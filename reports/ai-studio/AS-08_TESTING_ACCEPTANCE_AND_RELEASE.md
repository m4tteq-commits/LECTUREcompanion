# AS-08 — Testing, Acceptance and Release

**Verdict tehnic AS-08 pentru acceptarea produsului — BLOCKED.** Generarea, editarea, proveniența și exportul au dovezi funcționale. Criteriul de corectitudine academică a eșuat pe materiale românești de control, inclusiv în PDF-uri care au trecut toate verificările structurale. Fidelitatea pe cursuri reale anonimizate rămâne nevalidată.

**Distribuire — neautorizată.** Există un candidat local de testare 0.9.0. Clarificarea licențelor, acceptarea explicită a utilizatorului și remedierea problemelor academice sunt condiții distincte pentru distribuire.

## Matricea de acceptanță

| Criteriu | Rezultat | Dovezi |
|---|---|---|
| O singură transcriere | PASS | Modelul CUDA a terminat, 1/1 ferestre și 1/1 fragmente cu citare. Export A4 de 4 pagini, SHA-256 verificat. |
| Transcriere, PDF și notiță | PASS funcțional | Modelul CUDA a terminat, 1/1 ferestre și 4/4 fragmente cu citare. Export A4 de 4 pagini. Documentul include formulă, exemplu fundamentat și diagramă. Tabelul lipsește, deși fișa are două valori comparabile. |
| Transcriere lungă și Map-Reduce | PASS funcțional | 24 segmente, 5/5 ferestre procesate, 24/24 fragmente citate, 5 capitole, PDF de 7 pagini. Generarea a durat 207,5 s. Rezumatul repetă un subiect și include formulări administrative. Combinația surse mixte plus transcriere lungă în același job rămâne neacoperită nativ. |
| Regenerare fără pierderea editărilor | PASS pentru cazul controlat | Teste de pipeline și editor. Sesiunea WinUI AS-07 arată propunerea pe același snapshot, aplicarea explicită și păstrarea titlului editat. |
| Salvare, redeschidere și recuperare | PASS pentru salvarea făcută explicit | Testele redeschid draftul din disc și resping versiunile concurente. În AS-08, buildul WinUI pornit separat a redeschis un job lung din profilul copiat, cu 5 capitole și 24 referințe. Recuperarea editărilor nesalvate după terminarea forțată a aplicației rămâne neacoperită. |
| Citări și proveniență | PASS structural | 90/90 utilizări de alias validate, 20/20 fragmente citate ca provenind din curs și 10/10 perechi de intervale verificate în lotul academic. PDF-ul afișează etichete distincte. Semantica afirmațiilor are evaluare separată mai jos. |
| Formule, tabele, exemple, diagrame | PASS renderer, BLOCKED pentru completitudine academică | Fixture-ul controlat are toate blocurile. Modelul nativ a generat tabele în 2/10 fișe, diagrame în 9/10 și un singur bloc de exemplu în 10 fișe. Un exemplu etichetat explicit din curs a intrat în exportul mixt. |
| Export PDF și integritate | PASS | 6/6 exporturi AS-08 sunt A4, au text extractibil și același SHA-256 pe disc și în istoricul aplicației. Verificare vizuală pe pagini cu formule, diagrame, tabele, referințe, copertă, cuprins și continuare. |
| Sursă absentă, fragment invalid, fereastră eșuată | PASS automatizat | Testele existente verifică atașament lipsă/înlocuit, fragment neverificabil sau din afara selecției, plan incomplet, JSON parsabil neconform, cel mult o reparație per unitate și blocarea exportului invalid. Excepțiile au fost provocate prin fixtures, fără acces la biblioteca personală. |
| Anulare și reluare | PASS pentru starea și persistența jobului, avertisment de latență | Cazul CPU confirmă anulare în 47,409 s, fără rezultat publicat. Următorul job CPU a terminat în 71,625 s. Testele acoperă reluarea fără duplicare, persistarea checkpoint-ului și reîncercarea. WinUI AS-07 verifică pauza, reluarea și anularea pe CUDA. |
| UI, redimensionare, tastatură | PASS parțial | Probe la 1920 × 1080 cu 125% și 150%, la 1600 × 900 cu 125%, în fereastră și maximizat. Selectarea unei generări cu Enter și numele controalelor au fost vizibile în UI Automation. Cititorul de ecran, grila WinUI cu 40 de rânduri și ciclul suplimentar de închidere/redeschidere a draftului au rămas neacoperite după oprirea automatizării UI de către utilizator. Rezoluția și scalarea au fost restaurate la 1920 × 1080 și 125%. |
| ZimaOS opt-in | SKIPPED / NOT EXECUTED | Nu a fost identificat un endpoint de test izolat cu acreditări/volum dedicate. Testul real a ieșit prin condiția opt-in și nu a contactat serverul. HTTPS/certificatul, autentificarea, upload-ul, SHA-256, întreruperea și reluarea pe ZimaOS rămân nevalidate în AS-08. |
| Documente legacy, regresie Windows | PASS | 191 cazuri Windows executate efectiv, din care 69 AI Studio. Readerul v1 și exportul legacy sunt exercitate în suită. Nu există modificări AS-08 ale codului Android, serverului sau contractelor comune. |

[Logul probelor CUDA](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/academic-run.log) · [Rezultatele exporturilor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/pdf-verification.json) · [Logul CPU](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/cpu-run.log) · [Acceptarea WinUI AS-07](AS-07_WINUI_AI_STUDIO.md)

## Evaluarea academică

Zece mini-lecții românești sintetice, reprezentative pentru subiecte universitare. Etichetele au fost fixate înainte de rulare și includ idei-cheie, formule, valori, unități, exemple, intervale de transcriere și limitele dovezilor. Rezultatele native au fost comparate manual cu sursa. Nicio transcriere privată nu a fost copiată în repository. Un lot cu prelegeri reale anonimizate, revizuit de specialiști, este necesar înainte de a declara suporturile corecte academic. [Fixture-uri și etichete](evidence/AS-08/fixtures-ro.json) · [Metrici pe document](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/academic-metrics.json) · [Rezultate JSON complete](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/academic)

| Fișă | Rezultat al reviziei manuale |
|---|---|
| Energia cinetică | Formula și 9 J apar. Explicația AI compară 1,5 cu 3 m/s, dar asociază comparației 9 și 36 J, care corespund altor viteze pentru masa dată. Eroare numerică. |
| Legea lui Ohm | U = RI, 12 V și condiția de temperatură apar în text și tabel. Blocul de formulă conține exemplul numeric, iar formula generală lipsește din secțiunea dedicată. |
| Fotosinteză | Apar cloroplastele, ATP, oxigenul, ciclul Calvin și stroma. O propoziție leagă ambiguu oxigenul de cele două etape. Diagrama ajută la separarea lor, dar textul cere revizuire. |
| Probabilitate condiționată | Definiția, condiția P(B) > 0 și valoarea 0,25 sunt corecte în text. Expresia lipsește din blocul de formulă. |
| Derivată și viteză | Explicația oferă corect v(t) = 4t, apoi scrie s(t) = 12 m/s. Variabila poziției primește unitatea vitezei. |
| Controlul fluxului TCP | Sunt prezente receptorul, fereastra de congestie și minimul dintre ferestre. Blocul „exemplu” reformulează definiția, fără un scenariu practic. |
| Concentrația molară | c = n/V, 0,4 mol/L și lipsa datelor de temperatură sunt păstrate. Tabelul și diagrama apar, dar blocul de exemplu lipsește. |
| Elasticitatea cererii | Explicația redă raportul și −2. Citatul „Din curs” se oprește înainte de a numi variația procentuală a prețului. Citatul urmează textul sursă, dar extrasul incomplet pierde definiția. |
| Mediană | Documentul spune că mediana este 3, apoi că se calculează ca media dintre 3 și 5. Regula pentru număr impar este prezentată greșit. Repetiția apare în mai multe blocuri diferite. |
| Termodinamică | Semnul lui W, exemplul de 60 J și nedeterminarea temperaturii sunt corecte. Diagrama fluxurilor și exemplul tipizat lipsesc. |

- **JSON Schema 2020-12** confirmă 10/10 documente finale. Au fost 12 respingeri de validare și 7 reparații în 57 de completări pe unități. Rata răspunsurilor brute conforme la prima încercare la nivel de document nu a fost măsurată. Poarta necesară și controalele de reparare au funcționat pentru unitățile din probă.
- **Ancorare și acoperire.** 90/90 utilizări structurale de alias țintesc ferestre procesate. 20/20 fragmente sunt acoperite de paragrafe `course`. 20/20 dintre aceste paragrafe conțin text literal din fragment. Cele 29 elemente `course` și 22 elemente `ai` au etichete distincte. Aceste măsuri nu acordă automat credit academic propozițiilor AI și nu măsoară fidelitatea fiecărei afirmații parafrazate. Timestamp-urile verificate sunt cele din fixture, nu timpi furnizați liber de model.
- **Artefacte.** Capetele muchiilor sunt valide la 9/9 diagrame. Formula generală apare corect drept bloc separat în 3/6 fișe în care era așteptată — energia cinetică, concentrația molară și termodinamica. Tabelele apar la Ohm și concentrație, dar lipsesc inclusiv în proba mixtă cu valori comparabile. Nu au apărut exerciții, quiz sau flashcards.
- **Redundanță.** 0/32 paragrafe sunt duplicate textual în lotul scurt. Revizia manuală a găsit repetarea semantică a explicației despre mediană și repetarea titlului „Conservarea energiei” în rezumatul nativ lung.

## Verificarea visuală și a confidențialității

- [Fereastră inițială](evidence/AS-08/ui-fereastra.jpg) · [Editor cu 5 capitole maximizat la 1920 × 1080 / 125%](evidence/AS-08/ui-maximizat.jpg) · [Editor la 150%](evidence/AS-08/ui-editor-150.jpg) · [Editor la 1600 × 900 / 125%](evidence/AS-08/ui-editor-1600.jpg)
- [Exporturi native AS-08, inclusiv tabelul și diagrama Ohm](evidence/AS-08/pdf-as08-native.jpg) · [Copertă, cuprins și citări ale exportului WinUI](evidence/AS-08/pdf-nativ.jpg) · [Fixture cu formule, tabel și diagramă](evidence/AS-08/pdf-formule-tabele-diagrame.jpg) · [Fixture de stres, 40 de rânduri și 34 de pagini](evidence/AS-08/pdf-paginare-lunga.jpg)
- Workerul academic a avut numai conexiuni TCP observate pe loopback în 223 de eșantioane. Aceasta este observare specifică procesului, fără captură exhaustivă de pachete sau DNS. Rezultatul Release a fost generat cu motorul din staging și nu a inclus marcatorii de text/prompt/răspuns căutați în logul workerului. Verificarea logurilor Release este limitată la scenariul probat.
- Contractele și testele limitează identificatorii la snapshot și blochează sursele din afara selecției. RAG și modelul primesc planul fixat. Rendererul de diagrame compune forme și text controlat. Extragerea SVG și auditarea tuturor exporturilor împotriva referințelor externe rămân parțiale. [Telemetrie](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/privacy-telemetry-summary.txt) · [Smoke Release](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/release-smoke.log)

## Performanță și mediu

Ryzen 7 4800H, 15,42 GiB RAM fizic, NVIDIA GeForce RTX 2060 cu 6.144 MiB VRAM, driver 621.47, CUDA 12.9, Windows 11 Home x64, build 26300. Modelul implicit `qwen2.5-3b-instruct-q4_k_m.gguf`, 2.104.932.768 octeți, SHA-256 `626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d`. Context până la 8.192 de tokeni. Telemetria aplicației raportează 36 straturi GPU, iar logul nativ 37/37, incluzând stratul de ieșire în numărătoarea backend-ului.

Timpul total din lotul academic este 11,285–57,060 s, mediană 26,204 s. Runtime-ul măsoară 21,39–58,46 bucăți text/s, mediană 48,94. Contorul aplicației măsoară bucăți emise, deci tokens/s după tokenizer rămâne nemăsurat. Lotul nu reprezintă un benchmark controlat, deoarece proba CPU și unele operațiuni de build s-au suprapus. Vârful observat a fost 2.638 MiB VRAM la nivel de placă, 923 MB working set și 3,43 GB memorie privată a procesului CUDA. [Logul CUDA](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/academic/engine.log) · [Eșantioane independente](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/host-samples.jsonl)

## Comenzi și conservare

`$e` reprezintă `%LOCALAPPDATA%/LectureCompanionRecovery/AS-08-20261212`; `$engine` indică DLL-ul LocalAI compilat pentru linia respectivă, iar `$probe` DLL-ul harness-ului din folderul de dovezi.

| Comandă | Rezultat |
|---|---|
| `dotnet build windows/LectureCompanion.slnx -t:Rebuild` | Exit 0. 0 erori, 216 avertismente. Cele 214 chei distincte și frecvențele coincid cu AS-07. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/windows-build.log) · [Comparație](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/warning-comparison.log) |
| `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --logger 'trx;LogFileName=windows.trx' --results-directory $e` | Exit 0. VSTest raportează 192 cazuri trecute. 191 au rulat efectiv, deoarece cazul ZimaOS a ieșit anticipat. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/windows-tests.log) · [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/windows.trx) |
| `dotnet $probe $engine "$e/academic" academic "$e/fixtures-ro.json"` | Exit 0. 10 fișe și 3 scenarii operaționale publicate. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/academic-run.log) · [Harness](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/probe/Program.cs) |
| `dotnet $probe $engine "$e/cpu" cpu` | Exit 0. Anulare și job de control CPU. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/cpu-run.log) |
| `dotnet $probe $engine "$e/academic" export` | Exit 0. 6 PDF-uri. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/pdf-exports.log) · [Exporturi locale](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/academic/exports) |
| `.\scripts\package-windows.ps1 -InnoCompiler $compiler -Version 0.9.0 -OutputDirectory "$e/local-rc"` | Exit 0. Pachet local Inno Setup. Motorul din staging a terminat generarea de probă CUDA în 29,438 s. [Log de pachet](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/package.log) · [SHA-256 și semnătură](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/local-rc.sha256.txt) |

Fixture-urile PDF au fost randate prin `pdftoppm -r 85 -png`; `pdfinfo` a verificat paginarea. Verificarea pe text și dimensiuni a folosit Pypdf, în mediu separat de aplicație. Pentru buildul UI automatizat s-a folosit temporar un nume de assembly distinct, iar fișierul de proiect a fost restaurat byte cu byte. [Build de probă WinUI](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/winui-build.log)

Branch `codex/ai-studio-recovery`, HEAD `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Cele 118 căi necomise de la intrarea în AS-08 și toate cele 103 protejate sunt prezente. Toate cele 49 de intrări au fost verificate din nou în original și în copie. Worktree-ul `codex/phase8-remediation` este curat. Nu s-au creat commituri și nu s-a făcut push. [Inventar Git](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/git-after.txt) · [Hash-uri verificate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-08-20261212/recovery-sha256.csv)

## Probleme deschise și criterii 0.9.0

| Severitate | Problemă și efect | Criteriu de închidere |
|---|---|---|
| Blocant pentru acceptarea produsului | Contradicții numerice și semantice ajung în documente valide tehnic. Cazurile mediană, energie și derivată o demonstrează. | Zero erori materiale în cazurile de regresie și revizie pe un lot anonimizat real. Declarația de suport complet cere fidelitate, nu doar acoperirea la nivel de alias. |
| Ridicată | Citări literale uneori trunchiate. În economia probei, constructorul alternativelor Map limitează extrasul la 110 caractere, ceea ce taie definiția. | Extras complet ori marcare explicită a trunchierii, verificată în pipeline, editor și PDF. |
| Ridicată | Formule centrale, tabele și exemple tipizate lipsesc în prezența dovezilor. Unele blocuri de exemplu sunt respinse corect, iar un răspuns gol poate fi valid structural. | Fixture-uri cu artefacte așteptate, motiv vizibil al omisiunii și verificare a întregului lanț până la export. |
| Medie | Anularea CPU are latență de 47,4 s în proba actuală și nu are o limită garantată. | Măsurători la încărcări diferite și criteriu convenit pentru confirmarea stării de oprire. |
| Medie | Matricea vizuală a trecut pe un singur sistem. Testarea naratorului, a tabelelor lungi în editor și a recuperării după oprire forțată rămâne deschisă. | Verificare WinUI pe matricea convenită, inclusiv monitor/DPI diferit și scenarii asistive. |
| Ridicată dacă sincronizarea AI Studio intră în scopul 0.9.0 | Staging ZimaOS indisponibil. Drafturile AI Studio, snapshot-urile și istoricul PDF sunt locale; exportul se poate atașa prin fluxul de documente existent. Sincronizarea automată a draftului și a istoricului nu există în mapperul curent. | Staging izolat și dovadă pentru HTTPS, autentificare, upload/test SHA-256 și reluare. Orice extindere a sincronizării AI Studio cere specificație proprie. |
| Blocant pentru distribuție | QuestPDF 2025.12.4 are textul de licență aferent pachetului și tagului, iar notice-ul inclus în setup declară Community 3.0. Termenii Community 3.0 publici au altă dată și alte condiții. | Clarificare documentată pentru fișierul distribuit, eligibilitatea utilizării și notice-ul aplicabil; acceptare separată înainte de orice publicare. |

Defectele academice au fost consemnate pe rezultatele efective. Corectarea prompturilor sau a validării semantice ar schimba pipeline-ul acceptat și ar cere reluarea lotului; implementarea și runtime-ul au rămas la configurația verificată. Documentația licențelor citează [pachetul QuestPDF 2025.12.4](https://www.nuget.org/packages/QuestPDF/2025.12.4), [licența la tagul exact](https://github.com/QuestPDF/QuestPDF/blob/2025.12.4/LICENSE.md), [Community 3.0](https://www.questpdf.com/license/community.html) și [Qwen Research License](https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF/blob/main/LICENSE).

## Instalare locală, utilizare și recuperare

- Candidatul local `LectureCompanion-Windows-0.9.0-x64-setup.exe` este nesemnat, are 620.062.044 octeți și SHA-256 `c7f8ee31229af39c0a01e8dd4e663155c67a877294da88cb7045120b10cc3705`. Compilarea și motorul Release din staging au fost verificate. Instalarea peste versiunea utilizatorului și rollback-ul installerului nu au fost executate. Candidatul nu include fișiere GGUF.
- Pentru o instalare acceptată ulterior, se folosește un mediu Windows 11 x64 de test, se verifică SHA-256, se rulează installerul ca utilizator, apoi se configurează modelul local din AI local. Se deschide o lecție → AI Studio, se selectează sursele, se generează, se revizuiesc conținutul și citările, se salvează draftul și se exportă A4. Qwen2.5-3B este implicit. Qwen3.5-4B rămâne în profilul izolat. Configurația hardware de mai sus este demonstrată, fără validarea unor cerințe minime pentru toate calculatoarele.
- Pachetul curent folosește Windows App SDK 2.7.0, LLamaSharp și pachetele native 0.30.0, QuestPDF 2025.12.4 și PdfPig 0.1.16. Qwen2.5-3B se instalează separat. Licența modelului limitează dreptul standard la cercetare/evaluare necomercială și cere licență de la autor pentru utilizarea comercială. [Dependențe](../../docs/DEPENDENCIES.md) · [Modele](../../docs/AI_MODELS.md)
- Înaintea unui upgrade, se închid UI și LocalAI, se copiază profilul Windows complet cu baza SQLite și eventualele fișiere WAL/SHM, media, setările, snapshot-urile, drafturile și profilul LocalAI cu joburi și modele. Se includ directoarele media/AI externe și PDF-urile exportate în alte locații, se generează manifest SHA-256 și se verifică deschiderea copiei în profil izolat. Restaurarea se face cu procesele închise și cu versiunea Windows compatibilă a aplicației. Secretele DPAPI depind de contul Windows, deci migrarea pe alt cont poate cere reasociere.
- Criteriile 0.9.0 rămân corectitudine academică, integritate completă a surselor și exportului, testare de recuperare și accesibilitate, testare ZimaOS pentru funcțiile declarate, instalare/upgrade/rollback în mediu izolat, clarificarea licențelor și acceptarea explicită pentru distribuire.

**Raportul AS-08 a fost acceptat ca evaluare cu verdictul BLOCKED.** Produsul și distribuirea 0.9.0 nu au fost acceptate. [Checkpoint AS-08R](AS-08R_ACADEMIC_QUALITY_REMEDIATION.md)
