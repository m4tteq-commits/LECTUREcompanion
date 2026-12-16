# Export PDF — Faza 6

> **Stare:** implementat și verificat local pe Windows 11 (29 noiembrie 2026).
> Exportul rulează complet offline, din lecția AI salvată în SQLite, fără apeluri
> către cloud. QuestPDF Community este folosit conform licenței acceptate în
> Faza 0 (ADR-0009).

## 1. Ce produce exportul

Un document A4, cu copertă, cuprins real (numere de pagină calculate de motorul
PDF), antet/subsol, paginare `Pagina X din Y` și diacritice românești complete
(`ă â î ș ț`, majuscule incluse). Exportul este determinist pentru aceeași lecție
și aceleași opțiuni, cu excepția datei de generare din copertă.

| Element | Detaliu |
|---|---|
| Format | A4; copertă full-bleed; conținut cu margini de 2,1 cm |
| Font | Noto Sans (Regular/Bold/Italic), încorporat ca resursă; SIL OFL 1.1 |
| Diacritice | `ș`/`ț` cu virgulă dedesubt; ligaturi standard dezactivate pentru text extractibil |
| Copertă | titlu, subtitlu, materie, data generării, șablon |
| Cuprins | generat din secțiunile selectate, cu numere de pagină reale |
| Antet | titlul documentului și materia |
| Subsol | „Generat local de Lecture Companion” + pagina curentă/totală |
| Metadate | titlu, autor, subiect, cuvinte-cheie |

## 2. Șabloane

| Cheie | Etichetă UI | Implicit |
|---|---|---|
| `lecture_notes` | Notițe de curs | rezumat, obiective, capitole, concepte, definiții, formule, unități, exemple, concluzii |
| `study_guide` | Material de învățare | notițe, explicații și exemple AI, glosar și recapitulare |
| `exam_sheet` | Fișă de examen | concepte, definiții, formule, unități, exemple, recapitulare, concluzii |

Șabloanele sunt definite în `PdfTemplates` și pot fi extinse fără a schimba
contractul serviciului. Șablonul schimbă selecția implicită, nu conținutul:
utilizatorul poate bifa orice combinație de secțiuni.

## 3. Secțiuni și proveniență

| Secțiune | Cheie | Sursă | Etichetă |
|---|---|---|---|
| Rezumat | `summary` | sinteză AI din lecție | „Explicație AI” |
| Obiective | `objectives` | sinteză AI | „Explicație AI” |
| Capitole | `chapters` | lecție, cu surse pe segment | „Din curs” |
| Concepte importante | `keyPoints` | lecție, cu surse | „Din curs” |
| Definiții | `definitions` | lecție, cu surse | „Din curs” |
| Formule | `formulas` | lecție, cu surse | „Din curs” |
| Unități de măsură | `units` | extras determinist din text | „Din curs” |
| Exemple din curs | `examples` | lecție, cu surse | „Din curs” |
| Explicații și exemple AI | `aiExamples` | sinteză AI | „Explicație AI” |
| Concluzii | `conclusions` | sinteză AI | „Explicație AI” |
| Recapitulare | `review` | sinteză AI | „Explicație AI” |
| Glosar | `glossary` | sinteză AI | „Explicație AI” |
| Pasaje de verificat | `uncertain` | pasaje neclare și propuneri fără sursă suficientă | „De verificat” |
| Transcriere integrală | `transcript` | transcriere cu timestamp | „Din curs” |
| Flashcards | `flashcards` | carduri salvate | „Din curs” / „Explicație AI” / „De verificat” |
| Quiz | `quiz` | quiz salvat | întrebări + răspunsuri + explicații |

Reguli respectate de generator:

1. Nu inventează citate, formule, definiții, exemple, nume sau timestamp-uri.
2. Conținutul fără referință de segment este marcat **„De verificat”**.
3. Sinteza AI este marcată **„Explicație AI”**, niciodată ca afirmație a
   profesorului.
4. Timestamp-urile apar doar dacă segmentul sursă are timestamp în transcriere.
5. Transcrierea nu este inclusă automat; este o opțiune explicită.
6. Reperele folosesc transcrierea din care a fost generată lecția. Când
   incluzi anexa, capitolele cu surse au un link către pasajul corespunzător.

## 4. Fluxul din aplicație

1. Deschide lecția → tab **PDF**. Folosește **Pregătește lecția cu AI**
   pentru a porni generarea cu stilul **Ghid de studiu** preselectat.
2. Alege șablonul, titlul/subtitlul copertei și secțiunile dorite.
3. Bifează opțional transcrierea, flashcards și quiz-ul.
4. **Previzualizează** scrie PDF-ul în
   `%TEMP%\LectureCompanion\preview\` și îl deschide în vizualizatorul asociat.
5. **Exportă PDF** cere o locație prin `FileSavePicker` și salvează acolo.
6. Fiecare export reușit este înregistrat în istoric, cu pagini, dimensiune,
   SHA-256 și cale. Butonul **Deschide** redeschide fișierul.

Exportul citește lecția curentă din baza de date la fiecare rulare, deci
regenerarea după editarea lecției sau a cardurilor folosește întotdeauna ultima
versiune salvată.

## 5. API intern

```csharp
var result = await pdf.ExportAsync(
    lectureId,
    new PdfExportOptions(
        Template: PdfTemplates.StudyGuide,
        CoverTitle: "Arbori binari",
        IncludeTranscript: false,
        IncludeFlashcards: true,
        IncludeQuiz: true,
        Sections: [PdfSections.Summary, PdfSections.Chapters]),
    outputPath);
```

`PdfExportResult` conține `FilePath`, `FileName`, `SizeBytes`, `Sha256`,
`PageCount`, `Verified` și `Warnings`. Serviciul:

- scrie mai întâi într-un fișier `.part`, apoi îl mută atomic;
- verifică PDF-ul cu PdfPig (număr de pagini, caractere de înlocuire);
- salvează istoricul în `pdf_exports`;
- nu suprascrie un fișier existent fără confirmarea picker-ului.

## 6. Verificare automată și reală

`tests/LectureCompanion.Tests/Phase6PdfTests.cs`:

- generează un document cu diacritice, cuprins, surse, transcriere și quiz;
- verifică numărul de pagini și etichetele localizate din cuprins (nu cheile
  interne `summary`, `chapter-0`);
- extrage textul cu PdfPig și confirmă diacriticele `ă â î ș ț`;
- confirmă absența caracterelor de înlocuire `�`;
- verifică istoricul, SHA-256 și fișierul `.part`;
- rulează fără modele AI, pentru că folosește o lecție construită determinist.

Verificare reală pe 29 noiembrie 2026, din lecția demo din baza aplicației:

| Șablon | Pagini | Dimensiune | Caractere `�` |
|---|---|---|---|
| Notițe de curs | 9 | 115 KB | 0 |
| Material de învățare | 9 | 117 KB | 0 |
| Fișă de examen | 7 | 106 KB | 0 |

Previzualizarea din aplicație a generat 6 pagini (secțiunile implicite pentru
notițe, fără transcriere/flashcards/quiz) și a afișat-o în vizualizatorul
sistemului. Imaginile și PDF-urile sunt în `reports/phase6/`.

## 7. Limitări asumate

- PDF-ul este generat din lecția AI și materialele salvate; nu editează lecția.
- Nu include imagini sau tabele arbitrare din lecție în această fază.
- Previzualizarea folosește aplicația asociată sistemului pentru PDF.
- Fonturile sunt încorporate în assembly (aproximativ 2,3 MB), nu descărcate.
- Exportul nu este semnat digital și nu conține linkuri interactive către audio.
- Formatarea formulelor este textuală (Unicode), nu LaTeX randat.

## Exportul AI Studio v2 (AS-06)

`IPdfExportService.ExportStudyGuideAsync` primește lecția, ID-ul generării finalizate și opțiunile de export. Workflow-ul recitește plicul salvat și revalidează documentul față de snapshot-ul original. Rendererul primește documentul tipizat. Pentru PDF, fiecare fereastră trebuie procesată și fiecare fragment din snapshot trebuie citat printr-un element `Din curs`. Un material selectat exclus la capturare blochează exportul. Dacă o sursă se schimbă după capturare, exportul păstrează conținutul fixat și raportează diferența în rezultat.

Documentul A4 include copertă, cuprins cu legături interne, antet, subsol, formule selectabile, antete de tabel repetate și referințe numerotate. Grafurile sunt convertite local în SVG din forme controlate, cu legendă extractibilă. Un graf valid pentru care layout-ul nu este disponibil păstrează titlul, descrierea și legenda și returnează un avertisment. Formulele folosesc `plainText`, inclusiv indici și simboluri Unicode din document.

Exportul verifică PDF-ul temporar prin PdfPig, calculează SHA-256 și publică fișierul prin mutare atomică. Înlocuirea cere confirmare. Dacă inserarea în istoric eșuează, serviciul restaurează fișierul anterior sau elimină fișierul nou. Istoricul rămâne în `pdf_exports`, cu ID-ul jobului și hash-ul snapshot-ului în `options_json`. [Raport AS-06](../reports/ai-studio/AS-06_PDF_RENDERING_ENGINE.md)
