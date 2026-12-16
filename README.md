# Lecture Companion

**Lecture Companion** este o aplicație personală pentru înregistrarea, organizarea și învățarea din cursuri, cu două aplicații native și procesare AI locală:

- **Android** — captură audio pe Xiaomi 14, notițe, marcaje temporale, bibliotecă offline și sincronizare.
- **Windows 11** — bibliotecă, player, transcriere, generare de lecții, studiu, RAG/chat vocal și export PDF.
- **ZimaOS** — server self-hosted pentru sincronizare, stocare și asocierea dispozitivelor.

Transcrierea și inferența locală nu sunt trimise în cloud. Funcțiile importante rămân utilizabile offline, iar datele se sincronizează ulterior prin serverul personal.

## Stare curentă

| Element | Stare |
|---|---|
| Release 0.8.0 | Acceptat pentru utilizare personală la 6 decembrie 2026 |
| Android | Implementat; captură reală, Room/offline, coș, sync și blob resumable |
| Windows | Implementat; WinUI 3, bibliotecă, timeline, AI local, studiu și PDF |
| ZimaOS | Implementat; ASP.NET Core, PostgreSQL, blob storage, TLS și pairing |
| AI Studio v2 | Implementare introdusă pe `main` la 16 decembrie 2026; acceptarea finală AS-08 nu este încă documentată |

Detalii despre criteriile istorice și livrările de fază: [`PHASE_TRACKER.md`](PHASE_TRACKER.md).

## AI Studio și laptop AI host

Versiunea curentă a repository-ului include o evoluție peste workspace-ul de studiu existent:

- pagină WinUI **Study Guide / AI Studio** pentru sursele și opțiunile lecției;
- pipeline de generare împărțit pe contexte și capitole;
- suport pentru surse transcript, notițe, PDF și alte materiale locale;
- proveniență și distincția dintre afirmațiile provenite din curs și completările AI;
- export PDF din versiunea validată/editată;
- coadă AI pe server și worker Windows, păstrând inferența pe laptop;
- contracte și Schema JSON 2020-12 pentru formatul Study Guide v2.

AI Studio este documentat în [`docs/ai-studio/README_START_HERE.md`](docs/ai-studio/README_START_HERE.md). Pachetul include contextul produsului, compatibilitatea runtime, contractele, sursele, pipeline-ul, PDF-ul, UI-ul și criteriile de acceptanță.

## Arhitectura proiectului

| Director | Rol |
|---|---|
| `android/` | Kotlin + Jetpack Compose, Room, WorkManager, înregistrare și sincronizare |
| `windows/` | WinUI 3 + .NET 10, aplicația desktop, engine AI local și servicii |
| `server/` | ASP.NET Core + PostgreSQL, API de sync și coadă de joburi AI |
| `shared/` | OpenAPI 3.1, JSON Schema și exemple de contracte validate |
| `docs/` | arhitectură, dependențe, securitate, sync, modele, build și ghiduri |
| `prompts/` | prompturile fazelor 0–8 |
| `reports/` | rapoarte, dovezi și acceptarea fazelor implementate |
| `scripts/` | validatori, helper-e Android și verificări TLS/compose |

## Flux principal

1. Utilizatorul înregistrează cursul pe Android sau importă audio pe Windows.
2. Captura, notițele și marcajele rămân locale și intră în coada offline.
3. ZimaOS sincronizează entitățile și fișierele, cu checksum și reluare.
4. Windows transcrie și generează materiale exclusiv cu modele locale.
5. AI Studio compune un suport verificabil din sursele lecției și permite editarea.
6. Rezultatul este exportat în PDF offline și poate fi sincronizat înapoi.

## Cerințe

- **Android:** Android 14+; AGP 9.3.1, Gradle 9.5.0, Kotlin 2.4.21.
- **Windows:** Windows 11 x64 și .NET 10; WinUI 3 / Windows App SDK 2.7.
- **Server:** Docker Compose și ZimaOS; ASP.NET Core 10 și PostgreSQL 18.
- Hardware verificat: Xiaomi 14, ASUS TUF A15, Ryzen 7 4800H, RTX 2060 6 GB, 16 GB RAM.

AI-ul este optimizat pentru laptop. ZimaOS este folosit pentru stocare și sincronizare, nu pentru inferență.

## Comenzi rapide

### Android

```powershell
cd android
.\gradlew.bat :app:assembleDebug
.\gradlew.bat testDebugUnitTest
```

### Windows

```powershell
cd windows
dotnet build LectureCompanion.slnx
dotnet test tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj
```

### Server

```powershell
cd server
dotnet build LectureCompanion.Server.slnx
```

### Validarea contractelor

Din rădăcina repository-ului:

```powershell
py scripts/validate_contracts.py
```

Pentru mediul Linux, echivalentul `.NET` se poate rula cu `dotnet` în locul comenzilor Gradle Windows, iar Android este documentat în [`docs/DEVELOPER_SETUP.md`](docs/DEVELOPER_SETUP.md).

## Release 0.8.0

Livrarea acceptată conține:

- APK Android Release semnat;
- installer Windows per utilizator;
- arhiva ZimaOS/Compose;
- manifest și hash-uri SHA-256 în `release/phase8/remediation/SHA256SUMS.txt`.

Fișierele istorice release pot lipsi dintr-un checkout nou dacă directorul `release/` nu este inclus în controlul sursei. Instalarea, asocierea și actualizarea sunt descrise în [`docs/USER_GUIDE.md`](docs/USER_GUIDE.md).

## Documentație esențială

- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — arhitectura și fluxurile aplicației.
- [`docs/WINDOWS_APP.md`](docs/WINDOWS_APP.md) — workspace-ul Windows.
- [`docs/ANDROID_RECORDING.md`](docs/ANDROID_RECORDING.md) — captură, recuperare și limitele Android.
- [`docs/SYNC_PROTOCOL.md`](docs/SYNC_PROTOCOL.md) — protocol, conflicte, coadă și blob-uri.
- [`docs/SETUP_ZIMAOS.md`](docs/SETUP_ZIMAOS.md) — pornire pe ZimaOS.
- [`docs/LOCAL_AI_ENGINE.md`](docs/LOCAL_AI_ENGINE.md) — ASR, LLM, joburi, modele și loopback-only.
- [`docs/AI_MODELS.md`](docs/AI_MODELS.md) — modele, licențe, hash-uri și benchmark-uri.
- [`docs/STUDY_STUDIO.md`](docs/STUDY_STUDIO.md) — flashcards, quiz, repetare și progres.
- [`docs/RAG_AND_SEARCH.md`](docs/RAG_AND_SEARCH.md) — indexare, căutare și chat cu citări.
- [`docs/VOICE_ASSISTANT.md`](docs/VOICE_ASSISTANT.md) — push-to-talk și limitările Piper/VAD.
- [`docs/PDF_EXPORT.md`](docs/PDF_EXPORT.md) — export, șabloane, proveniență și integritate.
- [`docs/SECURITY.md`](docs/SECURITY.md) — TLS, pinning, tokenuri și operare.
- [`docs/BUILD_AND_TEST.md`](docs/BUILD_AND_TEST.md) — build-uri, teste și rezultate măsurate.
- [`docs/DEVELOPER_SETUP.md`](docs/DEVELOPER_SETUP.md) — configurarea mediului de dezvoltare.

Raportul de acceptare finală 0.8.0 este în [`reports/PHASE_08_FINAL_ACCEPTANCE.md`](reports/PHASE_08_FINAL_ACCEPTANCE.md), iar remedierea și limitările sunt în [`reports/PHASE_08_REMEDIATION.md`](reports/PHASE_08_REMEDIATION.md).
