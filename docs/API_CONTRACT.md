# Contract API — versiunea 1 (preliminar)

> **Statut:** implementat pentru Faza 3 (sync, pairing, blob-uri) și verificat
> cu teste de integrare pe SQLite; PostgreSQL real și deployment-ul ZimaOS nu
> au fost rulate pentru codul Fazei 3. Secțiunile marcate „neimplementat” sunt
> ținte, nu funcționalitate livrată. Contractul țintă complet (dashboard admin,
> backup, citire entități) rămâne pentru fazele următoare.
> **Regulă:** acest document și OpenAPI trebuie să rămână identice. Orice modificare de rută sau payload se face întâi în contract, apoi în cod.

## 1. Convenții generale

| Element | Valoare |
|---|---|
| Base URL | `https://<host>:<port>/api/v1` (host/port configurabile; candidat ZimaOS `https://192.168.1.134:18443/api/v1`, dar IP-ul nu se hardcodează) |
| Protocol | HTTPS obligatoriu în afara development-ului explicit |
| Format | JSON UTF-8; `Content-Type: application/json` |
| Versionare | prefix `/api/v1`; header `X-Protocol-Version: 1` |
| IDs | UUIDv7 string |
| Timp | ISO-8601 UTC cu milisecunde |
| Autentificare | `Authorization: Bearer <device-token>` |
| Request ID | `X-Request-Id` (client) / `X-Request-Id` (răspuns) |
| Idempotency | `Idempotency-Key` pentru `POST /sync/push` |
| Erori | RFC 9457 `application/problem+json` |
| Compresie | `gzip` pentru răspunsuri JSON mari, opțional |
| CORS | dezactivat implicit; clienții sunt native |

### 1.1 Headere de răspuns

```http
X-Request-Id: 0193a5c2-...
X-Protocol-Version: 1
Cache-Control: no-store
```

### 1.2 Formatul erorilor

```json
{
  "type": "https://lecturecompanion.local/errors/sync.rev_conflict",
  "title": "Conflict de versiune",
  "status": 409,
  "code": "sync.rev_conflict",
  "detail": "Entitatea a fost modificată de alt dispozitiv.",
  "instance": "/api/v1/sync/push",
  "request_id": "0193a5c2-...",
  "errors": [
    { "field": "ops[0].base_rev", "reason": "expected 4, got 3" }
  ]
}
```

## 2. Autentificare și asociere

### 2.1 Model

- Fiecare dispozitiv are un **token opac** de 32 bytes (base64url), generat de server.
- Serverul stochează doar `SHA-256(token)` și un prefix de 8 caractere pentru afișare.
- Tokenul are **scopes** și poate fi revocat oricând.
- Asocierea cere **cod temporar + aprobare explicită** pe server.
- Tokenul de dispozitiv se păstrează în Keystore (Android) / DPAPI (Windows).
- **Faza 3 (implementat):** tokenul Android este criptat AES-GCM cu o cheie
  non-exportabilă din AndroidKeyStore; tokenul în clar nu este scris pe disc.
- **Deviere Faza 3:** API-ul admin folosește un **bearer token** din
  `LC_ADMIN_TOKEN`, nu sesiunea cookie/Argon2id din contract. Dashboard-ul
  admin nu este implementat încă; tokenul este comparat în timp constant și
  este obligatoriu în `Production`. A se vedea §6.

### 2.2 Fluxul de asociere

```mermaid
sequenceDiagram
    autonumber
    actor U as Utilizator
    participant ADM as Dashboard server
    participant D as Dispozitiv nou
    participant S as Server

    U->>ADM: autentificare admin
    ADM->>S: POST /admin/pairing-codes
    S-->>ADM: cod 8 caractere + QR + expirare 10 min
    U->>D: scanează QR / introduce codul
    D->>S: POST /pairing/redeem {code, device}
    S-->>D: pairing_id + pairing_secret (short-lived)
    S-->>ADM: cerere pending
    U->>ADM: aprobă dispozitivul
    ADM->>S: POST /admin/pairing-codes/{id}/approve
    D->>S: POST /pairing/{id}/token (X-Pairing-Secret)
    S-->>D: device_token (o singură dată)
    D->>S: GET /sync/status (Bearer)
    S-->>D: 200 OK
```

### 2.3 `POST /admin/pairing-codes`

Autentificare: `Authorization: Bearer $LC_ADMIN_TOKEN` (Faza 3). Sesiunea admin
cookie/Argon2id este planificată, dar nu este implementată.

Request:

```json
{ "label": "Xiaomi 14", "expires_in_seconds": 600 }
```

Response `201`:

```json
{
  "pairing_id": "0193a5c2-7f10-7c3a-9d2e-1a2b3c4d5e6f",
  "code": "7K3M-9Q2P",
  "expires_at": "2026-11-24T10:25:00.000Z",
  "qr_payload": "lecturecompanion://pair?u=https%3A%2F%2F192.168.1.134%3A8443&c=7K3M-9Q2P&fp=SHA256%3Aab12..."
}
```

`code` este afișat o singură dată. Serverul păstrează doar hash-ul.

### 2.4 `POST /pairing/redeem`

Fără autentificare, rate-limited (5 încercări / 10 minute / IP).

```json
{
  "code": "7K3M-9Q2P",
  "device": {
    "name": "Xiaomi 14",
    "platform": "android",
    "app_version": "1.0.0",
    "public_key": "base64url-ed25519-opțional"
  }
}
```

Response `202`:

```json
{
  "pairing_id": "0193a5c2-...",
  "pairing_secret": "base64url-32-bytes",
  "status": "pending_approval",
  "expires_at": "2026-11-24T10:25:00.000Z"
}
```

Erori: `pairing.code_invalid` (404), `pairing.code_expired` (410), `pairing.code_used` (409), `rate_limited` (429).

**Faza 3:** `device.public_key` este acceptat și ignorat; nu există E2EE în v1.
Codul are 8 caractere normalizate (fără separator) și este stocat doar ca
`SHA-256`. Rate limit: 5 cereri / 10 minute / IP (`Pairing:RedeemRateLimitPerTenMinutes`).

### 2.5 `POST /pairing/{pairing_id}/token`

Header: `X-Pairing-Secret: <secret>`

Response `200` (o singură dată):

```json
{
  "device_id": "0193a5c2-...",
  "token": "base64url-32-bytes",
  "scopes": ["sync:read", "sync:write", "blob:read", "blob:write"],
  "server_time": "2026-11-24T10:16:00.000Z"
}
```

Dacă statusul este încă `pending_approval`: `202` cu `{ "status": "pending_approval" }`.
Dacă a fost refuzat: `403 pairing.denied`. Dacă a expirat: `410 pairing.expired`.
Dacă tokenul a fost deja emis: `409 pairing.used`. Dacă lipsește sau nu
corespunde secretul: `401 pairing.secret_missing` / `401 pairing.secret_invalid`.
Dacă cererea nu este încă aprobată: `409 pairing.not_approved`.

### 2.6 `POST /admin/pairing-codes/{pairing_id}/approve`

Autentificare: bearer admin (`LC_ADMIN_TOKEN`).

```json
{ "scopes": ["sync:read", "sync:write", "blob:read", "blob:write"] }
```

Response `200`: dispozitivul creat, fără token.

### 2.7 `POST /admin/pairing-codes/{pairing_id}/deny`

Autentificare: bearer admin. Response `204`.

### 2.8 `GET /admin/devices`

Autentificare: bearer admin.

Response `200`:

```json
{
  "devices": [
    {
      "id": "0193a5c2-...",
      "name": "Xiaomi 14",
      "platform": "android",
      "app_version": "1.0.0",
      "scopes": ["sync:read", "sync:write", "blob:read", "blob:write"],
      "status": "active",
      "paired_at": "2026-11-24T10:16:00.000Z",
      "last_seen_at": "2026-11-24T11:02:00.000Z",
      "revoked_at": null
    }
  ]
}
```

### 2.9 `POST /admin/devices/{device_id}/revoke`

Autentificare: bearer admin. Response `204`. Tokenul devine invalid imediat; sync-ul dispozitivului primește `401 auth.revoked`.

### 2.10 `POST /devices/self/token/rotate`

Autentificare: token curent (scope `sync:read`). Response `200` cu token nou; tokenul vechi este invalidat imediat. Utilizatorul este anunțat să actualizeze storage-ul securizat.

### 2.11 `POST /devices/self/revoke`

Autentificare: token curent (scope `sync:read`). Response `204`. Dispozitivul își
revocă propriul token; cererile următoare primesc `401 auth.revoked`. Android
apelează acest endpoint la „deconectare”, apoi șterge tokenul din Keystore.

## 3. Sincronizare

### 3.1 Model

- Feed global ordonat prin `change_seq`.
- Fiecare entitate are `rev` propriu.
- Clientul trimite `base_rev`; serverul respinge dacă nu corespunde.
- Operațiile au `op_id` UUIDv7 pentru idempotență. Înregistrările sunt păstrate în DB; **nu există încă un job de curățare la 30 zile** (țintă).
- Ștergerea este `op: "delete"` cu `deleted_at`; nu se trimite payload complet.
- **Tipuri canonice Faza 3:** `course`, `lecture`, `note`, `bookmark`,
  `recording_segment`. Aliasurile acceptate sunt `quick_note` → `note` și
  `segment` → `recording_segment`; serverul normalizează tipul înainte de
  stocare, astfel încât feed-ul conține doar numele canonice.
- `op_id` este unic global în tabela de operații procesate; un `op_id` refolosit
  de alt dispozitiv este respins (`rejected`), nu tratat ca duplicat.
- Serverul nu șterge fizic rândurile la `delete`: setează `DeletedAt`, crește
  `rev` și publică un tombstone (`deleted: true`, `payload: null`). Un `upsert`
  ulterior cu `base_rev` corect readuce entitatea (`DeletedAt = null`, `rev + 1`).

### 3.2 `GET /sync/status`

Autentificare: `sync:read`.

```json
{
  "protocol_version": 1,
  "server_time": "2026-11-24T11:05:00.000Z",
  "device_id": "0193a5c2-...",
  "latest_change_seq": 4821,
  "blob_storage": { "free_bytes": 182536110080, "used_bytes": 7843348480 },
  "limits": { "max_chunk_bytes": 8388608, "max_push_ops": 500, "max_blob_bytes": 4294967296 }
}
```

`blob_storage.used_bytes` este suma blob-urilor înregistrate, iar
`free_bytes` spațiul liber al volumului. Android folosește `limits` pentru
chunk-size și pentru a evita trimiterea unui fișier peste `max_blob_bytes`.

### 3.3 `GET /sync/changes`

Autentificare: `sync:read`.

| Parametru | Tip | Implicit | Note |
|---|---|---|---|
| `since` | int64 | `0` | cursor; `0` = snapshot inițial |
| `limit` | int | `200` | max 500 |
| `types` | csv | toate | valorile canonice: `course,lecture,note,bookmark,recording_segment`; aliasurile sunt normalizate |
| `include_deleted` | bool | `true` | tombstone-uri |

Response `200`:

```json
{
  "protocol_version": 1,
  "next_since": 4821,
  "has_more": true,
  "changes": [
    {
      "change_seq": 4820,
      "entity_type": "lecture",
      "entity_id": "0193a5c2-...",
      "op": "upsert",
      "rev": 4,
      "deleted": false,
      "payload": { "...": "entitatea completă" }
    },
    {
      "change_seq": 4821,
      "entity_type": "bookmark",
      "entity_id": "0193a5c2-...",
      "op": "delete",
      "rev": 2,
      "deleted": true,
      "payload": null
    }
  ]
}
```

**Regulă:** clientul aplică în ordinea `change_seq` și avansează cursorul doar după commit local.

**Faza 3:** `next_since` este ultimul `change_seq` returnat (sau cursorul
primit dacă pagina este goală). Android aplică într-o singură tranzacție Room,
ordonând părintele înaintea copilului (`course` → `lecture` → `note`/`bookmark`
→ `recording_segment`) și scrie cursorul în aceeași tranzacție.

### 3.4 `POST /sync/push`

Autentificare: `sync:write`.
Header: `Idempotency-Key: <uuid>` (opțional, dar recomandat; același batch retrimis nu se aplică de două ori).

Request:

```json
{
  "batch_id": "0193a5c2-...",
  "client_time": "2026-11-24T11:06:00.000Z",
  "ops": [
    {
      "op_id": "0193a5c2-aaaa-...",
      "entity_type": "quick_note",
      "entity_id": "0193a5c2-bbbb-...",
      "op": "upsert",
      "base_rev": 0,
      "payload": { "...": "entitatea" }
    }
  ]
}
```

Response `200`:

```json
{
  "server_time": "2026-11-24T11:06:01.000Z",
  "results": [
    {
      "op_id": "0193a5c2-aaaa-...",
      "status": "applied",
      "rev": 1,
      "change_seq": 4822
    }
  ]
}
```

Statusuri posibile per operație:

| Status | Semnificație | Acțiune client |
|---|---|---|
| `applied` | aplicat, `rev` nou | marchează op trimis |
| `duplicate` | `op_id` deja procesat | marchează op trimis |
| `conflict` | `base_rev` nu corespunde | creează copie de conflict, apoi push |
| `rejected` | validare/evaluare eșuată | nu retrimite automat; afișează eroarea |
| `not_found` | entitatea părinte lipsește | sincronizează părintele întâi |

Exemplu conflict:

```json
{
  "op_id": "0193a5c2-aaaa-...",
  "status": "conflict",
  "rev": 4,
  "current": { "...": "starea curentă de pe server" },
  "current_deleted": false,
  "detail": "base_rev=3, server rev=4"
}
```

`current_deleted` este `true` când serverul are un tombstone; atunci `current`
poate lipsi. Android păstrează ambele părți în `sync_conflicts` și oferă
„păstrează local” sau „folosește serverul”; nu suprascrie silent.

**Regulă:** serverul nu suprascrie silent. Clientul decide: păstrează ambele (copie), renunță sau merge manual.

**Faza 3 — idempotență:** `Idempotency-Key` este hash-uit împreună cu
`device_id`, iar răspunsul este returnat identic la retry. `op_id` este verificat
și individual: un duplicat al aceluiași dispozitiv primește `duplicate` cu
`rev`/`change_seq` originale. Retrimiterea aceluiași batch nu creează un al
doilea `change_seq`.

### 3.5 Limite

| Limită | Valoare | Comportament |
|---|---|---|
| operații per push | 500 (`Sync:MaxPushOps`) | `413 payload.too_large` |
| body JSON per push | 32 MiB (Kestrel) | `413` |
| `since` în viitor | — | `400 sync.invalid_cursor` |
| rate | 60 push/min/dispozitiv (`Sync:PushRateLimitPerMinute`) | `429 rate_limited` |

Limita de body este impusă de Kestrel la nivel de request; nu există încă o
limită separată de 1 MiB per entitate. Android trimite maximum 100 operații
per batch și 8 MiB per chunk.

## 4. Blob-uri și upload reluabil

### 4.1 `POST /blobs/uploads`

Autentificare: `blob:write`.

```json
{
  "sha256": "ab12...64hex",
  "size_bytes": 104857600,
  "mime_type": "audio/mp4",
  "filename": "seg-0001.m4a"
}
```

Response `201` (sesiune nouă):

```json
{
  "upload_id": "0193a5c2-...",
  "offset": 0,
  "chunk_size": 8388608,
  "expires_at": "2026-11-24T12:06:00.000Z"
}
```

Response `200` (blob existent):

```json
{ "status": "already_present", "blob_id": "ab12...64hex" }
```

Erori: `blob.too_large` (413), `blob.invalid_sha256` (400), `quota.exceeded` (507).

**Faza 3:** dacă există deja o sesiune `open` pentru același dispozitiv, SHA-256
și dimensiune, serverul returnează `200` cu sesiunea existentă și `offset`
curent (reluare). Un blob deja verificat returnează `200 already_present`.
Sesiunile expiră după 1 oră de inactivitate; fiecare chunk acceptat reînnoiește
termenul.

### 4.2 `PATCH /blobs/uploads/{upload_id}`

Header: `Upload-Offset: <int64>`
Body: bytes `application/octet-stream` (max 8 MiB).

Response `200`:

```json
{ "offset": 8388608 }
```

Erori:

- `409 blob.offset_mismatch` cu `{ "expected_offset": 8388608 }`
- `404 blob.upload_not_found`
- `410 blob.upload_expired`
- `422 blob.chunk_too_large`
- `400 validation_failed` dacă lipsește `Upload-Offset`

### 4.3 `POST /blobs/uploads/{upload_id}/complete`

Response `200`:

```json
{ "blob_id": "ab12...64hex", "verified": true, "size_bytes": 104857600 }
```

Dacă hash-ul nu corespunde: `422 blob.checksum_mismatch`, sesiunea este anulată, fișierul parțial este șters.
Dacă lipsesc bytes: `409 blob.incomplete_upload` cu `expected_offset`.
Apelul este idempotent: o sesiune deja `completed` returnează același rezultat.

### 4.4 `GET /blobs/{sha256}`

Autentificare: `blob:read`. Suportă `Range: bytes=...`; răspuns `206 Partial Content` pentru range.
Headers: `ETag: "<sha256>"`, `Content-Length`, `Accept-Ranges: bytes`, `Content-Type` din blob.

### 4.5 `GET /blobs/{sha256}/meta`

```json
{ "blob_id": "ab12...", "size_bytes": 104857600, "mime_type": "audio/mp4", "created_at": "..." }
```

### 4.6 Reguli

- Blob-urile sunt imuabile; nu există `PUT` care să suprascrie.
- `filename` este doar metadată; calea pe disc este derivată din hash.
- Upload-urile expiră după 1 oră de inactivitate; un upload întrerupt se
  reia de la `offset`-ul confirmat, fără a rescrie chunk-urile deja primite.
- **Faza 3:** nu există încă un job de garbage collection pentru blob-uri fără
  referințe. Blob-urile rămân pe disc până la o operație manuală/admin
  viitoare; nu se șterg automat.

## 5. Citire entități (minimal)

> **Faza 3: neimplementat.** Nu există încă endpoint-uri `GET /courses`,
> `/lectures`, `/search` etc. Sincronizarea prin `/sync/changes` este singura
> cale de citire implementată. Tabelul de mai jos rămâne țintă pentru o fază
> ulterioară și nu trebuie folosit ca și cum ar exista.

Endpoint-uri pentru diagnostic, admin și viitoare integrări. **Sincronizarea rămâne mecanismul principal** pentru clienți.

| Rută | Scop |
|---|---|
| `GET /courses?semester_id=&include_archived=` | listă materii |
| `GET /courses/{id}` | detaliu |
| `GET /lectures?course_id=&limit=&offset=` | listă lecții |
| `GET /lectures/{id}` | detaliu |
| `GET /lectures/{id}/bundle` | lecție + înregistrări + bookmarks + notițe + rezumat curent |
| `GET /search?q=&type=&limit=` | căutare server-side în metadata (fără conținut audio) |

Nu există endpoint-uri de scriere în afara `/sync/push`; asta evită două căi de modificare și conflicte ascunse.

## 6. Admin

| Rută | Metodă | Scop |
|---|---|---|
| `/admin/status` | GET | stare DB, storage, versiune, uptime, ultimul `change_seq` |
| `/admin/devices` | GET | listă dispozitive |
| `/admin/devices/{id}/revoke` | POST | revocare |
| `/admin/pairing-codes` | POST | cod nou |
| `/admin/pairing-codes` | GET | ultimele 100 de cereri |
| `/admin/pairing-codes/{id}/approve` | POST | aprobare |
| `/admin/pairing-codes/{id}/deny` | POST | refuz |
| `/admin/audit?limit=` | GET | **neimplementat** în Faza 3 |
| `/admin/backup/status` | GET | **neimplementat** în Faza 3 |
| `/admin/backup/run` | POST | **neimplementat** în Faza 3 |

**Autentificare admin — deviere Faza 3:** toate rutele `/api/v1/admin/*` cer
`Authorization: Bearer $LC_ADMIN_TOKEN`. Tokenul vine din mediu, este comparat
în timp constant și trebuie să aibă minim 24 de caractere în `Production`;
serverul refuză pornirea dacă lipsește. Contractul țintă (parolă Argon2id,
sesiune cookie `lc_admin` HttpOnly/Secure/SameSite=Strict, CSRF, rate limit de
login) **nu este implementat**; dashboard-ul admin nu există încă. Această
deviere este intenționată pentru a nu livra un dashboard nesecurizat în Faza 3.

## 7. Health și versiune

> Endpoint-urile de health/version sunt la **rădăcina serverului** (`/healthz`, `/readyz`, `/version`), nu sub `/api/v1`. Dashboard-ul admin este la `/admin`; API-ul admin este sub `/api/v1/admin`.

### `GET /healthz`

Fără autentificare. Doar liveness.

```json
{ "status": "ok", "service": "lecturecompanion-server" }
```

### `GET /readyz`

Fără autentificare. Verifică DB + storage.

```json
{ "status": "ready", "service": "lecturecompanion-server" }
```

Răspuns `503` cu `status: "not_ready"` dacă DB sau directorul de blob-uri nu
este disponibil. Nu expune căi, credențe, număr de utilizatori sau detalii de
infrastructură.

### `GET /version`

```json
{ "name": "lecturecompanion-server", "version": "0.3.0", "api": "v1" }
```

## 8. Coduri de eroare

| Cod | HTTP | Semnificație |
|---|---|---|
| `validation_failed` | 400 | payload invalid |
| `auth.missing_token` | 401 | lipsește header-ul |
| `auth.invalid_token` | 401 | token necunoscut |
| `auth.revoked` | 401 | token revocat |
| `auth.insufficient_scope` | 403 | scope lipsă |
| `pairing.code_invalid` | 404 | cod inexistent |
| `pairing.code_expired` | 410 | cod expirat |
| `pairing.code_used` | 409 | cod deja folosit |
| `pairing.code_generation_failed` | 503 | coliziune repetată la generarea codului |
| `pairing.denied` | 403 | aprobare refuzată |
| `pairing.expired` | 410 | cerere expirată |
| `pairing.used` | 409 | token deja emis / emitere în curs |
| `pairing.not_redeemed` | 409 | aprobare înainte de introducerea codului |
| `pairing.not_approved` | 409 | token cerut înainte de aprobare |
| `pairing.secret_missing` | 401 | lipsește `X-Pairing-Secret` |
| `pairing.secret_invalid` | 401 | secret de asociere greșit |
| `admin.not_configured` | 503 | `LC_ADMIN_TOKEN` nu este setat |
| `device.not_found` | 404 | dispozitiv inexistent |
| `sync.invalid_cursor` | 400 | cursor invalid/viitor |
| `sync.rev_conflict` | 409 | rezervat; conflictul este raportat per operație cu `status: "conflict"` |
| `sync.op_rejected` | 422 | rezervat; operația respinsă este raportată cu `status: "rejected"` |
| `blob.invalid_sha256` | 400 | SHA-256 nu are 64 de caractere hex |
| `blob.upload_not_found` | 404 | sesiune de upload inexistentă |
| `blob.offset_mismatch` | 409 | offset greșit |
| `blob.checksum_mismatch` | 422 | SHA-256 nu corespunde |
| `blob.incomplete_upload` | 409 | au lipsit bytes la finalizare |
| `blob.too_large` | 413 | peste limită |
| `blob.chunk_too_large` | 422 | chunk peste `max_chunk_bytes` |
| `blob.upload_expired` | 410 | sesiune expirată |
| `quota.exceeded` | 507 | spațiu insuficient |
| `payload.too_large` | 413 | body prea mare |
| `rate_limited` | 429 | prea multe cereri |
| `protocol.unsupported` | 400 | versiune protocol necunoscută |
| `not_found` | 404 | resursă inexistentă |
| `internal_error` | 500 | eroare server (fără detalii sensibile) |
| `service_unavailable` | 503 | DB/storage indisponibil |

## 9. Securitate la nivel de transport și cerere

- TLS 1.2+; țintă TLS 1.3. Certificatul leaf este emis de Caddy cu CA internă; pinning-ul se face pe **SPKI-ul CA-ului**, nu pe leaf (care se rotește automat).
- **Faza 3:** Android acceptă pin-ul dacă SHA-256(SPKI) al oricărui certificat
  din lanțul prezentat corespunde valorii configurate (de regulă CA-ul). Se
  verifică și valabilitatea + semnăturile lanțului; hostname-ul este verificat
  de `HttpsURLConnection`. Formatul acceptat este **hex** (opțional prefix
  `SHA256:`); pin-ul base64 din script se convertește sau se folosește linia
  „SPKI SHA-256 (hex)”. Pin-ul de leaf funcționează, dar se rupe la reînnoire,
  deci nu este recomandat.
- HSTS doar dacă domeniul/TLS-ul este stabil; altfel se evită blocarea pe IP.
- Fără CORS pentru API-ul de dispozitiv; dashboard-ul admin are origine proprie.
- Toate request-urile au limită de dimensiune și timeout.
- Fișierele încărcate sunt validate prin hash + MIME + extensie; numele nu ajunge niciodată în cale.
- `request_id` se loghează; body-ul nu.
- Tokenurile nu apar în query string, logs sau mesaje de eroare.

## 10. Contractul engine-ului AI local

Base URL implicit: `http://127.0.0.1:8765/v1` (loopback-only).
Autentificare: `X-Engine-Key: <32-byte base64url>`, stocat prin DPAPI.
Nu este expus în LAN decât după activare explicită și asociere.

| Rută | Metodă | Scop |
|---|---|---|
| `/health` | GET | stare engine, modele încărcate, memorie |
| `/hardware` | GET | CPU, RAM, GPU, VRAM, recomandări |
| `/models` | GET | catalog + modele instalate |
| `/models/install` | POST | instalare cu consimțământ, hash, licență |
| `/models/{id}` | DELETE | ștergere model instalat |
| `/jobs` | POST | creează job ASR/LLM/TTS/index |
| `/jobs/{id}` | GET | stare + progres |
| `/jobs/{id}/cancel` | POST | anulare |
| `/jobs/{id}/result` | GET | artefacte + metadate |
| `/chat/stream` | POST | SSE pentru chat (Faza 7) |
| `/tts` | POST | sinteză vocală (Faza 7) |
| `/embeddings` | POST | embeddings (Faza 7) |

Exemplu job ASR:

```json
POST /v1/jobs
{
  "kind": "transcribe",
  "input": { "audio_path": "C:\\...\\seg-0001.m4a", "language": "ro" },
  "options": { "model_id": "whisper-large-v3-turbo-q5", "word_timestamps": true }
}
```

```json
{
  "job_id": "0193a5c2-...",
  "state": "queued",
  "progress": 0
}
```

**Regulă:** engine-ul nu primește căi arbitrare din UI fără validare; căile sunt în directorul bibliotecii sau în cache-ul engine-ului. Nu se acceptă URL-uri externe.

## 11. Versionare și compatibilitate

- `/api/v1` îngheață semantica la lansare; câmpurile noi sunt opționale și ignorate de clienții vechi.
- Ștergerea unui câmp sau schimbarea sensului cere `/api/v2`.
- `X-Protocol-Version` este obligatoriu pentru sync; serverul răspunde `400 protocol.unsupported` dacă nu îl cunoaște.
- OpenAPI are `info.version` semantic; fiecare schimbare este însoțită de exemplu și contract test.
- Clienții păstrează compatibilitate cel puțin cu ultimele două versiuni minore de server.

## 12. Livrabile Faza 1 pentru contract

1. `shared/contracts/openapi/lecture-companion.v1.yaml`
2. `shared/contracts/schemas/*.json` pentru fiecare entitate sincronizată
3. `shared/contracts/examples/*.json`
4. Validator automat (Python sau .NET) care verifică OpenAPI + exemplele.
5. Test de contract care compară modelele C#/Kotlin cu schemele.
6. Documentație generată din OpenAPI, fără duplicare manuală.


## Anexă — Contractele interne AI Studio AS-03

AS-03 adaugă contractele locale v2 în `LectureCompanion.Core`. Fluxul HTTP actual `/v1/jobs/lesson`, formatul salvat v1 și exportul v1 își păstrează contractele. Anexa descrie granițele interne pentru Windows.

```mermaid
flowchart LR
    A["Snapshot aprobat al lecției"] --> B["Plan complet al ferestrelor"]
    B --> C["Aliasuri și text pentru model"]
    C --> D["JSON generat"]
    D --> E["Parsare și JSON Schema v2"]
    E --> F["DTO wire și normalizare"]
    A --> F
    B --> G["Registrul stării ferestrelor"]
    G --> F
    F --> H["Document canonic validat"]
    H --> I["WinUI și renderer PDF"]
    H --> J["Plic v2 cu hash-uri și registrul ferestrelor"]
    J --> E
```

| Graniță | Contract | Date și reguli |
| --- | --- | --- |
| Surse aprobate → generator | `StudyGuideSourceSnapshot` și `StudyGuideGenerationPlan` | Fragmente imutabile, hash-uri de conținut și snapshot, locatoare tipizate, aliasuri și plan cu context între 1 și 8.192. Toate fragmentele selectate trebuie să apară în plan. |
| Generator → model | `StudyGuideModelWindow` | Pentru fiecare fragment, modelul primește aliasul și textul. ID-urile reale, paginile, timestamp-urile și locatoarele rămân în snapshot. Cererea nu depinde de numele modelului. |
| Model → validare | Schema wire Draft 2020-12 cu `schemaVersion=2` | O singură schemă editabilă, folosită ca resursă în Core. Parsarea, validarea schemei și validarea semantică au etape de eroare distincte. [Schema v2](ai-studio/schemas/AI_STUDIO_STUDY_GUIDE_V2.schema.json) |
| Generare → publicare | `StudyGuideWindowOutcome` | Fiecare fereastră planificată are o stare. Rezultatul final cere cel puțin o fereastră procesată și admite o omisiune numai cu motiv explicit. O fereastră lipsă, eșuată, duplicată sau în așteptare blochează publicarea. Referințele factuale trebuie să provină din ferestre procesate. |
| Validare → PDF/WinUI | `ValidatedStudyGuide.Document` | Capitole și blocuri tipizate, definiții, formule, tabele, grafuri și citări cu locatoare interne. Proveniența stabilește ce etichetă se afișează. Layout-ul și numerotarea vizuală aparțin rendererului. |
| Validare → persistență | `StudyGuideContract.Serialize` și `ReadV2` | Plicul stochează versiunea 2, `promptVersion=study-guide-v2`, hash-urile snapshot-ului și planului, registrul ferestrelor și payload-ul wire validat. Citirea reconstruiește documentul în aceeași ordine numai cu snapshot-ul și planul original, prin aceeași validare. |

Blocul canonic `StudyGuideNumberedList` este disponibil pentru evoluția documentului de domeniu. Versiunea wire v2 din pachet acceptă `bulletList` și reprezintă formulele inline prin `equation`. Extinderea discriminatorilor wire cere o decizie de versionare. „Din curs” cere cel puțin o sursă reală dintr-o fereastră procesată. Pasajele `uncertain` sunt „De verificat”. Sintezele, glosarul și alte câmpuri fără proveniență factuală wire sunt tratate ca „Explicație AI” în modelul canonic.

AS-03 oferă codec-ul de persistență și contractele tipizate. Stocarea efectivă a snapshot-urilor, producerea rezultatelor de ferestre și conectarea generatorului la validare fac parte din etapele următoare. Rendererul și WinUI pot consuma documentul validat la integrarea lor.

## Anexă — Joburile de generare AI Studio AS-05

`StudyGuideWorkflow` fixează contextul AS-04 în profilul Windows, apoi trimite proiecția și ID-ul jobului către engine-ul local autentificat. Workerul verifică hash-urile snapshot-ului și ale planului și folosește tipul `study_guide_v2` în aceeași coadă SQLite. Formatul lecțiilor v1 rămâne disponibil prin ruta existentă.

| Operațiune | Contract intern |
| --- | --- |
| Pornire | `POST /v2/jobs/study-guide` primește `StudyGuideJobRequest`. O cerere identică pentru același ID este idempotentă. Contextul trebuie să se încadreze în intervalul validat de până la 8.192 de tokeni. |
| Progres, pause, cancel, resume, retry | Rutele existente `/v1/jobs/{id}` și subrutele jobului. `cancel_requested` și `pause_requested` indică o cerere în așteptare. Jobul păstrează ultimul checkpoint validat, inclusiv după anulare, și poate fi reîncercat. |
| Rezultat | `GET /v1/jobs/{id}/result` livrează plicul v2 numai după starea `completed` cu etapa `ready_for_preview`. `StudyGuideWorkflow.ReadAsync` reconstruiește documentul canonic prin verificarea plicului față de snapshot-ul local original. |
| Revizuire | `POST /v2/jobs/study-guide/{id}/chapters` cu `chapterId` creează un job separat. Referințele către părinte și către snapshot-ul inițial se păstrează. Rezultatul anterior rămâne disponibil. |

Map selectează indicii unor pasaje și teme copiate din fragmente. Reduce redactează explicațiile pe unități mici și primește textul fixat integral al ferestrei. Citatele, definițiile și notațiile explicite sunt atașate de backend cu aliasurile lor. O fereastră eșuată blochează publicarea. Un artefact opțional nevalid poate fi omis cu avertisment, iar dovezile valide din fereastră rămân în document. Plicul include modelul, quantizarea, opțiunile, versiunile, metricele și trasabilitatea pe capitol. [Raportul AS-05](../reports/ai-studio/AS-05_AI_GENERATION_PIPELINE.md)


## Anexă — Integrarea WinUI AS-07

- `GET /v2/jobs/study-guide/{id}/coverage` folosește autentificarea loopback existentă. Răspunsul conține `windows` în ordinea planului fixat, cu `windowId`, `status` și motivul înregistrat, dacă există. Ferestrele fără rezultat în checkpoint sunt în așteptare. Progresul, starea jobului și acțiunile se citesc în continuare prin rutele v1.
- `fullDetail=false` solicită redactare echilibrată. Omiterea opțiunii păstrează redactarea aprofundată și serializarea cererilor deja stocate. Exercițiile sunt dezactivate în profilul v2.
- Versiunile editate sunt păstrate local în `ai-studio/drafts/<job-id>.json`. Încărcarea verifică legătura cu snapshot-ul original și revalidează documentul. Previzualizarea folosește rendererul de export și nu adaugă o intrare în istoricul PDF. Exportul final înregistrează versiunea editată, snapshot-ul și SHA-256.


## Revizia academică AS-08R

Un job v2 finalizat este disponibil pentru revizie. Validarea schemei și a acoperirii rămâne obligatorie. Evaluarea academică verifică separat afirmațiile atribuite surselor, calculele și dezacordurile detectabile deterministic. Rezultatele care cer interpretare apar ca `De verificat`.

WinUI permite previzualizarea de revizie fără a înregistra un export. Exportul final cere acoperire integrală, absența constatărilor blocante și confirmarea umană asupra versiunii salvate. Confirmarea este locală, legată de SHA-256 al plicului v2 validat împreună cu hash-ul snapshot-ului și al planului. Editarea și aplicarea unui capitol regenerat invalidează confirmarea. Documentele vechi v2 intră în revizie la redeschidere; citirea și exportul v1 folosesc fluxul anterior.
