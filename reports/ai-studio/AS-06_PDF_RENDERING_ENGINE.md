# AS-06 — PDF Rendering Engine

**12 decembrie 2026 · Verdict `PASS WITH WARNINGS` · Checkpoint în așteptarea acceptării explicite**

Exportul v2 transformă documentul canonic validat într-un PDF A4 și folosește infrastructura de export și istoricul existente. AS-05 este acceptată cu limitările documentate. Tabelul a fost omis în proba reală de generare, fidelitatea semantică pe lecții reale rămâne de evaluat, iar anularea CPU rămâne cooperativă. Tabelul și diagramele din probele AS-06 provin dintr-un fixture controlat. [AS-05](AS-05_AI_GENERATION_PIPELINE.md)

## Implementare

- `IPdfExportService.ExportStudyGuideAsync` folosește ID-ul unei generări finalizate și îi revalidează plicul prin workflow-ul Windows și contractul AS-03. Punctul de randare primește `StudyGuideDocumentV2`. Verifică apartenența la lecție, proveniența și acoperirea prin elemente `Din curs` a fiecărui fragment din snapshot. O fereastră neprocesată, inclusiv una omisă justificat, sau un material selectat exclus la capturare blochează PDF-ul. Schimbarea ulterioară a surselor produce un avertisment și păstrează contextul fixat. [Renderer tipizat](../../windows/src/LectureCompanion.Services/PdfExportService.StudyGuide.cs)
- PDF-ul are copertă, cuprins cu numere calculate și legături interne, capitole, subcapitole, antet, subsol, numerotare și lista de surse. Renderizează text, liste, definiții, ecuații, exemple, callout-uri și cele trei etichete de proveniență. Markerii trimit la sursele existente. Locatoarele afișează pagini, diapozitive sau timestamp-uri cu milisecunde când sunt disponibile.
- Formulele folosesc `plainText` selectabil în Noto Sans, cu simbolurile din contract și cu variabile, unități și condiții disponibile. Tabelele repetă antetul și păstrează celulele cu text lung. Celulele care nu pot fi păstrate pe aceeași pagină se pot continua pe următoarea pagină.
- Diagramele folosesc numai forme, linii, poligoane și text scrise local în XML. Rendererul verifică numărul de noduri și muchii, ID-urile, etichetele și capetele muchiilor. Dimensiunile SVG sunt calculate în limitele paginii A4. Legenda și descrierea sunt text extractibil. Pentru bucle către același nod ori muchii paralele, layout-ul actual folosește fallback textual cu avertisment. [Generator SVG](../../windows/src/LectureCompanion.Services/DiagramSvgRenderer.cs)
- Publicarea reutilizează `.part`, PdfPig, SHA-256 și `pdf_exports`. Verificarea strictă cere text extractibil în fiecare zonă de conținut. Suprascrierea v2 necesită confirmare explicită. Eșecul inserării în istoric restaurează fișierul anterior sau elimină fișierul nou. Istoricul păstrează ID-ul jobului, versiunea și hash-ul snapshot-ului în `options_json`. Semantica exportului v1 rămâne verificată de suita existentă. [Infrastructură comună](../../windows/src/LectureCompanion.Services/PdfExportService.cs) · [Documentație](../../docs/PDF_EXPORT.md#exportul-ai-studio-v2-as-06)

## Demonstrație și verificare vizuală

| Fișier | Dovezi |
| --- | --- |
| [Suportul Energie și conversie](evidence/AS-06/suport-energie.pdf) | **4 pagini**. Două capitole, formule, tabel, diagramă vectorială, exemplu, trimitere la PDF și la transcriere. SHA-256 `a0c18cab670e09c86c09d709a95c011592cd10c93537aac049f711051bf294d5`. |
| [Stres de paginare](evidence/AS-06/suport-extins.pdf) | **34 de pagini**. Tabel cu 40 de rânduri și celule lungi. Au fost verificate primul și ultimul rând, antetul repetat și textul extractibil pe pagini. SHA-256 `e437a011dfe422da4ec485f70c0c065a458d502dfedf38d1007c31652c0dba5f`. |

Poppler `pdfinfo` raportează 595 × 842 pt (A4) pentru ambele. Am randat toate paginile cu `pdftoppm` și am inspectat individual exemplarul scurt, montajul documentului extins și paginile 4–5 la rezoluție mai mare pentru tabel. Versiunea finală ține diagrama, descrierea și legenda compactă pe aceeași pagină, iar secțiunea de surse are ambele intrări pe pagina indicată de cuprins. Am verificat vizual semnele matematice, diacriticele, alinierea coloanelor și paginarea. În documentele livrate, probele PdfPig au găsit text extractibil fără U+FFFD și au confirmat etichetele, marcajele și conținutul căutabil. [Toate paginile demo](evidence/AS-06/suport-energie-pagini.png) · [Continuarea tabelului](evidence/AS-06/tabel-antet-repetat.png)

## Teste și conservare

~~~powershell
dotnet build windows/LectureCompanion.slnx --no-incremental --no-restore --nologo
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --filter 'FullyQualifiedName~StudyGuidePdfTests|FullyQualifiedName~Phase6PdfTests' --logger 'trx;LogFileName=pdf-tests.trx' --results-directory $out
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --logger 'trx;LogFileName=windows.trx' --results-directory $out
~~~

`$out` este `%LOCALAPPDATA%/LectureCompanionRecovery/AS-06-20261212`. Pentru probele PDF, `LC_AS06_EVIDENCE_DIRECTORY` indică `reports/ai-studio/evidence/AS-06`. [Teste de acceptanță](../../windows/tests/LectureCompanion.Tests/StudyGuidePdfTests.cs)

Build **exit 0**, **0 erori**, **216 avertismente**, aceleași semnături și multiplicități ca la AS-05. Teste PDF **10/10** cu exit 0, dintre care opt v2 și două de regresie v1. Suita Windows a raportat 189 rezultate `Passed`, din care **188 teste executate efectiv** și cazul opt-in ZimaOS `SKIPPED / NOT EXECUTED`. Testele verifică și respingerea unei citări alterate după validare, refuzul unui snapshot cu o omisiune, refuzul unei citări care acoperă sursa doar prin `Explicație AI`, restaurarea după eșecul istoricului, SHA-256 identic la export repetat și absența fișierelor `.part` sau `.rollback` rămase. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/windows-build.log) · [Comparația avertismentelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/warning-comparison.log) · [PDF TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/pdf-tests.trx) · [Windows TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/windows.trx)

Worktree oficial `codex/ai-studio-recovery`, HEAD `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Toate cele 97 de căi necomise de la intrarea în AS-06 sunt prezente, inclusiv cele 86 protejate. Originalul și backup-ul corespund la 49/49 digesturi. 40 de fișiere încă se potrivesc în worktree. Diferențele includ extensiile documentate anterior și cele două fișiere de export recuperate, extinse în această fază. Manifestul AS-01R și worktree-ul curat de remediere au fost verificate. Staging gol, fără commit și fără push. [Inventarul SHA-256](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/recovery-sha256.csv) · [Stare înainte](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/git-before.txt) · [Stare după](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/git-after.txt)

## QuestPDF și distribuție

- Referința directă și fișierele `project.assets.json` rezolvă **QuestPDF 2025.12.4**. Staging-ul Windows 0.8.0 conține DLL **2025.12.4.0**, cu SHA-256 `1A0065FC124169330466C705FE82AA267FA342B5C2CB99D73545E295BF6E8AE1`. Pachetul declară acceptarea obligatorie și indică `PackageLicense.md`, SHA-256 `BC3327857D8449F52EB29E0C677A756A6CB8A2E42F61349F64FD681455B474A5`. Același tag upstream publică termenii Community MIT și ghidul de eligibilitate al acelei versiuni. Pachetul indică includerea textului de copyright și a permisiunii la distribuire. [NuGet 2025.12.4](https://www.nuget.org/packages/QuestPDF/2025.12.4) · [Licența la tag-ul 2025.12.4](https://github.com/QuestPDF/QuestPDF/blob/2025.12.4/LICENSE.md) · [Dovezi locale](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-06-20261212/questpdf-audit.log)
- Notice-ul pe care îl include Inno Setup etichetează versiunea 2025.12.4 drept Community 3.0. ADR-0009 propune 2026.9.2 și documentează Community 3.0. Termenii Community 3.0 au data de intrare în vigoare 6 iulie 2026 și indică o licență source-available. Dovezile pentru pachetul fixat susțin analiza bazată pe textul său de distribuție. Acceptarea pentru utilizarea personală 0.8.0 și setarea `LicenseType.Community` sunt documentate. Conformitatea unui instalator pentru redistribuire și includerea textului complet aplicabil rămân de confirmat înainte de release. Versiunea, setarea și notice-ul distribuit au rămas la configurația anterioară. [ADR-0009](../../docs/adr/ADR-0009-pdf-engine.md) · [Notice](../../docs/DEPENDENCIES.md) · [Community 3.0](https://www.questpdf.com/license/community.html)

## Limite rămase

- Formulele complexe rămân reprezentate prin notația Unicode furnizată. Randarea LaTeX integrală și un format landscape dedicat tabelelor foarte late rămân deschise.
- Poarta PDF tratează strict orice omisiune din snapshot. Un document AS-05 poate fi gata pentru previzualizare cu omisiuni justificate și poate fi respins la export.
- PDF-ul și istoricul sunt coordonate pentru erorile tratate în același proces. O oprire bruscă între publicarea atomică a fișierului și tranzacția SQLite rămâne o limită. Exportul repetat a fost determinist în același mediu, cu aceeași versiune salvată, aceleași opțiuni și aceeași metadata de copertă.
- Verificările au folosit fixtures locale, fără generare nouă prin model, fără schimbări de runtime. ZimaOS este `SKIPPED / NOT EXECUTED`. Qwen2.5-3B rămâne implicit, iar candidatul Qwen3.5-4B rămâne izolat.

**AS-06 acceptată explicit cu verdictul `PASS WITH WARNINGS`.** Clarificarea licenței QuestPDF 2025.12.4 și a notice-ului Community 3.0 rămâne deschisă. [Checkpoint AS-07](AS-07_WINUI_AI_STUDIO.md)
