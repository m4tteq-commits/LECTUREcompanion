# Lecture Companion — AI Studio: Suport de curs complet

**Tip:** specificație tehnică de implementare pentru agentul de programare  
**Revizie:** 1.0 · **Data:** 9 decembrie 2026  
**Profil implicit:** `study_guide_v2` · limba `ro-RO`  
**Opțiuni cerute:** exemple practice `true` · scheme/diagrame `true` · referințe la surse `true` · exerciții `false`

---

## 1. Obiectiv

Implementarea unui flux **AI Studio → Suport de curs complet → Preview/Editare → PDF**. Utilizatorul selectează înregistrarea, transcrierea și materialele de curs, iar aplicația produce un document didactic de tip suport universitar, nu doar un rezumat.

Documentul trebuie să includă, când există dovezi în materialele selectate:

- copertă, cuprins și structură logică pe capitole/subcapitole;
- rezumat executiv și obiective de învățare;
- explicații dezvoltate, concepte-cheie și definiții;
- formule cu variabile și unități explicate;
- exemple practice — separat marcate ca „Din curs” sau „Exemplu generat de AI”;
- scheme și diagrame generate din grafuri structurate, randate offline ca SVG;
- tabele cu comparații, parametri și valori preluate din surse;
- citări verificabile către timestamp-ul transcrierii sau pagina documentului;
- concluzii, glosar și o secțiune „De verificat” pentru informații incerte.

**Nu se generează:** exerciții, probleme de examen, quiz-uri sau flashcards pentru acest profil. Nu se include automat transcrierea integrală în PDF.

**Regula fundamentală:** modelul AI generează conținut structurat; codul .NET validează, normalizează și atribuie sursele; QuestPDF doar randează documentul. Modelul nu generează direct HTML/PDF și nu inventează ID-uri, pagini sau timestamp-uri.

## 2. Starea existentă și ce trebuie reutilizat

Specificația este adaptată la structura repository-ului `m4tteq-commits/LECTUREcompanion`, inspectat la commit-ul `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Agentul trebuie să verifice HEAD-ul actual înainte de modificare și să reconcilieze diferențele.

### 2.1 Deja implementat — nu se rescrie

| Componentă | Stare identificată | Acțiune |
|---|---|---|
| `LectureCompanion.LocalAI` | ASP.NET Core separat, `127.0.0.1:8765`, header `X-Engine-Key`, DPAPI, loopback-only | Se păstrează |
| `AiJobStore` / `AiJobWorker` | coadă persistentă, joburi, progres, pause/resume/cancel/retry și checkpoint | Se extinde pentru etapele suportului de curs |
| `ModelScheduler` | serializează sarcinile grele pentru a evita concurența ASR/LLM pe 6 GB VRAM | Se păstrează; un singur LLM încărcat |
| `LessonGenerator` | generare JSON, map-reduce pentru transcrieri lungi, checkpoint per fereastră, regenerare de secțiune | Se extinde; nu se creează un al doilea generator paralel |
| `LessonPrompt` / `JsonGrammar` | prompt versionat și gramatică GBNF generică pentru obiect JSON | Se adaugă schema v2 și validare reală JSON Schema |
| `RagIndexService` | SQLite `rag_documents`, `rag_chunks`, FTS5, BM25 + cosine + RRF; embedding hashed 384-d ca fallback | Se reutilizează pentru recuperarea surselor |
| `PdfExportService` | QuestPDF, A4, copertă, cuprins, Noto Sans, `.part`, PdfPig, SHA-256 și istoric | Se extinde rendererul existent |
| `PdfTemplates.StudyGuide` | există deja ca șablon `study_guide` | Se îmbogățește, nu se dublează |

### 2.2 Limitări confirmate în implementarea existentă

- `AiLessonDocument` v1 are capitole în `ContentMd`, definiții, formule, exemple și `SourceSegmentIds`, dar modelul de date nu exprimă încă blocuri complexe de tabel/diagramă.
- `PdfMarkdown.Parse` înțelege în principal titluri, liste și text simplificat; nu este un renderer Markdown complet.
- documentația PDF existentă menționează că imaginile/tabelele arbitrare nu sunt încă incluse, iar formulele sunt redate textual, nu ca matematică LaTeX.
- RAG-ul are referințe la pagini/timestamp-uri în chunk-uri, dar generatorul de lecții curent folosește în principal aliasuri pentru segmentele transcrierii.
- `JsonGrammar.Gbnf` asigură forma sintactică de obiect JSON, nu faptul că obiectul respectă toate câmpurile, tipurile și limitele unui contract.

### 2.3 Fișiere relevante existente

- `windows/src/LectureCompanion.LocalAI/Llm/LessonGenerator.cs`
- `windows/src/LectureCompanion.LocalAI/Llm/LessonPrompt.cs`
- `windows/src/LectureCompanion.LocalAI/Llm/JsonGrammar.cs`
- `windows/src/LectureCompanion.LocalAI/Llm/LlamaRunner.cs`
- `windows/src/LectureCompanion.Core/Domain/AiContracts.cs`
- `windows/src/LectureCompanion.Services/LocalAiWorkflow.cs`
- `windows/src/LectureCompanion.Services/LocalAiClient.cs`
- `windows/src/LectureCompanion.Services/PdfExportService.cs`
- `windows/src/LectureCompanion.Services/PdfExportModels.cs`
- `windows/src/LectureCompanion.Services/PdfMarkdown.cs`
- `docs/LOCAL_AI_ENGINE.md`, `docs/RAG_AND_SEARCH.md`, `docs/PDF_EXPORT.md`

---

## 3. Cerințe funcționale

### 3.1 Configurația presetului

```json
{
  "profile": "study_guide_v2",
  "language": "ro-RO",
  "detailLevel": "deep",
  "includePracticalExamples": true,
  "includeDiagrams": true,
  "includeTables": true,
  "includeSourceReferences": true,
  "includeExercises": false,
  "includeQuiz": false,
  "includeFlashcards": false,
  "includeFullTranscript": false,
  "sourceScope": "selected_lecture_sources"
}
```

`includeExercises=false` este o regulă de produs, nu doar o opțiune de UI: generatorul nu cere și nu persistă exerciții pentru acest preset. Opțiunile quiz/flashcards rămân dezactivate și nu sunt incluse în PDF.

### 3.2 Surse acceptate

Ordinea implicită a surselor:

1. transcrierea curentă, preferând versiunea editată de utilizator dacă există;
2. PDF-uri și prezentări atașate explicit lecției;
3. notițe și bookmarks ale lecției;
4. opțional, materiale din aceeași materie, numai dacă utilizatorul activează explicit „Folosește și materialele materiei”.

Nu se interoghează internetul și nu se introduc cunoștințe externe în modul implicit. Dacă materialele nu conțin o explicație suficientă, modelul poate adăuga o clarificare didactică numai cu `origin="ai"`, fără să o atribuie profesorului. Dacă o afirmație necesită o sursă factuală și nu există suport, se mută în `uncertain`.

### 3.3 Proveniență și citări

Fiecare bloc factual (`paragraph`, item de listă, definiție, formulă, exemplu, rând de tabel sau diagramă) trebuie să aibă referințe la una sau mai multe surse valide atunci când este etichetat `origin="course"`.

Aliasuri trimise modelului:

- `S1..Sn` — segmente de transcriere;
- `P1..Pn` — pagini/fragmente din PDF sau prezentări;
- `N1..Nn` — notițe/bookmarks.

Modelul returnează numai aliasurile. Backend-ul le rezolvă într-un registru controlat de aplicație (`SourceReference`). Nu se acceptă de la model `sourceId`, `pageNumber`, `startMs`, `endMs`, căi locale sau URL-uri. Toate aceste valori sunt calculate/copiate din datele originale după generare.

`origin` are numai valorile:

- `course` — element extras/parafrazat din materialul sursă;
- `ai` — explicație sau exemplu didactic creat de model;
- `verify` — element fără suport suficient, trimis în lista „De verificat”.

PDF-ul folosește citări numerotate `[1]`, `[2]` etc. și include la final „Surse și trimiteri”, cu timestamp sau pagină. În UI, clic pe citare deschide transcrierea la timestamp ori PDF-ul la pagina corectă.

### 3.4 Exemple practice

- Se activează implicit `includePracticalExamples=true`.
- Generatorul încearcă să adauge cel puțin un exemplu pentru fiecare capitol principal, când conținutul permite.
- Exemplele existente în curs sunt `origin="course"` și trebuie citate.
- Exemplele inventate ca exercițiu de explicație sunt `origin="ai"`; pot avea citări către conceptul pe care îl ilustrează, dar trebuie etichetate vizibil „Exemplu generat de AI”.
- Valorile numerice noi nu se prezintă ca date măsurate sau ca valori date de profesor. Orice ipoteză numerică se marchează explicit „valoare ipotetică pentru exemplificare”.

### 3.5 Scheme și diagrame

Diagramele se descriu ca structură de graf (noduri + muchii), nu ca PNG desenat de model și nu ca SVG/HTML arbitrar generat de model. Tipuri permise:

`flowchart`, `process`, `cycle`, `concept_map`, `sequence`, `energy_flow`, `block_diagram`.

- maximum 20 noduri și 30 muchii per diagramă;
- fiecare muchie trebuie să indice noduri existente;
- fiecare diagramă are `altText`, titlu, legendă opțională și surse;
- se randează local în SVG prin `DiagramSvgRenderer` cu layout-uri controlate;
- dacă graful este invalid, PDF-ul afișează un placeholder cu `altText`, iar jobul adaugă warning; nu se inserează SVG primit direct de la LLM.

---

## 4. Arhitectura țintă

```mermaid
flowchart TD
  UI[AI Studio / WinUI 3] --> WF[LocalAiWorkflow]
  WF --> SRC[StudyGuideContextBuilder]
  SRC --> DB[(SQLite RAG + transcript + attachments)]
  WF --> API[LocalAI API 127.0.0.1:8765]
  API --> JOB[AiJobStore / AiJobWorker]
  JOB --> SCHED[ModelScheduler]
  SCHED --> PLAN[LessonPlanner]
  PLAN --> MAP[Evidence Map / Map-Reduce]
  MAP --> GEN[Chapter and Block Generation]
  GEN --> VAL[Schema + Provenance + Quality Validation]
  VAL --> DOC[Normalized StudyGuideDocument v2]
  DOC --> STORE[(ai_lesson_generations)]
  DOC --> PREVIEW[Editor / Preview]
  PREVIEW --> PDF[PdfExportService]
  PDF --> Q[QuestPDF + SVG renderers]
  Q --> OUT[PDF A4 + export history]
```

### 4.1 Responsabilități pe proiect

**`LectureCompanion.App` (WinUI 3)**
- pagină/tab `AI Studio` în detaliul lecției;
- alegerea surselor, presetului și opțiunilor;
- progres pe etape, anulare, reluare;
- preview/editare pe capitole și blocuri;
- afișarea chipurilor de citare și a avertismentelor;
- comandă „Exportă PDF”.

**`LectureCompanion.Services`**
- `StudyGuideContextBuilder`: selectează sursele permise și construiește pachetul de dovezi;
- `LocalAiWorkflow`: creează request-ul jobului și transferă segmentele + sursele selectate către engine;
- `LessonDocumentMapper`: convertește wire v2 în modelul canonic cu surse rezolvate;
- `IPdfExportService` existent: exportă documentul salvat, nu cere AI în timpul randării.

**`LectureCompanion.LocalAI`**
- extinde `LessonGenerator`/`LessonPrompt` pentru profilul `study_guide_v2`;
- reutilizează `AiJobWorker`, checkpoint-ul și `ModelScheduler`;
- componente noi: `StudyGuidePlanner`, `StudyGuideQualityValidator`, `DiagramSpecValidator`;
- nu are acces la Internet și nu scrie conținutul cursurilor în loguri.

**`LectureCompanion.Core`**
- contracte noi pentru opțiuni, surse și document v2;
- enum-uri/constante pentru blocuri, proveniență și tipurile de surse;
- fără dependență de QuestPDF sau de implementarea inferenței.

**`LectureCompanion.Services` — PDF**
- `PdfStudyGuideComposer` sau componente echivalente în `PdfExportService`;
- `PdfBlockRenderer`, `DiagramSvgRenderer`, `IFormulaRenderer`;
- compatibilitate cu `AiLessonDocument` v1 pentru exporturile deja salvate.

### 4.2 Flux de request

Păstrează endpoint-ul existent `POST /v1/jobs/lesson` și `AiJobKinds.Lesson`, dacă forma contractului poate fi extinsă compatibil. Adaugă opțiunile noi ca proprietate opțională la request sau ca DTO nou care este mapat intern la jobul `lesson`. Nu schimba semantica request-urilor v1 deja salvate.

Dacă schimbarea contractului nu poate rămâne compatibilă, creează endpoint `POST /v2/jobs/lesson` și menține endpoint-ul v1 pentru documentele vechi. Nu reutiliza `AiJobKinds.Study`, acesta este deja destinat flashcards/quiz.

Toate endpoint-urile rămân pe loopback și păstrează `X-Engine-Key`, DPAPI și middleware-ul care refuză conexiunile non-loopback.

---

## 5. Contractul de date și JSON Schema

### 5.1 Separă wire model de modelul persistent

**Wire model (LLM):** conține `sourceAliases` (`S4`, `P2`, `N1`). Acesta este validat cu schema atașată `AI_STUDIO_STUDY_GUIDE_V2.schema.json`.

**Model persistent (aplicație):** conține `sourceRefs` rezolvate la ID-uri reale, tipul sursei, pagina/timestamp-ul, numele sursei și hash-ul documentului. Nu persistă aliasuri temporare ca referințe finale.

Nu deserializa răspunsul direct în entități EF. Ordinea obligatorie este: parse JSON → JSON Schema validation → deserializare wire DTO → normalizare → rezolvare aliasuri → validare de domeniu → persist.

### 5.2 Structura minimă a documentului persistent

```json
{
  "schemaVersion": 2,
  "promptVersion": "study-guide-v2",
  "title": "Titlul suportului de curs",
  "language": "ro-RO",
  "sourceSnapshotHash": "sha256-hex",
  "executiveSummary": ["Ideea principală..."],
  "learningObjectives": ["La final, studentul poate..."],
  "chapters": [
    {
      "id": "chapter-01",
      "title": "Titlul capitolului",
      "order": 1,
      "blocks": [
        {
          "type": "paragraph",
          "text": "Explicație clară...",
          "origin": "course",
          "sourceRefs": ["source-ref-id"]
        },
        {
          "type": "diagramRef",
          "diagramId": "diagram-01"
        }
      ]
    }
  ],
  "keyPoints": [],
  "definitions": [],
  "formulas": [],
  "examples": [],
  "tables": [],
  "diagrams": [],
  "conclusions": [],
  "glossary": [],
  "uncertain": [],
  "sources": []
}
```

`sourceSnapshotHash` se calculează determinist din ID-urile și hash-urile surselor incluse. Dacă sursele se modifică ulterior, UI-ul marchează documentul ca „generat dintr-o versiune anterioară a materialelor”.

### 5.3 Schema de răspuns a LLM

Fișierul `AI_STUDIO_STUDY_GUIDE_V2.schema.json` conține schema Draft 2020-12 pentru wire model. Cerințe:

- `additionalProperties: false` pentru obiectele principale;
- toate colecțiile cerute sunt obligatorii; când nu există conținut, modelul returnează `[]`;
- limite explicite `maxLength`, `maxItems` și tipuri enum;
- fiecare bloc citabil are `sourceAliases`;
- diagramele sunt grafuri valide, nu markup executabil;
- câmpurile timestamp, page, URL, file path și source IDs reale nu sunt permise în output-ul modelului.

### 5.4 Validare JSON în .NET

1. Păstrează GBNF-ul generic existent ca protecție pentru sintaxa JSON.
2. Adaugă validare de contract prin `JsonSchema.Net` (Draft 2020-12) sau un validator compatibil deja instalat în soluție. La data specificației, NuGet listează `JsonSchema.Net 9.7.1`, compatibil cu .NET 10; pin-uiește versiunea verificată în `Directory.Packages.props` și nu folosi `Version="*"`.
3. După schema validation, aplică verificări de domeniu suplimentare: referințe existente, lungimi, limite de graf, rânduri de tabel, câmpuri obligatorii și consistența provenienței.
4. Permite cel mult o reparație LLM pe JSON invalid. Dacă reparația eșuează, marchează etapa `failed` cu eroare clară; nu persistă document parțial drept complet.

### 5.5 Clase/record-uri recomandate în `LectureCompanion.Core`

```csharp
public sealed record StudyGuideOptions(
    bool IncludePracticalExamples = true,
    bool IncludeDiagrams = true,
    bool IncludeTables = true,
    bool IncludeSourceReferences = true,
    bool IncludeExercises = false,
    string DetailLevel = "deep",
    string SourceScope = "selected_lecture_sources");

public sealed record StudyGuideSourceChunk(
    string Alias,
    string SourceType,       // transcript | pdf_page | slide_page | note
    string SourceId,
    string DisplayName,
    string? PageNumber,
    long? StartMs,
    long? EndMs,
    string ContentHash,
    string Text);

public sealed record SourceReference(
    string Id,
    string SourceType,
    string DisplayName,
    string? PageNumber,
    long? StartMs,
    long? EndMs,
    string ContentHash);
```

Pentru blocurile canonice folosește modele tipizate sau discriminated union prin `Type` + record-uri dedicate. Evită un singur `Dictionary<string, object>` pentru conținutul PDF.

---

## 6. Pipeline AI — pași obligatorii

Jobul trebuie să raporteze progres separat pe fiecare etapă și să salveze checkpoint după unitățile costisitoare.

| Etapă | Nume progres | Operație |
|---|---|---|
| 0 | `validating_sources` | verifică transcriptul, sursele selectate, hash-urile și opțiunile |
| 1 | `building_evidence` | normalizează sursele, creează aliasuri și fragmentele de context |
| 2 | `planning_outline` | propune capitole și ordinea logică; planul este verificat față de surse |
| 3 | `extracting_evidence` | map: extrage idei, definiții, formule, exemple și referințe din ferestre |
| 4 | `generating_chapters` | dezvoltă fiecare capitol folosind doar dovezile relevante recuperate |
| 5 | `generating_examples` | produce exemple practice etichetate `ai` sau păstrează exemplele `course` |
| 6 | `generating_diagrams` | construiește grafuri structurale; fără SVG/HTML generat de LLM |
| 7 | `validating_document` | JSON Schema, proveniență, grafuri, tabele, consistență și duplicări |
| 8 | `saving_document` | normalizează aliasurile, persistă documentul v2 și metricile |
| 9 | `ready_for_preview` | UI poate deschide editorul și permite exportul PDF |

### 6.1 SourceContextBuilder

- Începe cu sursele selectate explicit de utilizator; nu trimite întregul corpus RAG în prompt.
- Pentru fiecare sursă, păstrează metadatele reale: transcript segment ID/timestamp, PDF attachment ID/page, note ID, content hash.
- Folosește `RagIndexService` existent: FTS5/BM25 + cosine + RRF. Nu înlocui pragurile de relevanță ale chat-ului fără un set de evaluare pentru generarea de documente.
- Alege fragmente diferite pentru fiecare subiect/capitol; elimină duplicatele și suprapunerile excesive.
- Înregistrează un `SourceSnapshotHash` și numărul surselor utilizate.
- Dacă există numai transcriere, fluxul trebuie să funcționeze fără atașamente.

### 6.2 Planning și map-reduce

- Nu cere modelului să scrie 15–20 de pagini într-o singură completare.
- Planifică structura înainte de redactare; titlurile trebuie să reflecte subiectele găsite efectiv.
- Refolosește ferestrele, checkpoint-urile și map-reduce din `LessonGenerator`.
- Dimensiunea ferestrelor se calculează din token budget-ul modelului, nu se fixează în caractere fără măsurare.
- Fiecare capitol este generat în una sau mai multe cereri scurte, pe baza dovezilor selectate pentru el.
- Reducerea finală unește capitolele și elimină repetițiile, fără să elimine sursele.
- Nu produce capitole goale doar pentru a umple un număr de pagini.

### 6.3 Promptul de sistem

Promptul `study-guide-v2` trebuie să conțină cel puțin aceste reguli:

1. Scrie în română corectă, cu diacritice, stil academic clar și explicații graduale.
2. Nu inventa fapte, cifre, formule, definiții sau afirmații ale profesorului.
3. Pentru conținut `course`, atașează aliasuri existente. Nu inventa aliasuri.
4. Conținutul creat pentru clarificare primește `origin="ai"` și nu este atribuit profesorului.
5. Exemplele numerice cu ipoteze trebuie să spună explicit că valorile sunt ipotetice.
6. Dacă nu există dovezi suficiente, adaugă elementul la `uncertain` și explică motivul.
7. Generează doar structura cerută de JSON Schema; fără text în afara JSON.
8. Nu genera exerciții/quiz/flashcards pentru `study_guide_v2`.
9. Nu returna pagini, timestamp-uri sau ID-uri persistente. Returnează doar aliasurile de sursă.
10. Diagramele sunt grafuri simple, lizibile și cu `altText` descriptiv.

### 6.4 Validarea calității

`StudyGuideQualityValidator` trebuie să verifice:

- toate aliasurile există în registrul request-ului;
- elementele `origin="course"` au cel puțin o sursă validă;
- elementele `origin="ai"` sunt etichetate în UI și PDF;
- elementele fără suport nu sunt promovate ca fapte, ci sunt `uncertain`;
- `startMs`/`endMs` sunt calculate doar din sursele canonice și au `startMs < endMs`;
- fiecare diagramă respectă limitele și toate muchiile indică noduri existente;
- fiecare rând de tabel are același număr de celule ca antetul;
- nu există formule goale, variabile fără explicații sau unități incoerente evidente;
- capitolele nu sunt duplicate și au ordinea stabilă;
- nu există conținut de tip exercițiu când `includeExercises=false`.

Nu folosi un scor AI neverificabil drept singura condiție de acceptare. Raportează warnings concrete și păstrează legătura spre sursă.

---

## 7. Modele AI și runtime

### 7.1 Model candidat

`Qwen3.5-4B Q4_K_M` este candidatul de test pentru generarea în română. Varianta GGUF publicată de `ggml-org` are aproximativ 3,03 GB, licență Apache 2.0 și instrucțiuni de utilizare prin llama.cpp. Dimensiunea fișierului nu este egală cu memoria totală necesară: contextul, KV cache, runtime-ul și straturile GPU consumă memorie suplimentară.

**Nu îl adăuga direct în catalog ca model recomandat înainte de testul de compatibilitate.** Repository-ul folosește LLamaSharp 0.30.0 / llama.cpp integrat; suportul pentru arhitectura și chat template-ul Qwen3.5 trebuie demonstrat pe build-ul exact. Dacă integrarea actuală nu îl încarcă stabil, actualizează backend-ul llama.cpp/LLamaSharp într-o ramură de test sau rulează un `llama-server` local izolat, printr-un `ILlmRuntime` adapter. Nu schimba întregul API al aplicației pentru a acomoda un singur model.

### 7.2 Profil inițial recomandat pentru laptopul cu 6 GB VRAM

- începe la context 8K; testează 12K/16K numai dacă există RAM/VRAM disponibilă;
- cuantizare Q4_K_M; nu cere încărcare completă pe GPU dacă nu rămâne memorie suficientă pentru cache și restul aplicației;
- `CPU fallback` obligatoriu;
- serializează inferența prin `ModelScheduler` existent;
- dezactivează modul de reasoning/thinking dacă template-ul/runtime-ul oferă un parametru verificat pentru asta; nu elimina orbește textul între tag-uri fără test;
- păstrează modelul Qwen2.5 deja suportat ca fallback până când Qwen3.5 trece toate testele;
- măsoară tokens/sec, timp de încărcare, RAM/VRAM maximă și rata de JSON valid pe același set de cursuri.

### 7.3 Model de embeddings

Nu bloca AI Studio pe instalarea unui al doilea model neural de embeddings. Reutilizează inițial indexul RAG existent și documentează că `HashedTextEmbedder` este fallback lexical determinist, nu embedding semantic neuronal. Un embedding multilingv ONNX/CPU poate fi o îmbunătățire separată, după evaluarea retrieval-ului românesc și migrarea controlată/reindexarea bazei.

### 7.4 Catalog, verificare și licențe

- instalarea modelului rămâne prin allowlist-ul `ModelCatalog`, cu dimensiune exactă, SHA-256, repository, licență și confirmare explicită;
- pin-uiește revision-ul repository-ului și SHA-256-ul fișierului GGUF; nu folosi URL `main` fără hash fix;
- nu descarcă automat modelul la prima generare;
- nu trimite transcripturi sau documente în cloud.

---

## 8. Persistență, versiuni și reluare

- Păstrează tabelele existente `ai_lesson_generations` și `ai_lesson_section_versions`.
- Adaugă doar câmpurile care lipsesc după inspectarea entity/migration actuale: `document_schema_version`, `generation_options_json`, `source_snapshot_hash` și, dacă nu există deja, un snapshot al referințelor canonice.
- `promptVersion` trebuie să fie `study-guide-v2`; `schemaVersion` este `2`.
- Documentele v1 existente trebuie să rămână lizibile și exportabile. Migrarea nu rescrie JSON-ul vechi în masă.
- `LessonDocumentReader` citește v1 și v2 și mapează ambele către un model intern comun de randare.
- Checkpoint-urile salvează outline-ul, ferestrele procesate, capitolele finalizate, warnings și indexul următoarei etape.
- Pauză/anulare/restart nu trebuie să dubleze capitolele și nici să piardă rezultatul unei ferestre completate.
- Regenerarea unui capitol creează o versiune nouă în istoricul existent; nu suprascrie în tăcere documentul editat de utilizator.
- Editările manuale trebuie marcate `userEdited=true`; o regenerare completă cere avertizare înainte să înlocuiască editările.

---

## 9. PDF — extensie a motorului existent

### 9.1 Șablon

Folosește `PdfTemplates.StudyGuide` (`study_guide`) și extinde `PdfSections`. Nu crea `PdfExportServiceV2` separat.

Adaugă secțiuni:

- `diagrams` — scheme/diagrame;
- `tables` — tabele explicative;
- `sources` — index de surse/citări.

Șablonul StudyGuide include implicit: summary, objectives, chapters, keyPoints, definitions, formulas, units, examples, aiExamples, diagrams, tables, conclusions, review și sources. Nu include transcript, exercises, quiz sau flashcards implicit.

### 9.2 Renderer pe blocuri

Înlocuiește calea care aplatizează tot `ContentMd` cu un renderer tipizat, dar menține `PdfMarkdown` pentru documentele v1:

- `ParagraphBlockRenderer` — paragraf, marcaje simple bold/italic;
- `HeadingBlockRenderer` — H2/H3;
- `ListBlockRenderer` — bullet/numbered;
- `CalloutBlockRenderer` — definiție, idee importantă, atenție, exemplu AI;
- `EquationBlockRenderer` — expresie, explicația variabilelor și unitățile;
- `TableBlockRenderer` — antet repetat, rânduri zebra, împărțire controlată la page break;
- `DiagramBlockRenderer` — SVG generat din graful validat;
- `CitationRenderer` — indici `[n]` și pagina „Surse și trimiteri”.

### 9.3 Diagrame SVG

`DiagramSvgRenderer` produce SVG local, determinist, folosind numai nodurile și muchiile validate. Respectă fonturile Noto, contrastul, spațierea, etichetele multiline și dimensiunea maximă. QuestPDF are suport SVG prin `container.Svg(...)`; dacă SVG-ul nu poate fi randat, folosește `altText` ca fallback.

Nu accepta direct SVG, HTML, CSS sau script de la model. Escape pentru XML la fiecare label.

### 9.4 Formule

Păstrează formula atât în `latex` cât și în `plainText`, cu listă de variabile și unități. Introdu o interfață `IFormulaRenderer`:

```csharp
public interface IFormulaRenderer
{
    bool TryRenderSvg(string latex, out string? svg, out string? warning);
}
```

MVP: dacă rendererul LaTeX offline nu este disponibil sau formula nu este în subsetul acceptat, afișează `plainText` într-un container dedicat și explică variabilele dedesubt. Nu afișa LaTeX brut ca și cum ar fi randat corect. SVG-ul rezultat trebuie validat și randat prin QuestPDF. Alegerea unei biblioteci matematice se face printr-un spike tehnic scurt și teste cu formule reale din curs, nu prin apel la un serviciu web.

### 9.5 Layout și calitate

Păstrează caracteristicile deja implementate: A4, Noto Sans, diacritice românești, copertă, cuprins cu pagini reale, antet/subsol, `Pagina X din Y`, metadate, scriere `.part`, mutare atomică, verificare PdfPig, SHA-256 și istoric `pdf_exports`.

- păstrează titlul capitolului împreună cu primul paragraf când încape;
- nu sparge un rând de tabel arbitrar; repetă antetul după page break;
- nu reduce fontul sub un prag lizibil doar pentru a încăpea conținutul;
- diagramele trebuie să rămână în pagina curentă dacă au dimensiune rezonabilă, altfel se mută integral pe pagina următoare;
- etichetează vizual „Din curs”, „Explicație AI” și „De verificat”;
- citările au același indice în tot documentul și în lista finală de surse.

### 9.6 Export API

Extinde `PdfExportOptions` cu opțiunile lipsă doar dacă nu sunt deja reprezentate de `Sections`. Păstrează `IncludeTranscript=false`, `IncludeQuiz=false`, `IncludeFlashcards=false`. Exportul citește snapshot-ul salvat/editat al documentului și nu rulează LLM în timpul PDF rendering.

---

## 10. UI — AI Studio

În detaliul unei lecții, adaugă o intrare „AI Studio”. Ecranul trebuie să ofere:

1. **Surse** — transcriere curentă, atașamente PDF/PPTX, notițe; indică numărul de pagini/segmente.
2. **Tip material** — preset fix „Suport de curs complet”.
3. **Opțiuni** — exemple practice ON, diagrame ON, referințe la surse ON, exerciții OFF (disabled/hidden pentru acest preset).
4. **Nivel** — „Detaliat” implicit; limbă română.
5. **Generare** — progres pe etape, timp, model, RAM/VRAM, pause/resume/cancel.
6. **Editor/preview** — capitole în arbore, conținut în panoul central, surse și warnings într-un panou lateral.
7. **Export** — PDF A4 din starea salvată curentă.

La fiecare bloc, afișează badge text (nu doar culoare) `Din curs`, `Explicație AI` sau `De verificat`. Clic pe sursă navighează la pagina/timestamp. Utilizatorul poate edita titluri, paragrafe, tabele și etichete; grafurile pot fi regenerate sau eliminate, dar nu trebuie să fie editate printr-un editor de text brut SVG.

Nu permite exportul ca „suport complet” dacă validarea a eșuat. Permite totuși salvarea draftului și afișarea explicită a erorilor/warnings.

---

## 11. API și stări de job

Request-ul extins trebuie să conțină:

- `modelId`, `lectureId`, `lectureTitle`, `courseName`, `language`;
- transcript segments;
- `supplementalSources` — chunk-uri selectate din PDF/notițe;
- `options` — configurația `StudyGuideOptions`;
- `promptProfile="study_guide_v2"`.

Răspunsul jobului rămâne `AiJobCreated`. Starea și progresul continuă prin endpoint-urile de job existente.

Exemple de `stage`:

`validating_sources`, `building_evidence`, `planning_outline`, `extracting_evidence`, `generating_chapters`, `generating_examples`, `generating_diagrams`, `validating_document`, `saving_document`, `ready_for_preview`.

Validări server-side:

- transcriptul/lecția există și aparțin bibliotecii locale;
- sursele suplimentare sunt în lista de atașamente permise pentru lecție/materie;
- `modelId` este în allowlist și are rol `llm`;
- `includeExercises` este `false` pentru `study_guide_v2`;
- limitează dimensiunea textului per chunk și numărul de surse;
- nu accepta căi locale sau URL-uri arbitrare în payload.

---

## 12. Testare și criterii de acceptanță

### 12.1 Unit tests

- schema v2 acceptă un document valid și respinge câmpuri necunoscute/tipuri greșite;
- respinge aliasuri de sursă inexistente;
- convertește `S1` și `P1` în referințe canonice corecte;
- `origin=course` fără sursă devine `uncertain` sau face validarea să eșueze;
- `includeExercises=false` nu produce exerciții;
- graful respinge muchii către noduri inexistente, duplicate și limite depășite;
- tabela respinge rândurile cu număr diferit de celule;
- formula păstrează `latex`, `plainText` și variabilele fără a inventa unități;
- reader-ul deschide documentele v1 și v2.

### 12.2 Pipeline/job tests

- transcript scurt: o singură trecere de extracție sau un număr redus de ferestre;
- transcript lung + atașamente: map-reduce, retrieval pe capitole și checkpoint;
- cancel/resume/restart fără duplicare de capitole;
- sursă lipsă: avertisment și secțiunea „De verificat”, nu citare inventată;
- re-generarea unui capitol păstrează versiunile precedente și editările celorlalte capitole;
- modelul eșuează la încărcare GPU: CPU fallback și status corect.

### 12.3 PDF integration tests

Generează automat cel puțin:

1. un suport scurt cu 2 capitole, 1 tabel, 1 formulă, 1 diagramă, citări transcript + PDF;
2. un suport lung de minimum 15 pagini, cu page break-uri în capitole și tabele;
3. un document cu diacritice românești `ă â î ș ț Ă Â Î Ș Ț` în titluri, tabele și surse;
4. un document doar din transcriere, fără PDF atașat;
5. o diagramă invalidă care cade pe `altText`, fără să strice PDF-ul.

Verificări:

- PdfPig poate deschide PDF-ul și extrage text;
- numărul de pagini este mai mare ca zero;
- nu există `U+FFFD` sau text tăiat;
- indicii citărilor din corp există în lista de surse;
- toate referințele indică pagina/timestamp-ul corect;
- fonturile sunt încorporate și diacriticele se văd corect;
- fișierul final are SHA-256 și intrare în `pdf_exports`;
- fișierul `.part` nu rămâne după succes/eșec.

### 12.4 Quality evaluation set

Construiește un set local de minimum 10 cursuri/fragmente etichetate manual, în română, cu:

- idei-cheie și definiții așteptate;
- formule și variabile;
- cel puțin un tabel sau o schemă când sursa o justifică;
- citări așteptate la segmente/pagini;
- exemple corecte vs. exemple pe care modelul nu trebuie să le atribuie profesorului.

Măsoară: source coverage, citation precision, schema pass rate, formula preservation, diagram validity, duplicate-section rate, tokens/sec și timp total. Nu promova modelul doar pe baza impresiei vizuale a unui singur PDF.

### 12.5 Definition of Done

- [ ] AI Studio generează `study_guide_v2` end-to-end dintr-o lecție selectată.
- [ ] Folosește sursele selectate și păstrează proveniența transcript/PDF/notițe.
- [ ] Exemplele și diagramele sunt incluse și etichetate corect.
- [ ] Nu sunt generate exerciții, quiz-uri sau flashcards.
- [ ] JSON Schema v2 este validat înainte de persistare.
- [ ] Documentele vechi v1 rămân utilizabile.
- [ ] Preview/editare funcționează înainte de export.
- [ ] PDF-ul respectă criteriile de paginare, diacritice, citări și verificare.
- [ ] Toate testele existente de fază trec; nu se regresează ASR, chat, RAG, study sau PDF.
- [ ] Logurile nu conțin prompturi, transcrieri, text de document, chei sau căi private.

---

## 13. Plan de implementare recomandat

### Faza A — contracte și compatibilitate model

1. Verifică HEAD și starea build/test.
2. Adaugă wire DTO și schema v2.
3. Adaugă `StudyGuideQualityValidator` și teste de alias/proveniență.
4. Testează Qwen3.5-4B GGUF cu versiunea exactă de llama.cpp/LLamaSharp; păstrează Qwen2.5 ca fallback dacă nu trece.

**Livrabil:** document v2 validabil, fără schimbări PDF.

### Faza B — context RAG și generare extinsă

1. Construiește `StudyGuideContextBuilder` în Services.
2. Extinde `LessonGenerator`/`LessonPrompt` cu `study_guide_v2`.
3. Adaugă outline → map → redactare capitole → exemple → grafuri → validare.
4. Persistă opțiunile, schema version și snapshot hash.
5. Testează checkpoint/retry și documentele v1.

**Livrabil:** document complet, cu surse rezolvate, disponibil în baza locală.

### Faza C — PDF blocks

1. Extinde modelul intern de randare pentru blocuri tipizate.
2. Implementează renderer tabele și `DiagramSvgRenderer`.
3. Adaugă sursele/citările în PDF.
4. Integrează `IFormulaRenderer` cu fallback text.
5. Adaugă PDF integration tests și verificări vizuale.

**Livrabil:** PDF profesional A4.

### Faza D — AI Studio UI și acceptance

1. Adaugă UI de selecție surse/opțiuni.
2. Adaugă progres, resume/cancel, editor și preview.
3. Adaugă export PDF din documentul editat.
4. Rulează setul de evaluare și publică raportul de fază.

**Livrabil:** flux complet utilizabil end-to-end.

---

## 14. Riscuri și decizii

| Risc | Măsură |
|---|---|
| Modelul inventează surse sau timestamp-uri | aliasuri validate; metadate atribuite numai de backend |
| Răspunsul JSON e sintactic valid, dar structural invalid | JSON Schema + validator de domeniu |
| RAG lexical ratează parafraze | evaluare pe română; eventual embeddings neuronale într-o fază separată |
| Qwen3.5 nu e compatibil cu runtime-ul LLamaSharp actual | spike de compatibilitate; adapter llama.cpp separat; fallback Qwen2.5 |
| Contextul consumă toată VRAM | context inițial 8K, scheduler serial, CPU fallback, profiling |
| SVG invalid sau prea complex | model de graf limitat + renderer SVG intern; fallback altText |
| Tabele/diagrame se rup între pagini | componente QuestPDF dedicate și teste cu PDF lung |
| Document nou strică lecțiile vechi | citire v1/v2; migrare aditivă; fără rewrite în masă |
| Prompturile ajung în debug logs | nu scrie prompt/output în loguri în Release; dezactivează `LC_LLM_DEBUG_DIR` în build-ul public |
| Licența PDF este documentată contradictoriu | ADR-0009 spune „necesită acord”, iar `PDF_EXPORT.md` spune „acceptată”; verifică starea reală și aliniază ADR/notice înainte de release |

---

## 15. Referințe tehnice

### Repository

- [LessonGenerator.cs](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/windows/src/LectureCompanion.LocalAI/Llm/LessonGenerator.cs)
- [LessonPrompt.cs](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/windows/src/LectureCompanion.LocalAI/Llm/LessonPrompt.cs)
- [AiContracts.cs](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/windows/src/LectureCompanion.Core/Domain/AiContracts.cs)
- [PdfExportService.cs](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/windows/src/LectureCompanion.Services/PdfExportService.cs)
- [PdfMarkdown.cs](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/windows/src/LectureCompanion.Services/PdfMarkdown.cs)
- [RAG_AND_SEARCH.md](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/docs/RAG_AND_SEARCH.md)
- [PDF_EXPORT.md](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/docs/PDF_EXPORT.md)
- [ADR-0009 — PDF engine/licență](https://github.com/m4tteq-commits/LECTUREcompanion/blob/ac577b15c9dd5fe923bab7dc00c4ec085c1f7959/docs/adr/ADR-0009-pdf-engine.md)

### Documentație externă

- [Qwen3.5-4B model card](https://huggingface.co/Qwen/Qwen3.5-4B) și [GGUF ggml-org](https://huggingface.co/ggml-org/Qwen3.5-4B-GGUF) — arhitectură și rulare locală; Q4_K_M are aproximativ 3,03 GB și este publicat sub Apache 2.0.
- [QuestPDF — suport SVG](https://www.questpdf.com/api-reference/image/svg.html), [Page](https://www.questpdf.com/api-reference/page/basics.html), [Page numbers](https://www.questpdf.com/api-reference/text/page-numbers.html).
- [QuestPDF Licensing](https://github.com/QuestPDF/QuestPDF/blob/main/LICENSE.md) — licență Community 3.0, efectivă din 6 iulie 2026; Community nu este licență OSI/MIT.
- [JSON Schema Draft 2020-12](https://json-schema.org/draft/2020-12) și [JsonSchema.Net](https://www.nuget.org/packages/JsonSchema.Net/9.7.1).
- [ASP.NET Core hosted services](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0) — model pentru worker/queue; proiectul trebuie să continue să folosească `AiJobWorker` existent.
- [SQLite FTS5](https://www.sqlite.org/fts5.html) — BM25, snippet și full-text retrieval.

