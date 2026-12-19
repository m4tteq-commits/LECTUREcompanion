# AS-07 — WinUI AI Studio

**Verdict propus — PASS WITH WARNINGS.** Interfața integrată, generarea locală, pauza și reluarea, editarea, redeschiderea și exportul PDF au fost exercitate în WinUI pe materiale sintetice. Scenariile automatizate verifică separat contractul, snapshot-ul, persistența și poarta de export.

## Implementare

- AI Studio este disponibil din meniul WinUI și din detaliul lecției. Selectorul folosește biblioteca existentă. Sursele includ transcrieri, PDF, PPTX, DOCX, TXT/MD, notițe și marcaje. Înregistrarea intră în context prin transcrierea ei. Materialele din aceeași materie cer activarea explicită a opțiunii. [Interfața WinUI](../../windows/src/LectureCompanion.App/Pages/StudyGuidePage.xaml) · [Catalogul de surse](../../windows/src/LectureCompanion.Services/StudyGuideSourceCatalog.cs)
- Presetul este română, nivel aprofundat, exemple, tabele, diagrame și referințe activate. Nivelul echilibrat este disponibil. Citările sunt obligatorii pentru validarea provenienței. Exercițiile și anexa cu transcriere integrală sunt inactive în profilul v2. Selectorul de modele afișează modele LLM instalate din catalog; Qwen2.5-3B rămâne implicit, iar candidatul Qwen3.5-4B rămâne în profilul izolat AS-02.
- Progresul vine din scheduler și din registrul ferestrelor din checkpoint. WinUI afișează etapele și numără ferestrele procesate, eșuate, omise și în așteptare. Valoarea 100% cere o stare finală validată. Comenzile refolosesc pauza, reluarea, anularea și reîncercarea din LocalAI. [ViewModel](../../windows/src/LectureCompanion.App/ViewModels/StudyGuideViewModel.cs) · [Contractul API](../../docs/API_CONTRACT.md)
- Editorul oferă capitole, titluri și texte, câmpuri pentru formule, grilă pentru tabele, câmpuri și previzualizare pentru diagrame, citări și etichete de proveniență. Editarea conținutului atribuit retrage citarea afectată și adaugă avertisment. Salvarea atomică revalidează documentul pe snapshot-ul jobului, iar o versiune învechită este respinsă. Regenerarea creează un job separat; propunerea se aplică numai la confirmare și numai pentru capitolul ales. [Serviciul de editare](../../windows/src/LectureCompanion.Services/StudyGuideDraftService.cs)
- Previzualizarea multipagină și exportul A4 folosesc documentul tipizat salvat. Poarta AS-06 respinge documentele invalide sau cu acoperire incompletă. Istoricul conține versiunea, hash-ul și calea PDF-ului, cu legătură pentru deschidere. [Integrarea rendererului](../../windows/src/LectureCompanion.Services/PdfExportService.StudyGuide.cs)

## Dovezi din WinUI

Profil de probă local și offline, cu o copie a bibliotecii sintetice AS-05. Numele de assembly al buildului de probă a fost schimbat temporar pentru ca instrumentul de captură să îl distingă de aplicația instalată; proiectul original a fost restaurat byte cu byte. Modelul folosit a fost Qwen2.5-3B Q4_K_M prin CUDA pe NVIDIA GeForce RTX 2060.

| Pas | Observație |
|---|---|
| Configurare | Selecția a trecut de la 1 la 3 materiale. Au fost incluse transcrierea editată, fișa PDF și notița. [Captură](evidence/AS-07/01-configurare.jpg) |
| Generare | Jobul `01a26a53-368c-7442-8294-518f52683d7c` a trecut prin „Pauză solicitată”, „În pauză” și reluare. A terminat la `ready_for_preview`, cu 1/1 ferestre procesate și două încercări, pe snapshot-ul `b4fefd0212357de3d8fa951b9c755f46682fe8782676157cb0f86d7453c59e56`. [Captură](evidence/AS-07/02-generare.jpg) |
| Editor | Am editat titlul „Energia mecanică – suport revizuit”, l-am salvat, apoi am redeschis jobul și am regăsit versiunea 2. Interfața a afișat patru referințe, inclusiv fișa la pagina 1 și localizări de transcriere și notiță. [Captură](evidence/AS-07/03-editor.jpg) |
| PDF | Previzualizarea nativă a afișat coperta editată și patru pagini. Exportul a creat fișierul de 98.303 octeți și istoricul a afișat același SHA-256 măsurat pe disc, `2b2bf51bcc8300afeccd985a6dae6b2d2ca45ffc30fc836cd0fd345533fc79ee`. [Previzualizare](evidence/AS-07/04-previzualizare-pdf.jpg) · [Istoric](evidence/AS-07/05-export.jpg) · [PDF exportat](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/suport-winui.pdf) |
| Regenerare | Jobul `01a26a57-53c4-7525-9934-ac8d67a274e9` a terminat pe același snapshot și a arătat propunerea separat. După confirmare, versiunea a trecut de la 2 la 3, iar titlul editat a rămas salvat. [Captură](evidence/AS-07/06-propunere-capitol.jpg) · [Dovezi din bazele locale](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/winui-evidence.txt) |
| Anulare | Un job separat, `01a26a59-b93f-78f7-b641-26d11a1b9b94`, a afișat „Oprire solicitată” și apoi „Oprit”. Editorul era indisponibil pentru jobul anulat. [Captură](evidence/AS-07/07-anulare.jpg) |

## Build și teste

| Comandă | Rezultat |
|---|---|
| `dotnet build windows/LectureCompanion.slnx -t:Rebuild` | Exit 0, 0 erori, 216 avertismente. Cele 214 chei distincte, comparate după eliminarea numerelor de linie, coincid cu AS-06. [Log final](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/windows-build-final.log) · [Comparația avertismentelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/warning-comparison.log) |
| `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --logger 'trx;LogFileName=windows.trx' --results-directory $e` | Exit 0, 192 cazuri raportate trecute, dintre care 191 au executat corpul testului. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/windows-tests.log) · [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/windows.trx) |
| `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --filter 'FullyQualifiedName~StudyGuide' --logger 'trx;LogFileName=ai-studio.trx' --results-directory $e` | Exit 0, 69 teste AI Studio trecute. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/ai-studio-tests.log) · [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/ai-studio.trx) |

`$e` indică `%LOCALAPPDATA%/LectureCompanionRecovery/AS-07-20261212`. ZimaOS este `SKIPPED / NOT EXECUTED`. Cazul opt-in returnează anticipat în absența configurării; runnerul îl contabilizează ca trecut. Au fost eliminate din mediul de test variabilele `LC_SERVER`, `LC_PAIRING_CODE` și `LC_PHASE6_OUT`.

Testele noi verifică selecția din catalog, invalidarea editărilor neconforme, protecția la scriere concurentă, redeschiderea cu snapshot identic, retragerea citării afectate, diferența dintre previzualizare și export, SHA-256, aplicarea strictă a propunerii și conservarea celorlalte editări. Validările AS-03–AS-06 exercită și acordul dintre JSON și schemă, ferestrele omise/eșuate, referințele invalide, checkpoint-urile de reluare și blocarea PDF-urilor incomplete.

## Conservare și limite

- Branch `codex/ai-studio-recovery`, HEAD `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Toate cele 103 căi din inventarul de la închiderea AS-06 sunt prezente, inclusiv cele 97 protejate. Worktree-ul `codex/phase8-remediation` este curat. Pentru folderul original și copia de siguranță, toate cele 49 de intrări recuperate corespund manifestului. [Stare Git](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/git-after.txt) · [Verificarea SHA-256](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-07-20261212/recovery-sha256.csv)
- PDF-urile și prezentările citate se deschid în aplicația asociată de Windows. Pagina sau diapozitivul sunt afișate în AI Studio; trimiterea directă la numărul paginii depinde de vizualizator. Pentru audio se folosește timestamp-ul deschis prin playerul existent.
- Editorul modifică structurile deja generate, inclusiv valorile și etichetele de tabel și diagramă. Adăugarea sau ștergerea arbitrară de noduri, rânduri și blocuri nu face parte din această versiune. Avertismentul despre bibliotecă modificată este verificat la randarea previzualizării sau exportului.
- Verificarea vizuală a folosit o singură configurație de afișare și materiale sintetice. După capturi, buildul final a inclus actualizarea etichetelor din lista joburilor, afișarea intervalelor de transcriere de la 0:00 și trecerea automată la editor. Aceste ajustări au fost compilate în buildul final. Comenzile au fost accesibile în arborele UI Automation. Acoperirea cititorului de ecran și a diferitelor rezoluții rămâne parțială.
- Latența anulării inferenței CPU rămâne deschisă. Interfața arată momentul solicitării separat de oprirea confirmată de backend.
- QuestPDF 2025.12.4 și notice-ul Community 3.0 urmează configurația acceptată în AS-06. Clarificarea licenței pentru redistribuire rămâne deschisă. [Checkpoint AS-06](AS-06_PDF_RENDERING_ENGINE.md)

Nu s-au creat commituri și nu s-a făcut push. AS-07 a fost acceptată explicit cu verdictul PASS WITH WARNINGS. [Checkpoint AS-08](AS-08_TESTING_ACCEPTANCE_AND_RELEASE.md)
