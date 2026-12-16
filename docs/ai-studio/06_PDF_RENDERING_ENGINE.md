# AS-06 — PDF Rendering Engine pentru suportul complet

## Prompt pentru agent

Extinde exportul PDF existent pentru a reda documentul canonic v2. Nu construi o a doua implementare PDF și nu muta inferența AI în renderer. Exportul trebuie să fie complet offline și determinist pentru aceeași versiune salvată și aceleași opțiuni.

## 1. Reutilizează serviciul existent

Inspectează și extinde `PdfExportService`, `PdfExportModels`, `PdfTheme`, `PdfMarkdown` și interfața `IPdfExportService`. Păstrează suportul pentru șabloanele `lecture_notes`, `study_guide` și `exam_sheet`, precum și istoricul existent `pdf_exports`.

`study_guide_v2` devine o versiune mai bogată a șablonului `study_guide`, nu o aplicație PDF separată.

## 2. Model de randare tipizat

Adaugă componente pentru blocuri:

- paragraph/rich text;
- heading/subheading;
- bullet/numbered list;
- formula;
- table;
- diagram;
- callout/definition/key point;
- source citation marker.

Nu te baza pe `PdfMarkdown.Parse` pentru a interpreta tabele sau blocuri grafice. Markdown simplificat rămâne doar fallback pentru conținutul v1.

## 3. Diagrame SVG

- Creează `DiagramSvgRenderer` care primește numai grafuri validate.
- Generează SVG determinist local, fără JavaScript, script, referințe externe, data URI arbitrar sau fonturi remote.
- Escapare XML pentru toate etichetele.
- Limitează dimensiunea, lungimea textului, nodurile și muchiile.
- Folosește layout-uri controlate per tip de diagramă; textul trebuie să rămână lizibil A4.
- Dacă graful nu poate fi randat, folosește fallback textual cu titlu și `altText`, plus warning. Nu bloca întregul PDF pentru o singură diagramă.
- PDF-ul trebuie să aibă text alternativ într-o formă extractibilă de PdfPig.

## 4. Formule

- Stochează expresia LaTeX ca text simplu în modelul canonic, nu HTML.
- Folosește renderer LaTeX/SVG local numai dacă dependența și licența sunt acceptabile.
- În lipsa rendererului, afișează `plainText` lizibil; nu afișa cod LaTeX brut dacă poate fi evitat.
- Include descrierea variabilelor și unităților.
- Nu inventa unități și nu transforma automat formule ambigue.

## 5. Tabele

- Antet vizual clar; repeat header pe paginile următoare dacă QuestPDF suportă configurația folosită.
- Control de lățime, word wrap, padding, borduri și `KeepWith`/page breaks.
- Nu despica arbitrar un rând între pagini dacă rendererul permite evitarea.
- Tabelele late pot folosi pagina Landscape doar la nivelul secțiunii dacă arhitectura PDF existentă permite fără instabilitate; altfel stack pe rânduri sau notează limitarea.
- Păstrează etichetele sursei și unitățile.

## 6. Citări și referințe

- În corp: citări numerotate `[1]`, `[2]`.
- La final: secțiunea „Surse și trimiteri”, cu tip, titlu, pagină sau timestamp.
- Un marker din corp trebuie să aibă o intrare în lista de surse.
- `course` și `ai` sunt marcate distinct; nu prezenta conținutul AI ca afirmație a profesorului.
- Include un timestamp/pagină numai din source reference validată.

## 7. Design și paginare

Document A4 academic:

- copertă;
- cuprins cu numere reale;
- antet/subsol și `Pagina X din Y`;
- Noto Sans/Noto Serif deja folosite dacă sunt disponibile și licențiate;
- diacritice românești cu virgulă dedesubt;
- spațiere generoasă, titluri ierarhizate, blocuri clare, contrast bun;
- paginile să nu aibă titluri orfane, blocuri tăiate sau grafice ilizibile.

Nu genera artificial 10–20 de pagini. Lungimea este determinată de conținutul susținut.

## 8. Export și integritate

- `PdfExportService` citește documentul salvat/editat, nu apelează LLM.
- Păstrează `.part` → verificare → move atomic, PdfPig, pagini, caractere U+FFFD, SHA-256 și istoricul.
- Dacă versiunea surselor diferă de snapshotul suportului, afișează warning că suportul a fost generat din surse mai vechi.
- Fără overwrite automat fără confirmare.

## 9. Licență

Înainte de modificări, verifică versiunea QuestPDF folosită efectiv și starea acceptării Community License în release-ul 0.8.0. Repository-ul a avut inconsecvențe de documentație între ADR și raportul de fază. Nu schimba versiunea sau licența fără justificare și fără actualizarea notice-urilor. Orice nou renderer SVG/LaTeX trebuie evaluat separat.

## 10. Teste PDF

- scurt: 2 capitole, formulă, tabel, diagramă și 2 surse;
- lung: cel puțin 15 pagini, page breaks, tabele multi-page și diagrame;
- transcript-only și document cu PDF atașat;
- diacritice `ă â î ș ț Ă Â Î Ș Ț` în titluri, tabel și referințe;
- diagramă invalidă → fallback fără crash;
- marker fără referință → testul eșuează;
- v1 export regression;
- SHA-256 și istoric corecte, fără `.part` rămas.

Pe lângă testele automate, inspectează vizual paginile-cheie și raportează capturi în `reports/ai-studio/evidence/`.

## 11. Livrabil

Creează `reports/ai-studio/AS-06_PDF_RENDERING.md` cu exemple, rezultate PdfPig, capturi și limitări. Nu trece la UI complet înainte să existe un renderer stabil pentru documentul v2.
