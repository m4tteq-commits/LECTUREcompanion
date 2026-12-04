# Build și test — rezultate Fazele 1–4

> Toate rezultatele de mai jos provin din rulări reale pe stația de dezvoltare și pe ZimaOS/Xiaomi 14, pe 24 noiembrie 2026. Comenzile marcate „blocat” nu au putut fi rulate și sunt explicate. Faza 4 a fost construită și testată pe Windows 11, cu sincronizare reală prin ZimaOS.

## 1. Rezumat

| Componentă | Build | Teste automate | Rulare |
|---|---|---|---|
| Android | ✅ `assembleDebug` | ✅ **46** teste JVM + **15** instrumentate (Faza 3) | ✅ emulator API 37; ✅ Xiaomi 14 (teste funcționale Faza 2) |
| Windows (WinUI 3) | ✅ `dotnet build` | ✅ **94** teste xUnit (Fazele 4–7) | ✅ fereastra pornește; ✅ sync real ZimaOS, player, CRUD; ✅ ASR + LLM local măsurate; ✅ engine pornit/oprit în test |
| Server (ASP.NET Core) | ✅ `dotnet build` | ✅ **10** teste (Faza 3, SQLite) + 3 teste Faza 1 | ✅ Kestrel local; ✅ HTTPS pe ZimaOS (Faza 1) |
| Contracte + politici | ✅ validare | ✅ **4** teste pytest | — |
| Docker Compose | ✅ `config -q` pe ZimaOS (plugin 2.32.4) | ✅ izolare + TLS | ✅ stack complet Phase 3 pe PostgreSQL 18 real |

**Total curent Android:** 46 JVM + 20 instrumentate pe emulator, 0 eșecuri (4 teste ZimaOS sunt sărite fără argumente). **Pe Xiaomi 14:** 5 teste reale împotriva ZimaOS. **Windows:** 94/94, inclusiv sync real cu ZimaOS, AI local și RAG/voce. **Server:** 10/10 pe SQLite. **Lint:** 0 erori, 37 warnings. **E2E local:** 1/1. **Backup/restore + rotații TLS:** verificate. **AI local:** 3 modele ASR și 3 modele LLM evaluate pe CPU, cu cifre măsurate. **RAG Faza 7:** rebuild 3,9 s și căutare mediană 24,0 ms pe un corpus sintetic de 450 fragmente.

## 2. Android

### 2.1 Build

```powershell
cd android
.\gradlew.bat :app:assembleDebug
```

Rezultat: `BUILD SUCCESSFUL`. Artefact: `android/app/build/outputs/apk/debug/app-debug.apk` (~35,5 MB, debug).

Toolchain confirmat în output: Gradle 9.5.0, AGP 9.3.1, built-in Kotlin 2.4.21, KSP 2.3.12, `compileSdk 37.1`, JDK 17.

### 2.2 Teste

> Rezultatele de mai jos sunt din Faza 2. Totalul curent (Faza 3) este în §2.6.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\android.ps1 testDebugUnitTest
```

| Modul | Teste | Rezultat |
|---|---|---|
| `:core:domain` | 29 | ✅ |
| `:core:data` | 12 | ✅ |
| **Total** | **41** | **0 eșecuri** |

Acoperire:

- UUIDv7: formă, versiune, variantă, ordonare temporală;
- validare adresă server: HTTPS implicit, port, HTTP marcat nesigur, respingere input invalid;
- codec de setări: valori implicite, roundtrip, fallback la date corupte, valori `false` explicite, limitare lungime segment 5–30;
- schema Room exportată: versiune 2, toate tabelele, coloane `rev`/`deleted_at`/`updated_at`;
- `RecorderStateMachine`: pornire, pauză/reluare, oprire, eroare, durată fără timpul pauzei;
- ADTS: header, parser, scanare frame-uri, durată, segment naming;
- `AdtsSegmentWriter`: `.part` → `.aac`, SHA-256, trunchiere la ultimul frame complet;
- `StoragePolicy`: prag 200 MB / 2× segment, fără ștergere de fișiere existente.

### 2.3 Problemă de mediu rezolvată

Worker-ul de test nu pornea din cauza ghilimelelor din `PATH` (detalii în [DEVELOPER_SETUP.md](DEVELOPER_SETUP.md) §3.3). **Problema a fost rezolvată permanent** la 24 noiembrie 2026; helper-ul `scripts/android.ps1` rămâne disponibil, dar nu mai este necesar. În sesiunea curentă, comenzile Gradle au rulat cu `--no-daemon` și `PATH` sanitizat în shell, deoarece `adb` moștenea în continuare intrări malformate.

### 2.4 Teste instrumentate

> Rezultatele de mai jos sunt din Faza 2. Totalul curent (Faza 3) este în §2.6.

```powershell
$env:ANDROID_SERIAL = "emulator-5554"
cd android
.\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon
```

**9 teste, 0 eșecuri**, pe emulator `Medium_Phone_API_37.0` (Android 17):

- persistență Room: curs, lecție, notiță, bookmark, segment;
- migrare reală v1→v2: bază SQLite v1 construită manual, deschisă cu Room v2, date păstrate;
- ADTS→M4A: structură validă (100 access units, 48 kHz, mono); comparația payload byte-identical este în smoke test, nu în testul instrumentat;
- recuperare: `.part` trunchiat/redenumit, segment `RECOVERED`, lecție `INTERRUPTED`, remux.

Pe Xiaomi 14, **APK-ul de test nu poate fi instalat**: HyperOS returnează `INSTALL_FAILED_USER_RESTRICTED` pentru `data-debug-androidTest.apk`, deși APK-ul aplicației se instalează. Nu este o eroare a testelor; testele rămân valide pe emulator. `MigrationTestHelper` nu a fost folosit: API-ul `androidTest` assets din AGP 9 a crăpat la rulare.

### 2.5 Lint

```powershell
.\gradlew.bat :app:lintDebug --no-daemon
```

Rezultat: **0 erori**, 34 avertismente. Avertismentele rămase sunt resurse text nefolosite, `targetSdk` mai vechi decât ultima versiune Android, typo-uri în cuvinte românești (`Alege`, `Profesor`) și iconițe. Eroarea `MissingPermission` de pe `AudioRecord` a fost rezolvată explicit: permisiunea este verificată în `RecordingService`, iar `SecurityException` este mapat la `PERMISSION_DENIED`.

### 2.6 Faza 3 — sync, pairing, blob

```powershell
cd android
.\gradlew.bat :core:domain:testDebugUnitTest :core:data:testDebugUnitTest :app:testDebugUnitTest --no-daemon
.\gradlew.bat :app:assembleDebug :app:lintDebug --no-daemon
.\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon
```

| Verificare | Rezultat |
|---|---|
| Teste JVM `core:domain` + `core:data` + `app` | **46/46**, 0 eșecuri |
| Teste instrumentate `core:data` | **24 total: 20 rulate, 4 sărite**, 0 eșecuri |
| `assembleDebug` | ✅ |
| Lint | **0 erori**, 37 warnings, 2 hints |
| E2E real cu server local (`SyncE2ETest`) | **1/1** |
| Download + reluare după socket întrerupt (`BlobDownloadHttpTest`) | **1/1** |

Testele instrumentate includ **8** cazuri `SyncEngineTest` (push metadata + reluare audio, conflict + keep-local, offline + retry, pull părinte-înainte-copil, download cu SHA, reluare din `.part`, întrerupere de rețea, checksum greșit), `SyncE2ETest` (pairing real, upload 2 MiB, checksum, notă offline, retry) și `BlobDownloadHttpTest` (server TCP care închide conexiunea la mijlocul corpului HTTP). `ZimaOsDeviceTest` este sărit automat când lipsesc argumentele `lc.*`. Detalii în [SYNC_PROTOCOL.md](SYNC_PROTOCOL.md) §13 și [PHASE_03_FINAL_REPORT](../reports/PHASE_03_FINAL_REPORT.md).

Serverul E2E a rulat pe `127.0.0.1:5199` cu SQLite; emulatorul a folosit `10.0.2.2:5199`. Pe Android API 37, APK-ul de test (targetSdk 37) are nevoie de grantul runtime `ACCESS_LOCAL_NETWORK`; aplicația (targetSdk 36) primește grantul implicit prin `INTERNET`. `SyncE2ETest` îl acordă în `setUp`.

## 3. Windows

### 3.1 Build

```powershell
cd windows
dotnet build LectureCompanion.slnx -c Debug
```

Rezultat: **0 erori**. Avertismentele rămase sunt `MVVMTK0045` (sfat de
compatibilitate AOT pentru câmpurile `[ObservableProperty]` din WinUI) și trei
`CA1416` în detectorul de hardware (registry Windows), nu erori și nu blocaje.

- `LectureCompanion.App` → `bin/Debug/net10.0-windows10.0.26100.0/win-x64/LectureCompanion.App.exe`
- Windows App SDK **2.7.0**, self-contained, unpackaged.
- `RuntimeIdentifier=win-x64` este implicit pentru build-ul AnyCPU.
- Migrarea `20261124184903_Phase4WindowsWorkspace` creează schema aditivă și
  tabelul FTS5 `search_fts` cu triggere.
- Migrarea `20261124195603_Phase5LocalAi` adaugă **aditiv** tabelele
  `ai_transcripts`, `ai_transcript_segments`, `ai_lesson_generations` și
  `ai_lesson_section_versions`; datele Fazei 4 rămân intacte.
- Migrarea `20261128225444_Phase6StudyMaterialsAndPdf` adaugă **aditiv** tabelele
  de studiu și `pdf_exports`; datele Fazelor 4–5 rămân intacte.
- Migrarea `20261203185117_Phase7RagChatVoice` adaugă **aditiv** tabelele
  `rag_documents`, `rag_chunks`, `chat_conversations`, `chat_messages` și tabelul
  FTS5 `rag_chunks_fts` cu triggere.
- Engine-ul `LectureCompanion.LocalAI` este construit separat și copiat în
  `bin/.../win-x64/LocalAI/` prin target-ul `CopyLocalAiEngine`.

### 3.2 Teste

```powershell
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
```

**94 teste, 0 eșecuri**:

- UUIDv7, parser adresă server, setări, migrări (Faza 1);
- politică de import: extensii, semnături, limită 2 GiB, link simbolic;
- durată audio WAV/M4A/MP3/FLAC/AAC;
- persistență SQLite, FTS5 cu diacritice, duplicate, arhivare, semestre,
  atașamente, dashboard;
- payload-uri canonice Android ↔ Windows (roundtrip);
- push/pull, `base_rev`, reluare `.part`, SHA-256, conflict + keep-local /
  use-server, offline + retry, pairing, revocare, rotație token;
- două revizii ale aceleiași entități în același batch (regresie găsită la primul
  sync real și reparată prin verificarea `DbSet.Local`);
- TLS pinning pe SPKI, DPAPI;
- `SyncApiIntegrationTests` — opt-in, rulează numai cu variabilele `LC_*` și
  aprobare externă; fără ele revine imediat.
- **Faza 5** (`Phase5LocalAiTests`): segmentare audio scurtă/lungă contiguă și în
  limite, catalog allowlist cu SHA-256 valid, coadă persistentă pause/resume cu
  checkpoint, retry după eșec, import transcript idempotent cu păstrarea textului
  brut la corectare, regenerare de secțiune fără atingerea celorlalte secțiuni și
  cu istoric.
- **Faza 6** (`Phase6StudyTests`, `Phase6PdfTests`): import idempotent
  flashcards/quiz cu timestamp-uri, editare/ștergere/marcare dificil, programare
  `again/hard/good/easy`, progres, notare grilă/adevărat-fals/răspuns liber,
  acceptarea unei parafraze, istoric; export PDF cu diacritice `ă â î ș ț`,
  cuprins localizat cu numere de pagină, surse, transcriere, quiz, SHA-256 și
  istoric.
- **Faza 7** (`Phase7RagChatTests`, `Phase7VoiceTests`): indexare transcrieri și
  lecții cu timestamp-uri, rebuild idempotent, editare notiță fără duplicate,
  filtre materie/lecție, diacritice, extragere PDF/TXT, refuz fără sursă, citări
  grounded, mod general, ciclu de viață conversații, comenzi cu confirmare;
  conversație vocală, întreruperea redării, microfon ocupat, fără pornire
  automată, transcriere incertă, TTS absent, serializarea `ModelScheduler` și
  pornirea/oprirea reală a procesului engine.

### 3.3 Rulare și verificare UI

```powershell
dotnet run --project src\LectureCompanion.App\LectureCompanion.App.csproj
```

Verificat pe Windows 11 (24–29 noiembrie 2026):

- fereastra pornește, toate paginile (Panou, Bibliotecă, Materii, Studiu,
  Sincronizare, Setări, AI) se instanțiază fără erori XAML;
- o materie, o lecție, o notiță și un marcaj create din UI persistă după restart;
- semestrul „2026-2027” cu perioadă persistă și numără materia legată;
- playerul pornește redarea (butonul devine „Pauză”), sliderul și playhead-ul
  avansează pe fișierul M4A real de 2 s;
- `Ctrl+F`, `Ctrl+N`, `Ctrl+I`, `F5`, `Ctrl+,`, `Alt+←`/`Esc` sunt înregistrate;
- **Studiu**: flashcard-uri și quiz generate cu Qwen2.5 3B pe CPU, repetare
  completă cu evaluări, quiz cu 2/3 corecte și răspuns liber acceptat ca
  formulare echivalentă, progres actualizat;
- **PDF**: tabul PDF se încarcă, previzualizarea generează 6 pagini și o deschide
  în vizualizator; istoricul afișează pagini, dimensiune și calea.

### 3.4 Integrare reală ZimaOS

Testul real a folosit serverul `192.168.1.134:18443`, pinul SPKI intermediate și
aprobare externă prin API-ul admin (fără token admin în client). Rezultat:

- pairing `Pending` → aprobare externă → `Paired`, token în DPAPI;
- pull: lecția Android „Conflict local” (`01a20ece-b49a-…`) cu 2 notițe și audio
  `294875d0…cbc09`, 17 657 bytes; SHA-256 verificat după descărcare;
- redare audio și timeline cu marcaj la 1,5 s și notițe la 0,5 s / 0,9 s;
- push: un bookmark Windows confirmat de server; apoi materie, lecție, notiță și
  marcaj create în aplicație au fost urcate cu `rev 1`;
- sincronizare manuală ulterioară: 5 trimise, 4 primite, 0 conflicte, 0 erori;
- biblioteca locală rămâne utilizabilă când serverul este oprit (teste fake +
  mesaj UI explicit).

Comenzile și variabilele `LC_*` sunt în
[WINDOWS_APP.md](WINDOWS_APP.md) §7.1 și în `reports/PHASE_04_REPORT.md`.

### 3.5 Faza 5 — AI local

```powershell
# engine separat
dotnet build src\LectureCompanion.LocalAI\LectureCompanion.LocalAI.csproj -c Debug

# engine manual, cu cheia din %LOCALAPPDATA%
src\LectureCompanion.LocalAI\bin\Debug\net10.0\LectureCompanion.LocalAI.exe `
  --root "$env:LOCALAPPDATA\LectureCompanion\LocalAI" --port 8765
```

Rezultate măsurate pe 24 noiembrie 2026, Windows 11, Ryzen 7 4800H, RTX 2060
6 GB, ~15,4 GiB RAM, **CPU-only** (runtime CUDA absent):

- ASR pe un fișier românesc sintetic etichetat (voce OneCore `ro-RO`), 70,49 s,
  16 kHz mono, două segmente audio (0–38,66 s și 38,66–70,49 s):

| Model ASR | Load | Procesare | RTF | RAM vârf proces | Segmente | Încredere |
|---|---:|---:|---:|---:|---:|---|
| whisper-small-q5_1 | 0,2 s | 25,8 s | **2,73×** | 666 MiB | 15 | 0,76–0,94 |
| whisper-large-v3-turbo-q5_0 | 2,1 s | 103,8 s | 0,68× | 1,06 GiB | 15 | 0,92–0,99 |
| whisper-large-v3-q5_0 | 3,1 s | 132,2 s | 0,53× | 1,86 GiB | 14 | 0,93–1,00 |

- Pauză la 52 %, reluare și finalizare: **15 segmente unice**, fără duplicate;
  segmentul deja transcris nu a fost reprocesat.
- LLM: Qwen2.5 3B/7B/14B Q4_K_M, JSON constrâns prin gramatică GBNF, aceleași trei
  segmente de test; cifrele detaliate sunt în
  [`AI_MODELS.md`](AI_MODELS.md) și `reports/PHASE_05_REPORT.md`.

Testele de integrare pentru engine au rulat cu `dotnet test` și acoperă
segmentarea, catalogul/hash-urile, coada persistentă și importul în baza locală.
Nu s-a descărcat niciun model fără confirmare explicită; toate cele șase modele
aprobate au fost verificate SHA-256 la instalare.

### 3.6 Faza 7 — RAG, chat și voce

```powershell
# build + toate testele
dotnet build LectureCompanion.slnx
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj

# benchmark reproductibil (RAG + chat Qwen2.5 3B pe CPU)
dotnet run --project tools\LectureCompanion.Phase7Bench\LectureCompanion.Phase7Bench.csproj -c Release -- --chat
```

Rezultate pe Windows 11, Ryzen 7 4800H, 16 GB RAM, RTX 2060 6 GB, **CPU-only**:

| Măsurătoare | Rezultat |
|---|---:|
| Corpus sintetic | 150 lecții, 1 500 segmente, 450 fragmente indexate |
| Rebuild index | 3,9 s |
| Mărime index | 974,6 KiB |
| Căutare hibridă (mediană / max) | **24,0 ms / 28,5 ms** |
| Chat 3B: încărcare + generare | 2,8 s + 9,9 s |
| Chat 3B: viteză / RAM vârf | 8,57 tok/s / 2 498 MiB |
| Chat 3B: total cerere | 14,2 s |
| TTS Piper / VAD Silero | **nemăsurat** — binarul și vocea nu sunt instalate |

Testele `Phase7VoiceTests` includ și o pornire reală a
`LectureCompanion.LocalAI.exe` pe un port liber, verificarea `/v1/health` și
oprirea prin `/v1/shutdown` cu cheia DPAPI. Detalii: `docs/RAG_AND_SEARCH.md`,
`docs/VOICE_ASSISTANT.md`, `reports/PHASE_07_REPORT.md`.

## 4. Server

### 4.1 Build

```powershell
cd server
dotnet build LectureCompanion.Server.slnx -c Debug
```

Rezultat: `Build succeeded. 0 Warning(s), 0 Error(s)`.

### 4.2 Teste

```powershell
dotnet test tests\LectureCompanion.Server.Tests\LectureCompanion.Server.Tests.csproj
```

**10 teste, 0 eșecuri** (3 health/ready + 7 Faza 3):

- `/healthz` → 200;
- `/api/v1/version` → 200, `api=v1`;
- `/readyz` → 503 când PostgreSQL este inaccesibil, fără scurgeri de credențiale în răspuns;
- pairing: cod → redeem → aprobare → token scoped; refuz; revocare imediată;
- push: aplicare, idempotență, conflict fără suprascriere;
- sync: token/scope/protocol obligatoriu, cursor;
- blob: upload reluabil, offset greșit, checksum, range download, persistență după restart.

Testele Fazei 3 folosesc providerul SQLite (`Database:Provider=sqlite`), nu PostgreSQL.

Migrarea `20261124160507_Phase3Sync` a fost generată cu `dotnet-ef` și apoi **aplicată pe PostgreSQL 18 real** pe ZimaOS; scriptul Npgsql (168 linii, toate tabelele Phase 3) rămâne disponibil pentru instalări noi.

### 4.3 Rulare reală

```powershell
dotnet run --project src\LectureCompanion.Server\LectureCompanion.Server.csproj --urls http://127.0.0.1:5199
```

| Cerere | Rezultat |
|---|---|
| `GET /healthz` | `200 {"status":"ok","service":"lecturecompanion-server"}` |
| `GET /api/v1/version` | `200 {"name":"lecturecompanion-server","version":"0.3.0","api":"v1"}` |
| `GET /readyz` | `503` fără PostgreSQL local; **`200`** cu PostgreSQL real prin tunel (§4.5) |

### 4.4 Docker Compose — configurație

`docker-compose config -q` a fost rulat **real** pe ZimaOS (24 noiembrie 2026), cu Docker 27.5.1 și Docker Compose **v5.8.0**, pentru fișierul din Faza 1.

> **Faza 3:** fișierul `server/docker-compose.yml` a fost validat cu `docker compose config -q` **pe ZimaOS** (plugin 2.32.4, cu `HOME` writable) și stack-ul a fost construit/pornit din el. Validarea statică `py scripts/validate_compose.py` trece în continuare.

| Comandă | Rezultat |
|---|---|
| `docker-compose config -q` | ✅ exit 0 |
| `docker-compose config --services` | `db`, `api`, `caddy` |
| porturi publicate | doar `caddy` → `18443:8443`; baza de date **fără** `ports` |

Validat suplimentar, local:

- sintaxa YAML (`PyYAML`);
- politicile de izolare (`scripts/validate_compose.py`): PostgreSQL fără port public, API doar prin proxy, fără host networking/privileged/device-uri, limite de resurse, volume/rețele prefixate `lc_`, montaj PostgreSQL 18 la `/var/lib/postgresql`, TLS cu emitere activă;
- `Dockerfile` multi-stage, non-root, healthcheck prin `curl`.

### 4.5 Deployment complet pe ZimaOS (24 noiembrie 2026)

Proiectul a fost pornit **real**, nu doar validat static:

```bash
export HOME=/DATA/AppData/lecturecompanion/home
cd /DATA/AppData/lecturecompanion/app
docker compose config -q
docker compose build api
docker compose up -d
```

> Faza 1 folosea binarul standalone; în Faza 3 s-a dovedit că pluginul `docker-compose` 2.32.4 exista deja în `/usr/lib/docker/cli-plugins`, iar eroarea venea din `HOME`/`DOCKER_CONFIG` = `/DATA/.docker` (fără permisiune).

| Componentă | Rezultat |
|---|---|
| `lecturecompanion-db-1` | ✅ `postgres:18-alpine`, healthy |
| `lecturecompanion-api-1` | ✅ `lecturecompanion-api`, healthy |
| `lecturecompanion-caddy-1` | ✅ `caddy:2-alpine`, up |
| porturi publicate | `0.0.0.0:18443->8443/tcp` și `[::]:18443->8443/tcp` |
| `api` | ✅ doar `8080/tcp` intern (`"8080/tcp": null`) |
| `db` | ✅ doar `5432/tcp` intern (`"5432/tcp": null`) |
| rețea | ✅ `lecturecompanion_lc_internal` (`172.18.0.0/16`) |
| containere existente | ✅ aceleași ID-uri înainte/după; niciunul oprit sau modificat |
| resurse | ✅ caddy 12,6 MiB / 128 MiB; api 37,5 MiB / 512 MiB; db 34,5 MiB / 1 GiB |

**Migrarea bazei de date:** `Database:AutoMigrate=true` aplică migrările la startup. La deployment-ul Phase 3, logul API a confirmat `Applying migration '20261124160507_Phase3Sync'`, iar `__EFMigrationsHistory` conține `InitialCreate` și `Phase3Sync`. Tabele rezultate: `blobs`, `blob_uploads`, `devices`, `pairing_codes`, `sync_entities`, `sync_changes`, `processed_operations`, `idempotency_records`, `__EFMigrationsHistory`.

**Persistență:** `docker compose up -d` a recreat `db` la schimbarea `.env`, dar volumul `lc_pgdata` a păstrat datele și migrările; `/healthz`, `/readyz` și `/api/v1/version` (`0.3.0`) au răspuns 200 după recreare.

**Admin:** `LC_ADMIN_TOKEN` generat pe server (32 bytes CSPRNG → 64 hex), doar în `.env` (mod 600). Fără token → `401`; cu token → `200`; rotație → vechi `401`, nou `200`; **0** apariții în loguri; token de dispozitiv pe `/admin/*` → `401`.

**Backup/restore:** restic criptat, snapshot `30896512`, `restic check` fără erori; restaurare într-un PostgreSQL separat cu count-uri și SHA identice, plus API temporar `ready`. Detalii în [ZIMAOS_DEPLOYMENT.md](ZIMAOS_DEPLOYMENT.md) §11.

**TLS:** leaf rotit fără re-pin; CA rotită cu pin nou și respingerea celui vechi. Detalii în §4.6 și [ZIMAOS_DEPLOYMENT.md](ZIMAOS_DEPLOYMENT.md) §12.

### 4.6 TLS și certificate pinning

| Verificare | Rezultat |
|---|---|
| TLS 1.3 | ✅ `TLS_AES_128_GCM_SHA256` |
| TLS 1.2 | ✅ `ECDHE-ECDSA-AES128-GCM-SHA256` |
| SAN certificat | ✅ `IP Address: 192.168.1.134` |
| Lanț verificat cu CA | ✅ handshake cu `root.crt` |
| HTTP simplu pe 18443 | ✅ respins cu `400 Client sent an HTTP request to an HTTPS server` |
| Pin leaf | ⚠️ se schimbă la reemitere (`0D:FA:…` → `5D:7C:…`) |
| Pin intermediate | ✅ stabil la rotația leaf: `a4cc61d7…1b97ea` |
| Pin după rotația CA | ✅ nou `98806733…2c82`; vechiul respins pe telefon |
| Android cu pin corect | ✅ full sync pe Xiaomi 14 |
| Android cu pin greșit | ✅ `Certificate pin mismatch` |

Două defecte reale au fost găsite și corectate:

1. `auto_https off` dezactiva **și** emiterea certificatului, nu doar redirectările; fiecare handshake eșua cu `no certificate available`. Corecție: `auto_https disable_redirects`.
2. Clienții care se conectează la un IP nu trimit SNI, deci Caddy nu avea cum să selecteze certificatul. Corecție: `default_sni {$LC_TLS_HOST}` și site explicit `https://{$LC_TLS_HOST}:8443`, cu `LC_TLS_HOST` din `.env`.

Pin-ul de producție este pe **SPKI-ul certificatului intermediate**, nu pe root (nu este trimis în handshake) și nu pe leaf: `scripts/spki_pin.py intermediate.crt`. Pin-ul leaf se schimbă la fiecare reînnoire (~12 h), deci ar fi cerut re-pin de mai multe ori pe zi. Detalii: [ZIMAOS_DEPLOYMENT.md](ZIMAOS_DEPLOYMENT.md) §6.

### 4.7 PostgreSQL real (validare inițială, container temporar)

Validare end-to-end fără expunere în LAN: container `postgres:18-alpine` pornit pe ZimaOS cu portul legat **doar la `127.0.0.1`**, accesat prin tunel SSH, apoi șters.

| Pas | Rezultat |
|---|---|
| `pg_isready` | ✅ |
| `dotnet ef database update --connection ...` | ✅ `Applying migration '20261124110526_InitialCreate'` |
| tabele create | `__EFMigrationsHistory`, `blobs`, `devices`, `pairing_codes`, `sync_entities` |
| server cu DB reală | `/healthz` 200, `/readyz` **200**, `/api/v1/version` 200 |
| curățenie | container șters; 0 containere rămase |

Observație pentru mentenanță: `ServerDbContextFactory` (design-time) folosește conexiunea locală implicită, deci `dotnet ef` are nevoie de `--connection` pentru o bază externă.

## 5. Android pe emulator

```powershell
adb -s emulator-5554 install -r android\app\build\outputs\apk\debug\app-debug.apk
adb -s emulator-5554 shell am start -n com.lecturecompanion/.MainActivity
```

### 5.1 Faza 1 — shell UI

Rezultat verificat: instalare reușită, proces activ, fără înregistrări în `logcat -b crash`; ecranul Acasă afișa titlul, starea „Offline”, cardurile și bara de navigare. Navigarea către Bibliotecă și Setări a funcționat; setările s-au salvat în `SharedPreferences`.

### 5.2 Faza 2 — captură reală, notițe, recuperare

Smoke test end-to-end pe același emulator:

| Pas | Rezultat |
|---|---|
| Înregistrare reală cu microfonul virtual | ✅ fișiere ADTS create, M4A derivat |
| Pauză / reluare | ✅ segmente separate, timpul pauzei exclus |
| Notiță rapidă la 00:42 | ✅ `timestamp_ms = 42.453` în Room |
| Bookmark „Important” la 01:41 | ✅ `timestamp_ms = 101.418` în Room |
| Oprire și finalizare | ✅ M4A **1.400.649 bytes**, **5.372 frame-uri**, **114.602 ms** |
| Integritate | ✅ SHA-256 segment = DB; payload M4A byte-identical cu ADTS (`10932251…f54afe`) |
| Ecran stins ~75 s | ✅ înregistrarea a continuat |
| Force-stop în timpul înregistrării | ✅ `.part` recuperat la pornire: **680 frame-uri**, **14.506 ms**, segment `RECOVERED`, lecție `INTERRUPTED` |
| Fotografie prin Photo Picker | ✅ copiată în spațiul privat, fără `READ_MEDIA_IMAGES` |
| CRUD materii, mutare/redenumire/ștergere lecție | ✅ inclusiv ștergerea fișierelor și a notei finale |
| Pluralizare UI | ✅ „1 notiță • 0 marcaje” / „0 notițe • 1 marcaj” |

Emulatorul nu este folosit pentru fiabilitatea microfonului; testează doar UI, DB, starea și fluxul de fișiere. Rezultatele complete: [ANDROID_RECORDING.md](ANDROID_RECORDING.md) §8.

### 5.3 Xiaomi 14 — teste reale

După activarea **Instalare via USB**, APK-ul s-a instalat pe `f3b6d9f0` (model `23127PN0CG`, Android 16, HyperOS `OS3.0.305.0.WNCEUXM`).

| Test | Rezultat |
|---|---|
| Înregistrare reală | ✅ **47,146 s**, 2 segmente, M4A **575.630 bytes** |
| Pauză/reluare | ✅ un ciclu: timer înghețat în pauză, reluat corect |
| Notiță / bookmark | ✅ **11,605 s** / **12,800 s** în Room |
| Remux real | ✅ **2.210 frame-uri**, payload ADTS vs M4A identic (`dba520a4…12957f`) |
| Redare pe telefon | ✅ `00:04 / 00:47` |
| Redare Windows (Media Foundation) | ✅ durată **47 s**, audio, poziția **2,99 s** |
| Ecran stins 30+ min | ✅ **31 min 28 s**, 4 segmente (3 × 10 min + 88,256 s), M4A **23.014.021 bytes** |
| Force-stop | ✅ `.part` recuperat, `RECOVERED`, lecție `INTERRUPTED` |
| Reboot | ✅ după deblocare, segment **14,165 s** recuperat, `INTERRUPTED` |
| Permisiune revocată | ⚠️ Android a omorât procesul; la relansare datele au fost recuperate. Mesajul în aplicație nu poate apărea după kill |
| Microfon ocupat | ⚠️ Android a preemptat Mi Sound Recorder; `MICROPHONE_BUSY` nu a fost reprodus |
| Fotografie / ștergere | ✅ fotografie copiată; director șters; rând DB tombstone pentru sync |
| Teste instrumentate | ✅ APK-ul de test se instalează cu `adb install -t`; 5 teste reale împotriva ZimaOS (§5.4) |
| Apel real / 2–3 h | ⏳ neexecutate |

Bateria după testul de 31 min: **68%**, baterie **30,9 °C**, CPU max ~**89,9 °C**. Nu au apărut crash-uri în `logcat -b crash`.

Detalii și tabelul de bifat: [XIAOMI14_HYPEROS_CHECKLIST.md](XIAOMI14_HYPEROS_CHECKLIST.md) §7.

### 5.4 Xiaomi 14 ↔ ZimaOS — Faza 3 (24 noiembrie 2026)

Dispozitiv: `f3b6d9f0`, model `23127PN0CG`, **Android 16 (SDK 36)**, conectat prin USB. Server: `https://192.168.1.134:18443`, pin intermediar hex. Aprobarea pairing-ului s-a făcut **extern**, din API-ul admin cu bearer, în timp ce testul aștepta; testul nu se poate auto-aproba.

| Test | Rezultat |
|---|---|
| `fullFlow` | ✅ **OK** — pairing pending → aprobare → token în Keystore (ciphertext, alias prezent); pin corect acceptat, pin greșit respins; notă sincronizată; M4A generat și urcat (checksum server); offline păstrat local și retry; conflict real (alt client) + „păstrează local”; download pe bază curată cu SHA identic și redare `MediaMetadataRetriever`; revocare → `401` |
| `adminRevocation` | ✅ **OK** — tokenul a început să primească `401` după revocarea din admin |
| `rangeResumeAndStorageGuard` | ✅ **OK** — `Range` real 206 de la 100 000; reluare dintr-un `.part` de 80 000; blob de 10 TB refuzat de garda de spațiu fără a scrie bytes; lecția reală a fost descărcată în continuare |
| `unknownCertificateIsRejected` | ✅ **OK** — după rotația CA, pinul vechi a produs `Certificate pin mismatch` |
| `BlobDownloadHttpTest` | ✅ **OK** — socket care închide conexiunea la mijlocul corpului; `.part` păstrat și reluare cu `Range` |
| `fullFlow` după rotația leaf | ✅ **OK** — pin neschimbat |
| `fullFlow` după rotația CA, pin nou | ✅ **OK** — fără re-pairing |

Timp de execuție `fullFlow`: ~17–21 s. Tokenul de admin nu a fost folosit pe telefon și nu apare în loguri.

## 6. Contracte și politici

```powershell
py scripts\validate_contracts.py
py scripts\validate_compose.py
py -m pytest shared\tests -q
```

| Verificare | Rezultat |
|---|---|
| OpenAPI 3.1 + `$ref` | ✅ |
| JSON Schema 2020-12 + exemple | ✅ |
| Politici Compose + TLS | ✅ |
| pytest | ✅ 4 teste (2 contracte + 2 politici Compose/TLS) |

## 7. Ce nu a fost testat (și de ce)

| Element | Motiv / stare |
|---|---|
| `docker compose config` | ✅ rulat pe ZimaOS (plugin 2.32.4) pe fișierul Phase 3 |
| PostgreSQL real | ✅ PostgreSQL 18 pe ZimaOS, migrarea `Phase3Sync` aplicată |
| Deployment complet | ✅ imagine 0.3.0, TLS, migrare, pairing, sync, download |
| Înregistrare audio, foreground service | ✅ implementate și testate pe emulator (§5.2) |
| Teste instrumentate Android | ✅ **20/20** pe emulator + **5** pe Xiaomi 14 (§5.4) |
| Xiaomi 14 / HyperOS | ✅ instalat, testat funcțional și cu teste instrumentate |
| Sincronizare reală, pairing | ✅ Android ↔ ZimaOS prin TLS cu pin CA (§5.4); ✅ Windows ↔ ZimaOS (§3.4) |
| Windows: import, player, CRUD, persistență | ✅ build, 74 teste, UI smoke și restart (§3) |
| Windows: conflict real pe ZimaOS | Neprovocat intenționat în Faza 4; motorul și UI-ul sunt testate cu serverul fake |
| Windows: atașamente sincronizate | Nu există entitate pe server; atașamentele sunt local-only și marcate în UI |
| Windows: interfață în engleză | Preferința este salvată, ecranele rămân în română |
| Windows: MSIX/instalator | Amânat pentru Faza 8; build unpackaged |
| Backup/restore criptat | ✅ restic + restaurare izolată verificată |
| Rotația certificatului | ✅ leaf și CA, cu re-pin |
| AI, modele, benchmark | ✅ Faza 5: ASR whisper small/turbo/large-v3, LLM Qwen2.5 3B/7B/14B, CPU-only; vezi §3.5, `AI_MODELS.md` |
| AI pe GPU (CUDA) | Runtime CUDA 12 absent; toate măsurătorile sunt CPU. Backend-ul CUDA este compilat și va fi folosit dacă DLL-urile sunt instalate |
| ASR pe vorbire română naturală, mai mulți vorbitori | ✅ doar eșantion sintetic etichetat (voce OneCore); nu există corpus real în mediu |
| Diarizare / identificare vorbitori | Neimplementată intenționat în Faza 5 |
| Descărcare modele fără acord | ✅ imposibilă: confirmare explicită în UI + allowlist cu SHA-256 |
| PDF | ? Faza 6: 3 ?abloane, cuprins, diacritice, previzualizare, istoric; `PDF_EXPORT.md` |
| Redare M4A pe Windows | ✅ verificată prin Media Foundation, 24 nov. 2026 |
| 2–3 h continuu, apeluri reale | ⏳ neexecutate; testul de 31 min a trecut |

### 7.1 Teste care necesită Xiaomi 14 fizic

Aceste teste nu pot fi înlocuite de emulator. Rezultatele deja obținute sunt în §5.3, iar checklist-ul complet este [XIAOMI14_HYPEROS_CHECKLIST.md](XIAOMI14_HYPEROS_CHECKLIST.md).

| Test | Stare 24 nov. 2026 |
|---|---|
| Permisiune microfon + înregistrare reală | ✅ 47 s, M4A redabil |
| Foreground service cu ecranul blocat, 30+ min | ✅ 31 min 28 s |
| Optimizări baterie / autostart HyperOS | ⚠️ setările nu au fost modificate; testul de 31 min a trecut cu starea curentă |
| Întreruperi: apel, notificare, audio focus | ⏳ apel real neexecutat; notificarea are acțiuni |
| Înregistrare continuă 2–3 h + storage | ⏳ neexecutat |
| Recuperare după force-stop / reboot | ✅ ambele |
| Calitatea audio și integritatea fișierelor | ✅ payload ADTS/M4A identic; calitatea auditivă nu a fost evaluată de agent |
| Redare M4A pe Windows | ✅ Media Foundation |
| Pairing + sync prin LAN/VPN | ✅ Faza 3: pairing, sync, download, conflicte, revocare prin TLS |

Criteriile de acceptare pentru Faza 1 rămân cele din `reports/PHASE_01_REVIEW.md`. Faza 2 are criteriile din `prompts/PHASE_02_ANDROID_CAPTURE.md`; starea este în `reports/PHASE_02_REPORT.md`.

## 8. Reproducere completă

```powershell
# Android (PATH este curățat; helperul rămâne doar rezervă)
cd android
.\gradlew.bat :app:assembleDebug
.\gradlew.bat testDebugUnitTest
.\gradlew.bat :app:lintDebug

# Instrumentate, cu emulatorul selectat explicit (3 dispozitive conectate)
$env:ANDROID_SERIAL = "emulator-5554"
.\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon

# Windows
cd ..\windows
dotnet build LectureCompanion.slnx -c Debug
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj

# Server
cd ..\server
dotnet build LectureCompanion.Server.slnx -c Debug
dotnet test tests\LectureCompanion.Server.Tests\LectureCompanion.Server.Tests.csproj

# Contracte + politici
cd ..
py scripts\validate_contracts.py
py scripts\validate_compose.py
py -m pytest shared\tests -q

# Pin SPKI (CA internă Caddy)
py scripts\spki_pin.py root.crt
```
