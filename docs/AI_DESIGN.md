# Design AI local

> **Statut:** proiect pentru Faza 0. Nicio performanță nu este promisă; toate cifrele sunt estimări până la benchmark pe laptopul real.
> **Regulă:** inferența principală rulează pe Windows, local. ZimaOS nu rulează modele. Nu există fallback cloud.

## 1. Principii

1. **Local și explicit.** Fiecare model este instalat de utilizator, cu dimensiune, licență, limbă și hash afișate.
2. **Separat de UI.** Engine-ul este un proces distinct, cu API versionat; un crash al modelului nu dărâmă aplicația.
3. **Grounding obligatoriu.** Conținutul generat este legat de transcript/fragment; unde nu există sursă, se marchează „De verificat”.
4. **Originalul rămâne.** Transcriptul brut, audio-ul și documentele sursă nu sunt modificate de AI.
5. **Resurse reale.** Se detectează memoria liberă și se încarcă un singur model greu odată.
6. **Fără telemetrie.** Niciun audio, transcript, prompt sau embedding nu părăsește dispozitivul.

### 1.1 Rolurile dispozitivelor

| Dispozitiv | Rol AI | Detalii |
|---|---|---|
| **ASUS TUF Gaming A15 FA506IV** | **stația principală de inferență** | ASR, LLM, embeddings, VAD, TTS, RAG, PDF; RTX 2060 6 GB + Ryzen 7 4800H + 16 GB RAM |
| **Xiaomi 14** | **captură și consultare** | înregistrare, notițe, bookmarks, redare, sync; fără LLM/ASR greu local |
| **ZimaOS** | **sync, stocare, backup** | fără GPU, fără modele AI, fără inferență; doar API/DB/blob-uri/backup |

**Consecință:** AI-ul nu rulează pe telefon și nu rulează pe ZimaOS. Dacă laptopul este oprit, telefonul înregistrează și salvează local; procesarea se face când laptopul revine. O funcție viitoare de dictare pe telefon prin laptop este opțională (Faza 7) și nu este promisă în v1.

## 2. Hardware țintă

| Resursă | Valoare verificată | Consecință |
|---|---|---|
| CPU | Ryzen 7 4800H (8C/16T) | fallback CPU pentru ASR/LLM; 6–8 thread-uri |
| RAM | ~15,4 GiB total, ~7,3 GiB liberi la audit | buget prudent; nu se încarcă modele simultan |
| GPU | RTX 2060, 6.144 MiB VRAM | LLM 7B Q4 la limită; 3B confortabil; 14B doar CPU/hibrid |
| Driver | NVIDIA 621.24, CUDA UMD 13.5 | binarele CUDA trebuie compatibile; fallback CPU obligatoriu |
| Stocare | ~290 GiB liberi | suficient pentru modele și cache, dar se gestionează explicit |

**Regulă de aur:** se măsoară `free_vram` înainte de încărcare; dacă estimarea depășește 85% din memoria liberă, se reduce numărul de GPU layers sau se trece pe CPU, cu mesaj clar.

## 3. Arhitectura engine-ului

```mermaid
flowchart TB
    subgraph ENGINE["LectureCompanion.LocalAI (proces separat)"]
        API["API local<br/>127.0.0.1:8765"]
        QUEUE["Coadă persistentă<br/>SQLite jobs"]
        MM["Model Manager<br/>catalog + hash + licență"]
        ASR["ASR adapter<br/>Whisper.net / whisper.cpp"]
        LLM["LLM adapter<br/>LLamaSharp / llama.cpp"]
        TTS["TTS adapter<br/>Piper"]
        VAD["VAD adapter<br/>Silero ONNX"]
        EMB["Embeddings adapter<br/>bge-m3 / e5"]
        CACHE[("Cache artefacte<br/>content-addressed")]
        LOG["Log tehnic<br/>fără conținut"]
    end

    APP["Windows UI / Services"] -->|"X-Engine-Key"| API
    API --> QUEUE
    QUEUE --> MM
    QUEUE --> ASR
    QUEUE --> LLM
    QUEUE --> TTS
    QUEUE --> VAD
    QUEUE --> EMB
    ASR --> CACHE
    LLM --> CACHE
    TTS --> CACHE
    QUEUE --> LOG
```

### 3.1 API

- `GET /v1/health`, `/v1/hardware`, `/v1/models`
- `POST /v1/jobs`, `GET /v1/jobs/{id}`, `POST /v1/jobs/{id}/cancel`, `GET /v1/jobs/{id}/result`
- `POST /v1/models/install`, `DELETE /v1/models/{id}`
- `POST /v1/chat/stream` (SSE), `POST /v1/tts`, `POST /v1/embeddings` (Faza 7)

### 3.2 Stocare

```text
%LOCALAPPDATA%\LectureCompanion\LocalAI\
├── models\            # modele instalate, imuabile
├── cache\             # rezultate intermediare, content-addressed
├── jobs.db            # coada persistentă
└── logs\              # metadate tehnice, rotație 14 zile
```

Căile sunt configurabile; nu se folosesc căi hardcodate în cod.

### 3.3 Joburi

```json
{
  "id": "0193a5c2-...",
  "kind": "transcribe",
  "state": "running",
  "progress": 0.42,
  "stage": "asr_segment_12_of_30",
  "model_id": "whisper-large-v3-turbo-q5",
  "input_ref": "blob:ab12...",
  "output_ref": null,
  "attempts": 1,
  "error": null
}
```

Stări: `queued`, `running`, `paused`, `failed`, `completed`, `cancelled`.
La restart, joburile `running` devin `queued` și se reiau din ultimul segment completat. Rezultatele parțiale sunt păstrate.

## 4. Pipeline ASR

```mermaid
flowchart LR
    A["Audio original"] --> B["Validare + citire metadata"]
    B --> C["VAD Silero<br/>detectare voce"]
    C --> D["Segmentare 30–60 s<br/>cu suprapunere mică"]
    D --> E["ASR Whisper local"]
    E --> F["Normalizare text<br/>păstrare timestamp"]
    F --> G["Transcript raw<br/>segmente + încredere"]
    G --> H["Editor corectare"]
    H --> I["Transcript edited<br/>versiune separată"]
```

### 4.1 Reguli

- Se păstrează audio-ul original și transcriptul `raw`.
- Timestamp-urile sunt relative la înregistrarea originală; segmentele au `start_ms`/`end_ms`.
- Segmentele lungi se taie la pauze detectate de VAD, nu arbitrar.
- Dacă un segment eșuează, jobul continuă cu restul și marchează segmentul `failed`; utilizatorul poate reîncerca doar segmentul.
- Limba: `auto` sau BCP-47; pentru română se testează explicit diacriticele și vocabularul tehnic.
- Încrederea este afișată doar dacă backend-ul o oferă; nu se inventează scoruri.

### 4.2 Alegerea ASR pe profil

| Profil | Model ASR | Parametri | Disk estimat | Motiv |
|---|---|---|---|---|
| **Eficient** | whisper-small, ggml q5 | 244M | ~0,3–0,5 GB | rapid, consum redus; calitate moderată |
| **Echilibrat** | whisper-large-v3-turbo, ggml q5 | 809M | ~0,6–1,0 GB | cel mai bun raport calitate/resurse pentru română |
| **Calitate** | whisper-large-v3, ggml q5 | 1550M | ~1,1–1,5 GB | calitate maximă; mai lent, poate cere CPU |

Cuantizările ggml reduc dimensiunea, dar diferențele exacte se verifică la instalare. Nu se promite un WER anume înainte de testul pe eșantioane românești. `whisper-large-v3-turbo` rămâne alegerea principală pentru profilul Echilibrat; `large-v3` se folosește doar dacă benchmark-ul arată un câștig real pentru română.

## 5. Pipeline LLM

### 5.1 Etape

1. Se selectează transcriptul `edited` curent (sau `raw`, dacă nu există editare).
2. Se construiește contextul din segmente, cu ID-uri și timestamp-uri.
3. Se rulează LLM-ul cu un prompt strict de grounding și un schema JSON de ieșire.
4. Se validează JSON-ul; dacă e invalid, se reîncearcă o dată cu reparare, apoi se marchează eroare.
5. Se persistă lecția cu `ai_generated=true`, `model_name`, `prompt_version`.
6. Fiecare secțiune importantă păstrează `source_refs` către segmente.

### 5.2 Contractul de conținut

| Tip | Marcaj UI | Regulă |
|---|---|---|
| Conținut din curs | „Din curs” | citat/parafrază cu `source_ref` |
| Explicație AI | „Explicație AI” | generată, marcată explicit, fără a pretinde că a fost spusă |
| De verificat | „De verificat” | transcript incert, termen ambiguu, formulă incompletă |

Promptul interzice explicit:

- inventarea de citate, formule, valori, nume, referințe;
- completarea golurilor ca și cum ar fi fost spuse la curs;
- atribuirea de identități reale vorbitorilor;
- timestamp-uri inventate.

### 5.3 Ieșire structurată

```json
{
  "title": "...",
  "executive_summary": ["..."],
  "learning_objectives": ["..."],
  "chapters": [
    {
      "title": "...",
      "start_ms": 0,
      "end_ms": 420000,
      "content_md": "...",
      "source_segment_ids": ["..."]
    }
  ],
  "key_points": [{ "text": "...", "source_segment_ids": ["..."] }],
  "definitions": [{ "term": "...", "definition": "...", "source_segment_ids": [] }],
  "formulas": [{ "expression": "...", "variables": [], "source_segment_ids": [] }],
  "examples": [{ "text": "...", "origin": "course", "source_segment_ids": ["..."] }],
  "ai_examples": [{ "text": "...", "origin": "ai" }],
  "open_questions": ["..."],
  "conclusions": ["..."],
  "exam_notes": ["..."],
  "glossary": [{ "term": "...", "definition": "..." }],
  "uncertain": [{ "text": "...", "reason": "..." }]
}
```

Validatorul verifică: schema, lungimi, prezența `source_segment_ids` pentru afirmațiile din curs, absența câmpurilor inventate.

### 5.4 Niveluri și stiluri

- **Nivel:** `short`, `balanced`, `deep`.
- **Stil:** `lecture_notes`, `study_guide`, `exam_sheet`.
- Regenerarea unei secțiuni folosește doar contextul relevant, nu întreaga lecție, și păstrează editările din celelalte secțiuni.

## 6. Profiluri hardware

| Profil | ASR | LLM | Embeddings | VAD / TTS | Încărcare | VRAM estimată | Așteptare |
|---|---|---|---|---|---|---|---|
| **Eficient** | whisper-small q5 | Qwen2.5-3B-Instruct Q4_K_M | multilingual-e5-small | Silero / Piper CPU | ASR apoi LLM; embeddings la cerere | ~2,5–3,5 GB | rapid, calitate moderată |
| **Echilibrat** | whisper-large-v3-turbo q5 | Qwen2.5-7B-Instruct Q4_K_M | bge-m3 (q8/f16 la cerere) | Silero / Piper CPU | secvențial, GPU layers adaptiv | ~5,5–6,5 GB | bun pentru uz zilnic |
| **Calitate** | whisper-large-v3 q5 | Qwen2.5-14B-Instruct Q4_K_M, fallback 7B Q6_K | bge-m3 f16 | Silero / Piper CPU | hibrid GPU/CPU; doar după benchmark | 8–10+ GB | lent, dar detaliat |

**Important:** estimările includ greutăți + KV cache + buffere, dar **nu** sunt măsurători. Pe 6 GB VRAM, profilul „Calitate” poate rula doar cu offload pe CPU; viteza reală se stabilește în Faza 5. Dacă 14B nu încape sau este impracticabil, profilul Calitate folosește 7B Q6_K și este documentat ca atare.

### 6.0 Componente concrete

| Componentă | Alegere | Licență | Rulare | Observații |
|---|---|---|---|---|
| VAD | Silero VAD v5+ ONNX | MIT | CPU | detectare voce, indiferent de profil |
| TTS | Piper `ro_RO/mihai/medium` | cod MIT, date CC0 | CPU | 22.050 Hz; singura voce RO verificată |
| Embeddings eficient | multilingual-e5-small | MIT | CPU/GPU la cerere | 384 dimensiuni, footprint redus |
| Embeddings echilibrat/calitate | bge-m3 | MIT | GPU la cerere, apoi descărcat | 1024 dimensiuni, multilingv |
| LLM principal | Qwen2.5-Instruct (3B/7B/14B) | Qwen Research License (3B); Apache-2.0 (7B, 14B) | GPU/CPU | cuantizare Q4_K_M/Q6_K |
| ASR principal | Whisper large-v3-turbo | MIT | GPU/CPU | fallback CPU obligatoriu |

Embeddings și TTS nu se încarcă simultan cu LLM-ul dacă memoria este limitată; se folosește coada secvențială.

### 6.1 Managementul memoriei

- Se descarcă modelul ASR înainte de a încărca LLM-ul, dacă VRAM liberă < prag.
- `gpu_layers` se alege automat, cu limită superioară configurabilă.
- `context_size` implicit 8k pentru lecții; se reduce dacă memoria este insuficientă.
- Un job mare cere confirmare dacă estimarea depășește memoria liberă.
- La `OutOfMemory`, jobul se marchează `failed` cu remediu local (model mai mic, mai puțini GPU layers, CPU).
- Se evită thrashing-ul: nu se încarcă/descarcă modele între fiecare segment.

## 7. Modele alese

| Rol | Model | Licență | Limbă | Dimensiune estimată | Profil |
|---|---|---|---|---|---|
| ASR | Whisper large-v3-turbo (ggml q5) | MIT (cod) / MIT (weights) | multilingv, RO | ~0,6–1,0 GB | Echilibrat |
| ASR | Whisper large-v3 (ggml q5) | MIT | multilingv, RO | ~1,1–1,5 GB | Calitate |
| ASR | Whisper small (ggml q5) | MIT | multilingv | ~0,3–0,5 GB | Eficient |
| LLM | Qwen2.5-7B-Instruct Q4_K_M | Apache-2.0 | RO rezonabil | ~4,7 GB | Echilibrat |
| LLM | Qwen2.5-3B-Instruct Q4_K_M | Apache-2.0 | RO moderat | ~2,0 GB | Eficient |
| LLM | Qwen2.5-14B-Instruct Q4_K_M | Apache-2.0 | RO bun | ~9,0 GB | Calitate / CPU |
| LLM fallback | Qwen2.5-7B-Instruct Q6_K | Apache-2.0 | RO rezonabil | ~6,2 GB | Calitate, dacă 14B nu este fezabil |
| TTS | Piper `ro_RO/mihai/medium` | cod MIT, date CC0 | RO | ~60–80 MB | toate |
| VAD | Silero VAD ONNX | MIT | independent | ~2 MB | toate |
| Embeddings | bge-m3 | MIT | multilingv | ~1–2 GB | Echilibrat/Calitate |
| Embeddings | multilingual-e5-small | MIT | multilingv | ~0,5 GB | Eficient |

**Reguli:**

- Licența se reconfirmă la descărcare, din pagina oficială a modelului.
- Modelele nu sunt incluse în repository.
- Fiecare model are SHA-256 și sursă allowlisted în catalog.
- Un model cu licență neclară nu se propune.
- Qwen3-8B rămâne doar candidat de benchmark, nu alegere implicită, până la test comparativ pe română.

## 8. Descărcarea modelelor

1. Utilizatorul deschide „Modele AI”.
2. Aplicația afișează catalogul: nume, rol, dimensiune, licență, limbă, RAM/VRAM estimată, sursă.
3. Utilizatorul bifează explicit și confirmă descărcarea.
4. Catalogul este **allowlisted**: URL HTTPS, sursă oficială, SHA-256, dimensiune și licență. Nu se acceptă URL arbitrar din UI.
5. Engine-ul descarcă în `.part`, verifică dimensiunea și SHA-256, apoi mută atomic în `models/`.
6. La eșec, `.part` este șters; nu se reia automat fără acțiune.
7. Se afișează spațiul ocupat și posibilitatea de ștergere.

**Nu se descarcă nimic automat** la instalare sau la primul startup. Fără cont, fără telemetrie, fără „latest” nerevizuit.

## 9. RAG și chat cu surse (Faza 7)

### 9.1 Indexare

- Chunk-uri: segmente de transcript (30–60 s), pagini de PDF, secțiuni de lecție.
- Fiecare chunk are: `source_type`, `source_id`, `page` sau `start_ms`, `text`, `embedding`, `hash`.
- Se indexează doar materialele din biblioteca personală.
- Indexul se actualizează incremental și poate fi reconstruit.
- Embeddings: **bge-m3** pe profilul Echilibrat/Calitate, **multilingual-e5-small** pe Eficient. Schimbarea modelului cere reconstrucția indexului; dimensiunea vectorului este stocată în schema indexului.

### 9.2 Căutare

- **Full-text:** SQLite FTS5 (BM25).
- **Semantic:** embeddings locale + cosine similarity.
- **Hibrid:** fuziune prin Reciprocal Rank Fusion.
- Filtre: lecție, materie, mai multe cursuri, bibliotecă.
- Rezultatele păstrează sursa exactă pentru citare.

### 9.3 Răspuns

- Mod implicit: **„Răspunde doar din curs”**.
- Dacă nu există suport, răspunsul spune clar că informația nu este în materialele selectate.
- Mod „Folosește și cunoștințe generale” este marcat vizual diferit.
- Citările includ titlu, pagină/timestamp și fragment.
- Nu se inventează surse sau timestamp-uri.

## 10. Voce (Faza 7)

- **Push-to-talk** implicit; hands-free doar opțional, cu indicator clar.
- ASR local → LLM local → TTS local (Piper).
- Textul recunoscut este afișat înainte/în paralel cu răspunsul.
- Întreruperea TTS este posibilă; barge-in se implementează doar dacă este fiabil.
- Microfonul nu pornește automat la lansarea aplicației.
- Comenzile care modifică/șterg date cer confirmare vizibilă.
- Android poate folosi laptopul ca engine AI doar opțional, după asociere și activare explicită; dacă laptopul e offline, aplicația continuă local.
- **Android nu folosește `SpeechRecognizer` care poate apela servicii cloud.** Dictarea pe telefon este fie locală (dacă se găsește un motor offline acceptabil), fie prin laptop, cu transfer explicit; altfel funcția nu se livrează în v1.
- Toate request-urile vocale către laptop sunt autentificate, în LAN/VPN, și nu conțin audio decât pentru funcția cerută explicit.

## 11. Diarizare

- **Opțională**, evaluată doar dacă rulează rezonabil pe 6 GB VRAM.
- Se etichetează clustere („Vorbitor 1”), nu identități reale.
- Utilizatorul poate redenumi etichetele.
- Dacă nu este fiabilă, funcția este marcată experimental sau nu se livrează.

## 12. Benchmarks obligatorii (Faza 5)

### 12.1 Eșantioane

- 3 fișiere românești: 1–2 min, 10 min, 30–60 min.
- 1 fișier englezesc tehnic.
- Zgomot de sală, microfon de telefon, vorbitor la distanță.
- Fișiere cu diacritice și termeni tehnici.

### 12.2 Metrici

| Metrică | Cum se măsoară |
|---|---|
| RTF (real-time factor) | durată audio / durată procesare |
| WER/CER | transcriere de referință manuală pe eșantioane |
| Timp până la primul token | LLM streaming |
| Tokens/s | generare |
| RAM/VRAM peak | contoare OS + nvidia-smi |
| Timp de încărcare model | cronometru |
| Stabilitate | 3 rulări, fără OOM |

### 12.3 Ținte de evaluare (nu garanții)

- ASR: RTF < 0,5 pe GPU pentru `whisper-medium`; < 1,0 pe CPU pentru `small`.
- LLM: ≥ 15 tokens/s pe GPU pentru 7B Q4; fallback CPU acceptabil pentru rezumate scurte.
- Memorie: niciun OOM pe profilul „Echilibrat” cu un singur model încărcat.
- Calitate: diacriticele românești păstrate rezonabil; termenii tehnici verificați manual.

Dacă țintele nu sunt atinse, se ajustează profilurile și se raportează realitatea, fără a ascunde rezultatele.

## 13. Confidențialitate și siguranță

- Fără apeluri către internet în timpul inferenței.
- Fără telemetrie, fără crash reporting extern.
- Logurile nu conțin text de curs, audio, prompturi sau token-uri.
- Fișierele temporare se șterg la finalul jobului, cu excepția cache-ului aprobat.
- Utilizatorul poate șterge modelele și cache-ul oricând.
- Rezultatele AI sunt marcate clar ca generate; utilizatorul are ultimul cuvânt.

## 14. Riscuri AI

| Risc | Impact | Mitigare |
|---|---|---|
| 6 GB VRAM insuficienți pentru 7B | job eșuat/lent | profil Eficient, offload CPU, GPU layers adaptiv |
| CUDA incompatibil cu driverul | engine nu pornește | build CPU fallback, verificare la instalare |
| Calitate ASR slabă pe română | transcript greșit | benchmark, modele mai mari, corectare manuală |
| Halucinații LLM | materiale false | grounding, schema, „De verificat”, citări |
| Model lipsește/corupt | job blocat | verificare hash, mesaj clar, retry |
| Diarizare nesigură | atribuiri greșite | etichete neutre, funcție opțională |
| Timp mare de procesare | frustrare | progres, anulare, segmentare, profiluri |
