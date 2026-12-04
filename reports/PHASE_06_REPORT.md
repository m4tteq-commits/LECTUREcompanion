# Raport Faza 6 — Studio de studiu și export PDF offline

> **Status:** implementat, construit și testat pe Windows 11 (29 noiembrie 2026).
> Acceptarea este **pending**; Faza 7 nu a fost începută.
> Commit: `7cd08f7`.
> **Regulă respectată:** materialele de studiu și PDF-urile sunt generate local,
> din lecția AI și transcrierea salvate în Faza 5. Nu există cloud, API extern,
> telemetrie de conținut sau o bază de date paralelă.

## 1. Rezumat

Faza 6 adaugă experiența de studiu peste lecțiile reale din Faza 5:

- flashcards generate local, cu întrebare/răspuns, categorie, dificultate, sursă,
  timestamp, origine și editare manuală;
- repetare programată cu algoritm SM-2 simplificat, coadă scadentă, evaluări
  `again/hard/good/easy` și istoric;
- quiz-uri cu grilă, adevărat/fals și răspuns liber, explicații, punctaj,
  istoric și notare tolerantă la formulări echivalente;
- progres local: carduri, scadente, noi, stăpânite, acuratețe, media quiz-urilor;
- export PDF offline cu trei șabloane, copertă, cuprins cu numere reale de
  pagină, antet/subsol, diacritice românești, previzualizare și istoric;
- integrare în lecția Windows (taburi Flashcards/Quiz/PDF) și în pagina **Studiu**.

Proveniența rămâne explicită în UI și PDF: **„Din curs”**, **„Explicație AI”**,
**„De verificat”**. Sinteza AI nu este prezentată ca afirmație a profesorului, iar
timestamp-urile apar numai din segmentele sursă.

## 2. Mediu

| Componentă | Valoare |
|---|---|
| Stație | ASUS TUF Gaming A15 FA506IV |
| CPU | AMD Ryzen 7 4800H, 8C/16T |
| RAM | ~15,4 GiB |
| GPU | NVIDIA RTX 2060 6 GB; runtime CUDA **absent** |
| OS | Windows 11 (10.0.26300) |
| .NET | 10.0.404 |
| Modele folosite | Qwen2.5 3B Instruct Q4_K_M (CPU) |
| Lecție demo | `01a20f50-0000-7000-8000-000000000001`, „Curs demo - arbori binari (TTS)” |

Toate inferențele din această fază au rulat pe CPU.

## 3. Implementare

### 3.1 Contracte și date

- `AiJobKinds.Study`, `AiStudyRequest/Result`, `AiStudyFlashcard`,
  `AiStudyQuizQuestion`, `AiStudyOrigins` în `LectureCompanion.Core`.
- Entități noi: `AiStudyGenerationEntity`, `StudyFlashcardEntity`,
  `StudyFlashcardReviewEntity`, `StudyQuizEntity`, `StudyQuizQuestionEntity`,
  `StudyQuizAttemptEntity`, `StudyQuizAnswerEntity`, `PdfExportEntity`.
- Migrarea aditivă `20261128225444_Phase6StudyMaterialsAndPdf`.
- Datele sunt în aceeași bază SQLite; tabelele Fazelor 4–5 rămân intacte.

### 3.2 Engine local

- Endpoint `POST /v1/jobs/study`; job persistent în `jobs.db`.
- `StudyPrompt` versiunea `study-v1`: prompt grounded, schema JSON, reguli de
  sursă, 3–4 variante pentru grilă, `Adevărat/Fals`, variante acceptate pentru
  răspuns liber.
- `StudyGenerator`: LLM → parser tolerant → o reparație JSON → validare surse și
  opțiuni → fallback determinist numai din definiții/formule/concepte/exemple cu
  sursă.
- Rezultatul este idempotent la reimport și nu șterge materialele altor joburi.

### 3.3 Serviciul de studiu

`StudyService` acoperă:

- import flashcards/quiz, citire materiale, creare/editare/ștergere carduri,
  marcare dificil;
- programare: `again` 10 min, `hard` ×1.2, `good` 1→3→ease, `easy` 2→5→ease×1.3;
  limite 10 min–365 zile, ease 1.3–3.0; „stăpânit” = interval ≥21 zile și ≥3
  repetări;
- quiz: pornire încercare, trimitere răspunsuri, notare, feedback, istoric;
- progres pe lecție/materie.

`AnswerMatcher` normalizează diacriticele, cazul, punctuația și spațiile, elimină
stopwords, aplică stemming simplu, verifică variantele acceptate și acoperirea
termenilor-cheie. O potrivire parțială primește 0,5 din punctaj. Este o metodă
**lexicală**, nu semantică/embedding.

### 3.4 UI Windows

- Navigare nouă **Studiu** (între Materii și Sincronizare).
- Pagina Studiu: materie/lecție, generare flashcards/quiz, taburi Flashcards,
  Quiz și Progres.
- Lecție: taburi noi **Flashcards**, **Quiz**, **PDF**; scurtături către Studiu.
- PDF: șablon, titlu/subtitlu, secțiuni, transcriere/flashcards/quiz, export,
  previzualizare, istoric cu pagini/dimensiune/deschidere.
- Încărcarea Studiului este best-effort pentru engine: materialele existente rămân
  utilizabile dacă engine-ul nu rulează; doar generarea este indisponibilă.

### 3.5 Generator PDF

- QuestPDF 2025.7.0 Community, A4; copertă full-bleed, conținut cu margini 2,1 cm.
- Noto Sans static (Regular/Bold/Italic/BoldItalic) încorporat ca resursă,
  licență SIL OFL 1.1; ligaturi standard dezactivate pentru text extractibil.
- Cuprins cu `SectionLink` și `BeginPageNumberOfSection`; etichete localizate.
- Antet de secțiune ținut cu primul card (`ShowEntire`); cardurile, definițiile,
  formulele, unitățile, exemplele, flashcards și întrebările nu se fracturează
  între pagini.
- Proveniență: badge-uri „Din curs”, „Explicație AI”, „De verificat”; legenda pe
  copertă și în cuprins.
- Transcrierea, flashcards și quiz-ul sunt opționale, niciodată implicite.
- Scriere `.part` → mutare atomică → verificare PdfPig (pagini, `�`) → istoric cu
  SHA-256.

## 4. Teste automate

```powershell
cd windows
dotnet build LectureCompanion.slnx
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
```

Rezultat real: **build 0 erori**, **74/74 teste trecute**, 0 eșecuri.

Teste noi:

- `Phase6StudyTests`:
  - import idempotent și păstrarea timestamp-urilor;
  - editare, ștergere, marcare dificil;
  - programare `again/hard/good/easy` și progres;
  - notare grilă, adevărat/fals și răspuns liber;
  - acceptarea unei parafraze corecte;
  - istoric și ștergere quiz.
- `Phase6PdfTests`:
  - diacritice `ă â î ș ț`, fără `�`;
  - cuprins localizat, fără chei interne (`summary`, `chapter-0`);
  - surse, transcriere, quiz, istoric;
  - SHA-256 și fișier `.part`.

Avertismente rămase: `MVVMTK0045` (AOT/WinUI pentru `[ObservableProperty]`) și
trei `CA1416` în detectorul de hardware (registry Windows). Nu sunt erori.

## 5. Verificare reală pe UI

### 5.1 Generare și repetare

- Qwen2.5 3B a generat **2 flashcards** și un **quiz cu 3 întrebări** din lecția
  demo. Lecția avea puține elemente cu sursă; generatorul a adăugat fallback
  determinist și a raportat avertismentul în UI.
- Generarea a durat câteva minute pe CPU (fără CUDA).
- Repetarea celor 2 carduri a funcționat: afișare răspuns, surse, evaluare
  `Bine`/`Ușor`, apoi „Repetarea s-a încheiat” și progres `0 de recapitulat`.

### 5.2 Quiz

- Quiz-ul s-a afișat cu grilă, opțiuni și răspuns liber.
- Un răspuns liber parafrazat a fost acceptat: **„formulare echivalentă”**.
- Rezultat real: **2/3 · 67% · 2/3 corecte**, cu răspuns corect, explicație și
  surse pentru fiecare întrebare.
- După submit, media quiz-urilor este reîncărcată (defect corectat la test).

### 5.3 PDF

Export real din lecția demo, cu transcriere, flashcards și quiz:

| Șablon | Pagini | Dimensiune | `�` |
|---|---|---|---|
| Notițe de curs | 9 | 115 KB | 0 |
| Material de învățare | 9 | 117 KB | 0 |
| Fișă de examen | 7 | 106 KB | 0 |

- Cuprins: `Rezumat 3`, `Obiective de învățare 3`, `Definiții și caracteristici 4`,
  `Concepte importante 4`, `Definiții 5`, `Exemple din curs 6`, `Concluzii 6`,
  `Recapitulare 6`, `Transcriere integrală 7`, `Flashcards 8`, `Quiz de verificare 9`.
- Previzualizarea din aplicație a generat 6 pagini (secțiunile implicite pentru
  notițe, fără transcriere/flashcards/quiz) și a deschis-o în vizualizator.
- Textul extras conține `ă`, `â`, `î`, `ș`, `ț` și majuscule; zero caractere de
  înlocuire.

Dovezi: `reports/phase6/` (capturi UI, pagini PDF, cele trei PDF-uri).

## 6. Defecte găsite la verificarea reală și corectate

1. **Cuprins cu chei interne** — `SectionLink` primea argumentele invers; afișa
   `summary`, `chapter-0`, `keyPoints`. Corectat la `SectionLink(text, section)`;
   testul verifică absența cheilor interne.
2. **Antet de secțiune orfan** — „Definiții” rămânea singur la sfârșitul paginii.
   Corectat prin păstrarea antetului împreună cu primul card (`ShowEntire`).
3. **Carduri fracturate între pagini** — linia „Surse” putea trece singură pe
   pagina următoare. Corectat cu `ShowEntire` pe carduri, definiții, formule,
   unități, exemple, flashcards și întrebări.
4. **Studiu dependent de engine** — dacă engine-ul nu răspundea, pagina nu încărca
   nici materialele existente. Corectat: încărcarea modelelor este best-effort.
5. **Selecție dublă materie/lecție** — evenimentele de selecție puteau înlocui
   lecția cerută la navigare. Corectat cu protecție în pagina Studiu.
6. **Conținut de quiz fără wrap** — textul depășea lățimea în ScrollViewer.
   Corectat prin dezactivarea scroll-ului orizontal.
7. **Media quiz neactualizată după submit** — statisticile din panoul stânga
   rămâneau vechi. Corectat prin reîncărcarea materialelor/progresului.

## 7. Limitări și în afara scopului

- **Editor complet de lecție** (text liber, imagini, tabele, reordonare) nu este
  implementat; Faza 5 permite regenerarea unei secțiuni, nu editarea liberă.
- **Task-uri/teme și notificări locale** nu sunt implementate.
- **PDF fără imagini/tabele arbitrare**; formulele sunt textuale (Unicode), nu
  LaTeX randat; nu există linkuri interactive către audio.
- **Notare liberă lexicală**: sinonimele neincluse în `acceptedAnswers` pot primi
  credit parțial sau zero; nu se folosesc embeddings.
- **Calitatea modelului mic**: Qwen2.5 3B a produs typo-uri („notare” în loc de
  „nod”) și doar 2 carduri din lecția demo, pentru că lecția avea puține elemente
  cu sursă. Elementele fără sursă rămân „De verificat”.
- **CPU-only**: runtime CUDA absent; generarea durează minute.
- **Local-only**: transcripturile, lecțiile, materialele și PDF-urile nu se
  sincronizează cu serverul.
- **Fără diarizare** și fără RAG/voce (Faza 7).

## 8. Fișiere principale

| Zonă | Fișiere |
|---|---|
| Contracte | `windows/src/LectureCompanion.Core/Domain/AiContracts.cs` |
| Date | `windows/src/LectureCompanion.Data/Entities/Entities.cs`, `Migrations/20261128225444_Phase6StudyMaterialsAndPdf.cs` |
| Engine | `windows/src/LectureCompanion.LocalAI/Llm/StudyPrompt.cs`, `StudyGenerator.cs`, `Jobs/AiJobWorker.cs`, `Program.cs` |
| Servicii | `StudyService.cs`, `AnswerMatcher.cs`, `PdfExportModels.cs`, `PdfExportService.cs`, `PdfTheme.cs`, `PdfMarkdown.cs` |
| UI | `Pages/StudyPage.xaml(.cs)`, `ViewModels/StudyViewModel.cs`, `Pages/LectureDetailPage.xaml(.cs)`, `ViewModels/LectureDetailViewModel.cs` |
| Fonturi | `Services/Assets/Fonts/NotoSans-*.ttf`, `OFL.txt` |
| Teste | `Phase6StudyTests.cs`, `Phase6PdfTests.cs` |
| Documentație | `docs/STUDY_STUDIO.md`, `docs/PDF_EXPORT.md` |

## 9. Comenzi rulate

```powershell
cd windows
dotnet build LectureCompanion.slnx
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
dotnet run --project src\LectureCompanion.App\LectureCompanion.App.csproj
```

Testul PDF poate fi rulat și separat:

```powershell
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj `
  --filter "FullyQualifiedName~Phase6PdfTests"
```

## 10. Dovezi

- `reports/phase6/study-page.png` — pagina Studiu cu materiale reale;
- `reports/phase6/quiz-result.png` — quiz 2/3, răspuns liber acceptat;
- `reports/phase6/pdf-export-tab.png` — formularul PDF din lecție;
- `reports/phase6/pdf-cover.png`, `pdf-toc.png`, `pdf-definitions.png`,
  `pdf-chapters.png`, `pdf-quiz.png` — pagini din materialul de învățare;
- `reports/phase6/lecture_notes.pdf`, `study_guide.pdf`, `exam_sheet.pdf` — cele
  trei șabloane generate din lecția demo.

## 11. Concluzie

Faza 6 este implementată și verificată local, cu build curat, 74 teste trecute,
flux UI real și PDF-uri reale fără caractere de înlocuire. Limitările sunt
explicite, iar editorul complet de lecție, task-urile și funcțiile vocale/RAG
rămân pentru fazele următoare. **Faza 7 nu a fost începută.**
