# Local AI Engine

> **Stare:** Faza 5 implementată pe Windows 11 (Ryzen 7 4800H, RTX 2060 6 GB, ~16 GB RAM). Toate inferențele rulează local, în procesul `LectureCompanion.LocalAI`. Nu există fallback cloud, API extern de inferență sau telemetrie de conținut.

## 1. De ce un proces separat

Engine-ul este o aplicație ASP.NET Core minimală, pornită de aplicația WinUI la cerere, care ascultă exclusiv pe `http://127.0.0.1:8765`. Separarea oferă:

- izolare: un model care consumă memorie sau un backend care crapă nu blochează UI-ul;
- persistență: joburile continuă dacă fereastra se închide sau UI-ul repornește;
- contract stabil: UI-ul folosește `AiContract.Version` (v1), nu tipuri interne ale engine-ului;
- posibilitatea de a opri complet engine-ul când nu este folosit.

Aplicația copiază tot output-ul engine-ului în `$(OutDir)\LocalAI\` prin target-ul MSBuild `CopyLocalAiEngine`. Executabilul este pornit cu `--root <AI root> --port 8765`.

## 2. Securitate

| Aspect | Implementare |
|---|---|
| Interfață | doar loopback (`127.0.0.1`), fără `0.0.0.0` |
| Autentificare | header `X-Engine-Key`, cheie aleatoare de 32 de bytes (256 de biți), transmisă hex |
| Stocare cheie | `<AI root>\engine.key`, base64, criptată cu DPAPI `CurrentUser` |
| Loguri | fără prompturi, transcripturi, audio, rezultate sau chei |
| Descărcări | doar URL-uri din catalogul intern, numai după confirmare explicită |
| Rețea | inferența nu deschide conexiuni; singura conexiune externă este descărcarea unui model aprobat, de pe Hugging Face |

Cheia este creată de engine la prima pornire. Aplicația o citește prin DPAPI și o trimite la fiecare cerere. `/v1/health` este singurul endpoint fără cheie, ca aplicația să poată detecta pornirea.

## 3. Stocare

```text
%LOCALAPPDATA%\LectureCompanion\LocalAI\      (implicit, configurabil)
├── engine.key                 # cheia API, DPAPI
├── jobs.db                    # coada persistentă SQLite (WAL)
├── models\
│   └── <model-id>\
│       ├── model.json         # manifest: fișiere, dimensiuni, SHA-256, licență
│       └── *.gguf / *.bin
├── cache\tmp\                 # fișiere .part pentru descărcări
└── logs\                      # doar metadate tehnice
```

Modelele sunt imuabile după instalare. Un fișier parțial are extensia `.part` și este reluat cu `Range`; la final se verifică SHA-256, apoi se mută atomic și se scrie manifestul.

## 4. API v1

Toate rutele, în afară de `/v1/health`, cer `X-Engine-Key`.

| Metodă | Rută | Rol |
|---|---|---|
| GET | `/v1/health` | stare, versiune, contract |
| GET | `/v1/hardware` | CPU, RAM, GPU, VRAM, CUDA, profiluri |
| GET | `/v1/models` | catalog + stare instalare + progres |
| POST | `/v1/models/install` | pornește instalarea unui model din allowlist |
| DELETE | `/v1/models/{id}` | șterge un model, cu gardă pentru job activ/model încărcat |
| POST | `/v1/jobs/transcribe` | creează job ASR |
| POST | `/v1/jobs/lesson` | creează job LLM: lecție completă sau regenerare de secțiune (`regenerateSection`) |
| POST | `/v1/chat/answer` | răspuns sincron de chat, grounded pe fragmentele trimise; returnează segmente + citări |
| POST | `/v1/asr/voice` | ASR sincron pentru un clip push-to-talk; șterge fișierul după procesare |
| GET | `/v1/jobs?limit=` | listă joburi, active primele |
| GET | `/v1/jobs/{id}` | stare, progres, etapă, eroare |
| GET | `/v1/jobs/{id}/result` | rezultat JSON (409 dacă nu e gata) |
| POST | `/v1/jobs/{id}/pause` | pauză cooperativă |
| POST | `/v1/jobs/{id}/resume` | reluare din checkpoint |
| POST | `/v1/jobs/{id}/cancel` | anulare |
| POST | `/v1/jobs/{id}/retry` | re-încercare după eșec |
| POST | `/v1/shutdown` | oprire controlată |

Contractele partajate sunt în `windows/src/LectureCompanion.Core/Domain/AiContracts.cs`. Modificările se fac întâi acolo, apoi în engine și UI.

### 4.1 Scheduler de resurse

`ModelScheduler` este un semafor global pentru munca grea: worker-ul de joburi,
`/v1/chat/answer` și `/v1/asr/voice` îl achiziționează înainte de a încărca un
model. Astfel două modele nu concurează pentru RAM/VRAM; o cerere interactivă
așteaptă un job în curs, iar UI-ul afișează starea. Chat-ul și ASR-ul vocal sunt
sincrone (nu trec prin coada de joburi), cu timeout HTTP extins la 10 minute.

## 5. Model manager

Catalogul este un allowlist compilat (`ModelCatalog`); UI-ul nu poate trimite URL-uri arbitrare. Fiecare intrare are:

- identificator stabil, rol (`asr` sau `llm`), nume, descriere;
- licență și URL de licență, sursă și repository oficial;
- limbă, cuantizare, dimensiune totală;
- unul sau mai multe fișiere cu dimensiune exactă și SHA-256;
- cerințe prudente de RAM/VRAM și profilul recomandat.

Instalarea:

1. utilizatorul bifează explicit confirmarea, după ce vede dimensiunea, licența, limba și sursa;
2. engine-ul descarcă în `cache\tmp`, cu reluare din `.part`;
3. verifică SHA-256 pentru fiecare fișier;
4. mută atomic în `models\<id>\` și scrie `model.json`;
5. ștergerea este refuzată dacă modelul este încărcat sau are un job activ.

Nu există descărcare automată la pornire sau în fundal fără un job cerut explicit.

## 6. Coada persistentă

`jobs.db` păstrează starea și checkpoint-ul. Un singur worker rulează joburi grele, ca un singur model să fie în memorie.

Stări: `queued`, `running`, `paused`, `failed`, `completed`, `cancelled`.

- **pause**: se setează `pause_requested`, se anulează cooperativ tokenul; handler-ul salvează checkpoint-ul și jobul devine `paused`;
- **resume**: jobul revine în `queued` și continuă din checkpoint (segmente/ferestre deja terminate sunt sărite);
- **cancel**: jobul devine `cancelled`; checkpoint-ul poate rămâne pentru diagnostic;
- **retry**: un job `failed` revine în `queued`, cu `attempts` incrementat;
- **restart**: joburile `running` fără cerere de pauză sunt re-puse în `queued`; cele cu `pause_requested` devin `paused`.

Checkpoint-urile ASR sunt scrise după fiecare segment audio complet. Cele LLM sunt scrise după fiecare fereastră de extracție. Astfel, reluarea nu duplică segmente sau ferestre.

## 7. ASR

- Decodare cu NAudio/Media Foundation (WAV, M4A/AAC, MP3, FLAC) la 16 kHz mono float; fișierul original este deschis read-only.
- Segmentare țintă 45 s, minim 20 s, maxim 60 s; tăierea se face în fereastra de 200 ms cu cea mai mică energie din apropierea țintei.
- Timestamp-urile provin din offset-ul de eșantioane al segmentului, nu din model.
- Whisper.net 1.9.1 (whisper.cpp) cu runtime CPU AVX2; runtime-ul CUDA este inclus în build, dar este folosit numai dacă DLL-urile CUDA 12 sunt prezente.
- Limbă automată (probă pe primele 30 s) sau manuală (`ro`, `en`, `fr`, `de`, `es`, `it`).
- Încrederea este probabilitatea medie a tokenurilor; sub 0.55 segmentul este marcat incert.
- Transcriptul brut (`TextRaw`) nu este suprascris de corecturi; corectura merge în `TextEdited`.

## 8. Generare de lecții

- Qwen2.5 Instruct, format ChatML, un singur model încărcat.
- Context 8192 tokeni pentru 3B/7B, 4096 pentru 14B; CPU fallback obligatoriu.
- Decodare constrânsă cu o gramatică GBNF care impune un obiect JSON valid; parserul tolerează și răspunsuri încadrate în array sau fence-uri, plus virgule finale.
- O singură trecere dacă promptul încape în buget; altfel map-reduce: ferestre de extracție, merge determinist, sinteză finală.
- Referințele modelului (`S1`, `S2`, ...) sunt aliasuri; se mapează la ID-urile reale de segment. Referințele inexistente sunt eliminate și raportate.
- Timestamp-urile capitolelor sunt calculate **numai** din segmentele sursă; modelul nu inventează timp.
- Secțiunile fără sursă ajung în „De verificat”; exemplele create de model sunt marcate `origin: ai`.
- O secțiune poate fi regenerată independent (`chapter:N` sau cheia secțiunii), păstrând istoricul în `ai_lesson_section_versions`.

Separarea în UI:

| Etichetă | Sursă |
|---|---|
| **Din curs** | capitol, idee, definiție, formulă sau exemplu cu `sourceSegmentIds` validate |
| **Explicație AI** | rezumat, obiective, concluzii, note de examen, glosar, exemple AI |
| **De verificat** | elemente fără sursă, segmente ASR incerte, avertismente |

## 9. Profiluri și hardware

| Profil | ASR | LLM | Observații |
|---|---|---|---|
| Eficient | Whisper small q5_1 | Qwen2.5 3B Q4_K_M | rulează pe CPU; cel mai rapid |
| Echilibrat | Whisper large-v3-turbo q5_0 | Qwen2.5 7B Q4_K_M | recomandat pe 6 GB VRAM când CUDA este disponibil |
| Calitate | Whisper large-v3 q5_0 | Qwen2.5 14B Q4_K_M | 14B nu încape în 6 GB; CPU/hibrid, lent |

Detecția hardware citește CPU (nume, nuclee fizice/logice), RAM totală/libră, GPU și driver prin `nvidia-smi`, VRAM totală/libră și prezența runtime-ului CUDA. Consumul raportat este:

- **RAM**: working set-ul procesului engine (`Environment.WorkingSet`), nu memoria totală a sistemului;
- **VRAM**: memoria alocată procesului engine, interogată prin `nvidia-smi --query-compute-apps`.

## 10. Pornire și depanare

```powershell
# Build complet (engine-ul este copiat în output-ul aplicației)
dotnet build windows\LectureCompanion.slnx

# Engine manual, pentru diagnostic
windows\src\LectureCompanion.LocalAI\bin\Debug\net10.0\LectureCompanion.LocalAI.exe --root "$env:LOCALAPPDATA\LectureCompanion\LocalAI" --port 8765
```

- `LectureCompanion.LocalAI.exe` ține `LectureCompanion.Core.dll` deschis; oprește procesul înainte de rebuild.
- Dacă `CUDA runtime absent`, engine-ul rulează pe CPU și scrie avertismentul în rezultat.
- Dacă un model nu încape în RAM, jobul eșuează cu mesaj despre memorie; UI-ul nu blochează Windows.
- Logurile tehnice sunt în `<AI root>\logs\engine.log`; nu conțin conținut de curs.

## 11. Limitări cunoscute (Faza 5)

- Runtime-ul CUDA nu este instalat pe mașina de test; toate benchmark-urile ASR/LLM sunt CPU.
- Nu există diarizare și nu se atribuie identități vorbitorilor.
- Modelele mici pot produce formulări sau titluri imperfecte; grounding-ul și etichetele reduc riscul, dar nu elimină nevoia de verificare.
- Corpusul românesc real este limitat; testele ASR au folosit o înregistrare sintetică etichetată (voce OneCore `ro-RO`).
- Transcrierile și lecțiile sunt local-only; serverul Fazei 3 nu are entități AI.
