# Phase tracker — Lecture Companion AI

Agentul trebuie să actualizeze acest fișier la finalul fiecărei faze. Nu marca o fază drept acceptată fără build/teste reale și verificarea criteriilor.

| Fază | Stare | Build verificat | Teste trecute | Revizie utilizator | Note |
|---|---|---|---|---|---|
| 0 — Arhitectură | **Acceptată** | N/A (fără cod) | N/A (fără cod) | ✅ 24 nov. 2026 | 15 ADR-uri; `reports/PHASE_00_REPORT.md`, `PHASE_00_REVIEW.md` |
| 1 — Fundație | **Acceptată** | ✅ Android, Windows, server, **deployment ZimaOS** | ✅ **40** (16+17+3+4) + deployment real | ✅ **24 nov. 2026** | A1/A2 confirmate; `reports/PHASE_01_REPORT.md`, `PHASE_01_REVIEW.md` |
| 2 — Android Capture | **Acceptată** (riscuri reziduale T4/T5/T9) | ✅ `assembleDebug`, lint 0 erori | ✅ **41** JVM + **9** instrumentate (emulator) + teste funcționale pe telefon | ✅ **24 nov. 2026** | Captură reală, ecran stins 31 min, force-stop, reboot, foto, Windows; rămân apelul, microfon ocupat și 2–3 h; `reports/PHASE_02_REPORT.md` |
| 3 — ZimaOS Sync | **Implementată — deployment ZimaOS și teste pe hardware real; acceptare pending** | ✅ `assembleDebug`; ✅ lint **0 erori** / 37 warnings; ✅ server build; ✅ deployment ZimaOS (imagine 0.3.0, migrare PostgreSQL 18) | ✅ **10** integrări server (SQLite) + **46** JVM + **20** instrumentate emulator + **5** teste reale pe Xiaomi 14 ↔ ZimaOS + backup/restore + rotație TLS | — | Pairing/aprobare/revocare, sync metadata+audio, download reluabil, offline, conflicte, coș, backup criptat, rotație CA; `reports/PHASE_03_FINAL_REPORT.md` |
| 4 — Windows Workspace | **Implementată — build, 63 teste și sync real ZimaOS; acceptare pending** | ✅ `dotnet build LectureCompanion.slnx` (0 erori) | ✅ **63** teste xUnit (62 locale + test opt-in real ZimaOS) + sync real Android→Windows→ZimaOS | — | Bibliotecă, materii/semestre, import validat, player + timeline, notițe/marcaje, atașamente locale, FTS5, sync bidirecțional; `reports/PHASE_04_REPORT.md`, `docs/WINDOWS_APP.md` |
| 5 — AI local | **Implementată — build, 70 teste, ASR + LLM măsurate pe CPU; acceptare pending** | ✅ `dotnet build LectureCompanion.slnx` (0 erori); ✅ engine separat copiat în output | ✅ **70** teste xUnit (63 Faza 4 + **7** noi) + benchmark ASR/LLM real | — | Engine loopback + cheie DPAPI, model manager cu hash/licență/confirmare, ASR Whisper, coadă persistentă, lecție groundedă, UI transcriere/lecție; **CPU-only** (runtime CUDA absent); `reports/PHASE_05_REPORT.md`, `docs/LOCAL_AI_ENGINE.md`, `docs/AI_MODELS.md` |
| 6 — Studio & PDF | **Implementată — build, 74 teste, UI real și PDF-uri verificate; acceptare pending** | ✅ `dotnet build LectureCompanion.slnx` (0 erori) | ✅ **74** teste xUnit (70 Fazele 4–5 + **4** Faza 6) + flux UI real pe lecția demo | — | Flashcards/quiz grounded din lecție, repetare SM-2 simplificat, notare tolerantă, progres; PDF offline cu 3 șabloane, cuprins cu numere reale, diacritice `ă â î ș ț`, istoric; **CPU-only**; `reports/PHASE_06_REPORT.md`, `docs/STUDY_STUDIO.md`, `docs/PDF_EXPORT.md` |
| 7 — RAG & Voice | **Implementată — build, 94 teste, benchmark CPU; acceptare pending** | ✅ `dotnet build LectureCompanion.slnx` (0 erori); ✅ engine real pornit/oprit în test | ✅ **94** teste xUnit (74 Fazele 4–6 + **12** RAG/chat + **8** voce) + benchmark RAG/chat | — | Index FTS5 + embeddings lexicale, chat cu citări/refuz, conversații, comenzi cu confirmare, voce push-to-talk cu Whisper/Qwen/Piper opțional, scheduler; **CPU-only**, Piper/VAD reale lipsesc; `reports/PHASE_07_REPORT.md`, `docs/RAG_AND_SEARCH.md`, `docs/VOICE_ASSISTANT.md` |
| 8 — Hardening & Release | Neîncepută | — | — | — | Necesită acceptarea Fazei 7 + hardware |

## Jurnal de decizii

| ID | Decizie | Status | Document |
|---|---|---|---|
| D-001 | Monorepo cu build-uri separate | Acceptat | `docs/adr/ADR-0001-repository-layout.md` |
| D-002 | Android: AGP 9.3.1 + Gradle 9.5.0 + built-in Kotlin 2.4.21 + KSP 2.3.12; minSdk 34, targetSdk 36, compileSdk **37.1** | Acceptat — implementat | `docs/adr/ADR-0002-android-stack.md` |
| D-003 | Windows .NET 10 LTS + WinUI 3 / Windows App SDK 2.7 | Acceptat — implementat | `docs/adr/ADR-0003-windows-stack.md` |
| D-004 | Server ASP.NET Core 10 + PostgreSQL 18 + blob volume; ZimaOS izolat | Acceptat — implementat | `docs/adr/ADR-0004-server-stack.md` |
| D-005 | Sync offline-first cu UUIDv7, revizii, copii de conflict, tombstone | Acceptat — contractat | `docs/adr/ADR-0005-sync-protocol.md` |
| D-006 | Captură AAC ADTS segmentată + remux lossless M4A | Acceptat | `docs/adr/ADR-0006-audio-capture.md` |
| D-007 | Engine AI separat pe ASUS A15; Whisper.net/LLamaSharp/Piper/Silero | Acceptat | `docs/adr/ADR-0007-local-ai-engine.md` |
| D-008 | Contracte OpenAPI 3.1 + JSON Schema | Acceptat — implementat | `docs/adr/ADR-0008-contracts.md` |
| D-009 | PDF cu QuestPDF Community 3.0 | Acceptat | `docs/adr/ADR-0009-pdf-engine.md` |
| D-010 | Pairing cu aprobare, token opac, TLS + pinning, rotație, fără E2EE v1 | Acceptat | `docs/adr/ADR-0010-auth-and-tls.md` |
| D-011 | SQLite/Room/EF Core + FTS5 | Acceptat — parțial (FTS5 în Faza 4) | `docs/adr/ADR-0011-local-storage.md` |
| D-012 | RAG local FTS5 + embeddings, fără vector DB extern | Acceptat | `docs/adr/ADR-0012-rag-search.md` |
| D-013 | Testare pe straturi + hardware real obligatoriu | Acceptat | `docs/adr/ADR-0013-testing-and-hardware.md` |
| D-014 | ZimaOS: DHCP reservation, porturi izolate, VPN, fără expunere DB | Acceptat — verificare pe server | `docs/adr/ADR-0014-zimaos-deployment.md` |
| D-015 | Backup criptat restic + copie offline + restaurare testată | Acceptat | `docs/adr/ADR-0015-encrypted-backups.md` |
| D-016 | `compileSdk 37.1` (minor) pentru Compose 1.13 | **Acceptat — 24 nov. 2026** | `reports/PHASE_01_REVIEW.md` |
| D-017 | Preferințe ne-secrete în SharedPreferences; DataStore amânat | **Acceptat — 24 nov. 2026** | `reports/PHASE_01_REVIEW.md` |
| D-018 | Adresa LAN corectă a ZimaOS este `192.168.1.134` (nu `192.168.11.34`); rămâne configurabilă, nu se hardcodează | Aplicat în documentație și valorile implicite | `docs/ZIMAOS_DEPLOYMENT.md` §1.1 |
| D-019 | Compose pe ZimaOS: pluginul `docker-compose` 2.32.4 există în `/usr/lib/docker/cli-plugins`; se rulează cu `HOME` într-un director writable (altfel `docker` încearcă `/DATA/.docker`, fără permisiune) | **Corectat și verificat — 24 nov. 2026** | `docs/ZIMAOS_DEPLOYMENT.md` §1.3 |
| D-020 | Caddy: `auto_https disable_redirects` (nu `off`), `default_sni {$LC_TLS_HOST}`, site `https://{$LC_TLS_HOST}:8443`; `LC_TLS_HOST` din `.env` | Implementat și verificat | `server/Caddyfile`, `docs/ZIMAOS_DEPLOYMENT.md` §6 |
| D-021 | PostgreSQL 18: volumul `lc_pgdata` se montează la `/var/lib/postgresql`, nu la `/var/lib/postgresql/data` | Implementat și verificat | `server/docker-compose.yml`, `scripts/validate_compose.py` |
| D-022 | Pinning pe **SPKI-ul CA-ului intermediate** din lanțul TLS (nu root, care nu este trimis; nu leaf, care se reînnoiește). Rotația leaf-ului păstrează pin-ul; rotația CA cere re-pin | Implementat și verificat pe Xiaomi 14 ↔ ZimaOS | `docs/SECURITY_DESIGN.md` §5.1, `scripts/spki_pin.py`, `docs/SECURITY.md` §4 |
| D-023 | Room v2 este **aditiv**: coloane noi cu valori implicite SQL, plus tabelul `recording_segments`; notițele v1 rămân intacte | Implementat — `MIGRATION_1_2` | `android/core/data/src/main/kotlin/.../Migrations.kt`, `schemas/2.json` |
| D-024 | Fotografia se alege cu **system Photo Picker** și se copiază în spațiul privat; fără `READ_MEDIA_IMAGES` | Implementat | `LectureDetailScreen.kt`, `RecordingFiles.kt` |
| D-025 | Captura scrie în `filesDir/recordings/<lectureId>/`; directorul personalizat (SAF) este amânat | Acceptat pentru Faza 2 | `docs/ANDROID_RECORDING.md` §9 |
| D-026 | Xiaomi 14: aplicația și **APK-ul de test** se instalează cu `adb install -r -t` după activarea „Instalare via USB”; testele instrumentate rulează pe telefon | Rezolvat — 24 nov. 2026 | `docs/XIAOMI14_HYPEROS_CHECKLIST.md` |
| D-027 | Bannerul de recuperare este ținut în `HomeViewModel`, ca să nu reapară la navigare | Implementat — `3b46f31` | `HomeScreen.kt`, `HomeViewModel.kt` |
| D-028 | Server Faza 3: sync feed global `change_seq`, `rev`/`base_rev`, `op_id`, tombstone; testat pe SQLite | Implementat — testat local | `server/.../SyncEndpoints.cs`, `docs/SYNC_PROTOCOL.md` |
| D-029 | Admin Faza 3 folosește bearer `LC_ADMIN_TOKEN`, nu sesiune/Argon2id; dashboard-ul nu există încă | Deviere asumată | `docs/API_CONTRACT.md` §6, `docs/SECURITY.md` §5 |
| D-030 | Conflicte Android: se păstrează ambele payload-uri; utilizatorul alege keep-local / use-server; fără last-write-wins | Implementat — testat | `SyncEngine.kt`, `SyncScreen.kt` |
| D-031 | Ștergere logică + audio mutat în `trash/`; restaurare explicită; fără ștergere permanentă automată | Implementat — testat | `LectureRepository.kt`, `TrashScreen.kt` |
| D-032 | Audio original ADTS rămâne local; se sincronizează M4A derivat, cu SHA-256 verificat la `complete` | Implementat — testat E2E | `SyncEngine.kt`, `BlobEndpoints.cs` |
| D-033 | Pinning Android pe SPKI SHA-256 în **hex**, acceptat pe orice certificat din lanț; se folosește certificatul **intermediate** | Implementat și testat pe hardware | `SyncApi.kt`, `docs/SECURITY.md` §4 |
| D-034 | APK-ul instrumentat are targetSdk 37 și cere grant runtime `ACCESS_LOCAL_NETWORK`; aplicația are targetSdk 36 și primește grant implicit | Rezolvat — test E2E trece | `androidTest/AndroidManifest.xml`, `SyncE2ETest.kt` |
| D-035 | Deployment ZimaOS Phase 3, migrarea PostgreSQL 18, backup/restore și rotația TLS | **Rezolvat — 24 nov. 2026** | `reports/PHASE_03_FINAL_REPORT.md` |
| D-036 | Download audio Android reluabil: `.download.part` ca cursor, `Range`, verificare SHA-256 înainte de atașare, gardă de spațiu liber | Implementat — testat pe telefon | `SyncEngine.kt`, `SyncApi.kt` |
| D-037 | Backup criptat restic (PostgreSQL + blob-uri + config) și restaurare izolată verificată prin count-uri, SHA și API temporar | Implementat — testat | `server/scripts/backup.sh`, `reports/PHASE_03_FINAL_REPORT.md` |
| D-038 | Schema Windows Faza 4 este **aditivă**: coloane noi + tabele semestre/atașamente/sync/conflicte/upload/evenimente; FTS5 `search_fts` cu triggere și backfill | Implementat — migrare aplicată | `windows/.../20261124184903_Phase4WindowsWorkspace.cs` |
| D-039 | Import Windows: extensie + semnătură + limită 2 GiB + refuz link simbolic; copiere read-only și SHA-256; durata audio citită fără ffmpeg | Implementat — testat | `ImportPolicy.cs`, `AudioMetadataReader.cs`, `ImportService.cs` |
| D-040 | Tokenurile Windows stau în DPAPI, niciodată în `settings.json`; pinning TLS pe SPKI SHA-256 acceptat pe orice certificat din lanț, cu validare hostname/lanț | Implementat — testat | `DpapiSecretStore.cs`, `TlsPinning.cs` |
| D-041 | Atașamentele rămân **local-only** în Faza 4 și sunt marcate explicit; serverul Fazei 3 nu are entitate de atașament | Acceptat ca limitare | `docs/WINDOWS_APP.md` §8 |
| D-042 | AI este afișat „Neconfigurat — Faza 5”; fără stare live simulată; transcrierea este doar placeholder, niciodată inventată | Implementat | `DashboardViewModel.cs`, `TranscriptViewer.xaml`, `AiPage.xaml` |
| D-043 | Pull-ul Windows vede entitățile nou-adăugate dar nesalvate prin `DbSet.Local`; astfel două revizii ale aceleiași entități în același batch nu mai produc duplicate tracked | Corectat după primul sync real, cu test de regresie | `SyncService.ApplyUpsertAsync`, `SyncEngineTests` |
| D-044 | Semestrul este organizare locală Windows; numele lui călătorește în payload-ul materiei, fără entitate nouă pe server/Android | Implementat | `SyncPayloadMapper.cs` |
| D-045 | Testul de integrare reală folosește opțional profilul aplicației (`LC_USE_APP_PROFILE=1`) și păstrează pairing-ul (`LC_KEEP_PAIRED=1`); aprobarea rămâne externă, fără token admin în client | Implementat — rulat pe ZimaOS | `SyncApiIntegrationTests.cs` |
| D-046 | AI local rulează într-un **proces separat** ASP.NET Core pe `127.0.0.1:8765`, contract v1; cheie aleatoare DPAPI `CurrentUser`, header `X-Engine-Key`; fără cloud/telemetrie | Implementat — testat | `LectureCompanion.LocalAI/Program.cs`, `docs/LOCAL_AI_ENGINE.md` §2 |
| D-047 | ASR: Whisper.net 1.9.1/whisper.cpp; LLM: LLamaSharp 0.30.0/llama.cpp; modele q5/q4; **CPU fallback obligatoriu**, CUDA doar dacă runtime-ul este prezent | Implementat — măsurat CPU | `WhisperTranscriber.cs`, `LlamaRunner.cs`, `docs/AI_MODELS.md` |
| D-048 | JSON LLM constrâns cu gramatică GBNF, parser tolerant + o reparație; transcript lung prin map-reduce; aliasuri `S1..Sn` mapate la ID-uri reale; timestamp-uri numai din segmentele sursă | Implementat - testat 3B/7B/14B | `LessonGenerator.cs`, `JsonGrammar.cs` |
| D-049 | Catalogul de modele este un allowlist compilat cu dimensiuni și SHA-256 exacte; descărcarea cere confirmare explicită; ștergerea este blocată cât timp modelul este încărcat sau are job activ | Implementat — 6 modele verificate | `ModelCatalog.cs`, `ModelManager.cs` |
| D-050 | Transcrierile și lecțiile sunt **local-only**, în tabele noi aditive (`ai_transcripts`, `ai_transcript_segments`, `ai_lesson_generations`, `ai_lesson_section_versions`); serverul Fazei 3 nu are entități AI | Implementat — migrare `20261124195603_Phase5LocalAi` | `TranscriptService.cs`, `docs/DATA_MODEL.md` |
| D-051 | Testul ASR românesc folosește o înregistrare **sintetică etichetată** (voce OneCore `ro-RO`), deoarece nu există corpus real în mediu; rezultatele nu se prezintă drept vorbire naturală | Acceptat ca limitare - documentat | `docs/AI_MODELS.md` §1 |
| D-052 | În modul automat, limba detectată este aplicată explicit procesorului Whisper (`ChangeLanguage`), nu doar salvată în rezultat; altfel whisper.cpp decoda implicit în engleză pe audio românesc | Corectat - verificat pe UI (15 segmente românești) | `WhisperTranscriber.cs` |
| D-053 | Secțiunile regenerate fără referințe sunt normalizate cu `sourceSegmentIds: []`, iar `LessonView` tolerează liste și elemente nule; altfel redeschiderea lecției după regenerarea `keyPoints` bloca aplicația cu o excepție în firul XAML | Corectat - verificat prin redeschidere și regenerare | `TranscriptService.cs`, `LessonView.xaml.cs` |
| D-054 | Materialele de studiu folosesc tabele **aditive** în aceeași bază SQLite (`ai_study_generations`, `study_*`, `pdf_exports`); nu există bază paralelă și datele Fazelor 4–5 rămân intacte | Implementat — migrare `20261128225444_Phase6StudyMaterialsAndPdf` | `StudyService.cs`, `docs/STUDY_STUDIO.md` |
| D-055 | Generarea flashcards/quiz trece prin engine-ul local (`/v1/jobs/study`), cu prompt grounded, aliasuri `S1..Sn`, verificarea referințelor și fallback determinist numai din elemente cu sursă | Implementat — testat 3B pe CPU | `StudyGenerator.cs`, `StudyPrompt.cs` |
| D-056 | Repetarea folosește un algoritm SM-2 simplificat documentat (`again` 10 min, `hard` ×1.2, `good` 1→3→ease, `easy` 2→5→ease×1.3; limite 10 min–365 zile, ease 1.3–3.0) | Implementat — testat | `StudyService.ReviewFlashcardAsync`, `docs/STUDY_STUDIO.md` §4 |
| D-057 | Notarea răspunsurilor libere este **lexicală** (diacritice/case/punctuație, stopwords, stemming simplu, variante acceptate, acoperire de termeni, credit parțial 0,5); nu se pretinde potrivire semantică | Implementat — testat cu parafrază | `AnswerMatcher.cs` |
| D-058 | PDF: QuestPDF 2025.7.0 Community, A4, Noto Sans static încorporat (OFL) pentru `ș/ț`, ligaturi standard dezactivate pentru text extractibil | Implementat — verificat cu PdfPig | `PdfExportService.cs`, `PdfTheme.cs` |
| D-059 | Proveniența este explicită în PDF: „Din curs”, „Explicație AI”, „De verificat”; sinteza AI nu este prezentată ca afirmație a profesorului, iar timestamp-urile apar numai din segmentele sursă | Implementat — verificat vizual | `PdfExportService.cs`, `docs/PDF_EXPORT.md` |
| D-060 | Cuprinsul folosește `SectionLink(text, section)` cu etichete localizate; antetul unei secțiuni este ținut cu primul card (`ShowEntire`), iar cardurile nu se fracturează între pagini | Corectat după inspecția PDF real | `PdfExportService.cs` |
| D-061 | Exportul scrie întâi `.part`, mută atomic, verifică paginile și caracterele de înlocuire cu PdfPig și salvează istoricul cu SHA-256 | Implementat — testat | `PdfExportService.cs`, `Phase6PdfTests.cs` |
| D-062 | Defecte UI găsite la testul real și corectate: încărcarea Studiului nu mai depinde de engine (materialele existente rămân utilizabile), selecția materiei/lecției la navigare este protejată de evenimente duplicate, conținutul quiz-ului se împachetează pe lățime, iar media quiz se actualizează după submit | Corectat — verificat pe UI | `StudyViewModel.cs`, `StudyPage.xaml` |
| D-063 | În Faza 6, scopul autorizat de utilizator acoperă studiul și PDF-ul; editorul complet de lecție, task-urile/temele și imaginile/tabelele din PDF rămân neimplementate și sunt raportate ca limitări | Asumat — documentat | `reports/PHASE_06_REPORT.md` §7 |
| D-064 | RAG folosește SQLite existent: `rag_documents`, `rag_chunks`, FTS5 `rag_chunks_fts` cu triggere; fără vector DB separat | Implementat — testat | `RagIndexService.cs`, `docs/RAG_AND_SEARCH.md` |
| D-065 | În lipsa unui model neural, embeddings sunt `HashedTextEmbedder` (384 d, cuvinte + trigrame, L2); fallback lexical determinist, nu semantic neuronal | Acceptat cu limitări | `RagText.cs`, `docs/adr/ADR-0012-rag-search.md` |
| D-066 | Chat-ul combină BM25 + cosine cu RRF; dovada cere FTS sau cosine ≥ 0,18; fără dovezi, refuz explicit | Implementat — testat | `ChatService.cs`, `Phase7RagChatTests.cs` |
| D-067 | Răspunsurile au segmente cu origine `course/ai/general/verify`; citările necunoscute sunt eliminate; fallback extractiv, niciodată afirmație inventată a profesorului | Implementat — testat | `ChatService.cs`, `ChatContracts.cs` |
| D-068 | Indexare incrementală la notițe (create/edit/delete) și după importul transcrierii/lecției/materialelor; rebuild complet din UI | Implementat — testat | `LibraryService.cs`, `LocalAiWorkflow.cs` |
| D-069 | Voce push-to-talk implicit, hands-free opțional; microfonul se deschide doar pentru un tur; fără wake-word | Implementat — testat cu fake-uri | `VoiceAssistantService.cs`, `docs/VOICE_ASSISTANT.md` |
| D-070 | `ModelScheduler` serializează worker-ul, chat-ul și ASR-ul; un singur model greu încărcat | Implementat — testat | `ModelScheduler.cs`, `AiJobWorker.cs` |
| D-071 | TTS Piper este opțional; fără binar/voce, răspunsul rămâne în text și UI-ul o spune explicit | Implementat — testat | `PiperSpeechSynthesizer.cs`, `Phase7VoiceTests.cs` |
| D-072 | Comenzile care modifică date cer confirmare; comenzile vocale ambigue cer reformulare | Implementat — testat | `AppCommandService.cs` |
| D-073 | API-ul AI în LAN (secțiunea E) nu este implementat; engine-ul rămâne loopback-only cu cheie DPAPI | Neimplementat intenționat — documentat | `docs/LOCAL_NETWORK_AI.md`, `docs/adr/ADR-0016-voice-assistant-and-scheduler.md` |

## Probleme/blocaje

### RESOLVED — confirmate de utilizator, 24 noiembrie 2026

| # | Blocaj | Stare | Dovadă |
|---|---|---|---|
| 1 | Docker/compose nevalidat | **RESOLVED** | `docker-compose config -q` exit 0; stack complet `db`+`api`+`caddy` pornit; PostgreSQL 18 real, migrare `InitialCreate`, 5 tabele; `/readyz` 200 |
| 2 | Compose lipsește pe ZimaOS | **RESOLVED** | plugin `docker-compose` 2.32.4 în `/usr/lib/docker/cli-plugins`; se rulează cu `HOME` writable |
| 3 | `PATH` cu ghilimele | **RESOLVED** | curățat în registry (utilizator + sistem) cu backup; `gradlew.bat --no-daemon testDebugUnitTest` → 16 teste, fără helper |

### Rezolvate în timpul deployment-ului (24 nov. 2026)

4. ~~`auto_https off` oprea emiterea certificatului~~ → `auto_https disable_redirects` + `default_sni` + `LC_TLS_HOST`.
5. ~~PostgreSQL 18 respingea volumul la `/var/lib/postgresql/data`~~ → montaj la `/var/lib/postgresql`.
6. ~~`docker-compose build` cere buildx, absent pe ZimaOS~~ → `docker compose build api` a funcționat în Faza 3 (plugin 2.32.4 cu buildx prezent).

### Deschise

7. **Teste instrumentate Android** — ✅ **20/20** pe emulator (API 37) în Faza 3, inclusiv E2E real cu server local.
8. **Xiaomi 14 / HyperOS** — ✅ aplicația și APK-ul de test se instalează cu `-t`; testele Fazei 3 rulează pe telefon. Rămân **T4 apel**, **T5 microfon ocupat** și **T9 2–3 h** din Faza 2.
9. **Pinning în clienți** — ✅ Android verificat pe Xiaomi 14 ↔ ZimaOS: pin corect acceptat, pin greșit respins, leaf rotit fără re-pin, CA rotită cu respingere până la re-pin. ✅ Windows implementat și testat (unit + sync real cu pin intermediate).
10. **Backup/restore și rotația CA** — ✅ restic criptat, `restic check` fără erori, restaurare izolată cu count-uri și SHA identice, API temporar funcțional; rotația leaf și CA testată.
11. **Benchmark AI** — toate cifrele rămân estimări până în Faza 5.
12. **Fără E2EE v1** — risc acceptat explicit: serverul poate citi metadata și audio.
13. **MSIX packaging** — amânat pentru Faza 8; build-ul actual este unpackaged.
14. **Docker Desktop local** — opțional; toate comenzile Docker au rulat pe ZimaOS.
15. **Director personalizat pentru înregistrări** — amânat; captura folosește spațiul privat al aplicației.
16. **Teste 2–3 h, apeluri, reboot, redare Windows** — rămân din Faza 2 (T4/T5/T9).
17. **PostgreSQL real Faza 3** — ✅ migrarea `20261124160507_Phase3Sync` aplicată pe PostgreSQL 18 (ZimaOS); 9 tabele + istoric migrări verificat.
18. **Deployment ZimaOS Faza 3** — ✅ imagine 0.3.0 construită și pornită; pairing, sync, download, revocare și conflicte testate pe telefon prin TLS.
19. **`docker compose config`** — ✅ rulat pe ZimaOS cu `HOME` writable, exit 0.
20. **GC blob-uri și ștergere permanentă** — neimplementate; nu se șterge automat nimic.
21. **Backup offsite** — restic rulează pe același disc; copia offsite rămâne operațională, nu testată aici.
22. **Spațiu insuficient** — garda este testată cu un blob peste capacitatea liberă; nu s-a umplut fizic telefonul.
23. **Admin dashboard** — lipsește; aprobarea/revocarea s-au făcut prin API-ul admin cu bearer, nu prin UI.
24. **Atașamente Windows** — local-only în Faza 4; serverul nu are entitate de atașament. UI le marchează, nu le prezintă ca sincronizate.
25. **Interfața Windows în engleză** — preferința este salvată, dar ecranele rămân în română („în pregătire”).
26. **Conflict real pe ZimaOS în Faza 4** — neprovocat intenționat; motorul și UI-ul sunt testate cu serverul fake, iar conflictul real a fost verificat pe Android în Faza 3.
27. **MSIX și instalator Windows** — amânate pentru Faza 8; build-ul este unpackaged, self-contained.
28. **Editor complet de lecție** — neimplementat în Faza 6; lecția poate fi regenerată pe secțiuni (Faza 5), dar nu editată liber cu imagini/tabele.
29. **Task-uri/teme și notificări locale** — neimplementate; nu fac parte din scopul autorizat al Fazei 6.
30. **PDF fără imagini/tabele arbitrare** — secțiunile și formulele sunt textuale; tabelele și imaginile din lecție nu sunt randate încă.
31. **Notare liberă lexicală** — sinonimele neincluse în `acceptedAnswers` pot fi evaluate incomplet; nu se folosesc embeddings.
32. **Calitatea modelelor mici** — Qwen2.5 3B a produs typo-uri (ex. „notare” în loc de „nod”) și doar 2 carduri din lecția demo, pentru că lecția avea puține elemente cu sursă; UI afișează avertismentul, iar elementele fără sursă rămân „De verificat”.
33. **Generare lentă pe CPU** — 2 carduri / 3 întrebări au durat câteva minute; CUDA nu este activ.
34. **Embedding lexical** — `HashedTextEmbedder` nu înțelege sinonime/parafraze ca un model neural; un bge/e5 cere instalare, ADR și rebuild.
35. **Piper/VAD reale lipsesc** — TTS-ul și Silero VAD nu au fost rulate pe asset-uri reale; detecția de liniște este pe energie, iar testele vocale folosesc fake-uri.
36. **Total voice response nemăsurat** — fără Piper nu se poate măsura ASR + LLM + TTS cap-coadă; ASR-ul și chat-ul au fost măsurate separat.
37. **UI Asistent neverificat manual complet** — build-ul și testele acoperă serviciile/VM; navigarea și fluxul vocal real trebuie confirmate vizual la acceptare.
38. **PDF scanat/tabele** — fără OCR și fără indexare structurală a tabelelor/imaginilor.

## Istoric Git

| Commit | Conținut |
|---|---|
| `e7c425f` | baseline Faza 0: arhitectură, ADR-uri, review |
| `2dc5406` | hash baseline în documentație |
| `8227492` | `feat: phase 1 foundation (android, windows, server, contracts)` — cod, teste, documentație |
| `a098109` | `docs: record phase 1 commit hash` |
| `9dfe86a` | `docs: correct ZimaOS LAN address to 192.168.1.134 and record network check` |
| `dff8fba` | `docs: record ZimaOS inventory (hardware, containers, missing compose plugin)` |
| `dfb3d2e` | `docs: resolve environment blockers (PATH, ZimaOS compose, real PostgreSQL)` — **păstrat ca referință** |
| `1f8b4c5` | `feat: verify ZimaOS deployment, TLS and certificate pinning` |
| `0818c09` | `docs: accept phase 1 and authorize phase 2` |
| `fe59c37` | `feat: phase 2 android capture (recording, notes, offline library)` — cod, teste, documentație |
| `3b46f31` | `fix: keep recovery banner dismissed across navigation` — găsit la testul pe telefon |
| `010b04b` | `docs: record Xiaomi 14 phase 2 test results` — teste reale, limitări, tracker |
| `57447d2` | `feat: phase 3 zimaos sync (pairing, resumable blobs, offline queue)` — server, Android, teste, documentație |
| `8df3481` | `feat: finalize phase 3 zimaos deployment and resumable audio download` — download, test hardware, backup/restore, rotații TLS, raport final |
| `f4bec76` | `feat: phase 4 windows workspace (library, player, imports, zimaos sync)` — workspace Windows, 63 teste, sync real, documentație și dovezi |
| `03b7b4f` | `feat: phase 5 local ai engine (asr, lesson generation, model manager)` — engine local, 70 teste, benchmark-uri ASR/LLM pe CPU, UI transcriere/lecție, documentație și raport |
| `7cd08f7` | `feat: phase 6 study materials and offline pdf export` — flashcards/quiz grounded, repetare, notare, progres, PDF cu 3 șabloane, 74 teste, documentație și dovezi |
| `98c2d20` | `feat: phase 7 local rag, grounded chat and voice assistant` — index FTS5 + embeddings lexicale, chat cu citări/refuz, conversații, comenzi cu confirmare, voce push-to-talk cu Whisper/Qwen/Piper opțional, scheduler, 94 teste, benchmark-uri, documentație și ADR-0016 |

## Următoarea acțiune

1. **Faza 7 este implementată, construită, testată și documentată; acceptarea este pending.** Windows 11: build 0 erori, **94/94** teste xUnit.
2. **RAG:** index FTS5 + embeddings lexicale locale; rebuild 3,9 s și căutare mediană 24,0 ms pe 450 fragmente sintetice (`reports/phase7/`).
3. **Chat:** Qwen2.5 3B pe CPU a răspuns în 14,2 s (2,8 s încărcare + 9,9 s generare, 2 498 MiB RAM); citările și refuzul sunt testate.
4. **Voce:** push-to-talk, întreruperea redării, microfon ocupat, lipsa TTS și scheduler-ul sunt testate; engine-ul real pornește/oprește în test. Piper, vocea română și Silero VAD lipsesc din mediu.
5. **De verificat la acceptare:** pagina Asistent într-o sesiune reală, o întrebare cu citare, o întrebare fără sursă, un tur vocal (fără Piper răspunsul rămâne în text).
6. **Limitări asumate:** embedding lexical, CPU-only/CUDA nefolosit, fără OCR/structură PDF, fără API AI în LAN, total voice response nemăsurat.
7. **Nu se începe Faza 8** până la acceptarea explicită a Fazei 7. Rezultatele sunt în `reports/PHASE_07_REPORT.md`; documentația în `docs/RAG_AND_SEARCH.md`, `docs/VOICE_ASSISTANT.md`, `docs/LOCAL_NETWORK_AI.md`.
