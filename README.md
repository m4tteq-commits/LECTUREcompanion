<h1 align="center">Lecture Companion</h1>

<p align="center">
  <strong>Record a lecture on your phone. Turn it into structured, source-aware study material on your laptop. Keep AI inference on your own hardware.</strong>
</p>

<p align="center">
  <a href="https://kotlinlang.org/"><img alt="Kotlin 2.4.21" src="https://img.shields.io/badge/Kotlin-2.4.21-7F52FF?logo=kotlin&logoColor=white"></a>
  <a href="https://developer.android.com/compose"><img alt="Jetpack Compose" src="https://img.shields.io/badge/Jetpack_Compose-BOM_2026.11.01-4285F4?logo=jetpackcompose&logoColor=white"></a>
  <a href="https://dotnet.microsoft.com/"><img alt=".NET 10" src="https://img.shields.io/badge/.NET-10_LTS-512BD4?logo=dotnet&logoColor=white"></a>
  <a href="https://learn.microsoft.com/windows/apps/winui/"><img alt="WinUI 3" src="https://img.shields.io/badge/WinUI_3-App_SDK_2.7-0078D4?logo=windows&logoColor=white"></a>
  <a href="https://developer.android.com/"><img alt="Android 14+" src="https://img.shields.io/badge/Android-14%2B-3DDC84?logo=android&logoColor=black"></a>
  <a href="https://www.postgresql.org/"><img alt="PostgreSQL 18" src="https://img.shields.io/badge/PostgreSQL-18-4169E1?logo=postgresql&logoColor=white"></a>
  <a href="docs/AI_MODELS.md"><img alt="Local AI" src="https://img.shields.io/badge/AI-Local_Inference-FF6F00"></a>
  <a href="reports/PHASE_08_FINAL_ACCEPTANCE.md"><img alt="Release 0.8.0" src="https://img.shields.io/badge/Release-0.8.0-2EA44F"></a>
  <a href="LICENSE"><img alt="AGPL 3.0" src="https://img.shields.io/badge/License-AGPL--3.0-blue"></a>
</p>

**Lecture Companion** is a local-first lecture capture and study system made of three cooperating parts: an **Android capture app**, a **Windows 11 study workstation**, and an optional **self-hosted synchronization server**. Record on the phone, review and process on the laptop, then synchronize study material back to your devices.

The central design rule is that **AI inference runs locally on the Windows machine**. The server coordinates synchronization, file storage, device authorization and optional remote AI jobs; it does not host the inference models.

> The product UI and most in-depth project documentation are written in **Romanian**, because the software was built around a real Romanian university workflow. This README is the English project overview.
>
> This document describes the repository state inspected on 21 December 2026. The 0.8.0 release and the newer AI Studio v2 work have different acceptance statuses; see [Project status](#project-status-and-known-limitations).

---

## Contents

- [Why this project?](#why-this-project)
- [How it works](#how-it-works)
- [Screenshots](#screenshots)
- [Feature overview](#feature-overview)
- [Local AI architecture](#local-ai-architecture)
- [Model catalog and benchmarks](#model-catalog-and-benchmarks)
- [Engineering highlights](#engineering-highlights)
- [Architecture and repository layout](#architecture-and-repository-layout)
- [Requirements](#requirements)
- [Build and test](#build-and-test)
- [Privacy and security](#privacy-and-security)
- [Project status and known limitations](#project-status-and-known-limitations)
- [Documentation](#documentation)
- [License](#license)

## Why this project?

Many lecture-recording and AI note-taking products upload recordings and transcripts to a provider's cloud. Lecture Companion takes a different approach:

- **Local AI inference.** Speech recognition, language-model generation, retrieval and optional speech synthesis run on the Windows workstation. There is no cloud inference provider or automatic cloud fallback in the implementation.
- **Offline-first capture.** Recording, notes, bookmarks and the local library do not depend on the home server being online. Synchronization waits in a persistent queue and can resume later.
- **Your server, your data.** A self-hosted ASP.NET Core and PostgreSQL stack keeps paired devices synchronized and stores file blobs. It does not run Whisper or the LLM.
- **Source-aware study material.** The established Windows study workflow retains source references and timestamps. The newer AI Studio v2 work adds a more explicit snapshot, provenance and academic-review pipeline; that pipeline is still under acceptance and must not be treated as academically certified.
- **Inspectable engineering.** API contracts, schemas, phase trackers, acceptance reports, dependency records and model hashes are kept in the repository.

## How it works

1. **Capture on Android.** Start a lecture recording, add notes and timestamped bookmarks, and pause or resume as needed.
2. **Keep working offline.** The audio segments and library records are stored locally. Room and the sync outbox preserve pending work when the network is unavailable.
3. **Synchronize through your server.** Paired devices use HTTPS. Metadata is synchronized through a change feed; audio and other files use content hashes and resumable transfers.
4. **Process on Windows.** The desktop app imports or receives the lecture, transcribes audio with Whisper, and uses a local LLM for lesson and study-material generation.
5. **Study and search.** Review transcripts, create flashcards and quizzes, search indexed course material, and ask questions with retrieved citations.
6. **Export and synchronize results.** Export PDFs locally. Supported study materials can be published and downloaded by authorized paired devices.

For remote AI jobs, the server leases a queued job to the paired Windows AI Host. The Windows worker downloads only authorized sources and executes inference through the local engine. The server remains the coordinator, not the model runtime.

### System flow

```mermaid
flowchart LR
    subgraph AND["Android capture app"]
        A1["Lecture recording<br/>AAC-LC / ADTS segments"]
        A2["Notes and bookmarks<br/>with timestamps"]
        A3["Room database<br/>offline outbox + WorkManager"]
        A1 --> A3
        A2 --> A3
    end

    subgraph SERVER["Self-hosted server / ZimaOS"]
        S1["ASP.NET Core API<br/>pairing + sync"]
        S2[("PostgreSQL 18")]
        S3["Blob storage<br/>SHA-256 + resumable transfers"]
        S4["Remote AI job queue<br/>leases + progress"]
        S1 --- S2
        S1 --- S3
        S1 --- S4
    end

    subgraph PC["Windows study workstation"]
        W1["WinUI 3 workspace<br/>library + timeline player"]
        W2["Whisper ASR<br/>transcription + checkpoints"]
        W3["Local LLM<br/>lessons + study material"]
        W4["RAG / chat / voice<br/>Study Studio + AI Studio"]
        W5["PDF export<br/>local files"]
        H1["Windows AI Host<br/>remote job worker"]
        E1["Local AI Engine<br/>127.0.0.1:8765"]
        W1 --> W2 --> W3 --> W4 --> W5
        H1 --> E1
    end

    A3 -- "HTTPS · device token · SHA-256" --> S1
    S1 -- "sync changes + blobs" --> W1
    S4 -- "lease + authorized sources" --> H1
    W5 -- "eligible study material" --> S1
    S1 -- "download / sync" --> A3
```

## Screenshots

The images below are real screenshots already stored in the repository. They document the established Windows workspace, study/PDF workflow and Phase 7 assistant. They are evidence captures from earlier accepted phases, not a claim that every newer AI Studio v2 screen has passed final acceptance.

### Windows workspace

| Dashboard and library | Courses and semesters |
|---|---|
| ![Windows dashboard](reports/phase4/dashboard-metrics.png) | ![Course and semester organization](reports/phase4/courses-semester.png) |

| Lecture detail and playback | Library after restart |
|---|---|
| ![Lecture playback](reports/phase4/lecture-playing.png) | ![Library after application restart](reports/phase4/after-restart-library.png) |

### Study Studio and PDF export

| Study Studio | Quiz result |
|---|---|
| ![Study Studio page](reports/phase6/study-page.png) | ![Quiz result](reports/phase6/quiz-result.png) |

| PDF cover | PDF chapters and content |
|---|---|
| ![PDF cover](reports/phase6/pdf-cover.png) | ![PDF chapter layout](reports/phase6/pdf-chapters.png) |

### RAG assistant and voice

| Grounded answer | Citation navigation |
|---|---|
| ![Assistant answer with citations](reports/phase7/acceptance/06-grounded-answer.png) | ![Citation navigation](reports/phase7/acceptance/11-citation-navigated.png) |

<p align="center">
  <img src="reports/phase7/acceptance/29-ptt-listening.png" alt="Push-to-talk assistant listening state" width="640">
</p>
<p align="center"><em>Push-to-talk listening state from the Phase 7 Windows acceptance captures.</em></p>

## Feature overview

### Android capture app

- One-tap lecture capture through Android's microphone foreground service.
- Audio capture using `AudioRecord` and `MediaCodec`, encoded as AAC-LC.
- Independent ADTS segments: pause closes the active capture session; resume begins a new segment.
- Persistent notification with pause, resume and stop controls.
- Microphone-focus and recording-silencing handling.
- Cold-start recovery for interrupted recordings. Only bytes already persisted to disk are recovered; an incomplete trailing ADTS frame is truncated rather than reconstructed.
- Lossless ADTS-to-M4A remuxing. The ADTS files remain the archive of record.
- Courses, lectures, notes and timestamped bookmarks.
- Local Room database, offline outbox, conflict tracking and WorkManager synchronization.
- Pairing, device status, resumable downloads and offline access to synchronized study materials.

### Windows study workstation

The WinUI 3 desktop application provides:

- A library organized by semesters, courses and lectures.
- Local audio and attachment import with file validation, duplicate detection and SHA-256 verification.
- Lecture playback, timeline navigation, notes and bookmarks.
- Transcript generation, editing and review.
- Structured lesson generation from selected lecture sources.
- Flashcards, quizzes, review scheduling and study-progress tracking.
- Offline PDF export with Romanian diacritics, contents, source references and export history.
- Local full-text and hybrid retrieval, chat conversations, citation navigation and course/lecture scoping.
- A push-to-talk voice assistant. Optional hands-free behavior uses local voice-activity/silence detection; optional TTS uses Piper when the executable and voice model are installed.

### Study Studio

The established study workflow includes:

- Flashcard creation, editing, difficulty marking and review.
- Quiz generation and attempts, including supported multiple-choice, true/false and free-text answers.
- Review ratings (`again`, `hard`, `good`, `easy`) and a simplified SM-2-style scheduling flow.
- Progress statistics for due/new/difficult/mastered cards, review accuracy and quiz results.
- Source segment and timestamp references where available.

### RAG assistant and voice

The Windows assistant can retrieve from indexed local material, including transcripts, generated lessons, notes, supported attachments and study material. It supports course and lecture scope, stored conversations, source citations and navigation back to the relevant source. If the retrieved evidence is insufficient, the assistant can return an explicit insufficient-evidence response rather than pretending that a source was found.

The voice workflow is push-to-talk by default:

1. The user explicitly starts microphone capture.
2. Whisper transcribes the audio locally.
3. The question is sent through local retrieval and the local LLM.
4. The answer and citations are shown in text.
5. Piper can optionally synthesize the answer; without Piper, the text answer remains available.

There is no always-on microphone or mandatory wake word in the documented voice workflow.

### AI Studio v2 — newer development

The current `main` branch also contains a newer structured Study Guide / AI Studio v2 workflow. It extends the earlier lesson generator with:

- Explicit source selection across transcripts, notes, bookmarks and supported attachments.
- A pinned source snapshot containing source identifiers, revisions, hashes, text fragments and locators.
- Context- and chapter-oriented generation stages.
- Structured content fields for summaries, objectives, chapters, definitions, formulas, examples, tables, diagrams, conclusions and glossary entries.
- Provenance labels that distinguish material derived from the course, AI explanations and content requiring verification.
- Versioned JSON contracts, schema validation and additional claim-grounding checks.
- A Windows editor and PDF preview/export gate.
- A remote job queue and Windows AI Host that keep inference on the laptop.
- Document version history and a synchronization path for eligible Android recipients.

**AI Studio v2 is not academically certified.** Its implementation is present in `main`, but its academic acceptance remains blocked. See [AI Studio acceptance status](#project-status-and-known-limitations) before using generated guides as study material.

### Self-hosted synchronization server

The ASP.NET Core server supports:

- Temporary pairing codes, explicit administrator approval and per-device tokens.
- Device scopes, token rotation and revocation.
- Versioned synchronization changes and conflict handling.
- Content-addressed blob storage with SHA-256 verification.
- Chunked, resumable upload and download.
- A persistent remote AI job queue with leases, heartbeats, progress, cancellation and completion reporting.
- Protected, versioned AI Studio document transfers and authorized recipient access.
- PostgreSQL persistence and Docker Compose deployment behind Caddy HTTPS.

## Local AI architecture

The Local AI Engine is a separate .NET process started by the Windows application. It listens on **`127.0.0.1:8765`** by default, not on the LAN. The app communicates with it through a versioned local JSON API.

| Responsibility | Implementation |
|---|---|
| Speech recognition (ASR) | Whisper.net 1.9.1 / whisper.cpp |
| Local language model | LLamaSharp 0.30.0 / llama.cpp |
| Voice activity detection | Silero VAD component |
| Speech synthesis (optional) | Piper executable + separately installed voice |
| Local retrieval | SQLite FTS5, BM25, local vectors and Reciprocal Rank Fusion (RRF) |
| Local engine persistence | SQLite job queue, checkpoints and model metadata |
| Engine authentication | Random per-user key protected with Windows DPAPI |

The engine persists its own job queue, serializes memory-intensive model work and supports checkpoint/retry behavior for the relevant job types. Model downloads are separate from inference: they use the allowlisted model catalog, require explicit user confirmation and verify SHA-256 hashes.

For RAG, the Windows database stores documents and chunks locally. FTS5 provides full-text ranking; local vector similarity can be fused with it using RRF. A deterministic feature-hashing embedder is available without a neural embedding model, while the optional multilingual MiniLM model enables semantic embeddings. These approaches are not equivalent: the feature-hashing fallback is not a pretrained semantic embedding model.

## Model catalog and benchmarks

Models are **not bundled** in the repository and are not installed silently. The current allowlisted catalog includes:

| Role | Model | Quantization | Approx. size | Catalog minimum RAM | Catalog minimum VRAM |
|---|---|---:|---:|---:|---:|
| ASR | Whisper small | q5_1 | 181 MiB | 1.4 GB | 0.9 GB |
| ASR | Whisper large-v3-turbo | q5_0 | 547 MiB | 3.0 GB | 2.4 GB |
| ASR | Whisper large-v3 | q5_0 | 1,031 MiB | 4.8 GB | 3.2 GB |
| LLM | Qwen2.5 3B Instruct | Q4_K_M | 1.96 GiB | 4.5 GB | 2.6 GB |
| LLM | Qwen2.5 7B Instruct | Q4_K_M | 4.36 GiB | 11 GB | 5.0 GB |
| LLM | Qwen2.5 14B Instruct | Q4_K_M | 8.37 GiB | 16 GB | 9.0 GB |
| Embedding | Multilingual MiniLM-L12 | q8_0 | 126 MiB | 512 MB | 512 MB |

The full catalog is approximately **17.6 GB (16.4 GiB)**. Actual memory use depends on context size, runtime, offload settings and concurrent system load. The 14B profile cannot fit entirely in a 6 GB VRAM GPU and may need CPU/hybrid execution.

### Measured CPU benchmarks

Measurements below were recorded on an AMD Ryzen 7 4800H workstation with 16 GB RAM and an RTX 2060 6 GB. The CUDA runtime was absent during this benchmark series, so these are **CPU-only results**. The ASR audio was a locally generated synthetic Romanian sample, not a real lecture recording; the LLM prompt used a short synthetic Romanian transcript.

| Task | Model | Measured result |
|---|---|---|
| Transcribe a 70.49 s sample | Whisper small q5_1 | 25.8 s; 2.73× real-time; 666 MiB peak process RAM |
| Transcribe a 70.49 s sample | Whisper large-v3-turbo q5_0 | 103.8 s; confidence values 0.92–0.99 in this test |
| Transcribe a 70.49 s sample | Whisper large-v3 q5_0 | 132.2 s; highest measured accuracy in this test |
| Generate from a 45 s transcript | Qwen2.5 3B Q4_K_M | 9.28 tokens/s; 2.47 GiB peak RAM |
| Generate from a 45 s transcript | Qwen2.5 7B Q4_K_M | 4.09 tokens/s; 5.00 GiB peak RAM |
| Generate from a 45 s transcript | Qwen2.5 14B Q4_K_M | 1.86 tokens/s; 8.86 GiB peak RAM |

These are environment-specific measurements, not performance guarantees. The methodology, model licenses, source URLs and per-file SHA-256 hashes are documented in [`docs/AI_MODELS.md`](docs/AI_MODELS.md).

**Model license note:** the Qwen2.5 3B model uses the Qwen Research License; the 7B and 14B models use Apache-2.0. Whisper and the MiniLM catalog entry have their own upstream terms. Check each model's current license before use; the repository's AGPL license does not override model licenses.

## Engineering highlights

- **Contract-first APIs.** OpenAPI 3.1 and JSON Schema contracts, protocol versioning, UUIDv7 identifiers and a dedicated contract validator.
- **Offline-first data model.** Local repositories remain the writers of user data; failed network calls preserve pending outbox and blob work for retry.
- **Resumable transfers.** Blob transfers use content hashes, chunk offsets and integrity validation. Interrupted downloads can resume from partial files.
- **Recording recovery.** Audio segments are independently finalized and scanned on startup; incomplete trailing ADTS frames are truncated rather than fabricated.
- **Persistent AI work.** The local engine stores jobs and checkpoints; the remote worker uses leases and heartbeats so the server can coordinate processing without running inference.
- **Explicit trust boundaries.** Local engine authentication, device tokens, device scopes, TLS, pairing approval and revocation are implemented as separate controls.
- **Phase-gated delivery.** The project tracks phase acceptance, test evidence, architecture decisions and known risks instead of treating every merged feature as release-ready.
- **Dependency and model license tracking.** Dependencies and model files are recorded; model downloads are allowlisted and hash-verified.

## Architecture and repository layout

```text
LECTUREcompanion/
├── android/
│   ├── app/                          # Android application and Compose UI
│   └── core/
│       ├── domain/                   # domain models and rules
│       ├── data/                     # Room, repositories, files and sync
│       └── designsystem/             # theme and reusable UI components
├── windows/
│   ├── src/
│   │   ├── LectureCompanion.App/     # WinUI 3 application and ViewModels
│   │   ├── LectureCompanion.Core/    # domain contracts and rules
│   │   ├── LectureCompanion.Data/    # EF Core and local SQLite database
│   │   ├── LectureCompanion.Services/# library, sync, RAG, study and PDF services
│   │   └── LectureCompanion.LocalAI/ # separate local ASR/LLM engine
│   └── tests/                        # Windows and shared service tests
├── server/
│   ├── src/LectureCompanion.Server/  # ASP.NET Core API
│   ├── tests/                        # server integration tests
│   ├── docker-compose.yml            # API, PostgreSQL and Caddy
│   └── Caddyfile
├── shared/
│   ├── openapi/                      # OpenAPI contract
│   ├── schemas/                      # JSON Schema definitions
│   └── examples/                     # contract examples
├── docs/                             # user, developer, security and architecture docs
├── prompts/                          # phase and implementation prompts
├── reports/                          # phase reports, test evidence and screenshots
├── scripts/                          # validators and build/deployment helpers
├── PHASE_TRACKER.md
├── PROGRESS_TRACKER.md
└── LICENSE
```

Each platform has its own build and test workflow. There is no single command that compiles Android, Windows and the server together.

## Requirements

### Android

- Android 14 or newer (**minSdk 34**).
- JDK 17.
- Android SDK Platform 37.1.
- Gradle Wrapper 9.5.0, Android Gradle Plugin 9.3.1, Kotlin 2.4.21 and KSP 2.3.12.

### Windows

- Windows 11 x64 for the desktop application.
- .NET 10 SDK (the documented development environment uses 10.0.404).
- Windows App SDK 2.7.0 / WinUI 3.
- NVIDIA GPU and compatible CUDA runtime for GPU acceleration; CPU execution remains available when the GPU runtime is absent or incompatible.

### Server

- Linux or ZimaOS host with Docker Engine and Docker Compose v2.
- PostgreSQL 18 in the documented Compose stack.
- Persistent volumes for the database, blobs and Caddy state.
- HTTPS hostname/IP and certificate pin configuration appropriate for the devices' network.

### Reference hardware used during project validation

| Role | Device |
|---|---|
| Mobile capture | Xiaomi 14 |
| Local AI and study workstation | ASUS TUF A15 — Ryzen 7 4800H, RTX 2060 6 GB, 16 GB RAM |
| Sync and storage | ZimaOS home server |

The project is designed so that the laptop performs AI inference. ZimaOS provides synchronization and storage, not model execution.

## Build and test

The following commands are starting points for each component. Device tests, PostgreSQL tests and live sync tests may require a configured emulator/device, a dedicated test server or opt-in environment variables.

### Android

Run in PowerShell:

```powershell
cd android
.\gradlew.bat :app:assembleDebug
.\gradlew.bat testDebugUnitTest
```

Instrumented tests require a connected emulator or device:

```powershell
$env:ANDROID_SERIAL = "emulator-5554"
.\gradlew.bat :core:data:connectedDebugAndroidTest
```

### Windows

```powershell
cd windows
dotnet build LectureCompanion.slnx -c Debug
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
```

### Server

```powershell
cd server
dotnet build LectureCompanion.Server.slnx
dotnet test tests\LectureCompanion.Server.Tests\LectureCompanion.Server.Tests.csproj
```

The test project uses SQLite for many API tests. PostgreSQL-specific migrations and deployment checks need a real PostgreSQL-backed test environment; SQLite tests alone do not prove the production PostgreSQL deployment.

### Contract and Compose validation

From the repository root:

```powershell
py scripts/validate_contracts.py
py scripts/validate_compose.py
```

For complete environment setup, platform-specific test commands and opt-in test variables, see [`docs/DEVELOPER_SETUP.md`](docs/DEVELOPER_SETUP.md) and [`docs/BUILD_AND_TEST.md`](docs/BUILD_AND_TEST.md).

## Privacy and security

- **No cloud inference dependency.** Prompts, transcripts and model inference are processed locally by the Windows engine. There is no automatic cloud-model fallback.
- **Local engine boundary.** The engine binds to loopback (`127.0.0.1:8765`) and requires a per-user key protected with Windows DPAPI.
- **No content telemetry.** The engine documentation specifies that prompts, transcripts, audio, generated results and keys are not written to its logs. The project does not add a cloud AI telemetry SDK.
- **Separate credentials still exist.** “No cloud AI API key” does not mean “no credentials”: the local engine has its own key, the server has an administrator bearer token, and paired devices use revocable bearer tokens.
- **Pairing and scopes.** Devices are explicitly approved, receive scoped tokens and can be revoked or rotated.
- **HTTPS and pinning.** Caddy terminates TLS. Clients can validate a configured CA SPKI pin. The API and PostgreSQL are not directly published in the default Compose topology.
- **Network exposure.** The HTTPS bind defaults to loopback and can be changed to a selected LAN interface. The deployment guide recommends private LAN/VPN access rather than direct public exposure.

### Important: no end-to-end encryption

The current synchronization protocol does **not** implement end-to-end encryption. The self-hosted server can read synchronized metadata and audio files; published study documents and PDFs are available to authorized server-side operations and paired recipients according to their scopes and grants. Data stays within the devices and server you configure, but the server is not cryptographically prevented from reading it.

Lecture recordings may contain other people's voices. Check your institution's rules and obtain any required consent before recording.

## Project status and known limitations

The repository contains two distinct delivery tracks. They should not be described as one acceptance result.

### Release 0.8.0 — accepted for personal use

The historical phases 0–8 and **Release 0.8.0** were accepted for personal use on **6 December 2026**, with the residual risks and limitations recorded in the acceptance/remediation reports. The delivery included a signed Android release APK, a per-user Windows installer, a ZimaOS/Docker Compose archive and a SHA-256 manifest. The historical release files may not be present in a fresh source checkout if the release directory is not tracked.

The 0.8.0 acceptance is not a blanket claim that every later feature is approved or that every type of data syncs in every direction. Consult the release reports for exact coverage and known gaps.

### AI Studio v2 — implemented on `main`, acceptance blocked

The newer AI Studio v2 and document-sync work exists in the current repository, but the acceptance reports do not authorize presenting it as an academically validated product:

- **AS-08 technical verdict: BLOCKED.** The pipeline, editing, provenance and PDF renderer have functional evidence, but academic correctness failed on synthetic Romanian control lessons. Some incorrect formulas, numeric relationships or explanations appeared in PDFs that passed structural validation. Fidelity on anonymized real lectures remains unvalidated.
- **AS-09D technical checkpoint: PASS WITH WARNINGS; academic status: BLOCKED.** Additional claim-grounding checks were implemented. The report still identifies unsupported or unverifiable important claims that require human review; deterministic checks do not prove every generated explanation academically correct.
- **AS-10C document synchronization: administratively closed without a technical PASS.** Partial transfer, recovery and recipient flows have evidence, but the final WinUI publication check and corresponding QA-backend records were not confirmed. The progress tracker explicitly retains the academic status as BLOCKED.
- **Distribution of AI Studio v2 is not authorized by the current acceptance records.** Treat generated guides as drafts requiring human verification, not as certified course material.

The PDF export gate requires a complete document and an eligible academic approval for final export. A draft preview is not an approval.

Other documented limitations include the lack of E2EE, the absence of a full administrator dashboard and the optional external installation of Piper and its voice model. Some integration tests require hardware, service credentials or an isolated PostgreSQL/ZimaOS environment.

## Documentation

### User guides

| Document | Contents |
|---|---|
| [`docs/USER_GUIDE.md`](docs/USER_GUIDE.md) | Installation, pairing, updates and the main user workflow |
| [`docs/ANDROID_RECORDING.md`](docs/ANDROID_RECORDING.md) | Audio capture, segment handling, recovery and Android limitations |
| [`docs/WINDOWS_APP.md`](docs/WINDOWS_APP.md) | Windows workspace and application behavior |
| [`docs/STUDY_STUDIO.md`](docs/STUDY_STUDIO.md) | Flashcards, quizzes, review scheduling and progress |
| [`docs/RAG_AND_SEARCH.md`](docs/RAG_AND_SEARCH.md) | Local indexing, hybrid search and cited chat |
| [`docs/VOICE_ASSISTANT.md`](docs/VOICE_ASSISTANT.md) | Push-to-talk, VAD, Piper and voice limitations |
| [`docs/PDF_EXPORT.md`](docs/PDF_EXPORT.md) | PDF templates, sources, provenance and integrity |
| [`docs/AI_MODELS.md`](docs/AI_MODELS.md) | Model catalog, licenses, SHA-256 hashes and benchmarks |

### Architecture, development and operations

| Document | Contents |
|---|---|
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | System architecture and application data flows |
| [`docs/DEVELOPER_SETUP.md`](docs/DEVELOPER_SETUP.md) | Build tools and development environment setup |
| [`docs/TECH_STACK.md`](docs/TECH_STACK.md) | Technology decisions, versions and license notes |
| [`docs/DEPENDENCIES.md`](docs/DEPENDENCIES.md) | Third-party dependency inventory |
| [`docs/SYNC_PROTOCOL.md`](docs/SYNC_PROTOCOL.md) | Pairing, sync, conflicts, queues and blob transfers |
| [`docs/API_CONTRACT.md`](docs/API_CONTRACT.md) | API contract overview |
| [`docs/LOCAL_AI_ENGINE.md`](docs/LOCAL_AI_ENGINE.md) | Local engine API, job store, security and model runtime |
| [`docs/SETUP_ZIMAOS.md`](docs/SETUP_ZIMAOS.md) | ZimaOS deployment and pairing quickstart |
| [`docs/ZIMAOS_DEPLOYMENT.md`](docs/ZIMAOS_DEPLOYMENT.md) | Network, deployment and operational details |
| [`docs/SECURITY.md`](docs/SECURITY.md) | TLS, pinning, tokens, access scopes and known security limitations |
| [`docs/SECURITY_DESIGN.md`](docs/SECURITY_DESIGN.md) | Security design and threat model |
| [`docs/BACKUP_RESTORE.md`](docs/BACKUP_RESTORE.md) | Backup and restoration procedures |
| [`docs/BUILD_AND_TEST.md`](docs/BUILD_AND_TEST.md) | Build, test and validation evidence |

### AI Studio v2 and project tracking

- [`docs/ai-studio/README_START_HERE.md`](docs/ai-studio/README_START_HERE.md) — AI Studio entry point and implementation rules.
- [`docs/ai-studio/REFERENCE_MASTER_SPEC.md`](docs/ai-studio/REFERENCE_MASTER_SPEC.md) — product and technical reference specification.
- [`docs/ai-studio/10C_DOCUMENT_SYNC.md`](docs/ai-studio/10C_DOCUMENT_SYNC.md) — versioned document synchronization protocol.
- [`PHASE_TRACKER.md`](PHASE_TRACKER.md) — release phases 0–8 and their acceptance records.
- [`PROGRESS_TRACKER.md`](PROGRESS_TRACKER.md) — current AI Studio v2 checkpoints.
- [`reports/ai-studio/`](reports/ai-studio/) — AI Studio test reports and evidence.
- [`reports/PHASE_08_FINAL_ACCEPTANCE.md`](reports/PHASE_08_FINAL_ACCEPTANCE.md) and [`reports/PHASE_08_REMEDIATION.md`](reports/PHASE_08_REMEDIATION.md) — 0.8.0 release acceptance and residual risks.

## License

The project code is licensed under **GNU Affero General Public License v3.0 (AGPL-3.0)**. See [`LICENSE`](LICENSE).

Third-party libraries, fonts, native runtimes and AI models may use different licenses. The project license does not replace the license terms of those components. Check [`docs/DEPENDENCIES.md`](docs/DEPENDENCIES.md) and each model's upstream license before redistributing or using it commercially.