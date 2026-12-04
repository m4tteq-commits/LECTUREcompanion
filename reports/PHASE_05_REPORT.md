# Raport Faza 5 — Engine AI local (ASR, transcriere, lecții)

> **Status:** implementat, construit și testat pe Windows 11. Acceptarea este **pending**; Faza 6 nu a fost începută.
> **Regulă respectată:** nicio inferență nu folosește cloud, API extern sau telemetrie de conținut. Singura conexiune externă este descărcarea modelelor aprobate, după confirmare explicită.

## 1. Rezumat

Faza 5 livrează un engine AI local separat de UI, cu:

- ASR română/engleză prin Whisper.net/whisper.cpp, cu limbă automată sau manuală, timestamp-uri și încredere;
- coadă persistentă SQLite cu `queued/running/paused/failed/completed/cancelled`, checkpoint, reluare după restart, pause/resume/cancel/retry;
- manager de modele cu allowlist, licență, dimensiune, SHA-256, descărcare reluabilă numai după confirmare și ștergere controlată;
- generare locală de lecții cu Qwen2.5 și LLamaSharp, JSON constrâns prin gramatică, grounding pe segmente, map-reduce pentru transcripturi lungi și regenerare de secțiune;
- UI Windows pentru hardware, profiluri, catalog, joburi, transcriere editabilă și lecție structurată;
- migrare EF Core aditivă pentru transcrieri și lecții, păstrate local-only.

Rezultatele măsurate sunt în §5. Toate rulările ASR/LLM sunt **pe CPU**, deoarece runtime-ul CUDA 12 nu a fost prezent la măsurare; o încercare cu DLL-urile CUDA 12 instalate local este documentată în §5.4.

## 2. Mediu

| Componentă | Valoare |
|---|---|
| Stație | ASUS TUF Gaming A15 FA506IV |
| CPU | AMD Ryzen 7 4800H, 8C/16T, 8 fire pentru inferență |
| RAM | 16 556 576 768 bytes (~15,4 GiB) |
| GPU | NVIDIA GeForce RTX 2060, 6 442 450 944 bytes VRAM, driver 621.24 |
| Runtime CUDA | absent la măsurătorile de bază |
| OS | Windows 10.0.26300 (Windows 11) |
| .NET | 10.0.404 |
| Modele descărcate | 6, total ~17,6 GB (16,4 GiB), toate SHA-256 verificate |

## 3. Implementare

### 3.1 Engine

`windows/src/LectureCompanion.LocalAI` — ASP.NET Core minimal, `127.0.0.1:8765`, contract v1. Cheia este generată aleator (32 bytes), protejată cu DPAPI `CurrentUser` în `<AI root>\engine.key`; toate rutele, în afară de `/v1/health`, cer `X-Engine-Key`. Middleware-ul refuză orice request non-loopback.

Endpointuri: hardware, models, install/delete, jobs transcribe/lesson, stare/rezultat, pause/resume/cancel/retry, shutdown. Contractele sunt în `LectureCompanion.Core/Domain/AiContracts.cs`.

### 3.2 Model manager

Catalog compilat cu șase modele aprobate; fiecare are repository oficial, licență, limbă, cuantizare, dimensiune exactă și SHA-256 pe fișier. Descărcarea folosește `.part` + `Range`, verifică hash-ul, mută atomic și scrie `model.json`. Ștergerea este refuzată dacă modelul este încărcat sau are job activ. Nu există descărcare automată.

### 3.3 Coadă persistentă

`jobs.db` (SQLite WAL) + un singur worker. Checkpoint ASR după fiecare segment audio; checkpoint LLM după fiecare fereastră. Pause este cooperativ: anulare token + salvare checkpoint + stare `paused`. La restart, joburile `running` revin în `queued`, cele cu `pause_requested` devin `paused`.

### 3.4 ASR

Media Foundation decodează WAV/M4A/AAC/MP3/FLAC la 16 kHz mono. Audio-ul este împărțit la 45 s țintă (20–60 s) în fereastra de 200 ms cu energie minimă. Timestamp-urile provin din offset-ul de eșantioane. Whisper.net 1.9.1 rulează pe CPU AVX2; runtime-ul CUDA este inclus în build. Încrederea sub 0,55 marchează segmentul incert. Textul brut rămâne `TextRaw`; corectura merge în `TextEdited`.

### 3.5 LLM

Qwen2.5 Instruct (ChatML), un singur model încărcat, context 8192 (3B/7B) sau 4096 (14B). Decodare constrânsă cu gramatică GBNF pentru obiect JSON valid; parser tolerant + o reparație. Prompt scurt → o trecere; prompt lung → ferestre de extracție, merge determinist, sinteză. Aliasurile `S1..Sn` sunt mapate la ID-urile reale; referințele inexistente sunt eliminate. Timestamp-urile capitolelor sunt calculate exclusiv din segmentele sursă. O secțiune poate fi regenerată independent, cu istoric.

### 3.6 UI

- **AI local**: hardware, runtime, profiluri Eficient/Echilibrat/Calitate, catalog cu dimensiune/licență/sursă, confirmare la descărcare, ștergere, joburi cu pause/resume/cancel/retry.
- **Lecție → tab Transcriere**: pornire ASR, limbă, model, progres, segmente cu timestamp și încredere, seek în player, corectare fără pierderea textului brut.
- **Lecție → tab Lecție AI**: generare cu nivel/stil/model, secțiuni cu etichete „Din curs” / „Explicație AI” / „De verificat”, chip-uri de sursă, regenerare per secțiune.
- Polling la 2 s, cu gardă împotriva suprapunerii; jobul continuă în engine dacă fereastra se închide.

### 3.7 Bază de date

Migrare aditivă `20261124195603_Phase5LocalAi`:

- `ai_transcripts` (job unic, model, limbă, audio SHA, status, runtime, RTF);
- `ai_transcript_segments` (`text_raw`, `text_edited`, încredere, incert);
- `ai_lesson_generations` (document JSON, nivel, stil, prompt, metrici);
- `ai_lesson_section_versions` (istoric regenerări).

Datele Fazei 4 rămân intacte. Transcrierile și lecțiile nu se sincronizează; serverul Fazei 3 nu are entități AI.

## 4. Modele și licențe

| Model | Rol | Licență | Dimensiune | Sursă |
|---|---|---|---:|---|
| whisper-small-q5_1 | ASR | MIT | 190 085 487 B | ggerganov/whisper.cpp |
| whisper-large-v3-turbo-q5_0 | ASR | MIT | 574 041 195 B | ggerganov/whisper.cpp |
| whisper-large-v3-q5_0 | ASR | MIT | 1 081 140 203 B | ggerganov/whisper.cpp |
| qwen2.5-3b-instruct-q4_k_m | LLM | Apache-2.0 | 2 104 932 768 B | Qwen/Qwen2.5-3B-Instruct-GGUF |
| qwen2.5-7b-instruct-q4_k_m | LLM | Apache-2.0 | 4 683 073 632 B | Qwen/Qwen2.5-7B-Instruct-GGUF |
| qwen2.5-14b-instruct-q4_k_m | LLM | Apache-2.0 | 8 988 110 496 B | Qwen/Qwen2.5-14B-Instruct-GGUF |

Hash-urile complete și benchmark-urile detaliate: `docs/AI_MODELS.md`.

## 5. Benchmark-uri măsurate

### 5.1 ASR

Audio: 70,49 s, 16 kHz mono, voce sintetică etichetată OneCore `ro-RO`, două segmente (0–38,66 s, 38,66–70,49 s).

| Model | Load | Procesare | RTF | RAM vârf | Segmente | Încredere |
|---|---:|---:|---:|---:|---:|---|
| small q5_1 | 0,2 s | **25,8 s** | **2,73×** | 666 MiB | 15 | 0,76–0,94 |
| turbo q5_0 | 2,1 s | 103,8 s | 0,68× | 1,06 GiB | 15 | 0,92–0,99 |
| large-v3 q5_0 | 3,1 s | 132,2 s | 0,53× | 1,86 GiB | 14 | 0,93–1,00 |

Măsurătorile au fost refăcute pe stația idle după corectarea limbii în modul automat; rulările anterioare, cu alte joburi active, au fost cu 40–55 % mai lente. Cifrele depind de încărcarea sistemului, de aceea sunt raportate și RTF-ul, nu doar timpul.

Pauză la 52 %, reluare: 15 segmente unice, fără duplicate; segmentul terminat nu a fost reprocesat.

### 5.2 LLM

Trei segmente românești (45 s), nivel `short`, gramatică JSON, CPU. Rulările de mai jos au fost făcute pe stația idle; o primă serie, cu alte joburi active, a fost cu 20–25 % mai lentă.

| Model | Load | Primul token | Generare | Tokeni | viteză | RAM vârf | Runtime |
|---|---:|---:|---:|---:|---:|---:|---|
| Qwen2.5 3B Q4_K_M | 2,7 s | 19,5 s | 69,9 s | 648 | **9,28 tok/s** | 2,47 GiB | CPU |
| Qwen2.5 7B Q4_K_M | 13,8 s | 43,3 s | 121,4 s | 497 | **4,09 tok/s** | 5,00 GiB | CPU |
| Qwen2.5 14B Q4_K_M | 36,0 s | 102,8 s | 273,2 s | 508 | **1,86 tok/s** | 8,86 GiB | CPU |

Viteza este `tokeni / timp total de inferență` și include evaluarea promptului; decodarea propriu-zisă a rulat la ~12,8 tok/s (3B), ~6,4 tok/s (7B) și ~3,0 tok/s (14B).

Observații de calitate:

- 3B și 7B au produs ocazional cuvinte în spaniolă/portugheză în câmpurile de sinteză; conținutul cu sursă a rămas ancorat.
- 14B a returnat un document valid, cu 2 obiective, 1 capitol (segmentul `s1`), 1 punct cheie și 1 glosar; segmentul despre complexitate apare doar în rezumat și concluzii. La `short`, acoperirea capitolelor este incompletă la toate modelele.
- Fără gramatică, 3B a returnat un array la nivel superior și parsarea a eșuat; gramatica a eliminat clasa de erori.
- Timestamp-urile nu au fost inventate: capitolele primesc min/max din segmentele sursă.

Pe transcriptul real al lecției demo (15 segmente, 70 s), Qwen2.5 3B la nivel `balanced` a produs 1058 tokeni în 108,9 s (9,71 tok/s end-to-end, primul token 27,4 s, vârf 2,59 GB RAM), cu 1 trecere și 0 referințe invalide. Este exemplul folosit în UI pentru capturile din §6.4.

### 5.3 Consum

Raportarea RAM este working set-ul procesului engine, nu memoria totală a sistemului. VRAM este interogată per proces prin `nvidia-smi`; când nu există alocare GPU, câmpul este `null`.

### 5.4 Încercare GPU

S-au instalat local DLL-urile `nvidia-cuda-runtime-cu12` și `nvidia-cublas-cu12` (fără a le include în repository). `cudaRuntimePresent` a devenit `true`, iar LLamaSharp a încărcat modelul 3B fără eroare. Totuși, logul llama.cpp a arătat `dev = CPU` și `backend_ptrs.size() = 1`; viteza a rămas ~7,6 tok/s, iar VRAM per proces a rămas 0. Concluzie: **backend-ul CUDA nu a fost efectiv folosit** pe această configurație; nu raportăm cifre GPU. Engine-ul detectează acum realitatea (runtime raportat `CPU` dacă nu există VRAM alocată) și adaugă un avertisment.

## 6. Teste executate

### 6.1 Build

```powershell
cd windows
dotnet build LectureCompanion.slnx -c Debug
```

Rezultat: **0 erori**, 128 warnings `MVVMTK0045` (AOT/WinUI), neschimbate ca natură.

### 6.2 Teste automate

```powershell
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
```

**70/70 teste trec** (63 Faza 4 + 7 noi):

- segmentare audio scurtă/lungă: contiguitate, limite 20–60 s, acoperire completă;
- catalog: 6 modele, SHA-256 de 64 caractere hex, dimensiuni, roluri, profiluri;
- coadă: pause/resume cu checkpoint persistent, retry după eșec, tranziții de stare;
- transcript: import idempotent, păstrarea `text_raw`, corectare și revenire la brut;
- lecție: regenerare de secțiune actualizează doar secțiunea vizată și păstrează istoricul.

### 6.3 Teste manuale/API

- instalare 6 modele prin engine, cu hash verificat;
- transcriere reală pe fișierul de 70,49 s cu toate cele 3 modele ASR;
- pause la 52 % → `paused` → `resume` → `completed` fără duplicate;
- lecție 3B/7B/14B prin API, rezultat JSON valid;
- UI smoke: pagina AI local, hardware, catalog, dialog transcriere, pagina lecției cu player și taburi.
- testul UI a expus un defect real: în modul „Automată”, limba detectată (`ro`) era salvată, dar nu era aplicată procesorului Whisper, așa că whisper.cpp decoda implicit în engleză. Defectul a fost corectat în `WhisperTranscriber` (`ChangeLanguage`) și reverificat: 15 segmente românești, RTF 2,61.
- corectare în UI: segmentul 0 a fost editat, `HasEdited` a devenit `true` și `RawText` a rămas neschimbat; golirea câmpului a revenit la textul ASR brut.
- `DELETE /v1/models/{id}` în timpul unui job activ a răspuns `409` cu mesajul „Există un job activ pentru acest model”.
- `cancel` pe un job aflat încă în coadă l-a trecut direct în `cancelled`, fără să consume modelul.
- redeschiderea unei lecții cu date AI a expus un blocaj: o secțiune `keyPoints` regenerată fără referințe lăsa o listă nulă în document, iar randarea XAML închidea aplicația. Corectat prin normalizarea `sourceSegmentIds: []` la aplicarea secțiunii și prin randare tolerantă la liste/elemente nule; reverificat prin redeschidere și regenerare din UI.

### 6.4 UI smoke

Fereastra pornește, pagina „AI local” afișează hardware, runtime, profiluri și 6 modele instalate; pagina lecției afișează playerul, taburile Notițe/Marcaje/Atașamente/Transcriere/Lecție AI, butoanele „Transcrie audio” și „Generează lecția AI”. Dialogul de transcriere afișează limbă, model și textul de consimțământ.

Fluxul complet a fost rulat din UI pe lecția demo: transcriere cu Whisper small (15 segmente, RTF 2,61, limbă detectată `ro`), lecție cu Qwen2.5 3B la nivel `balanced`, regenerare de secțiune (`keyPoints`) și redeschiderea lecției după salvare. Capturile finale sunt `%TEMP%\opencode\final-01-dashboard.png` … `final-06-chapter.png`, la fereastra 1500×1010 (DPI-aware), pe stația de test.

## 7. Criterii de acceptare

| Criteriu | Rezultat |
|---|---|
| Fișier audio transcris fără internet | ✅ 70,49 s, 3 modele, CPU |
| Timestamp-uri coerente cu playerul | ✅ derivate din eșantioane; seek în UI |
| Oprit/reluat fără duplicare | ✅ pause la 52 %, resume, 15 segmente unice |
| Lecția distinge curs vs AI | ✅ „Din curs” / „Explicație AI” / „De verificat” |
| Model nedescărcat fără acord | ✅ confirmare explicită + allowlist + SHA-256 |
| Fără cloud/API extern/telemetrie | ✅ doar loopback; singura conexiune este download-ul aprobat |
| Performanțe din măsurători reale | ✅ §5, CPU-only documentat |
| Regenerare de secțiune | ✅ implementată și testată |
| Model manager cu licență/hash/ștergere | ✅ implementat și testat |
| Migrare aditivă | ✅ 4 tabele noi, datele Fazei 4 intacte |

## 8. Limitări și devieri

1. **CPU-only în măsurători.** Runtime-ul CUDA lipsește; DLL-urile instalate local nu au activat backend-ul CUDA în LLamaSharp. Nu s-au raportat cifre GPU.
2. **Audio ASR sintetic.** Nu există corpus românesc real în mediu; testul folosește TTS etichetat. Nu se pretinde calitate pe vorbire naturală.
3. **Fără diarizare.** Nu se atribuie identități vorbitorilor.
4. **Calitate variabilă la modele mici.** 3B/7B pot deriva lingvistic în sinteză; la regenerarea secțiunii `keyPoints`, 3B a returnat propoziții din transcript fără referințe, marcate în UI „De verificat” / „fără timestamp sursă”. Grounding-ul și etichetele reduc riscul, dar verificarea umană rămâne necesară.
5. **14B este lent pe CPU** (273 s pentru 508 tokeni, 1,86 tok/s end-to-end) și consumă 8,86 GiB RAM; nu este recomandat pentru sesiuni interactive, deși încape în 16 GB.
6. **Transcrierile/lecțiile sunt local-only.** Nu există sincronizare cu serverul.
7. **Fără undo pentru ștergerea modelelor.** Ștergerea este confirmată, dar nu poate fi anulată; modelul poate fi descărcat din nou.
8. **Pagina AI face polling la 2 s** cât timp este activă; este o alegere simplă pentru Faza 5.

## 9. Fișiere principale

- `windows/src/LectureCompanion.LocalAI/Program.cs` — API, cheie, rute.
- `.../Jobs/AiJobStore.cs`, `AiJobWorker.cs` — coadă, checkpoint, stări.
- `.../Asr/WhisperTranscriber.cs`, `AudioSegmenter.cs` — ASR, segmentare.
- `.../Llm/LessonGenerator.cs`, `LessonPrompt.cs`, `JsonGrammar.cs`, `LlamaRunner.cs` — LLM, grounding, JSON.
- `.../Models/ModelCatalog.cs`, `ModelManager.cs` — allowlist, descărcare, hash.
- `.../Hardware/HardwareDetector.cs` — hardware, resurse.
- `windows/src/LectureCompanion.Core/Domain/AiContracts.cs` — contracte.
- `windows/src/LectureCompanion.Services/LocalAiEngineHost.cs`, `LocalAiClient.cs`, `TranscriptService.cs`, `LocalAiWorkflow.cs`.
- `windows/src/LectureCompanion.App/Pages/AiPage.xaml(.cs)`, `LectureDetailPage.xaml(.cs)`, `Controls/TranscriptViewer.*`, `Controls/LessonView.*`.
- `windows/src/LectureCompanion.Data/Migrations/20261124195603_Phase5LocalAi.cs`.
- `windows/tests/LectureCompanion.Tests/Phase5LocalAiTests.cs`.
- `docs/LOCAL_AI_ENGINE.md`, `docs/AI_MODELS.md`, `docs/BUILD_AND_TEST.md` §3.5.

## 10. Următoarea acțiune

Faza 5 se oprește aici. Nu se începe Faza 6 (editor de lecții, flashcards, quiz-uri, PDF) până la acceptarea explicită. Pentru acceptare sunt utile:

1. un fișier audio românesc real, cu acord de utilizare;
2. acceptarea limitării CPU-only sau instalarea runtime-ului CUDA 12 și o nouă măsurătoare;
3. revizuirea UI și a textelor în limba română.
