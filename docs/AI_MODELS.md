# Modele AI locale — catalog, licențe și benchmark-uri

> **Regulă:** modelele nu sunt incluse în repository și nu se descarcă automat. Fiecare instalare cere confirmare explicită în pagina „AI local” și verifică SHA-256. Toate cifrele de mai jos sunt **măsurate** pe stația de test, nu estimări.

Din **AI local → Importă model local**, alege rolul și fișierul. Transcrierea
folosește modele Whisper `.bin`, generarea și embeddings folosesc modele GGUF
compatibile, iar sinteza Piper folosește un fișier `.onnx` cu `.onnx.json`
alături. Pentru GGUF împărțit, lasă toate părțile în același director și
selectează oricare dintre ele. Aplicația păstrează o copie în biblioteca locală.

În **Modele implicite și procesare**, poți seta separat modelul pentru voce,
transcriere, chat, generare de materiale și căutare. Pentru GGUF, modul **GPU**
încearcă să încarce toate straturile pe GPU, iar **GPU + CPU** distribuie
straturile. Modurile GPU cer un runtime compatibil. Whisper folosește
accelerarea backendului în ambele moduri GPU. Piper rulează pe CPU.

În dialogul **Transcrie audio**, poți furniza vocabularul cursului pentru
nume proprii și termeni tehnici. Opțiunea de decodare mai atentă evaluează
mai multe variante în Whisper și poate dura mai mult. Detectarea automată
folosește porțiunea cu sunet. Intervalele de liniște de la margini sunt
omise la decodare, iar timpii din transcriere se raportează la fișierul
audio original.

Bifează **Sală mare sau cu ecou** când reflexiile acoperă vorbirea.
Aplicația atenuează reflexiile tardive și zgomotul jos înainte de
transcriere, păstrând audio-ul original și timpii din lecție.

## 1. Mediul de măsurare

| Componentă | Valoare |
|---|---|
| CPU | AMD Ryzen 7 4800H, 8 nuclee fizice / 16 fire, 8 fire folosite de engine |
| RAM | 16 556 576 768 bytes (~15,4 GiB) total |
| GPU | NVIDIA GeForce RTX 2060, 6 442 450 944 bytes VRAM (~6,0 GiB), driver 621.24 |
| Runtime CUDA | **absent** la măsurare (`cudaRuntimePresent=false`); toate rulările sunt CPU |
| OS | Windows 10.0.26300 (Windows 11) |
| .NET | 10.0.404 |
| ASR | Whisper.net 1.9.1 / whisper.cpp, runtime CPU AVX2 |
| LLM | LLamaSharp 0.30.0 / llama.cpp, backend CPU; backend CUDA 12 compilat dar nefolosit |

Audio de test ASR: înregistrare **sintetică etichetată**, generată local cu vocea OneCore `Microsoft Andrei` (`ro-RO`), 70,49 s, 16 kHz mono, 16 biți, SHA-256 `810ffaa57249dbd2ca4992300cbccd011bdf2ad4ab9563ce321f34c73947df6e`. Textul este un fragment tehnic despre arbori binari de căutare. Nu este o înregistrare reală de curs și nu conține vorbitori multipli.

Transcript de test LLM: trei segmente românești (45 s în total) despre sortarea prin selecție, cu ID-uri `s1`–`s3`.

## 2. Catalogul aprobat

| ID | Rol | Sursă oficială | Licență | Cuantizare | Dimensiune | RAM minimă | VRAM minimă | Profil |
|---|---|---|---|---:|---:|---:|---|---|
| `whisper-small-q5_1` | ASR | `ggerganov/whisper.cpp` | MIT (cod + greutăți Whisper) | q5_1 | 190 085 487 B (181 MiB) | 1 400 MB | 900 MB | Eficient |
| `whisper-large-v3-turbo-q5_0` | ASR | `ggerganov/whisper.cpp` | MIT | q5_0 | 574 041 195 B (547 MiB) | 3 000 MB | 2 400 MB | Echilibrat |
| `whisper-large-v3-q5_0` | ASR | `ggerganov/whisper.cpp` | MIT | q5_0 | 1 081 140 203 B (1 031 MiB) | 4 800 MB | 3 200 MB | Calitate |
| `qwen2.5-3b-instruct-q4_k_m` | LLM | `Qwen/Qwen2.5-3B-Instruct-GGUF` | Qwen Research License | Q4_K_M | 2 104 932 768 B (1,96 GiB) | 4 500 MB | 2 600 MB | Eficient |
| `qwen2.5-7b-instruct-q4_k_m` | LLM | `Qwen/Qwen2.5-7B-Instruct-GGUF` | Apache-2.0 | Q4_K_M | 4 683 073 632 B (4,36 GiB, 2 fișiere) | 11 000 MB | 5 000 MB | Echilibrat |
| `qwen2.5-14b-instruct-q4_k_m` | LLM | `Qwen/Qwen2.5-14B-Instruct-GGUF` | Apache-2.0 | Q4_K_M | 8 988 110 496 B (8,37 GiB, 3 fișiere) | 15 000 MB | 9 000 MB | Calitate |

Total aprobat și descărcat: **~17,6 GB** (16,4 GiB).

Modelul 3B are termeni pentru cercetare sau evaluare necomercială. Consultă [licența modelului 3B](https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF/blob/main/LICENSE) înainte de utilizare. Modelele 7B și 14B folosesc Apache-2.0.

Licențele runtime-urilor: Whisper.net și whisper.cpp — MIT; LLamaSharp și llama.cpp — MIT; .NET și ASP.NET Core — MIT; NAudio — MIT; Microsoft.Data.Sqlite — MIT.

### 2.1 Hash-uri SHA-256 (verificate la instalare)

| Model | Fișier | SHA-256 |
|---|---|---|
| whisper-small-q5_1 | `ggml-small-q5_1.bin` | `ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb` |
| whisper-large-v3-turbo-q5_0 | `ggml-large-v3-turbo-q5_0.bin` | `394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2` |
| whisper-large-v3-q5_0 | `ggml-large-v3-q5_0.bin` | `d75795ecff3f83b5faa89d1900604ad8c780abd5739fae406de19f23ecd98ad1` |
| qwen2.5-3b-instruct-q4_k_m | `qwen2.5-3b-instruct-q4_k_m.gguf` | `626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d` |
| qwen2.5-7b-instruct-q4_k_m | `...-00001-of-00002.gguf` | `dfce12e3862a5283ccfb88221b48480e58745165de856439950d0f22590580db` |
| qwen2.5-7b-instruct-q4_k_m | `...-00002-of-00002.gguf` | `539cf93f78e887edea1c04e2d7d8cdaca9d01dae9c9025bcb8accbe29df3d72a` |
| qwen2.5-14b-instruct-q4_k_m | `...-00001-of-00003.gguf` | `a09ea5e7b1eafb1b30b241726c3cc3c905c96f14ad41e246ffa5f44e53904f68` |
| qwen2.5-14b-instruct-q4_k_m | `...-00002-of-00003.gguf` | `21b9457d079680d284e90ef69607c4b2d8ef64a09d4729cb7b5e1357bdba41ae` |
| qwen2.5-14b-instruct-q4_k_m | `...-00003-of-00003.gguf` | `c8d37006760a387a35216e070e6664d7da927f10be8eb870fef2e3d4833d9976` |

Hash-urile complete pentru toate fișierele sunt scrise în `<AI root>\models\<id>\model.json` la instalare și afișate în catalogul intern.

## 3. Rezultate ASR (CPU)

Aceleași două segmente audio pentru toate modelele; tăierea la 38,66 s (fereastra cu energie minimă). `RTF > 1` înseamnă mai rapid decât timpul real.

| Model | Load | Procesare | RTF | RAM vârf (proces) | VRAM | Segmente | Interval încredere | Observații |
|---|---:|---:|---:|---:|---|---:|---|---|
| whisper-small-q5_1 | 0,2 s | **25,8 s** | **2,73×** | 666 MiB | — | 15 | 0,76–0,94 | rapid; erori pe termeni tehnici („arborii binar”, „notare”, „Stargerea”) |
| whisper-large-v3-turbo-q5_0 | 2,1 s | 103,8 s | 0,68× | 1,06 GiB | — | 15 | **0,92–0,99** | echilibrul recomandat; text tehnic aproape perfect |
| whisper-large-v3-q5_0 | 3,1 s | 132,2 s | 0,53× | 1,86 GiB | — | 14 | **0,93–1,00** | cea mai bună acuratețe; unește ocazional două propoziții într-un segment |

Concluzie practică: pe CPU, `small` este de ~4,0× mai rapid decât `turbo` și de ~5,1× decât `large-v3`, cu o pierdere vizibilă de acuratețe pe vocabular tehnic românesc. `turbo` este alegerea implicită pentru profilul Echilibrat; `large-v3` se justifică doar când acuratețea primează și timpul nu contează. Măsurătorile de mai sus au fost refăcute pe stația idle; rulările anterioare, făcute cu alte joburi active, au fost cu 40–55 % mai lente (de exemplu `small` 44,6 s), deci cifrele depind de încărcarea sistemului.

### 3.1 Segmentare, pauză și reluare

- 70,49 s → două segmente: `0–38 660 ms` și `38 660–70 490 ms`.
- Timestamp-urile segmentelor urmăresc audio-ul; abaterea observată față de textul rostit este sub ~200 ms la începutul propozițiilor.
- Test pauză: job oprit la 52 %, stare `paused`, `canResume=true`; după reluare a procesat doar al doilea segment și a produs **15 segmente unice**, fără duplicate.
- Un job întrerupt de închiderea aplicației este re-pus în coadă la următoarea pornire și continuă din checkpoint.

## 4. Rezultate LLM (CPU)

Prompt: `lesson-v1`, nivel `short`, stil `lecture_notes`, aceleași trei segmente. Decodare cu gramatică JSON (GBNF), temperatură 0,2, seed 42. Măsurători pe stația idle; o primă serie, cu alte joburi active, a fost cu 20–25 % mai lentă.

| Model | Load | Primul token | Generare | Tokeni | viteză | RAM vârf (proces) | VRAM | Trecere |
|---|---:|---:|---:|---:|---:|---:|---|---:|
| qwen2.5-3b-instruct-q4_k_m | 2,7 s | 19,5 s | 69,9 s | 648 | **9,28 tok/s** | 2,47 GiB | — | 1 |
| qwen2.5-7b-instruct-q4_k_m | 13,8 s | 43,3 s | 121,4 s | 497 | **4,09 tok/s** | 5,00 GiB | — | 1 |
| qwen2.5-14b-instruct-q4_k_m | 36,0 s | 102,8 s | 273,2 s | 508 | **1,86 tok/s** | 8,86 GiB | — | 1 |

`speed = tokeni / timp total de inferență` și include evaluarea promptului (prefill). Viteza de decodare propriu-zisă este mai mare: ~12,8 tok/s (3B), ~6,4 tok/s (7B) și ~3,0 tok/s (14B), calculată ca `tokeni / (timp total − primul token)`. Numărul de tokeni este aproximativ (bucăți de text emise).

Observații:

- JSON-ul este valid structural datorită gramaticii; fără gramatică, Qwen2.5-3B a produs un array la nivel superior și a eșuat parsarea.
- `firstTokenMs` include evaluarea promptului; pentru transcripturi lungi, timpul crește proporțional.
- 3B și 7B au produs ocazional cuvinte în spaniolă/portugheză („Aprenda”, „Comprender”) în câmpurile de sinteză. Conținutul cu sursă a rămas ancorat în transcript.
- 7B a acoperit doar primul segment într-un capitol la nivelul `short`; 3B a grupat toate cele trei segmente. Ambele sunt corecte ca grounding, dar nivelul `balanced`/`deep` este recomandat pentru acoperire.
- 14B a produs un document valid, dar la nivelul `short` a generat un singur capitol (segmentul `s1`), două obiective și un glosar; segmentul `s2` (complexitate) apare doar în rezumat și concluzii. Inferența a durat 273 s, cu 8,86 GiB RAM de vârf — fezabil pe 16 GB, dar prea lent pentru uz interactiv.
- Niciun model nu a inventat timestamp-uri: capitolele primesc timpii minim/maxim ai segmentelor sursă.

## 5. GPU: ce s-a încercat

- Backend-urile `LLamaSharp.Backend.Cuda12.Windows` și `Whisper.net.Runtime.Cuda.Windows` sunt incluse în build.
- Driverul NVIDIA este prezent, dar runtime-ul CUDA 12 (`cudart64_12.dll`, `cublas64_12.dll`) lipsește din sistem.
- Engine-ul detectează absența runtime-ului și rulează pe CPU, cu avertisment explicit în rezultat.
- Pentru a activa GPU: instalează runtime-ul CUDA 12 (sau copiază DLL-urile `cudart64_12.dll`, `cublas64_12.dll`, `cublasLt64_12.dll` într-un director din `PATH`) și repornește engine-ul. `cudaRuntimePresent` va deveni `true`, iar `SuggestedGpuLayers` va încărca layere pe GPU în limita VRAM libere.
- Nu s-au raportat cifre GPU pentru că nu au fost măsurate; nu se folosesc estimări.

## 6. Reproducere

```powershell
# 1. Engine-ul pornește din output-ul aplicației sau din build-ul propriu
windows\src\LectureCompanion.LocalAI\bin\Debug\net10.0\LectureCompanion.LocalAI.exe `
  --root "$env:LOCALAPPDATA\LectureCompanion\LocalAI" --port 8765

# 2. Cheia este în engine.key (DPAPI CurrentUser); toate cererile folosesc X-Engine-Key
# 3. Instalarea unui model se face din UI sau prin POST /v1/models/install, cu confirm=true
# 4. Transcriere: POST /v1/jobs/transcribe cu audioPath + audioSha256 + modelId
# 5. Lecție: POST /v1/jobs/lesson cu segmentele transcriptului
```

Testele automate ale engine-ului și ale persistenței rulează cu:

```powershell
cd windows
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj --filter "FullyQualifiedName~Phase5LocalAiTests"
```
