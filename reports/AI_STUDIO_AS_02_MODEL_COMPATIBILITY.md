# AS-02 — Full Compatibility Validation

**Verdict `PASS WITH WARNINGS` pentru Qwen3.5-4B Q4_K_M la contextul curent de 8.192.** Candidatul a încărcat și a generat pe CPU și CUDA, a trecut 10 generări consecutive în fiecare mod și a trecut proba v2 ghidată cu un capitol. `LessonGenerator` a produs capitole cu surse și timestamp-uri pe intrări scurte și pe Map-Reduce. Compatibilitatea rămâne condiționată de verificarea formei și acoperirii răspunsului, anularea întârziată în prefill și tratarea lipsei de memorie pe GPU. Raportul documentează și intrările pe care ambele modele au eșuat. Nu autorizează integrarea.

## Baza verificării și proveniența

Validarea a rulat la 10 decembrie 2026 pe worktree-ul oficial `codex/ai-studio-recovery`, la `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Rapoartele, manifestul și dovezile AS-01R rămân păstrate. AS-01R a fost acceptată ca `PASS WITH WARNINGS`. Build-ul commit-ului curat nu a fost rulat, testul ZimaOS este `SKIPPED / NOT EXECUTED`, iar cele 216 avertismente sunt preexistente față de sursele auditate. În această etapă s-a modificat doar raportul AS-02. Cele 69 de căi necomise din AS-01R rămân păstrate, iar raportul AS-02 era deja a 70-a cale. [Checkpoint AS-01R](./AI_STUDIO_RECOVERY_BASELINE.md) · [Raportul AS-02 inițial, păstrat ca dovadă](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/AS-02-initial-report.md)

| Caracteristică | Qwen2.5-3B, referința | Qwen3.5-4B, candidatul izolat |
| --- | --- | --- |
| Fișier GGUF v3 | `qwen2.5-3b-instruct-q4_k_m.gguf` | `Qwen3.5-4B-Q4_K_M.gguf` |
| Cuantizare și dimensiune | Q4_K_M, 2.104.932.768 octeți | Q4_K_M, 3.032.091.584 octeți |
| SHA-256 | `626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d` | `217002fa8008ef4fc6d548353a3aebef055a96e6ff8e0e2c0953ef8254a89c14` |
| Header GGUF | `qwen2`, 435 tensori, 36 blocuri, context nativ 32.768, embedding 2.048 | `qwen35`, 426 tensori, 32 blocuri, context nativ 262.144, embedding 2.560 |
| Tokenizer și stop | `gpt2/qwen2`, EOS 151645, template ChatML | `gpt2/qwen35`, EOS/EOT 248046 `<\|im_end\|>` raportat nativ, PAD 248044, template ChatML cu `enable_thinking` |
| Licență | Qwen Research License conform publicării și catalogului. Manifestul local rămas din instalarea veche indică Apache-2.0, în dezacord cu sursa. | Apache-2.0 conform sursei și conversiei publicate. |
| Profil folosit | Model stabil citit din profilul local existent, fără modificare. | Import `local-9c50a781546147848117028232472b19` în `IsolatedLocalAI`, cu digest confirmat înainte și după import. |

Candidatul provine din revizia `8d43d974efc48399cb58957ad49c8b26bf5a109c` a conversiei publicate de ggml-org. Pachetul instalat și metadatele lui au fost identificate separat de modelul Transformers. [Artefactul fixat](https://huggingface.co/ggml-org/Qwen3.5-4B-GGUF/blob/8d43d974efc48399cb58957ad49c8b26bf5a109c/Qwen3.5-4B-Q4_K_M.gguf) · [Dovada importului](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-20261210/Qwen35/installation.json) · [Headerul GGUF al candidatului](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-20261210/Qwen35/gguf-metadata.json) · [Licența modelului 3B](https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF/blob/main/LICENSE)

### Backend și resurse

- Windows 11 Home x64, build 26300, SDK .NET 10.0.404. AMD Ryzen 7 4800H cu 8 nuclee și 16 fire. RAM vizibilă 16.168.532 KiB, din care 7.015.008 KiB liberi la inventar. RTX 2060 cu 6.144 MiB VRAM, 5.665 MiB liberi la inventar, compute capability 7.5 și driver NVIDIA 621.47.
- LLamaSharp și pachetele native CPU și CUDA12 Windows sunt la **0.30.0**. Revizia llama.cpp din metadatele NuGet este `c0c7e147e7efa6c5858754b47259ba4880f8a906`. CPU a folosit nativ AVX2, iar probele GPU au folosit CUDA 12.9 și cuBLAS 12.9.2.10 din instalarea existentă. Variabilele CUDA au fost setate doar pentru procesele de probă. Am confirmat SHA-256 identic cu build-ul worktree-ului pentru `LocalAI`, `Core`, `LLamaSharp`, cele două `llama.dll` și `ggml-cuda.dll`. [Amprentele binarelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/binary-sha256.json)
- Toate probele obișnuite au folosit context **8.192**, batch 128 și 8 fire. Probele CPU au cerut 0 straturi. Probele GPU au cerut modul explicit `Gpu`; logul nativ oferă numărătoarea offload-ului. Capacitățile native cum ar fi `qwen35` sunt confirmate din revizie și din încărcarea și generarea efective, pe ambele backend-uri. [Implementarea qwen35 din revizia declarată](https://github.com/ggml-org/llama.cpp/blob/c0c7e147e7efa6c5858754b47259ba4880f8a906/src/models/qwen35.cpp)

### Metodă

Procesele au rulat secvențial și au folosit aceleași prompturi între modele pe același backend. „Rece” desemnează primul model încărcat și prima inferență într-un proces nou. Cache-ul de fișiere al sistemului și cache-urile driverului nu au fost șterse. Toate probele au folosit prompturi și transcrieri sintetice și DLL-urile existente. Nu au fost apelate servicii externe de inferență. Timpul până la primul fragment (TTFT) începe la intrarea în generare. Timpul post-TTFT este diferența față de durata generării, iar rata de decodare folosește fragmentele aproximative raportate de runner, minus primul. Vârfurile RAM reprezintă working set-ul procesului. VRAM este eșantionată la nivel de placă, deci include activitatea de fundal. Senzorul per proces nu a furnizat o atribuire utilizabilă pe acest host. Logurile nu consemnează prompturile sau textul generat.


## Benchmark CPU și CUDA

Timpii din tabel sunt în milisecunde. Coloana „rece” arată în ordine generare totală, TTFT și intervalul după primul fragment. Pentru încălzire, mediana este din 10 apeluri consecutive, fără schimbarea modelului și cu același prompt în aceeași combinație.

| Model și backend | Încărcare | Rece total / TTFT / post-TTFT | Rece fragmente/s după TTFT | Cald total / TTFT median | Cald fragmente/s median (min–max) | Working set maxim MiB | VRAM globală MiB inițial → maxim | Dovadă |
| --- | ---: | --- | ---: | --- | --- | ---: | --- | --- |
| Qwen2.5-3B · CPU | 4502 | 5679 / 2024 / 3655 | 14,77 | 5463 / 1838 | 15,04 (12,94–15,39) | 2422 | fără offload | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-3b-bench.log) · [Eșantioane](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-3b-bench-samples.json) |
| Qwen3.5-4B · CPU | 14028 | 7037 / 3110 / 3927 | 7,13 | 6890 / 2936 | 6,92 (5,42–7,90) | 3705 | fără offload | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-4b-bench.log) · [Eșantioane](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-4b-bench-samples.json) |
| Qwen2.5-3B · CUDA | 23469 | 1697 / 742 / 955 | 61,78 | 929 / 79 | 69,50 (67,12–70,83) | 631 | 127 → 2425 | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-bench.log) · [Eșantioane](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-bench-samples.json) |
| Qwen3.5-4B · CUDA | 10591 | 1486 / 737 / 749 | 37,38 | 748 / 112 | 44,16 (43,55–44,44) | 950 | 127 → 3541 | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-bench.log) · [Eșantioane](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-bench-samples.json) |

Toate cele 40 de generări calde s-au încheiat, fără atingerea plafonului. Candidatul a produs termeni din cerință și diacritice în toate repetările. În generarea liberă a emis și marcaje de thinking. Probele JSON scurte nu le-au emis. Raportat la mediană, decodarea candidatului a fost cu aproximativ **54% mai lentă pe CPU** și **36% mai lentă pe CUDA** decât referința. În runda CUDA cu același nivel inițial de VRAM al plăcii, candidatul a atins cu **1.116 MiB** mai mult. Logul nativ a confirmat **37/37 straturi** offload la 3B și **33/33** la 4B. Contorul aplicației a afișat 36 respectiv 32 de blocuri.

### Investigația primei rulări CUDA de 99 s

În proba inițială, încărcarea a durat 9.828 ms. După încărcare, generarea liberă a durat 99.132 ms, dintre care **76.898 ms până la primul fragment** și **22.234 ms după primul**. Același proces a produs apoi JSON scurt în 1.341 ms. Rularea este un vârf observat într-o singură execuție. [Măsurătorile inițiale](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-20261210/Qwen35/installation.json)

În validarea nouă, primul răspuns al candidatului a durat **1.486 ms** (TTFT 737 ms), iar a doua probă într-un proces nou a durat **1.383 ms** (TTFT 658 ms). În fiecare dintre acestea, a doua rezervare de context nativă s-a încheiat la aproximativ 0,14 s de la începutul apelului. Măsurătorile vechi nu au instrumentarea necesară pentru a atribui întârzierea exactă driverului, contextului sau altui proces. Separarea etapelor și repetarea arată că **99 s nu este un etalon al vitezei susținute**.

- Qwen2.5-3B: încărcare 2,154 s, prima generare 1,466 s, TTFT 0,522 s, post-TTFT 0,944 s și 62,50 fragmente/s. [Repetarea în proces nou](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-coldrep.log)
- Qwen3.5-4B: încărcare 3,448 s, prima generare 1,383 s, TTFT 0,658 s, post-TTFT 0,725 s și 38,62 fragmente/s. [Repetarea în proces nou](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-coldrep.log)

## Validarea JSON și contractele aplicației

Am aplicat trei verificări distincte. Prima parsează răspunsul brut ca obiect JSON. A doua folosește parserul real `LessonGenerator.ParseWire` și o verificare strictă a formelor cerute în promptul de producție `LessonPrompt.Schema`. A treia folosește fișierul `docs/ai-studio/schemas/AI_STUDIO_STUDY_GUIDE_V2.schema.json` și validatorul Draft 2020-12 din `jsonschema 4.25.1`, instalat local în directorul de dovezi. Contractul de producție `AiLessonDocument` și schema AI Studio v2 sunt teste separate. Schema v2 din pachet nu este încă legată de fluxul Windows.

În proba deterministă a contractului de producție, intrarea cu `S1`, `s2`, duplicatul `S1`, două citări inexistente și timestamp-uri inventate a păstrat doar `fixture-080` și `fixture-081`. Intervalul final a fost **370–21.370 ms**, calculat din surse. Au fost raportate două citări eliminate, iar exemplul lipsit de sursă a fost mutat la „De verificat”. Parserul a respins JSON-ul incomplet și tipul greșit al câmpului `chapters`. A deserializat însă obiectul fără câmpuri și valorile de timing întoarse din exemplul adversarial. Validarea și normalizarea după parsare sunt necesare chiar și când obiectul are sintaxă validă.

Pentru schema v2, obiectul de referință valid și capitolul cu `intro` opțional au trecut. Lipsa câmpului obligatoriu `language`, valoarea `en-US` și JSON-ul tăiat au fost respinse. În proba reală cu plafon de 5 fragmente, GBNF nu a împiedicat ieșirea trunchiată, iar parserul a respins obiectul incomplet.

| Model și backend | JSON simplu | JSON imbricat, listă Unicode, valori și câmp opțional | Trunchiere la 5 fragmente | Prompt lung cu GBNF |
| --- | --- | --- | --- | --- |
| Qwen2.5-3B · CPU | trecut | tipuri sau valori greșite; opțional omis | respins | 5096 caractere, 54,890 s, TTFT 40,998 s, JSON valid, câmpuri neconforme |
| Qwen3.5-4B · CPU | trecut | liste și valori corecte; opțional omis | respins | 5096 caractere, 89,187 s, TTFT 61,944 s, JSON valid, câmpuri neconforme |
| Qwen2.5-3B · CUDA | trecut | tipuri sau valori greșite; opțional omis | respins | 18317 caractere, 5,287 s, TTFT 3,276 s, JSON valid, câmpuri neconforme |
| Qwen3.5-4B · CUDA | trecut | liste și valori corecte; opțional omis | respins | 18317 caractere, 9,049 s, TTFT 4,479 s, JSON valid, câmpuri neconforme |

Tokenizarea cu aceleași ponderi și opțiunile de chat a măsurat **1.594 / 5.751** tokeni de intrare pentru promptul mediu/lung la 3B și **1.460 / 5.265** la 4B, într-un context de 8.192. Eșecurile de câmpuri ale probelor lungi au apărut sub plafonul de generare și în interiorul contextului. JSON-ul brut generat cu schema textuală de producție la plafonul de 1.100 de fragmente a fost trunchiat la ambele modele. În plus, obiectele lungi parsabile nu au avut câmpul de secțiune așteptat, deci numărul de cuvinte din răspunsul brut nu dovedește o secțiune completă.

| Generare AI Studio v2 pe CUDA | Referința Qwen2.5-3B | Candidatul Qwen3.5-4B |
| --- | --- | --- |
| Obiect minim | JSON parsabil. Respins pentru proprietate suplimentară la rădăcină. | JSON parsabil. Respins pentru șir gol în `executiveSummary`. |
| Capitol ghidat cu forma exactă, sursă `S1` și `intro` opțional | JSON parsabil. 26 de erori de schemă, inclusiv câmpuri obligatorii lipsă și tipuri greșite în capitole. | **Valid integral față de fișierul de schemă**, cu zero erori ale validatorului. |

Proba cu exemplu ghidat demonstrează că 4B poate satisface schema. Eșecul probei precedente arată că GBNF generică și instrucțiunea de format nu sunt suficiente pentru validitate consecventă. [Exemplarul 3B](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-structured-repeat.log) · [Exemplarul 4B](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-structured-repeat.log)

## Fluxul existent LessonGenerator

Am apelat generatorul existent pe CUDA pentru aceleași transcrieri în ambele modele. Transcrierea mare are **41 de segmente și 22.939 de caractere**. Aliasele au fost urmărite în checkpoint-uri, iar rezultatul final a fost verificat față de lista ID-urilor și de intervalele reale ale segmentelor. Timpii de mai jos includ încărcarea și generarea. În rezultatele cu capitole, forma normalizată a trecut verificarea strictă de tipuri și câmpuri pentru contractul curent.

| Model și intrare | Durată | Rezultat | Proveniență și acoperire | Dovadă |
| --- | ---: | --- | --- | --- |
| Qwen2.5-3B · 3 segmente | 30,381 s | 1 capitole: 35 cuvinte / 2 surse / 0–20000 ms | 6 citări; 0 păstrate invalide | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-chapter-proof.log) |
| Qwen2.5-3B · 4 segmente | 45,461 s | JSON invalid după o încercare de reparare | 0 capitole livrate | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-workflows.log) |
| Qwen2.5-3B · 41 segmente | 136,858 s | 5/5 checkpoint-uri, 4 ferestre omise, 1 capitol: 66 cuvinte, 1 surse, 88370–98370 ms | 1 intrări în rezumat; 0 citări invalide păstrate | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-workflows.log) |
| Qwen3.5-4B · 3 segmente | 26,135 s | 3 capitole: 24 cuvinte / 1 surse / 0–10000 ms; 21 cuvinte / 1 surse / 10000–20000 ms; 0 cuvinte / 1 surse / 20000–30000 ms | 8 citări; 0 păstrate invalide | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-chapter-proof.log) |
| Qwen3.5-4B · 4 segmente | 58,334 s | JSON invalid după o încercare de reparare | 0 capitole livrate | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-workflows.log) |
| Qwen3.5-4B · 41 segmente | 111,254 s | 5/5 checkpoint-uri, 3 ferestre omise, 1 capitol: 52 cuvinte, 9 surse, 88370–186370 ms | 3 intrări în rezumat; 0 citări invalide păstrate | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-workflows.log) |

Pe intrarea cu trei segmente, 4B a produs **două capitole cu text și trei dintre conceptele așteptate în fiecare**, plus un capitol cu sursă și titlu, dar fără corp. 3B a produs un capitol cu toate cele cinci concepte urmărite în proba sintetică. Capitolul gol arată de ce verificarea structurii și a timestamp-ului nu acoperă complet utilitatea rezultatului. La patru segmente, ambele modele au eșuat după reparare. La 41 de segmente, ambele au ajuns la sinteză și au restituit capitole ancorate corect, cu acoperire parțială. Avertismentele au identificat ferestrele omise. Numărătoarea folosește cele cinci checkpoint-uri observate; valoarea `Passes=2` raportată actualmente de generator nu echivalează cu numărul de ferestre. Verificarea ancorelor confirmă identitatea și timpul. Nu certifică fiecare afirmație ca adevărată semantic sau reprezentativitatea unei lecții reale.

În proba pe template a importului, ChatML, mesajul de sistem și marcajul de asistent au fost prezente. Euristica `Automatic` a cerut **0 straturi pentru ID-ul local 4B**, față de 99 pentru Qwen2.5-3B pe GPU-ul detectat în proba respectivă. Rezultatele CUDA ale candidatului folosesc modul explicit GPU. Această diferență trebuie păstrată în orice evaluare de utilizare prin setările existente.

## Stabilitate, anulare și memorie

În proba de prefill, tokenul de anulare a fost solicitat la **600 ms** pe ambele backend-uri, folosind promptul de 18.317 caractere. Proba de decodare cu timp fix a declanșat anularea la 3.200 ms pe CPU și 1.200 ms pe CUDA. O probă separată a declanșat anularea **după patru fragmente efectiv observate**, prin `StatelessExecutor` cu ponderile și parametrii aceluiași runner. După fiecare anulare a urmat imediat în proces o probă JSON scurtă, apoi unload.

| Model și backend | Prefill, timp până la revenire | Anulare cu timp fix în decodare | După 4 fragmente, latență după cerere | Revenire funcțională | La unload |
| --- | --- | --- | --- | --- | --- |
| Qwen2.5-3B · CPU | 92,863 s, 0 fragmente | 3,286 s (31 fragmente) | 38 ms după 4 fragmente | 3/3 JSON valide | 2107 → 61 MiB working set |
| Qwen3.5-4B · CPU | 120,520 s, 0 fragmente | 3,256 s (11 fragmente) | 39 ms după 4 fragmente | 3/3 JSON valide | 3362 → 69 MiB working set |
| Qwen2.5-3B · CUDA | 3,563 s, 0 fragmente | 1,214 s (excepție de anulare) | 12 ms după 4 fragmente | 3/3 JSON valide | 2173 → 337 MiB VRAM globală |
| Qwen3.5-4B · CUDA | 4,690 s, 0 fragmente | 1,224 s (excepție de anulare) | 11 ms după 4 fragmente | 3/3 JSON valide | 3234 → 333 MiB VRAM globală |

Față de cei **162,913 s** consemnați anterior pentru 3B pe CPU, repetarea contemporană a durat **92,863 s**. Candidatul a durat **120,520 s**, cu **27,657 s** mai mult decât referința din aceeași rundă. Ambele au revenit cu zero fragmente după prefill. Diferența între runde arată variabilitate la aceeași cerere de anulare; timpul din decodarea activă este mult mai scurt. Anularea tardivă în prefill rămâne o limitare a experienței chiar dacă următoarea cerere funcționează. [Loguri anulare CPU 3B](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-3b-cancel.log) · [CPU 4B](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-4b-cancel.log) · [CUDA 3B](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-cancel.log) · [CUDA 4B](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-cancel.log)

### Memorie insuficientă

Am provocat erorile în procese separate, cu limită de commit impusă printr-un Windows Job Object. Pentru contextul supradimensionat de 131.072 am păstrat un prag de oprire de 2.500 MiB RAM liberă la host, un termen de 75 s pe proces și modul CUDA explicit. Contextul supradimensionat este un test de presiune. La 3B depășește și contextul nativ publicat pentru model. Niciun watchdog nu a intervenit.

| Model | Presiune controlată | Rezultat observat | Dovadă |
| --- | --- | --- | --- |
| Qwen2.5-3B | CPU, limită commit 192 MiB, context 8.192 | Buffer CPU eșuat la încărcare (771.872.768 octeți). `LoadWeightsFailedException`, exit 1, runner fără model încărcat. | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-3b-pressure.log) |
| Qwen2.5-3B | CUDA, limită commit 768 MiB, context cerut 131.072 | Încărcarea ponderilor a eșuat înainte de crearea contextului, exit 1. | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-gpu-pressure.log) |
| Qwen2.5-3B | CUDA, limită commit 4 GiB, context 131.072 | Încărcarea ponderilor a reușit. Alocarea KV de 4.608 MiB a primit CUDA OOM; procesul izolat a terminat cu `0xC0000005` (3221225477), fără recuperare în același proces. | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-3b-vram-pressure.log) |
| Qwen3.5-4B | CPU, limită commit 192 MiB, context 8.192 | Buffer CPU eșuat la încărcare (1.747.103.744 octeți). `LoadWeightsFailedException`, exit 1, runner fără model încărcat. | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/cpu-4b-pressure.log) |
| Qwen3.5-4B | CUDA, limită commit 768 MiB, context cerut 131.072 | Încărcarea ponderilor a eșuat înainte de crearea contextului, exit 1. | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-gpu-pressure.log) |
| Qwen3.5-4B | CUDA, limită commit 4 GiB, context 131.072 | Încărcarea ponderilor a reușit. Alocarea KV de 4.096 MiB a primit CUDA OOM; procesul izolat a terminat cu `0xC0000005` (3221225477), fără recuperare în același proces. | [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-4b-vram-pressure.log) |

Pe CUDA, eșecul real al alocării a fost înregistrat explicit prin `cudaMalloc failed: out of memory` la crearea cache-ului KV, după ce ponderile erau deja încărcate. Runtime-ul ghidat de acest harness nu a avut o recuperare gestionată în proces pentru contextul respectiv. Testele au fost izolate și nu au oprit aplicația principală. Fallback-ul CPU verificat anterior rămâne distinct de o eroare CUDA survenită după încărcare. La **8.192** nu au apărut aceste erori în probele normale.

## Decizie și dovezi

**`PASS WITH WARNINGS` la contextul curent și în profilul izolat.** Păstrez această limită de verdict deoarece am demonstrat încărcarea, inferența repetată, anularea în decodare cu reluare, un răspuns valid față de schema v2 și rezultate ancorate de generator pe eșantioanele de lecție. Pierderea ferestrelor, capitolul gol, JSON-ul trunchiat sau neconform, latența de prefill și eroarea fatală la contextul supradimensionat rămân probleme măsurate. Automatizarea trebuie să trateze aceste situații explicit înainte ca modelul să fie folosit drept implicit. Păstrarea Qwen2.5 ca referință și fallback este compatibilă cu acest verdict.

- Am rulat `dotnet build FullProbe.csproj --nologo --no-restore` după restore din cache. Suitele suplimentare au fost compilate cu `dotnet build GpuProbe.csproj --nologo --source "$env:USERPROFILE\.nuget\packages" -p:NuGetAudit=false` și comanda echivalentă pentru `VramProbe.csproj`. Toate cele trei build-uri finale izolate au exit 0. [Build principal](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/harness-build.log) · [Build suplimentar](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/gpu-probe-build.log) · [Build presiune VRAM](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/vram-probe-build.log)
- Am executat `python -u run-validation.py`, `python -u run-supplement.py` și `python -u run-vram-pressure.py`. Scripturile pornesc procese .NET separate cu argumentele `<profil> <id model> <cpu|gpu> <suită>` și consemnează exit code-ul fiecărei probe. Sunt **26 de procese cu rezultate consemnate**, dintre care 6 teste de presiune cu exit nenul. O probă care ajunge la final cu exit 0 poate conține un răspuns neconform sau un eșec de lecție capturat; verdictul folosește evenimentele, nu doar codul de ieșire. [Agregat și toate măsurătorile](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/validation-metrics.json) · [Harness principal](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/Program.cs) · [Orchestrare](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/run-validation.py) · [Toate logurile și eșantioanele](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210)
- SHA-256 a rămas identic pentru ambele GGUF după validare. Modelul implicit, implementarea, runtime-ul și dependențele NuGet ale aplicației au rămas intacte. Verificarea nu a inclus UI, joburi prin HTTP sau server real, evaluare lingvistică extinsă, ori o rulare lungă pe toate scenariile posibile. [SHA-256 după probe](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-02-Full-20261210/final-model-sha256.json)

Checkpoint-ul a fost acceptat explicit de utilizator la 11 decembrie 2026 cu verdictul `PASS WITH WARNINGS`, pentru contextul de 8.192. Qwen2.5-3B rămâne modelul implicit, iar Qwen3.5-4B rămâne candidatul experimental din profilul izolat. Limitările deschise sunt urmărite în [raportul AS-03](ai-studio/AS-03_CONTRACTS.md). Validarea s-a oprit înainte de integrare, commit sau push.
