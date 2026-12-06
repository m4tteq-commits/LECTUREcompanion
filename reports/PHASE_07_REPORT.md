# Raport Faza 7 — RAG local, chat cu surse și asistent vocal

> Data: 3 decembrie 2026
> Mediu: Windows 11, Ryzen 7 4800H, 16 GB RAM, NVIDIA RTX 2060 6 GB (driver 621.24), .NET SDK 10.0.404
> Build: `dotnet build LectureCompanion.slnx` — **0 erori**
> Teste: **94/94** xUnit, 0 eșecuri

## 1. Obiectiv și rezultat

Faza 7 a fost implementată complet în scopul autorizat:

- index local pentru transcrieri, lecții structurate, notițe, PDF-uri/materiale și
  materiale de studiu;
- căutare hibridă FTS5 + embeddings, fuziune RRF, filtre materie/lecție,
  actualizare incrementală și reconstrucție completă;
- chat cu conversații multiple, titlu automat, arhivare/ștergere, scop selectabil,
  citări, marcaje de proveniență și refuz explicit fără dovezi;
- asistent vocal push-to-talk cu Whisper, Qwen2.5 și Piper opțional, indicator de
  microfon, oprire imediată a redării, microfon ocupat și hands-free opțional;
- comenzi contextuale cu confirmare obligatorie pentru orice modificare de date;
- teste, documentație, ADR-uri, benchmark și raport.

**Nu s-a început Faza 8.** Motorul AI rămâne local, pe loopback, fără cloud,
telemetrie sau API LAN.

## 2. Arhitectură livrată

### 2.1 RAG

- `rag_documents` + `rag_chunks` + `rag_chunks_fts` în același SQLite.
- Extragere locală: PdfPig (PDF), `System.IO.Compression` + XML (DOCX/PPTX),
  text direct (TXT/MD).
- `HashedTextEmbedder`: 384 dimensiuni, feature hashing peste cuvinte + trigrame,
  L2 normalizat. Este un fallback lexical determinist, documentat ca atare; nu
  există model neural de embeddings instalat.
- Fuziune BM25 + cosine prin Reciprocal Rank Fusion; prag de dovezi în chat:
  potrivire FTS sau cosine ≥ 0,18.
- ID-uri deterministe și `content_hash` pentru idempotență; editarea unei notițe
  sau importul unei lecții actualizează fragmentele, fără duplicate.

### 2.2 Chat

- `ChatService` persistă conversațiile și mesajele, generează titluri, validează
  citările și elimină ID-urile inexistente.
- Răspunsurile au `segments` cu origine: `course`, `ai`, `general`, `verify`.
- Dacă engine-ul lipsește sau răspunsul este invalid, se folosește un răspuns
  extractiv din fragmentele găsite; fără dovezi, refuz explicit.
- Pagina **Asistent** oferă conversații, context (toate materiile / materie /
  lecție), „doar din materialele mele”, citări clicabile către lecție + timestamp,
  stare index și reconstrucție.

### 2.3 Voce

- `VoiceAssistantService`: push-to-talk, stări `Idle/Listening/Recognizing/
  Thinking/Speaking/Error`, TTS întreruptibil, microfon ocupat, fără pornire
  automată, text păstrat dacă TTS lipsește.
- `VoiceAsr` refolosește `WhisperTranscriber`; `ChatGenerator` refolosește
  LLM-ul existent. Nu s-a duplicat niciun motor.
- `ModelScheduler` serialiează worker-ul de joburi, chat-ul și ASR-ul vocal, ca
  două modele să nu concureze pentru RAM/VRAM.
- Implementări Windows: `WaveInMicrophoneCapture` (NAudio), `WaveOutPlayback`,
  `PiperSpeechSynthesizer`. Piper și vocea română sunt opționale.

### 2.4 Comenzi și navigare

- `AppCommandService` recunoaște intenții românești: deschide lecție, caută în
  materie, mergi la minut/capitol, explică secțiune, rezumă, compară cursuri,
  creează/șterge notiță, pornește quiz.
- Orice comandă care modifică date cere confirmare explicită; comenzile ambigue
  cer reformulare.
- Citările deschid lecția la timestamp prin `LectureNavigation`.

## 3. Fișiere principale

| Zonă | Fișiere |
|---|---|
| Contracte | `windows/src/LectureCompanion.Core/Domain/ChatContracts.cs`, `AppSettings.cs` |
| Date | `Entities.cs`, `LectureCompanionDbContext.cs`, `Migrations/20261203185117_Phase7RagChatVoice.cs` |
| RAG | `RagText.cs`, `DocumentTextExtractor.cs`, `RagIndexService.cs` |
| Chat | `ChatService.cs`, `AppCommandService.cs` |
| Voce | `VoiceAssistantService.cs`, `LocalAI/Asr/VoiceAsr.cs`, `ModelScheduler.cs` |
| Engine | `LocalAI/Llm/ChatPrompt.cs`, `ChatGenerator.cs`, `Program.cs`, `AiJobWorker.cs` |
| UI | `App/Audio/*`, `Pages/AssistantPage.xaml(.cs)`, `ViewModels/AssistantViewModel.cs`, `MainWindow.xaml(.cs)` |
| Teste | `Phase7RagChatTests.cs` (12), `Phase7VoiceTests.cs` (8) |
| Benchmark | `windows/tools/LectureCompanion.Phase7Bench/` |
| Documentație | `docs/RAG_AND_SEARCH.md`, `docs/VOICE_ASSISTANT.md`, `docs/LOCAL_NETWORK_AI.md`, `docs/adr/ADR-0016-voice-assistant-and-scheduler.md` |

## 4. Teste

```powershell
cd windows
dotnet build LectureCompanion.slnx
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
```

Rezultat: **94/94**, 0 eșecuri (74 baseline Fazele 4–6 + 12 RAG/chat + 8 voce).

### 4.1 RAG și chat (12)

1. rebuild indexează transcrieri și returnează timestamp-uri;
2. rebuild este idempotent și elimină duplicatele;
3. editarea notiței actualizează incremental, fără duplicate;
4. filtre pe materie și lecție;
5. diacritice românești căutabile fără diacritice;
6. PDF extras cu metadate de pagină;
7. TXT extras local;
8. refuz când nu există sursă;
9. răspuns grounded cu citări și timestamp;
10. mod general marcat, fără citări false din curs;
11. ciclu de viață conversații: titlu, arhivare, ștergere;
12. comenzi contextuale + confirmare pentru mutații.

### 4.2 Voce (8)

1. push-to-talk: transcriere → răspuns → TTS, cu citare;
2. redarea poate fi întreruptă, textul rămâne;
3. microfon ocupat raportat fără înregistrare;
4. microfonul nu pornește fără un tur explicit;
5. transcriere românească incertă cere reformulare;
6. TTS absent păstrează răspunsul în text;
7. `ModelScheduler` serializează munca grea;
8. **proces real** `LectureCompanion.LocalAI.exe`: pornire pe port liber,
   `/v1/health`, oprire prin `/v1/shutdown` cu cheia DPAPI.

## 5. Benchmark

Comandă:

```powershell
cd windows
dotnet run --project tools\LectureCompanion.Phase7Bench\LectureCompanion.Phase7Bench.csproj -c Release -- --chat
```

Corpus sintetic: 150 lecții, 1 500 segmente, 450 fragmente indexate.

| Măsurătoare | Rezultat |
|---|---:|
| Seed corpus | 733 ms |
| Rebuild index | 3 884 ms |
| Mărime index | 974,6 KiB |
| Căutare hibridă — medie | 24,50 ms |
| Căutare hibridă — mediană | **24,01 ms** |
| Căutare hibridă — maxim | 28,51 ms |
| Chat Qwen2.5 3B — încărcare | 2 754 ms |
| Chat Qwen2.5 3B — generare | 9 918 ms |
| Chat Qwen2.5 3B — total | **14 169 ms** |
| Chat Qwen2.5 3B — tokeni | ≈85 |
| Chat Qwen2.5 3B — viteză | 8,57 tok/s |
| Chat Qwen2.5 3B — RAM vârf | 2 498 MiB |
| Runtime | **CPU** |
| VRAM alocată | 0 (backend CUDA nefolosit) |
| TTS Piper | **nemăsurat** — binar/voce lipsă |
| VAD Silero | **nemăsurat** — model lipsă |

Dovezi: `reports/phase7/benchmark_raw.txt` (jurnal complet) și
`reports/phase7/benchmark_summary.txt`.

### 5.1 Hardware și CUDA

- RTX 2060 6 GB este detectată, dar în Faza 5 s-a confirmat că runtime-ul CUDA
  nu este efectiv folosit de llama.cpp (`dev = CPU`), iar VRAM per proces rămâne
  0. În Faza 7 chat-ul a raportat `runtime=CPU`.
- Toate cifrele de mai sus sunt CPU-only. Nu se raportează cifre GPU.
- Fallback-ul CPU rămâne obligatoriu și funcțional.
- `ModelScheduler` previne încărcarea simultană a două modele; un job lung poate
  întârzia o cerere interactivă, iar UI-ul afișează starea.

## 6. Confidențialitate și securitate

- Fără cloud, telemetrie sau analytics.
- Indexul, embeddings, conversațiile și mesajele sunt în SQLite local.
- Engine-ul ascultă doar pe `127.0.0.1`; middleware-ul respinge non-loopback cu
  403. Toate rutele, mai puțin `/v1/health`, cer cheia DPAPI.
- Clipul vocal este șters după ASR (`DeleteAfter=true`).
- Microfonul este deschis doar la cerere explicită; fără wake-word.
- Comenzile care modifică date cer confirmare; ștergerea unei notițe fără țintă
  clară este refuzată.
- Secțiunea opțională „API AI în LAN” **nu este implementată**; vezi
  `docs/LOCAL_NETWORK_AI.md`.

## 7. Limitări și riscuri rămase

1. **Embedding lexical, nu neural.** `HashedTextEmbedder` este determinist și
   offline, dar poate rata sinonime/parafraze. Un model bge/e5 cere instalare,
   ADR nou și rebuild complet.
2. **Piper, vocea română și Silero VAD lipsesc din mediu.** Orchestrarea vocală
   este testată cu implementări false; TTS-ul real și VAD-ul real nu au fost
   rulate. Detecția de liniște implementată este pe energie.
3. **Total voice response nu este măsurat** fără Piper. ASR-ul real a fost
   măsurat în Faza 5 (whisper-small: RTF 2,73 pe 70 s audio), iar chat-ul în
   Faza 7 (14,2 s).
4. **PDF scanat nu este OCR-uit**; tabelele și imaginile nu sunt indexate
   structural.
5. **Calitatea răspunsului depinde de modelul local.** Qwen2.5 3B poate produce
   formulări imperfecte; citările și marcajele reduc riscul, dar verificarea
   umană rămâne necesară.
6. **UI-ul Asistent a fost verificat prin build și prin testele ViewModel/
   serviciilor, nu printr-o sesiune manuală completă în această rundă.** Pagina
   se instanțiază la navigare; fluxurile critice sunt acoperite de teste.
7. **Un job lung poate întârzia chat-ul** din cauza scheduler-ului; este un
   compromis deliberat pentru a evita depășirea memoriei.
8. **Indexul este derivat.** Dacă o actualizare incrementală eșuează, butonul de
   reconstrucție repară starea.

## 8. Verificare pentru acceptare

1. `dotnet build LectureCompanion.slnx` → 0 erori.
2. `dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj` →
   94/94.
3. Porniți aplicația, deschideți **Asistent**, apăsați **Reconstruiește indexul**
   și întrebați ceva din lecția demo; verificați citarea și marcajul „Din curs”.
4. Întrebați ceva ce nu există în materiale; verificați refuzul explicit.
5. Țineți apăsat butonul de voce și eliberați; verificați textul recunoscut.
   Fără Piper, răspunsul trebuie să rămână în text, cu mesajul explicativ.
6. Opțional: instalați Piper + vocea `ro_RO` și verificați redarea/întreruperea.
7. Verificați că engine-ul nu este accesibil din altă mașină din LAN.

## 9. Decizie cerută

Faza 7 este implementată, construită, testată și documentată. **Se cere
acceptarea explicită a Fazei 7.** Faza 8 (hardening & release) nu va începe până
la acceptare.

Limitările de mai sus sunt asumate și documentate; în special asset-urile vocale
reale (Piper/VAD) și un eventual model neural de embeddings rămân îmbunătățiri
viitoare, nu blocaje ascunse.

## 10. Reverificare locală — 6 decembrie 2026

- Arhiva omitea `ModelCatalog.cs` și `ModelManager.cs`. Am recuperat fișierele originale din copia locală a proiectului și am verificat că au aceleași hash-uri SHA-256. `.gitignore` permite acum directorul sursă `Models` al motorului, păstrând excluderea modelelor descărcate.
- Testele existente au detectat că parserul Windows accepta o adresă `ftp://`. Parserul validează acum schema explicită înainte de normalizare. Adresele fără schemă folosesc în continuare HTTPS implicit.
- `dotnet build windows/LectureCompanion.slnx --no-restore --nologo -v quiet` a trecut cu 0 erori și 2 avertismente la build-ul incremental. `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo` a raportat 108 teste trecute, dintre care 107 au exercitat fluxuri locale. Testul opțional de integrare a ieșit fără conectare la ZimaOS.
- `dotnet run --no-build --project windows/tools/LectureCompanion.Phase7Acceptance -- --rag-eval` a găsit lecția corectă în primele rezultate în toate cele 9 cazuri cu sursă. Un sinonim nu a trecut pragul de dovezi, iar cele două întrebări fără sursă au fost refuzate. Microfonul și Piper nu au fost verificate în această rundă.

Utilizatorul a acceptat Faza 7 la 6 decembrie 2026.
