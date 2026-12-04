# Raport final Faza 3 — integrare reală ZimaOS + Xiaomi 14

Data: **24 noiembrie 2026**
Autor: agent (OpenCode), la cererea utilizatorului
Statut: **implementat și testat pe hardware real; acceptare pending**

> Acest raport completează [`PHASE_03_REPORT.md`](PHASE_03_REPORT.md) (testele
> locale SQLite + emulator) și înlocuiește afirmațiile „netestat pe ZimaOS”.
> Toate rezultatele de mai jos provin din comenzi rulate efectiv pe ZimaOS
> (`192.168.1.134`) și pe Xiaomi 14 (`f3b6d9f0`). Ce nu a fost rulat este
> marcat explicit în §11.

## 1. Rezumat

| Obiectiv | Rezultat |
|---|---|
| Deployment ZimaOS pentru codul Fazei 3 | ✅ imagine `lecturecompanion-api` 0.3.0, stack pornit |
| Migrarea `Phase3Sync` pe PostgreSQL 18 real | ✅ aplicată la startup, verificată în `__EFMigrationsHistory` |
| Pairing + aprobare + token în Keystore | ✅ pe Xiaomi 14, aprobare externă |
| Sync notă + upload audio prin TLS cu pin | ✅ |
| Offline + retry | ✅ notă păstrată local, urcată după revenire |
| Conflict + „păstrează local” | ✅ conflict real generat de un al doilea client |
| Download audio cu SHA-256, reluare, redare | ✅ inclusiv `Range` real și gardă de spațiu |
| Revocare self + admin | ✅ token respins cu `401` |
| Backup criptat + restaurare izolată | ✅ count-uri și SHA identice, API temporar `ready` |
| Rotație leaf + rotație CA | ✅ fără re-pin la leaf; cu re-pin la CA |
| Securitatea tokenului admin | ✅ 256 biți, rotație, fără loguri, separat de dispozitive |
| Servicii ZimaOS existente | ✅ neafectate (aceleași containere înainte/după) |

## 2. Mediu

| Element | Valoare |
|---|---|
| Server | ZimaCube, ZimaOS 1.8.0, Linux 6.18.9 x86_64, 4 nuclee, 11 GiB RAM |
| Docker / Compose | 27.5.1 / plugin 2.32.4 (`/usr/lib/docker/cli-plugins`) |
| API | `lecturecompanion-api`, versiune **0.3.0**, ASP.NET Core 10 |
| Bază de date | PostgreSQL **18** (`postgres:18-alpine`), volum `lc_pgdata` |
| TLS | Caddy 2, CA internă (root + intermediate), leaf reînnoit |
| Telefon | Xiaomi 14 `23127PN0CG` (`houji`), **Android 16 / SDK 36**, USB |
| Client test | `ZimaOsDeviceTest` + `BlobDownloadHttpTest` rulate cu `am instrument` |

## 3. Deployment ZimaOS

Sursele au fost sincronizate în `/DATA/AppData/lecturecompanion/app`, cu backup
prealabil `app.bak-20261124-200907`. `.env` conține `LC_ADMIN_TOKEN` generat pe
server (32 bytes CSPRNG → 64 hex) și pin-ul intermediate.

```bash
export HOME=/DATA/AppData/lecturecompanion/home
cd /DATA/AppData/lecturecompanion/app
docker compose config -q        # exit 0
docker compose build api        # OK
docker compose up -d
```

Log API:

```text
Applying migration '20261124160507_Phase3Sync'.
Now listening on: http://[::]:8080
Hosting environment: Production
```

### 3.1 Dovezi

| Verificare | Rezultat |
|---|---|
| `/api/v1/version` | `{"name":"lecturecompanion-server","version":"0.3.0","api":"v1"}` |
| `/healthz`, `/readyz` | `ok`, `ready` |
| Migrări | `20261124110526_InitialCreate`, `20261124160507_Phase3Sync` |
| Tabele | `blobs`, `blob_uploads`, `devices`, `pairing_codes`, `sync_entities`, `sync_changes`, `processed_operations`, `idempotency_records`, `__EFMigrationsHistory` |
| `5432` din LAN | închis |
| `8080` din LAN | închis |
| `18443` | deschis (Caddy, TLS) |
| Alte containere | aceleași 14, niciunul oprit/modificat |
| `config -q` | exit 0 |
| Pin în `.env` | `LC_TLS_CA_SPKI_SHA256` = pin intermediate |

> Capcană reală: dacă `LC_ADMIN_TOKEN` este exportat în shell, `${LC_ADMIN_TOKEN}`
> din compose folosește valoarea din shell, nu din `.env`. Rotația se face cu
> `env -u LC_ADMIN_TOKEN docker compose up -d --force-recreate api`.

## 4. Pairing și sincronizare pe Xiaomi 14

Pairing-ul a fost aprobat **din exterior** (API admin cu bearer, prin SSH/TLS)
în timp ce testul aștepta. Testul nu are token de admin și nu se poate aproba
singur.

### 4.1 `fullFlow` — OK

1. `engine.pair()` → `Pending`; tokenul lipsește înainte de aprobare.
2. Polling `checkPairing()` → `Paired` după aprobare.
3. Tokenul este încifrat AES-GCM; preferințele conțin ciphertext, nu tokenul;
   aliasul `lecturecompanion_device_credentials` există în AndroidKeyStore.
4. `status` cu pin corect → OK; cu pin greșit → `Certificate pin mismatch`.
5. Notă + lecție sincronizate; `audio_sha256` și `audio_size_bytes` prezente în
   payload-ul de pe server.
6. M4A generat pe telefon (AAC 44,1 kHz, 2 s) urcat cu checksum; serverul a
   confirmat `COMPLETED`.
7. Server oprit logic (URL unreachable): sync `OFFLINE`, nota rămâne local;
   după revenire, retry `SUCCESS` și nota apare în feed.
8. Al doilea client modifică lecția pe server; editarea locală produce conflict
   real; „păstrează local” → re-queue → titlul final pe server este cel local.
9. Bază Room nouă + fișier audio șters → sync descarcă blob-ul, SHA-256 identic,
   `MediaMetadataRetriever` raportează durată > 500 ms.
10. `unpair()` → tokenul vechi primește `401`.

Durată: **~17–21 s** pe rețeaua LAN.

### 4.2 Revocare din admin — OK

`adminRevocation`: după ce adminul a revocat dispozitivul, testul a observat
`401` la următorul `status`, fără a modifica local tokenul.

### 4.3 Cazuri-limită — OK

`rangeResumeAndStorageGuard`:

- `Range: bytes=100000-` pe ZimaOS → `206`, `Content-Range` corect, SHA-ul
  porțiunii identic;
- download întrerupt simulat printr-un `.part` de 80 000 bytes → reluare și
  fișier final identic cu originalul;
- lecție falsă cu `audio_size_bytes = 10 TB` → garda de spațiu refuză înainte
  de orice scriere, sync-ul continuă, lecția reală se descarcă.

## 5. Download audio — implementare

Adăugat în Faza 3 finală, fără a rescrie sync-ul existent:

- coloane aditive `audio_sha256`, `audio_size_bytes`, `audio_mime_type` pe
  `lectures`; migrare Room **3 → 4** (`MIGRATION_3_4`);
- `HttpSyncApi.downloadBlob(...)` cu `Range`, `206`/`200`, `Content-Range`,
  scriere streaming în fișier;
- `SyncEngine.downloadBlobs()`:
  - `.part` separat (`lecture.m4a.download.part`) ca offset de reluare;
  - verificare spațiu liber (rămas + 16 MiB) înainte de transfer;
  - verificare dimensiune + SHA-256 înainte de mutarea în `lecture.m4a`;
  - maxim 5 încercări la checksum greșit; eroarea este vizibilă în sync;
  - `playback_path` se setează doar după verificare;
- UI: „Audio de descărcat: N” în ecranul de sync.

### 5.1 Dovezi

| Test | Rezultat |
|---|---|
| `BlobDownloadHttpTest` (emulator + telefon) | socket real care închide conexiunea la mijloc; `.part` păstrat; reluare cu `Range`; fișier final identic |
| `SyncEngineTest` (4 teste noi) | download cu SHA, reluare din `.part`, întrerupere de rețea + retry, checksum greșit nu se atașează |
| Xiaomi 14 ↔ ZimaOS | `Range` 206 real, reluare, SHA, redare, gardă de spațiu |
| Lint | 0 erori, 37 warnings, 2 hints |

## 6. Backup și restaurare

Implementat `server/scripts/backup.sh` (restic 0.20.0, container efemer).

```bash
/DATA/AppData/lecturecompanion/bin/backup.sh
# snapshot 30896512 saved
# restic check: no errors were found
```

Conținut: `db.dump` (`pg_dump -Fc`), `blobs.tar.gz` (volumul `lc_blobs`),
`config.tar.gz` (`.env`, compose, Caddyfile, exemplu), `manifest.txt`
(SHA-256 + count-uri).

### 6.1 Restaurare izolată (executată)

1. `restic restore latest` → `sha256sum -c` pe manifest: **toate OK**.
2. PostgreSQL separat (`lc_restore_test_pg`), `pg_restore --clean --if-exists`.
3. Count-uri producție = restaurare: `devices=1`, `courses=1`, `lectures=1`,
   `notes=2`, `blobs=1`, `blob_bytes=17657`.
4. Blob restaurat: SHA-256 `c0d7ca08…b60be15`, identic cu DB.
5. API temporar pe `127.0.0.1:18080`: `/readyz` → `ready`,
   `/api/v1/admin/status` → `database: ok`, `blob_storage: ok`,
   lista de dispozitive conține dispozitivul revocat.
6. Containerele și volumul temporar au fost șterse.

## 7. TLS și pinning

| Moment | Pin intermediate | Rezultat Android |
|---|---|---|
| Inițial | `a4cc61d7…1b97ea` | fullFlow OK |
| După rotația leaf | `a4cc61d7…1b97ea` | fullFlow OK (fără modificări) |
| După rotația CA | `98806733…2c82` | pin vechi → `Certificate pin mismatch`; pin nou → fullFlow OK |

- Leaf: `0D:FA:50:86…` → `5D:7C:3D:9C…`, fără re-pin.
- Root-ul **nu** este trimis în handshake; de aceea pin-ul se pune pe
  certificatul **intermediate**.
- Rotația CA nu invalidează tokenurile: este nevoie doar de noul pin. Nu s-a
  făcut re-pairing.

## 8. Securitatea administratorului

| Verificare | Rezultat |
|---|---|
| Entropie | 32 bytes CSPRNG → 64 hex (256 biți) |
| Repository | absent; `.env` ignorat de Git |
| Loguri | **0** apariții |
| Fără token / cu token | `401` / `200` |
| Rotație | vechi `401`, nou `200` |
| Transport | doar HTTPS prin Caddy; `8080` nu este public |
| Separare | token dispozitiv pe `/admin/*` → `401`; token admin pe `/sync/*` → `401` |

## 9. Teste rulate (total)

| Suite | Rezultat |
|---|---|
| `dotnet test server/LectureCompanion.Server.slnx` (SQLite) | **10/10** |
| Android JVM (`core:domain`, `core:data`, `app`) | **46/46** |
| Android instrumentat emulator API 37 | **24 total: 20 rulate, 4 sărite**, 0 eșecuri |
| Xiaomi 14 ↔ ZimaOS | **5/5** (`fullFlow`, `adminRevocation`, `rangeResumeAndStorageGuard`, `unknownCertificateIsRejected`, `BlobDownloadHttpTest`) |
| `assembleDebug` + `lintDebug` | ✅ 0 erori / 37 warnings / 2 hints |
| `docker compose config -q` pe ZimaOS | ✅ |
| Backup + `restic check` | ✅ |
| Restaurare izolată | ✅ |

## 10. Fișiere modificate în această rundă

Android:

- `core/data/.../db/Entities.kt`, `Daos.kt`, `Migrations.kt`,
  `LectureCompanionDatabase.kt` — `audio_*` + migrare 3→4;
- `core/data/.../files/RecordingFiles.kt` — `.download.part`;
- `core/data/.../sync/SyncApi.kt` — `downloadBlob`, `DownloadResult`;
- `core/data/.../sync/SyncEngine.kt` — download, reluare, spațiu, erori vizibile;
- `core/data/.../sync/SyncPayloads.kt` — metadata audio în payload;
- UI sync (`SyncScreen.kt`, `SyncViewModel.kt`, `strings.xml`);
- teste: `SyncEngineTest` (+4), `BlobDownloadHttpTest`, `ZimaOsDeviceTest`,
  `SyncE2ETest`, `MigrationV1ToV2Test`.

Server / operațional:

- `server/scripts/backup.sh` (nou);
- `server/.env.example` — pin pe intermediate;
- `docs/ZIMAOS_DEPLOYMENT.md`, `docs/SECURITY.md`, `docs/SECURITY_DESIGN.md`,
  `docs/SYNC_PROTOCOL.md`, `docs/SETUP_ZIMAOS.md`, `docs/BUILD_AND_TEST.md`,
  `README.md`, `PHASE_TRACKER.md`.

## 11. Limitări și ce nu a fost executat

- **Backup offsite** și `restic forget --prune`: neexecutate; repo-ul este pe
  același disc.
- **Programarea zilnică** a backup-ului: script gata, cron neconfigurat.
- **Spațiu insuficient**: garda a fost testată cu un blob peste capacitatea
  liberă, nu prin umplerea fizică a telefonului.
- **Dashboard admin**: nu există; aprobarea/revocarea s-au făcut prin API.
- **E2EE**: nu există; serverul poate citi metadata și audio.
- **GC blob-uri / ștergere permanentă**: neimplementate.
- **T4 apel, T5 microfon ocupat, T9 2–3 h**: rămân din Faza 2.
- **Windows client**: pinning-ul și sync-ul Windows rămân pentru Faza 4.
- **Teste pe alt telefon**: doar Xiaomi 14.

## 12. Cerere de acceptare

Faza 3 este implementată, deployment-uită pe ZimaOS și testată pe hardware real
conform criteriilor din `prompts/PHASE_03_ZIMA_SYNC.md`. **Nu încep Faza 4**
până la acceptarea explicită.

Pentru acceptare, te rog confirmă:

1. deployment-ul ZimaOS și migrarea PostgreSQL 18;
2. pairing-ul, sync-ul, download-ul și revocarea pe Xiaomi 14;
3. backup-ul criptat și restaurarea izolată;
4. politica de pinning pe certificatul intermediate și procedura de re-pin;
5. limitările din §11 ca riscuri reziduale acceptate.
