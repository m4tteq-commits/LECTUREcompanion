# Raport Faza 3 — server ZimaOS și sincronizare securizată

Data: 24 noiembrie 2026
Autor: implementare asistată, verificată local pe Windows + emulator Android

> **Notă istorică:** acest raport descrie starea după testele locale
> (SQLite + emulator). Integrarea reală cu ZimaOS, PostgreSQL 18, Xiaomi 14,
> backup/restore și rotațiile TLS sunt în
> [`PHASE_03_FINAL_REPORT.md`](PHASE_03_FINAL_REPORT.md). Afirmațiile „netestat
> pe ZimaOS” din §5 sunt depășite de raportul final.

## 1. Rezultat

Faza 3 este **implementată și testată local** și ulterior **deployment-uită pe
ZimaOS** (vezi raportul final). Acceptarea rămâne pending.

| Componentă | Stare |
|---|---|
| Server pairing/revocare/token | ✅ implementat + teste de integrare |
| Sync metadata (`change_seq`, `rev`, `base_rev`, `op_id`, tombstones) | ✅ implementat + teste |
| Blob upload reluabil + checksum + range download | ✅ implementat + teste |
| Android outbox, backoff, pull, conflicte, coș | ✅ implementat + teste |
| UI sync/pairing/conflicte/setări/trash | ✅ implementat, build + lint |
| E2E real Android ↔ server local | ✅ 1/1 |
| Deployment ZimaOS Phase 3 | ❌ neexecutat |
| Migrare PostgreSQL reală | ❌ neexecutată |
| TLS/pinning pe dispozitiv real cu CA ZimaOS | ❌ neexecutat |

## 2. Ce s-a implementat

### 2.1 Server

- `ServerOptions` citește totul din configurare/mediu: `LC_ADMIN_TOKEN`,
  `LC_PUBLIC_URL`, `LC_TLS_CA_SPKI_SHA256`, `Storage:*`, `Sync:*`, `Pairing:*`.
- Provider comutabil `Database:Provider=postgres|sqlite`; testele folosesc SQLite.
- Migrare EF `20261124160507_Phase3Sync`.
- Pairing: cod 8 caractere, TTL, aprobare/refuz, token opac o singură dată,
  rotație, self-revoke, revocare admin, rate limit.
- Admin: bearer `LC_ADMIN_TOKEN` comparat în timp constant; `Production`
  refuză pornirea fără el.
- Sync: feed global, push idempotent, conflict per operație, tombstone,
  `current_deleted`, `op_id` unic.
- Blob: sesiune reluabilă, offset, checksum SHA-256, dimensiune, `already_present`,
  download cu `Range`, meta.
- Health/ready/version, problem details fără stack trace.
- `docker-compose.yml` și `.env.example` actualizate cu token admin, URL public,
  pin CA, blob root, cotă, auto-migrare.

### 2.2 Android

- Room v3 aditiv: `synced_rev`, `trash_path`, `sync_outbox`, `sync_conflicts`,
  `sync_meta`, `blob_uploads`; `MIGRATION_2_3`.
- `SyncEngine`: materializare outbox, push parent-first, upload M4A reluabil,
  pull ordonat, conflicte, restaurare, backoff exponențial, stare vizibilă.
- `HttpSyncApi`: client HTTP fără dependențe suplimentare, timeout-uri,
  `X-Protocol-Version`, TLS pinning opțional.
- `DeviceTokenStore`: AES-GCM cu cheie AndroidKeyStore.
- `SyncWorker` + `SyncScheduler`: periodic 15 min, Wi-Fi-only, manual.
- UI: ecran sync, pairing, status, conflicte, rotație token, deconectare,
  setări server/pin, coș cu restaurare.
- `INTERNET` adăugat în manifest; debug cleartext doar pentru
  `10.0.2.2`/`localhost`/`127.0.0.1`.

## 3. Teste rulate efectiv

### 3.1 Server

```powershell
dotnet test server\LectureCompanion.Server.slnx -c Debug
```

Rezultat: **10/10 passed**, 0 failed, 7 s.

Acoperire: pairing/approve/token, revocare, self-revoke, rotație, push
applied/duplicate/conflict, feed cursor, blob create/upload/resume/checksum/
range, persistență după restart, admin auth. Provider: SQLite.

### 3.2 Android JVM

```powershell
.\gradlew.bat :core:domain:testDebugUnitTest :core:data:testDebugUnitTest :app:testDebugUnitTest --no-daemon
```

Rezultat: **46/46 passed**, 0 failed (fișiere XML `testDebugUnitTest`).

### 3.3 Android instrumented

```powershell
.\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon
```

Dispozitiv: `Medium_Phone_API_37.0(AVD)` / `emulator-5554`.

Rezultat: **15/15 passed**, 0 failed:

| Clasă | Teste |
|---|---|
| `AdtsToM4aRemuxerTest` | 1 |
| `MigrationV1ToV3Test` | 1 |
| `RoomPersistenceTest` | 5 |
| `RecoveryIntegrationTest` | 3 |
| `SyncEngineTest` | 4 |
| `SyncE2ETest` | 1 |

`SyncEngineTest` acoperă: push metadata + reluare audio după întrerupere,
conflict + keep-local, offline + retry, pull părinte-înainte-copil.
`RoomPersistenceTest` include un caz nou care verifică mutarea audio în
`trash/` și restaurarea lui explicită.

### 3.4 E2E real

Server local: `http://127.0.0.1:5199`, SQLite, blob root temporar, admin token
de test. Emulator: `http://10.0.2.2:5199`.

Flux verificat:

1. pairing cu cod + aprobare admin + token;
2. push course/lecture/note/bookmark/segment;
3. upload audio real 2 MiB (M4A) cu SHA-256;
4. `/api/v1/sync/changes` conține toate entitățile, iar payload-ul lecției are
   `audio_sha256` corect;
5. `/api/v1/blobs/{sha}/meta` raportează `size_bytes = 2097152`;
6. server oprit (port greșit) → notă nouă rămâne local, stare `OFFLINE`,
   `pending_ops > 0`;
7. server repornit → nota este urcată, `synced_rev` setat.

Rezultat: **1/1 passed**, 7.2 s.

### 3.5 Build și lint

```powershell
.\gradlew.bat :app:assembleDebug :app:lintDebug --no-daemon
```

Rezultat: **BUILD SUCCESSFUL**; lint **0 errors, 37 warnings, 2 hints**.
Warning-urile sunt în principal `UnusedResources`, `OldTargetApi` (target 36 vs
37), `TrustAllX509TrustManager` raportat pe un jar transformat (nu pe sursa
`TlsPinning`), plus recomandări de dependențe.

### 3.6 Validare compose

```powershell
py scripts\validate_compose.py
```

Rezultat: `Compose policy OK: isolated project, no public database, resource
limits set, TLS issuance enabled.`

`docker compose config` **nu** a putut fi rulat: Docker și WSL nu sunt
instalate în acest mediu. Rămâne de rulat pe ZimaOS/CI.

### 3.7 Script de migrare PostgreSQL

```powershell
dotnet-ef migrations script --project server\src\LectureCompanion.Server\LectureCompanion.Server.csproj --startup-project server\src\LectureCompanion.Server\LectureCompanion.Server.csproj --no-build
```

Rezultat: script Npgsql generat (168 linii), cu tabelele `blobs`, `devices`,
`pairing_codes`, `sync_entities`, `blob_uploads`, `idempotency_records`,
`processed_operations`, `sync_changes`. **Nu a fost aplicat** pe o bază
PostgreSQL reală; doar compilarea și generarea DDL au fost verificate.

## 4. Probleme întâlnite și rezolvate

| Problemă | Cauză | Rezolvare |
|---|---|---|
| `EPERM` la socket în testul E2E | APK-ul de test nu avea `INTERNET` | permisiune în manifestul app + `core:data` + androidTest |
| `SocketTimeoutException` către `10.0.2.2` | APK-ul de test are targetSdk 37 → Android 17 blochează rețeaua locală fără `ACCESS_LOCAL_NETWORK` | permisiune declarată + `UiAutomation.grantRuntimePermission` în `setUp`; aplicația rămâne targetSdk 36 și primește grant implicit |
| Testul E2E nu pornea din Gradle | argumentul `-P...` era interpretat de PowerShell | citare corectă `"-Pandroid.testInstrumentationRunnerArguments.class=..."` |
| `SyncPayloadsTest` aștepta `Int`, dar câmpul este `Long` | aserțiuni greșite | corectate la `3L`/`4L` |
| Upload reluat pierdea offset-ul la eroare de rețea | update-ul folosea `updateState` fără offset | adăugat `markPending` care păstrează `upload_id` + `offset` |

## 5. Limitări și riscuri rămase

1. ~~**PostgreSQL real**: migrarea Phase 3 nu a fost aplicată~~ → ✅ aplicată pe PostgreSQL 18 pe ZimaOS (raport final §3).
2. ~~**ZimaOS**: codul Phase 3 nu a fost construit/rulat pe server~~ → ✅ deployment și teste pe hardware (raport final §3–4).
3. ~~**Pinning**: testat doar cu HTTP local~~ → ✅ testat pe Xiaomi 14 ↔ ZimaOS, inclusiv rotații (raport final §7).
4. **Admin**: bearer `LC_ADMIN_TOKEN`, fără dashboard/Argon2id/CSRF/audit.
5. **Fără E2EE**: serverul poate citi metadata și audio.
6. **Fără GC blob-uri** și fără ștergere permanentă automată a coșului.
7. ~~**Download audio în Android** nu este implementat~~ → ✅ implementat și testat (raport final §5).
8. ~~**Xiaomi 14**: APK-ul de test blocat de HyperOS~~ → ✅ instalat cu `-t`; 5 teste pe telefon.
9. ~~**`docker compose config`** nu a fost rulat~~ → ✅ rulat pe ZimaOS.

## 6. Fișiere principale

Server:

- `server/src/LectureCompanion.Server/Program.cs`
- `.../Endpoints/SyncEndpoints.cs`, `BlobEndpoints.cs`, `PairingEndpoints.cs`,
  `AdminEndpoints.cs`
- `.../Auth/AuthFilters.cs`, `.../Infrastructure/ServerOptions.cs`,
  `BlobStorage.cs`, `ApiProblem.cs`
- `.../Data/Entities.cs`, `ServerDbContext.cs`
- `.../Migrations/20261124160507_Phase3Sync.cs`
- `server/tests/.../Phase3ApiTests.cs`, `ServerTestFactory.cs`
- `server/.env.example`, `server/docker-compose.yml`

Android:

- `core/data/src/main/kotlin/.../sync/SyncEngine.kt`, `SyncApi.kt`,
  `DeviceTokenStore.kt`, `SyncPayloads.kt`, `TokenStore.kt`
- `core/data/src/main/kotlin/.../db/Entities.kt`, `Daos.kt`, `Migrations.kt`,
  `LectureCompanionDatabase.kt`
- `app/src/main/kotlin/.../screens/SyncScreen.kt`, `TrashScreen.kt`
- `app/src/main/kotlin/.../viewmodel/SyncViewModel.kt`, `TrashViewModel.kt`
- `app/src/main/kotlin/.../sync/SyncWorker.kt`
- `app/src/main/AndroidManifest.xml`
- `core/data/src/androidTest/.../sync/SyncEngineTest.kt`, `SyncE2ETest.kt`

Documentație:

- `docs/SYNC_PROTOCOL.md`
- `docs/SETUP_ZIMAOS.md`
- `docs/SECURITY.md`
- `docs/API_CONTRACT.md`
- `docs/SECURITY_DESIGN.md`
- `docs/ZIMAOS_DEPLOYMENT.md`
- `PHASE_TRACKER.md`

## 7. Următorii pași (înainte de acceptare)

1. Pe ZimaOS: build imagine API din codul Phase 3, backup, `docker compose
   config`, `up -d`, aplică `Phase3Sync` pe PostgreSQL real.
2. Pairing real Android ↔ ZimaOS prin HTTPS, cu pin CA hex; verifică revocarea
   și rotația.
3. Sync real al unei lecții cu audio; oprește serverul la mijlocul upload-ului
   și verifică reluarea + checksum.
4. Testează backup/restore criptat și rotația CA.
5. Numai după acestea, marchează Faza 3 acceptată și începe Faza 4.
