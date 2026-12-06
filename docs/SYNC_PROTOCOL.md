# Protocol de sincronizare — Faza 3

> **Status:** implementat și testat local pe Android (emulator) + server ASP.NET
> Core cu SQLite. **Nu** a fost testat încă pe PostgreSQL real sau pe ZimaOS
> pentru codul Fazei 3. Nu se pretinde altceva.
>
> Documentul descrie comportamentul real al codului din
> `server/src/LectureCompanion.Server/Endpoints/` și
> `android/core/data/src/main/kotlin/com/lecturecompanion/core/data/sync/`.
> Contractul HTTP complet este în [`API_CONTRACT.md`](API_CONTRACT.md).

## 1. Scop

Sincronizare offline-first între aplicația Android și serverul self-hosted:

- metadata: materii, lecții, notițe, bookmarks, segmente de înregistrare;
- audio derivat (M4A) ca blob imuabil, verificat prin SHA-256;
- reluare după offline, întrerupere de rețea sau oprirea aplicației;
- conflicte explicite, fără suprascriere silent;
- ștergere logică cu coș de recuperare;
- asociere/revocare de dispozitive cu token-uri scoped.

Înregistrarea audio **nu depinde niciodată** de server. Motorul de sync citește
cozile locale și nu blochează captura.

## 2. Entități și identitate

| Tip canonic | Alias acceptat | Părinte |
|---|---|---|
| `course` | — | — |
| `lecture` | — | `course` |
| `note` | `quick_note` | `lecture` |
| `bookmark` | — | `lecture` |
| `recording_segment` | `segment` | `lecture` |

- ID-urile sunt UUIDv7 generate pe client (`UuidV7.generate`).
- Serverul normalizează aliasurile înainte de stocare; feed-ul folosește doar
  numele canonice.
- Ordinea de aplicare pe client: `course` → `lecture` → `note` / `bookmark` →
  `recording_segment`.

## 3. Versionare și feed

Fiecare entitate are:

| Câmp | Semnificație |
|---|---|
| `rev` | versiunea locală, incrementată la fiecare modificare |
| `synced_rev` | ultima versiune confirmată de server |
| `change_seq` | poziția globală în feed-ul serverului |
| `deleted_at` | tombstone local/server |

Reguli:

1. Clientul trimite `base_rev = synced_rev` (sau `0` pentru creare).
2. Serverul aplică operația doar dacă `base_rev` corespunde `rev`-ului curent.
3. La succes, serverul incrementează `rev` și alocă un `change_seq` global.
4. Clientul marchează `synced_rev` **după** răspunsul `applied`/`duplicate`.
5. `op_id` este UUIDv7 și face operația idempotentă. Serverul păstrează
   operațiile procesate și respinge un `op_id` refolosit de alt dispozitiv.
6. `Idempotency-Key` pe batch face retrimiterea aceluiași request să returneze
   exact același răspuns, fără un al doilea `change_seq`.

## 4. Push

`POST /api/v1/sync/push` cu `Authorization: Bearer <device-token>`,
`X-Protocol-Version: 1` și opțional `Idempotency-Key`.

```json
{
  "batch_id": "0193...",
  "client_time": "2026-11-24T11:06:00.000Z",
  "ops": [
    {
      "op_id": "0193...",
      "entity_type": "note",
      "entity_id": "0193...",
      "op": "upsert",
      "base_rev": 0,
      "payload": { "id": "...", "lecture_id": "...", "body": "..." }
    }
  ]
}
```

Răspuns per operație:

| `status` | Semnificație | Client |
|---|---|---|
| `applied` | aplicat, are `rev` + `change_seq` | marchează `synced_rev` |
| `duplicate` | `op_id` deja procesat | marchează ca trimis |
| `conflict` | `base_rev` diferit | creează conflict local |
| `rejected` | validare eșuată | nu retrimite automat |
| `not_found` | părintele/entitatea lipsește | sincronizează părintele întâi |

Conflictul include `current` (starea serverului, dacă există) și
`current_deleted`. Serverul nu suprascrie și nu rezolvă conflictul în locul
utilizatorului.

### 4.1 Ordine și batch-uri

- Android trimite maximum **100** operații per batch.
- Push-ul rulează în runde (maximum 20) până când coada nu mai are rânduri
  `PENDING` scadente.
- `ops` goale sunt respinse cu `validation_failed`.
- Peste `Sync:MaxPushOps` (implicit 500) → `413 payload.too_large`.
- Peste 60 push-uri/minut/dispozitiv → `429 rate_limited`.

## 5. Pull

`GET /api/v1/sync/changes?since=<cursor>&limit=200&include_deleted=true`.

- `since = 0` cere snapshot-ul inițial.
- `next_since` este ultimul `change_seq` din pagină (sau cursorul primit dacă
  pagina este goală).
- `has_more` indică dacă mai există pagini.
- Android aplică pagina într-o singură tranzacție Room, ordonând părintele
  înaintea copilului, și scrie cursorul în aceeași tranzacție. Dacă tranzacția
  eșuează, cursorul nu avansează.
- Un `change_seq` deja aplicat ( `synced_rev >= rev` ) este ignorat.
- `include_deleted=false` filtrează tombstone-urile; clientul folosește
  întotdeauna `true` pentru a putea aplica ștergerile.

## 6. Conflicte

Conflictul apare când:

1. `base_rev` trimis nu corespunde `rev`-ului serverului; sau
2. în timpul pull-ului, entitatea are modificări locale nesincronizate.

Politica Android:

- Se păstrează **ambele** payload-uri în `sync_conflicts`:
  `local_payload`, `server_payload`, `server_rev`, `server_deleted`.
- Utilizatorul alege:
  - **Păstrează local** → operația este reintrodusă cu
    `base_rev = server_rev` și un `rev` local curent; următorul push o aplică.
  - **Folosește serverul** → payload-ul serverului este aplicat local (sau
    tombstone-ul, dacă `server_deleted`), iar operația locală este ștearsă.
- Nu există last-write-wins automat și nicio suprascriere silent.
- Conflictul rămâne vizibil în ecranul de sync până la o alegere explicită.

## 7. Ștergere, coș și restaurare

- Ștergerea este logică: `deleted_at` + `rev + 1`, apoi `op: "delete"`.
- Pe server, rândul rămâne în `SyncEntities` cu `DeletedAt`; feed-ul publică un
  tombstone (`deleted: true`, `payload: null`).
- Pe Android, ștergerea unei lecții mută audio în `filesDir/trash/<id>-<ts>/`
  și păstrează rândul cu `trash_path`. Fișierul **nu** este șters fizic.
- Restaurarea este explicită: fișierele sunt mutate înapoi, `deleted_at` este
  curățat, `rev` crește, iar un `upsert` este trimis la următorul sync.
- Serverul acceptă un `upsert` peste un tombstone dacă `base_rev` corespunde
  `rev`-ului tombstone-ului; entitatea redevine activă.
- Nu există ștergere permanentă automată în Faza 3. Curățarea manuală a
  coșului și GC-ul de blob-uri rămân pentru o fază ulterioară.

## 8. Blob-uri audio

Audio original ADTS rămâne local. Se sincronizează **M4A derivat** (playback)
ca blob imuabil.

### 8.1 Upload reluabil

1. `POST /api/v1/blobs/uploads` cu `sha256`, `size_bytes`, `mime_type`,
   `filename`.
   - `201` = sesiune nouă;
   - `200` = blob deja prezent (`already_present`) sau sesiune deschisă
     reluată cu `offset` curent.
2. `PATCH /api/v1/blobs/uploads/{id}` cu `Upload-Offset` și maximum 8 MiB.
   - `200 { offset }` = acceptat;
   - `409 blob.offset_mismatch` include `expected_offset`; clientul sare la el;
   - `410 blob.upload_expired` / `404` → se creează o sesiune nouă.
3. `POST /api/v1/blobs/uploads/{id}/complete`:
   - serverul recalculează SHA-256 și dimensiunea;
   - succes → `{ blob_id, verified: true, size_bytes }`;
   - hash greșit → `422 blob.checksum_mismatch`, fișierul parțial este șters;
   - apel repetat pe o sesiune completă → același rezultat (idempotent).
4. Android păstrează `upload_id` și `offset` în `blob_uploads`; după o
   întrerupere, reia de la offset, nu de la zero.
5. La `blob.upload_expired`/`not_found`, Android resetează offset-ul și
   recreează sesiunea; la `checksum_mismatch` reîncearcă de maximum 5 ori,
   apoi marchează `FAILED` și nu mai blochează restul cozii.

### 8.2 Download

`GET /api/v1/blobs/{sha256}` cu `blob:read`, suport `Range`, `ETag` = SHA-256.
`GET /api/v1/blobs/{sha256}/meta` returnează dimensiunea, MIME și data creării.

Android descarcă audio pentru lecțiile primite de la server (payload-ul conține
`audio_sha256` și `audio_size_bytes`, salvate acum în coloanele `audio_*` ale
lecției):

1. Dacă fișierul final lipsește, se folosește `lecture.m4a.download.part`.
2. Lungimea fișierului `.part` este trimisă ca `Range: bytes=<offset>-`; un
   răspuns `206` continuă descărcarea, un `200` o reia de la zero.
3. Înainte de orice scriere se verifică spațiul liber (dimensiune rămasă +
   16 MiB marjă); dacă nu încape, descărcarea este amânată și sync-ul continuă.
4. După transfer se verifică dimensiunea și SHA-256. Fișierul este mutat la
   `lecture.m4a` și `playback_path` este setat **numai** dacă hash-ul coincide.
5. Un transfer întrerupt păstrează `.part`; următorul sync reia de la offset.
   Un hash greșit șterge `.part` și reîncearcă de maximum 5 ori.

Testat pe Xiaomi 14: `Range` real (206, offset 100 000), reluare dintr-un
`.part` de 80 000 bytes, gardă de spațiu cu un blob de 10 TB declarat, SHA-256
identic și redare prin `MediaMetadataRetriever`.

### 8.3 Checksum

- SHA-256 este calculat local înainte de upload.
- Serverul verifică hash-ul și dimensiunea la `complete`.
- Un blob verificat nu este rescris; `already_present` evită duplicarea.
- Testul E2E a comparat `audio_sha256` din payload-ul lecției cu hash-ul
  fișierului și a confirmat `size_bytes` prin `/meta`.

## 9. Client offline-first

### 9.1 Outbox

- `sync_outbox` conține `op_id`, tip, id, `op`, `base_rev`, `local_rev`,
  `state`, `attempts`, `next_attempt_at`, `last_error`.
- Stări: `PENDING`, `IN_FLIGHT`, `CONFLICT`, `REJECTED`.
- `materializeMetadata()` scanează rândurile cu `rev != synced_rev` și creează
  sau actualizează operația. O operație `REJECTED` este reîncercată doar dacă
  utilizatorul a produs o versiune locală mai nouă.

### 9.2 Backoff

- Exponential: `1s * 2^attempts`, plafon 5 minute.
- `NetworkException`, `5xx` și `429` sunt retryable; `4xx` de validare nu.
- Un upload întrerupt păstrează `upload_id` + `offset` și este reluat.

### 9.3 Wi-Fi și automatizare

- `syncOnWifiOnly` → WorkManager `NetworkType.UNMETERED` și verificare
  `ConnectivityManager` la sync-ul manual.
- `automaticSync` → worker periodic la 15 minute, backoff exponențial.
- `offlineOnly` → niciun sync; starea este `DISABLED`.
- Sincronizarea manuală funcționează și când `automaticSync` este oprit.

### 9.4 Stare vizibilă

Ecranul de sync afișează:

- `IDLE`, `RUNNING`, `SUCCESS`, `OFFLINE`, `ERROR`, `DISABLED`,
  `NOT_CONFIGURED`, `NOT_PAIRED`, `WAITING_FOR_WIFI`, `PENDING_APPROVAL`;
- ultima sincronizare, operații în așteptare, blob-uri în așteptare, conflicte,
  operații respinse și ultima eroare;
- pairing pending, aprobare, rotație token, deconectare;
- lista conflictelor cu „păstrează local” / „folosește serverul”;
- nota explicită că înregistrarea nu depinde de server și că nu există E2EE.

## 10. Asociere și autentificare

1. Adminul creează un cod de 8 caractere (TTL 10 min) prin
   `POST /api/v1/admin/pairing-codes`, cu bearer `LC_ADMIN_TOKEN`.
2. Serverul returnează codul o singură dată + `qr_payload`
   (`lecturecompanion://pair?u=...&c=...&fp=...`).
3. Android introduce codul manual (scanarea QR nu este încă implementată) și
   primește `pairing_secret`.
4. Adminul aprobă explicit; Android cere tokenul cu `X-Pairing-Secret`.
5. Tokenul opac este returnat o singură dată și salvat criptat în Keystore.
6. Serverul stochează doar `SHA-256(token)` + prefix.
7. Scopes: `sync:read`, `sync:write`, `blob:read`, `blob:write`.
8. Revocare admin sau self-revoke → `401 auth.revoked` imediat.
9. Rotația tokenului invalidează tokenul vechi imediat.

## 11. Configurare relevantă

| Cheie | Implicit | Efect |
|---|---|---|
| `LC_ADMIN_TOKEN` | — | bearer admin; obligatoriu în Production, min. 24 caractere |
| `LC_PUBLIC_URL` | gol | URL-ul din QR; gol = derivat din request |
| `LC_TLS_CA_SPKI_SHA256` | gol | pin CA hex, inclus în QR dacă e setat |
| `Storage:BlobRoot` | `data/blobs` | directorul blob-urilor |
| `Storage:QuotaBytes` | `0` | cotă aplicație; `0` = doar spațiu liber |
| `Storage:MaxBlobBytes` | 4 GiB | limită per fișier |
| `Storage:MaxChunkBytes` | 8 MiB | limită per chunk |
| `Sync:MaxPushOps` | 500 | operații per push |
| `Sync:PushRateLimitPerMinute` | 60 | rate per dispozitiv |
| `Pairing:CodeTtlSeconds` | 600 | TTL cod |
| `Pairing:RedeemRateLimitPerTenMinutes` | 5 | rate redeem per IP |
| `Database:Provider` | `postgres` | `sqlite` pentru teste |
| `Database:AutoMigrate` | `true` | migrare la startup |

## 12. Endpoint-uri implementate

| Metodă | Rută | Scope |
|---|---|---|
| GET | `/healthz`, `/readyz`, `/version` | — |
| POST | `/api/v1/admin/pairing-codes` | admin |
| GET | `/api/v1/admin/pairing-codes` | admin |
| POST | `/api/v1/admin/pairing-codes/{id}/approve` | admin |
| POST | `/api/v1/admin/pairing-codes/{id}/deny` | admin |
| GET | `/api/v1/admin/devices` | admin |
| POST | `/api/v1/admin/devices/{id}/revoke` | admin |
| GET | `/api/v1/admin/status` | admin |
| POST | `/api/v1/pairing/redeem` | — (rate-limited) |
| POST | `/api/v1/pairing/{id}/token` | pairing secret |
| POST | `/api/v1/devices/self/token/rotate` | `sync:read` |
| POST | `/api/v1/devices/self/revoke` | `sync:read` |
| GET | `/api/v1/sync/status` | `sync:read` |
| GET | `/api/v1/sync/changes` | `sync:read` |
| POST | `/api/v1/sync/push` | `sync:write` |
| POST | `/api/v1/blobs/uploads` | `blob:write` |
| PATCH | `/api/v1/blobs/uploads/{id}` | `blob:write` |
| POST | `/api/v1/blobs/uploads/{id}/complete` | `blob:write` |
| GET | `/api/v1/blobs/{sha256}` | `blob:read` |
| GET | `/api/v1/blobs/{sha256}/meta` | `blob:read` |

Toate rutele de sync/blob/self cer `X-Protocol-Version: 1`.

## 13. Dovezi de test (rulate)

| Test | Rezultat |
|---|---|
| `dotnet test server/LectureCompanion.Server.slnx` | **10/10** — pairing/revocare, push/idempotență/conflict, feed, blob resume/checksum/range, persistență după restart (SQLite) |
| Android JVM (`core:domain`, `core:data`, `app`) | **46/46** |
| Android instrumented (`core:data`, emulator API 37) | **24 total, 20 rulate, 4 sărite** — `SyncEngineTest` **8** (push + audio resume, conflict/keep-local, offline/retry, pull părinte-înainte-copil, download + reluare + checksum), `RoomPersistenceTest` 5, `RecoveryIntegrationTest` 3, `BlobDownloadHttpTest` 1 (socket întrerupt real), `SyncE2ETest` 1, restul migrare/remux; `ZimaOsDeviceTest` este sărit fără argumente |
| Xiaomi 14 ↔ ZimaOS (TLS + pin) | **5/5** — `fullFlow` (pairing/aprobare/notă/upload/offline/conflict/download/revocare), `adminRevocation`, `rangeResumeAndStorageGuard`, `unknownCertificateIsRejected`, `BlobDownloadHttpTest` |
| Backend ZimaOS | PostgreSQL 18 + migrare `Phase3Sync`; backup restic și restaurare izolată verificate |

Testul E2E a rulat cu serverul pe `127.0.0.1:5199` (emulator `10.0.2.2`) și
SQLite. Scriptul de pornire este `scripts/run-phase3-e2e.ps1`. A necesitat
permisiunea `INTERNET` și, pe API 37, grantul runtime
`ACCESS_LOCAL_NETWORK` pentru APK-ul de test (targetSdk 37); aplicația are
targetSdk 36 și primește grantul implicit prin `INTERNET`.

## 14. Limitări cunoscute

- `docker compose config` a fost rulat pe ZimaOS; validarea statică locală
  `scripts/validate_compose.py` rămâne utilă pentru CI.
- Scanarea QR în Android nu este implementată; codul se introduce manual.
- Nu există E2EE: serverul poate citi metadata și audio.
- Nu există GC pentru blob-uri orfane și nu există ștergere permanentă
  automată a coșului.
- Pinning-ul Android acceptă pin-ul pe orice certificat din lanț; în practică se
  folosește certificatul **intermediate** în hex.
- Tokenul admin este un bearer din mediu, nu sesiunea dashboard din contract.
- Garda de spațiu a fost testată cu un blob peste capacitatea liberă, nu prin
  umplerea fizică a telefonului.
- Descărcarea nu are încă politică de păstrare/evictare locală (audio rămâne
  pe telefon până la ștergerea lecției).

## Candidatul 0.8.0 · materiale de studiu

Tipul `study_material` reutilizează operațiile, cursorul incremental, reviziile, tombstone-urile și deduplicarea existentă. Manifestul JSON are `lectureId`, `kind`, `title`, `createdAt`, `sha256` și `sizeBytes`. `kind` poate fi `transcript`, `lesson`, `flashcard`, `quiz`, `quiz_result` sau `pdf`. Datele JSON includ conținutul și referințele către sursă. Fișierul PDF circulă prin endpointurile de blob cu hash verificat.

Windows generează și poate modifica materialele offline. Sync trimite numai o revizie al cărei conținut s-a schimbat. Android consultă copia locală după verificarea hash-ului și lungimii. Într-un conflict, Windows păstrează ambele manifeste până la alegerea utilizatorului. Clienții remediați reiau feed-ul la prima migrare pentru a recupera tipul nou. Operațiile offline recunoscute anterior rămân în coadă dacă au modificări mai noi.
