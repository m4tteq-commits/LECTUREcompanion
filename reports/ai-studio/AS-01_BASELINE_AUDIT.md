# AS-01 — Audit baseline și arhitectură existentă

Data auditului: 9 decembrie 2026, Europe/Bucharest.

**Rezultat:** build Windows reușit, 216 avertismente și 0 erori. VSTest a raportat 123 cazuri trecute, dintre care unul este cazul ZimaOS opt-in care a ieșit fără să contacteze serverul. Identitatea Git a folderului local rămâne necunoscută. Singura livrare în proiect este acest raport.

## 1. Identitatea surselor și limitele auditului

- Folder auditat: `C:/Users/matte/Pictures/LECTUREcompanion-main/LECTUREcompanion-main`. Folderul și directoarele părinte verificate nu au metadate Git. Cu `GIT_OPTIONAL_LOCKS=0`, `git status --short --branch`, `git rev-parse HEAD`, `git log -1 --format='%H %aI %cI %s'` și `git remote -v` au returnat fiecare **128**, cu mesajul `not a git repository`. Branch-ul, HEAD-ul, data commit-ului local, remote-ul și distincția între modificări locale și commit-uri ulterioare sunt **necunoscute**. Absența metadatelor este o limitare preexistentă a folderului.
- Referința pachetului este `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`, „Include remaining accepted 0.8.0 project files”, 6 decembrie 2026, 17:27:29 UTC. Am consultat arborele public GitHub pentru acest commit și am comparat bloburile cu `git hash-object --path=<cale> -- <fișier>`. Domeniu: `windows/`, extensii `.cs`, `.xaml`, `.csproj`, `.slnx`, cu `bin/obj` excluse. Rezultat: 104 identice, 49 diferite sau suplimentare, 0 lipsă. Proba măsoară diferențele de conținut față de referință, fără a reconstitui istoricul local. [Commit-ul public de referință](https://github.com/m4tteq-commits/LECTUREcompanion/commit/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959)
- Diferențe relevante verificate: migrarea `20261208121643_SemanticRagEmbeddings` și `RoomAudioEnhancer.cs` sunt suplimentare. `RagIndexService.cs`, `RagText.cs`, `Program.cs`, `LlamaRunner.cs`, `LessonGenerator.cs`, `LessonPrompt.cs`, `ModelCatalog.cs`, `ModelManager.cs`, `LocalAiEngineHost.cs`, `LocalAiClient.cs`, `LocalAiWorkflow.cs`, `PdfExportService.cs`, `PdfExportModels.cs` și fișierele detaliului de lecție diferă de referință.
- Build-ul și testele au rulat dintr-o copie temporară integrală a surselor Windows, fără artefactele `bin`, `obj`, `.vs` și `TestResults` preexistente. Am verificat prin SHA-256 154 de fișiere de cod, soluție și configurație Windows (`.cs/.xaml/.csproj/.slnx/.props/.targets`) între sursă și copia de build, cu zero diferențe. Testele au folosit date sintetice și baze temporare. Nu s-au modificat surse, baze de date ale aplicației, setări, modele, branch-uri sau commit-uri.

Terminologie folosită mai jos: **Confirmat prin cod** desemnează traseul urmărit static. **Confirmat prin test** desemnează acoperirea din suita executată aici. **Istoric** desemnează dovezi din fazele anterioare. **Ipoteză** desemnează un aspect de verificat. **Necunoscut** desemnează un rezultat fără probă în acest audit.

## 2. Soluție și dependențe reale

`windows/LectureCompanion.slnx` include cinci proiecte de produs, un proiect de teste și două unelte. `Core` deține contractele wire și tipurile de domeniu. `Data` deține entitățile, maparea EF Core, SQLite și migrațiile. `LocalAI` este executabilul ASP.NET Core care deține inferența, catalogul, schedulerul și coada locală. `Services` deține clientul/host-ul LocalAI, orchestrarea Windows, extragerea, căutarea RAG, persistența lecției și exportul. `App` deține UI-ul WinUI, playerul și integrarea. `Tests` rulează baseline-ul xUnit. `Phase7Bench` și `Phase7Acceptance` sunt unelte construite de soluție, fără executare hardware în AS-01.

| Componentă | Versiune verificată | Evidență |
| --- | --- | --- |
| SDK .NET x64 / MSBuild | 10.0.404 / 18.9.15 | `dotnet --info`; fără `global.json` sau workload instalat |
| Runtime Windows de test | Windows 10.0.26300, RID `win-x64`, .NET host și ASP.NET Core 10.0.15 | `dotnet --info`; App țintește `net10.0-windows10.0.26100.0`, build implicit `win-x64`; celelalte proiecte de produs țintesc `net10.0` |
| Windows App SDK / Windows SDK BuildTools | 2.7.0 / 10.0.28000.3231 | App `.csproj` și `project.assets.json` restaurat |
| LLamaSharp și backends CPU, CUDA12 Windows | 0.30.0 pentru toate trei | LocalAI `.csproj`, assets restaurate și cache NuGet |
| llama.cpp | `c0c7e147e7efa6c5858754b47259ba4880f8a906` indicat în release notes din `llamasharp.nuspec` | Metadate pachet LLamaSharp 0.30.0. Backend-ul efectiv la încărcarea unui model nu a fost măsurat în AS-01 |
| Whisper.net și runtimes direct declarate CPU / CUDA Windows | 1.9.1 | LocalAI `.csproj` și assets restaurate |
| EF Core SQLite / Microsoft.Data.Sqlite | 10.0.15 / 10.0.15 | Data și LocalAI `.csproj`, assets restaurate |
| QuestPDF / PdfPig | 2025.12.4 / 0.1.16 | Services `.csproj`, assets restaurate; PdfPig apare și în Tests |
| ONNX Runtime / NAudio / CommunityToolkit.Mvvm | 1.32.0 / 2.4.0 / 8.4.2 | Services, LocalAI, App și assets restaurate. ONNX este utilizat de `SileroVadDetector` |
| Test SDK / xUnit / runner / PDFtoImage | 18.12.0 / 2.9.3 / 3.1.5 / 5.4.0 | Tests `.csproj`; suitei i-a fost aplicat build-ul proaspăt al soluției |

Nu a fost găsit `Directory.Packages.props` în arborele de surse. Versiunile sunt declarate în proiectele individuale. Cache-ul conține și QuestPDF 2025.7.0 și alte versiuni PdfPig, însă rezolvarea build-ului din acest audit este cea din tabel.

## 3. Fluxul existent

```mermaid
flowchart LR
    A["Android / ZimaOS / import local"] --> W["Bibliotecă Windows și fișiere locale"]
    W --> T["Transcriere locală și segmente în SQLite"]
    T --> U["Detaliu lecție • Lecție AI"]
    U --> C["LocalAiWorkflow și LocalAiClient"]
    C --> E["LocalAI pe loopback • job de lecție"]
    E --> Q["AiJobStore / AiJobWorker / ModelScheduler"]
    Q --> L["LessonGenerator / LessonPrompt / LlamaRunner"]
    L --> Q
    Q --> C
    C --> S["TranscriptService • document v1 și versiuni de secțiune"]
    S --> U
    S --> P["PdfExportService • PDF local și istoric"]
    W --> R["DocumentTextExtractor / RagIndexService"]
    T --> R
    S --> R
    R --> H["Căutare / chat cu citări"]
```

## 4. Inventar și răspunsuri tehnice

### Existent

**LocalAI, coadă și scheduler — confirmat prin cod și testele de lifecycle.** `LectureCompanion.LocalAI/Program.cs` înregistrează singleton-urile și workerul, expune `/v1/jobs/lesson`, starea, rezultatul, pauza, anularea, reluarea și retry. Kestrel ascultă pe IPv4 loopback; middleware-ul respinge adresele non-loopback, iar endpointurile, cu excepția GET health, cer `X-Engine-Key`. `EngineKey.cs` protejează cheia prin DPAPI. `AiContract.DefaultPort` este 8765, dar `LectureCompanion.Services/LocalAiEngineHost.cs` pornește procesul gestionat cu `--port 0` și află portul din endpointul publicat local. `LocalAiClient.cs` este clientul autentificat. `Jobs/AiJobStore.cs` păstrează într-un SQLite separat payloadul, rezultatul, checkpointul și starea; claim-ul tranzacțional alege cel mai vechi job eligibil. `Jobs/AiJobWorker.cs` execută joburile și gestionează tranzițiile și anularea. `ModelScheduler.cs` este un semafor cu o singură permisiune, comun workerului, chatului, ASR vocal și endpointului de embeddings. `LlamaRunner` are și un lock intern pentru resursele sale. Probe executate: pauză/relansare cu checkpoint, retry, serializarea schedulerului și lansare/health/shutdown LocalAI cu rădăcină temporară.

**Model și compute — confirmat prin cod și inventar read-only.** `Models/ModelCatalog.cs` listează Qwen2.5 Instruct GGUF Q4_K_M la 3B, 7B și 14B, cu profilurile Eficient, Echilibrat și Calitate. La lecție, `LectureDetailViewModel.LoadAiOptionsAsync` prioritizează modelul instalat din `GenerationModelId`, apoi sortează după mărime; `LectureDetailPage.xaml.cs` preselectează primul element. Preferința din fișierul local implicit este goală sau absentă, deci alegerea inițială pentru modelele observate este **3B**. Profilul Echilibrat din catalog recomandă 7B, iar chatul are fallback propriu către 3B în `ChatService.DefaultModelId`. În rădăcina implicită LocalAI există manifest și 1/2/3 fișiere GGUF pentru 3B/7B/14B; integritatea ponderilor, configurația unui proces activ și încărcarea nativă nu au fost măsurate.

- `Llm/LlamaRunner.cs` folosește 8.192 tokeni context implicit, 4.096 la ID-uri cu `14b`, batch 128 și minimum două thread-uri. CPU cere zero straturi, GPU explicit cere 999, hibridul limitează cererea la 1–200. Auto folosește 0 cu sub 2.400 MiB liberi sau fără CUDA; pentru 3B cere 24 sau 99 peste 3.500 MiB; pentru 7B cere 8/16/24 peste 3.600/4.400/5.200 MiB; 14B revine la 0 în euristica Auto. `LoadAsync` reîncearcă pe CPU la eșec GPU în modul Auto; modurile manuale au validări explicite. `LessonGenerator` eliberează runnerul în `finally`.
- **Confirmat static în upstream:** tabela arhitecturilor din revizia declarată include `qwen2`, `qwen3`, `qwen35` și `gemma3`. Această listă confirmă recunoașterea upstream a ID-urilor. Compatibilitatea unui GGUF concret cu DLL-urile Windows, tokenizerul, template-ul și EOS/stop rămâne **necunoscută**. Runnerul aplică ChatML pentru modelele de catalog și încearcă `LLamaTemplate` din GGUF pentru importuri `local-*`; stop-urile configurate sunt `<|im_end|>` și `<|endoftext|>`. Qwen3.5-4B este absent din catalogul auditat și rămâne candidat. [Tabela arhitecturilor la revizia declarată](https://github.com/ggml-org/llama.cpp/blob/c0c7e147e7efa6c5858754b47259ba4880f8a906/src/llama-arch.cpp)

### Parțial

**Generare, JSON și proveniență.** `Core/Domain/AiContracts.cs` definește contractul runtime v1 și DTO-urile `AiLessonRequest`, `AiLessonResult`, `AiLessonDocument`. Cererea lecției transportă segmente de transcriere cu ID și timestamp, nivel, stil, limbă, model și cheie opțională de regenerare. `LocalAiWorkflow.cs` pornește/polează jobul, importă rezultatul și declanșează reindexarea. `Llm/LessonPrompt.cs` construiește prompturile; `Llm/LessonGenerator.cs` încearcă un singur prompt în buget și trece la ferestre de aproximativ 5.200 caractere, checkpoint-uri și sinteză când e nevoie. Folosește aliasuri pentru segmente, elimină referințe nevalide și separă exemplele AI și elementele de verificat. `Llm/JsonGrammar.cs` impune un obiect JSON generic prin GBNF în samplerul LLamaSharp; generatorul parsează, poate cere o reparare și normalizează structura și referințele. Plafonul de tokeni poate întrerupe obiectul, iar gramatica generică nu impune schema v2, câmpurile obligatorii sau validitatea semantică a citărilor. Rezumatele, obiectivele și concluziile v1 sunt liste de stringuri, fără referințe per afirmație. Confirmat prin cod; calitatea unei generări reale pe modele nu a fost testată aici.

**Persistență v1 și regenerare — confirmat prin cod și test.** `Data/Entities/Entities.cs`, `Data/LectureCompanionDbContext.cs` și migrarea `20261124195603_Phase5LocalAi.cs` definesc `ai_lesson_generations`, cu FK obligatorie spre transcriere, plus lecție, job, model, prompt version, nivel/stil, stare și metrici. `Services/TranscriptService.cs` scrie `AiLessonDocument` în coloana TEXT `document_json` folosind `AiTranscriptJson.Options` (Web/camelCase, compact, omite null). Citirea veche deserialează direct același DTO; o eroare JSON produce document null. `PromptVersion` identifică promptul; nu există discriminator de schemă v2 sau snapshot de surse. Regenerarea reutilizează jobul de lecție și înlocuiește doar cheia sau capitolul indicat prin `ApplySectionAsync`; rândul `ai_lesson_section_versions` salvează noul JSON al secțiunii. Testul verifică izolarea schimbării și rândul istoric. Fluxul UI regenerare + reafișare există; editorul liber, restaurarea versiunilor din UI și salvarea unui draft v2 nu au fost identificate.

**RAG și extragere — confirmat prin cod, cu acoperire parțială prin teste.** `Services/RagIndexService.cs` indexează transcrierea și lecția AI finalizate selectate ca cele mai recente, notițele, atașamentele și materialele de studiu. `DocumentTextExtractor.cs` extrage local text PDF pe pagini cu PdfPig, DOCX din paragrafele `word/document.xml`, PPTX pe slide-uri (numărul este transmis în `Page`) și TXT/MD. DOCX, TXT și MD nu au paginare; nu există OCR în extractor. Testele automate acoperă PDF/pagină și TXT; DOCX/PPTX sunt confirmate prin cod.

- `RagDocumentEntity` păstrează ID-ul și tipul sursei, lecția/materia, titlul, hashul, metadate JSON și datele de creare/actualizare. `RagChunkEntity` păstrează ID/document/ordinal, text, secțiune, start/end ms sau pagină/slide, origine, ID-uri segmente ca JSON, vector lexical și dimensiune, vector semantic/model și datele de creare/actualizare. `RagHit` expune metadatele citării și scorurile.
- Există indexare incrementală la nivel de sursă, prin ID determinist de document și hash, cu rescrierea chunk-urilor la schimbare. Testele verifică rebuild idempotent și editarea notiței. `RagText.cs` oferă vector lexical hash-uit de 384 dimensiuni. FTS5, cosine și embeddings GGUF locale opționale se combină în căutare; semantica este versionată cu ID-ul modelului în migrarea `20261208121643_SemanticRagEmbeddings.cs` și testată cu embedding simulat în `Phase7RagChatTests.cs`. ONNX nu este backend-ul acestei căi.
- `RagQuery` filtrează lecție/materie/tipuri de surse; nu are listă de ID-uri selectate. Hashul de upsert nu include ID-urile segmentelor, iar chunk-urile regenerate primesc ID-uri noi. Indexul live nu oferă un snapshot imuabil. Filtrarea și snapshotul trebuie validate înainte de folosirea citărilor v2; includerea automată a lecțiilor AI și materialelor de studiu ar permite citarea conținutului derivat ca sursă primară.

**Referințe în UI — confirmat prin cod.** `Controls/LessonView.xaml.cs` emite eveniment de seek pentru sursele rezolvate în segmente; `LectureDetailPage.xaml.cs` îl leagă de player. Notițele cu timestamp și marcajele au acțiune proprie „Salt”. `AssistantViewModel.OpenCitationAsync` navighează la lecție și timestamp când există; numărul paginii este afișabil, dar handlerul nu deschide poziția paginii/slide-ului sau o notiță după ID. Un atașament se poate deschide separat din tabul Atașamente, prin aplicația asociată. Aceste legături WinUI au fost urmărite în cod fără test UI interactiv în AS-01.

**PDF — confirmat prin cod și test.** `Services/PdfExportService.cs` generează offline din ultima lecție AI salvată și, opțional, din transcriere și materiale de studiu. Suportă A4, copertă, cuprins cu legături și pagini, antet/subsol, Noto Sans, rezumat, obiective, capitole, puncte-cheie, definiții, formule textuale, unități, exemple cu origine, concluzii, glosar, secțiuni de verificat, transcriere, flashcards și quiz. `PdfExportModels.cs` definește cele trei șabloane și selecția secțiunilor. `PdfMarkdown.cs` interpretează linii de text, titluri 1–3 și liste cu buline; numerotarea listei este convertită în buline și marcajul inline uzual este eliminat. Nu s-au identificat interpretare Markdown pentru tabele, imagini, cod, linkuri de document sau layout generic pentru diagrame, formule matematice ori alte blocuri v2. Citările existente folosesc segmente/timestamp; PDF-ul poate trimite intern la transcriere când secțiunea este inclusă.

- Rendererul verifică fișierul temporar cu PdfPig, îl mută la destinație și salvează în `pdf_exports` ID lecție/generare, șablon, fișier și cale locală, mărime, SHA-256, pagini, opțiuni JSON și dată. Maparea este în `Entities.cs`, `LectureCompanionDbContext.cs` și `20261128225444_Phase6StudyMaterialsAndPdf.cs`. `20261206161757_Phase8StudyMaterialSync.cs` este migrarea istorică de sincronizare a materialelor și face parte din baseline-ul de păstrat.
- `LectureDetailPage.PreviewPdf_Click` generează în directorul temporar și deschide aplicația asociată. Folosește același `ExportAsync`, deci apare și în istoric. Previziualizarea este existentă ca flux extern; previzualizarea integrată și exportul dintr-o revizie v2 explicit selectată sunt lipsă. Testele validează PDF scurt/lung, diacritice, cuprins, surse și opțiunile de includere a transcrierii.

### Lipsă în sursele Windows inspectate

- Workstream AI Studio v2 integrat, profilul `study_guide_v2` executabil, validarea și citirea versionată a contractului wire v2. Schema furnizată există în `docs/ai-studio/schemas/`.
- Selecție per sursă cu snapshot persistent și mapare stabilă a referințelor la transcript/pagină/slide/notiță pentru conținutul editabil. Fluxul actual de lecție impune transcriere.
- Editor de suport complet, export din revizie explicită și randarea blocurilor tipizate v2 pentru diagrame și tabele. Exportul, coada, inferența, catalogul, indexul și regenerarea de secțiune sunt deja implementări de reutilizat.

## 5. Baseline executat și dovezi reutilizabile

| Comandă executată | Exit code | Rezultat |
| --- | --- | --- |
| `dotnet --info` | 0 | SDK, runtime și RID verificate |
| `dotnet --list-sdks` | 0 | 10.0.404 |
| `dotnet --list-runtimes` | 0 | ASP.NET Core 10.0.9/10.0.15; .NET Core și Windows Desktop pe 8/9/10, cu ultima instalare 10.0.15 |
| `robocopy <proiect>/windows <temporar>/windows /E /XD bin obj .vs TestResults /R:0 /W:0 /NFL /NDL /NJH /NJS /NP` | 1 | Cod robocopy pentru fișiere copiate |
| `dotnet build windows/LectureCompanion.slnx --nologo` | 0 | Debug, 8 proiecte, 216 avertismente și 0 erori, 2 min 34,45 s |
| `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo` | 0 | 123 trecute, 0 eșuate, 0 declarate skipped de VSTest, durată teste 17 s |

Build-ul a restaurat pachetele pe copia temporară. Avertismentele de baseline includ `MVVMTK0045` (WinRT/AOT), `CA1416` (API Windows), `CS9113`, `CS9124` și `CS0067`. **Eșec preexistent:** nu s-a observat un eșec de build sau test; probele Git au eșuat preexistent din cauza lipsei metadatelor. **Neexecutat:** serverul real ZimaOS, GPU/CPU inference pe ponderi reale, dispozitive audio fizice, UI interactiv, instalator și rularea pe ARM64. În shell-ul de test, `LC_SERVER`, `LC_PAIRING_CODE` și `LC_PHASE6_OUT` au fost eliminate doar din mediu. Cazul `SyncApiIntegrationTests.Real_zimaos_pull_imports_android_audio_and_notes` se întoarce înainte de accesul la server în această configurație; VSTest îl numără ca trecut.

- `Phase5LocalAiTests.cs` oferă fixture-uri pentru catalog/import, job store, transcrieri și regenerare izolată de secțiune. `Phase7VoiceTests.cs` oferă probe pentru scheduler și lifecycle LocalAI fără dispozitive reale.
- `Phase6PdfTests.cs` și `Phase6StudyTests.cs` servesc ca regresii pentru PDF clasic și funcțiile Quiz/Flashcards. `reports/PHASE_06_REPORT.md` și `reports/phase6/` păstrează rezultate și capturi istorice.
- `Phase7RagChatTests.cs` și `Phase7RagEvidenceTests.cs` oferă fixture-uri pentru index, filtrare, pagini/timestamps, diacritice și refuz fără dovezi. `reports/PHASE_07_REPORT.md` și `reports/phase7/acceptance/` păstrează evaluarea istorică RAG și navigarea la timestamp.
- `reports/PHASE_05_REPORT.md`, `reports/PHASE_08_FINAL_ACCEPTANCE.md` și `reports/phase8/final/llm-*.txt` oferă puncte de comparație istorice pentru runtime și CPU/CUDA. Faza 7 consemnează CPU-only în probele ei; Faza 8 confirmă CUDA cu log nativ și VRAM, inclusiv un caz cu etichetă runtime divergentă. Aceste rapoarte nu stabilesc backend-ul folosit azi.

## 6. Contradicții și riscuri

| Constatare | Consecință / probă de clarificare |
| --- | --- |
| Contextul AS-00 descrie 8765; host-ul aplicației cere port dinamic pe loopback | Păstrarea clientului și a descoperirii endpointului. Dovadă: `AiContract`, `Program.cs`, `LocalAiEngineHost` |
| QuestPDF 2025.12.4 rezolvat; ADR-0009 propune 2026.9.2 / Community 3.0; raportul Fazei 6 citează 2025.7.0 | `PdfExportService` setează `LicenseType.Community`. `questpdf.nuspec` pentru 2025.12.4 cere acceptare și include `PackageLicense.md`, care descrie opțiunea Community MIT și nivelurile plătite. `docs/PDF_EXPORT.md` spune că licența a fost acceptată, iar ADR-ul rămâne „Propus”. Nu am găsit `THIRD_PARTY_NOTICES.md` sau notice QuestPDF în UI-ul sursă verificat. Acceptarea formală, acoperirea distribuției și notice-urile din installer sunt **necunoscute**; reconcilierea cu pachetul exact rămâne pentru etapa PDF/release |
| ADR-0009 descrie export din editor și export versionat; preview-ul curent folosește ultimul document v1 și scrie istoric | Un export reproductibil trebuie să identifice exact revizia/snapshotul; preview integrat este separat de generarea temporară actuală |
| RAG istoric descris drept lexical, însă sursele curente includ embeddings GGUF opționale | Confirmarea modelului folosit și separarea surselor primare de materialele derivate sunt necesare pentru evaluarea v2 |
| Mesajele de excepție sunt logate de `AiJobWorker`, `LessonGenerator` și `LlamaRunner` în unele căi | **Ipoteză:** o excepție poate introduce o cale locală sau alt detaliu privat. Verificarea sanitizării și a logurilor pe fixture-uri face parte din acceptanța v2. Payloadul și rezultatul se păstrează local în SQLite |
| Heuristica GPU/context și template-ul sunt dependente de ID, iar forma JSON este controlată doar generic | AS-02 trebuie să verifice încărcarea reală și EOS/template/GBNF. AS-03 trebuie să păstreze un contract validat, independent de model |

## 7. Punct de integrare și fișiere de extins

**Integrare recomandată:** detaliul lecției, `LectureDetailPage.xaml`, în `DetailTabs`, la tabul „Lecție AI” și în coordonare cu tabul „PDF”. `LectureDetailPage.xaml.cs` leagă acțiunile, navigarea la surse și playerul. `LectureDetailViewModel.cs` deține `LectureId`, modelele instalate și starea jobului. `LessonView` este suprafața existentă de afișare și regenerare. Verdictul de integrare vine din traseul codului, fără modificare UI în audit.

Căile din tabel sunt relative la `windows/src/`. Sunt punctele de extensie existente anticipate; contractul final și noile fișiere vor fi stabilite la checkpoint-ul fazei responsabile.

| Fază | Fișiere existente de extins | Scop |
| --- | --- | --- |
| AS-03 | `LectureCompanion.Core/Domain/AiContracts.cs`, `LectureCompanion.Data/Entities/Entities.cs`, `LectureCompanion.Data/LectureCompanionDbContext.cs`, `LectureCompanion.Services/TranscriptService.cs` | Contract v2 în paralel cu v1, citire explicită după versiune și persistență aditivă; păstrarea migrațiilor publicate |
| AS-04 | `LectureCompanion.Services/DocumentTextExtractor.cs`, `LectureCompanion.Services/RagIndexService.cs`, `LectureCompanion.Services/RagText.cs`, `LectureCompanion.Services/LocalAiWorkflow.cs` | Extragere, filtrare și referințe stabile pentru sursele selectate, cu snapshot și separarea conținutului derivat |
| AS-05 | `LectureCompanion.LocalAI/Program.cs`, `LectureCompanion.LocalAI/Jobs/AiJobWorker.cs`, `LectureCompanion.LocalAI/Llm/LessonGenerator.cs`, `LectureCompanion.LocalAI/Llm/LessonPrompt.cs`, `LectureCompanion.LocalAI/Llm/JsonGrammar.cs`, `LectureCompanion.Services/LocalAiClient.cs`, `LectureCompanion.Services/LocalAiWorkflow.cs` | Traseu versionat de job și generare pe ferestre cu verificare/citare v2. Refolosirea `Jobs/AiJobStore.cs`, `ModelScheduler.cs` și `Llm/LlamaRunner.cs` ca infrastructură |
| AS-06 | `LectureCompanion.Services/PdfExportService.cs`, `LectureCompanion.Services/PdfExportModels.cs`, `LectureCompanion.Services/PdfTheme.cs` | Randare din versiunea validată, blocuri tipizate și opțiuni. `PdfMarkdown.cs` rămâne parserul traseului v1 |
| AS-07 | `LectureCompanion.App/Pages/LectureDetailPage.xaml`, `LectureCompanion.App/Pages/LectureDetailPage.xaml.cs`, `LectureCompanion.App/ViewModels/LectureDetailViewModel.cs`, `LectureCompanion.App/Controls/LessonView.xaml.cs` | Selecție surse, generare, editare/validare, preview, export și navigare la surse |

`LectureCompanion.LocalAI/Models/ModelCatalog.cs`, `Models/ModelManager.cs` și `Llm/LlamaRunner.cs` sunt puncte condiționale de extensie doar după decizia AS-02. Nu este necesară o a doua coadă, un al doilea scheduler, un index separat sau un al doilea serviciu PDF. Android și serverul ZimaOS nu sunt puncte de integrare ale generatorului Windows. Regresiile se pot adăuga în fixture-urile enumerate în secțiunea 5.

## 8. Ordine și checkpoint

Ordinea recomandată de pachet rămâne AS-02 runtime, AS-03 contracte, AS-04 proveniență, AS-05 generare, AS-06 PDF, AS-07 WinUI, AS-08 acceptanță și AS-09 predare. AS-02 nu a fost început.

1. **Identitatea checkout-ului.** Care este checkout-ul Git autoritativ pentru implementare și unde trebuie conservate diferențele din folderul auditat? Este necesar înainte de a declara un HEAD de lucru sau de a planifica commit-uri. Auditul static și baseline-ul folderului sunt utilizabile independent.
2. **Poarta AS-02.** Poate runtime-ul instalat să încarce și să genereze corect din modelul candidat, dacă acesta este aprobat, păstrând modelul Qwen2.5 funcțional? Rămân de măsurat backend-ul real pe CPU/CUDA, româna, JSON/GBNF, template/EOS, anularea și unload-ul, plus proveniența și licența GGUF-ului exact. Niciun model nu a fost descărcat și nicio greutate nu a fost încărcată în AS-01. Lipsa candidatului nu blochează verificarea modelului de bază după autorizarea fazei.
3. **Porți ulterioare.** În AS-03/04 trebuie decisă reprezentarea unei lecții fără transcriere și a reviziilor/citărilor stabile peste reindexare. În AS-06/08 trebuie reconciliate versiunea QuestPDF, licența și notice-urile pachetului de distribuție. Aceste decizii nu blochează testarea runtime-ului.
