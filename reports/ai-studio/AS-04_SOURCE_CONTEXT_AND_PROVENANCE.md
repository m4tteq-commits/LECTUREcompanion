# AS-04 — Source Context and Provenance

**11 decembrie 2026 · Verdict `PASS` pentru context și proveniență · Checkpoint acceptat explicit de utilizator**

AS-03 este acceptată ca bază a contractelor v2. AS-04 livrează captura, persistența și consumul contextului local pentru un job, cu teste pe SQLite și fișiere temporare. Conectarea completă la generatorul v2 și producerea unui document prin inferență aparțin AS-05. [Acceptarea AS-03](AS-03_CONTRACTS.md) · [Documentația RAG](../../docs/RAG_AND_SEARCH.md#10-contextul-surselor-pentru-ai-studio-as-04)

## Implementare

| Graniță | Comportament verificat |
| --- | --- |
| Selecție și captură | `StartAsync` primește ID-ul jobului, lecția, selecția explicită, temele și bugetul de context. Preferă ultima transcriere finalizată și textul editat. În mod implicit, materialele sunt limitate la lecție. O selecție explicită cu scope pe materie permite materiale din aceeași materie. Sursele din afara scope-ului sunt excluse și raportate. [Cititorul de surse](../../windows/src/LectureCompanion.Services/StudyGuideSourceReader.cs) |
| Proveniență și integritate | Snapshot-ul păstrează ID-ul sursei, ID-ul lecției și al materiei, numele, revizia disponibilă, SHA-256 al sursei și al fragmentului, aliasul și textul exact pentru model. Locatoarele includ segmentul și intervalul transcrierii, pagina fizică PDF, poziția PPTX din ordinea relațiilor de prezentare, paragraful XML DOCX și ID-urile notițelor/bookmark-urilor cu timestamp unde există. TXT/MD indică documentul. Atașamentele trebuie să corespundă hash-ului bibliotecii. Atașamentele sunt citite și reverificate prin același flux local. Fragmentele cu localizare invalidă sunt excluse și semnalate. [Extractor](../../windows/src/LectureCompanion.Services/DocumentTextExtractor.cs) |
| Captură reproductibilă | `StudyGuideContextStore` salvează în profilul local un checkpoint versionat, cu hash al payload-ului, SHA-256 al snapshot-ului și al planului, selecția fixată, versiuni, excluderi, aliasuri și temele cu dovezile lor. Publicarea este atomică și fără suprascriere. Apelurile concurente pentru același ID ajung la același checkpoint. Reutilizarea aceluiași ID cu altă cerere este respinsă. Un checkpoint corupt eșuează la citire. [Stocare](../../windows/src/LectureCompanion.Services/StudyGuideContextStore.cs) |
| Map-Reduce și acoperire | `ForWindow` citește doar aliasuri și text din snapshot-ul fixat. Planul conține toate fragmentele admise, iar `MeasureCoverage` verifică rezultatele față de plan și calculează ferestre procesate, omise justificat, eșuate și în așteptare. Măsoară și numărul fragmentelor acoperite. Fereastra lipsă rămâne în așteptare. Condiția AS-03 pentru publicare rămâne în vigoare. [Builder](../../windows/src/LectureCompanion.Services/StudyGuideContextBuilder.cs) |
| Capitole și istoric | `PrepareRegenerationAsync` redeschide dovezile capitolului din checkpoint. Citirea și regenerarea nu au nevoie de materialele originale ori de indexul curent. Istoricul local înregistrează cererea și ID-urile referințelor. `RecordChapterCitationsAsync` acceptă capitole dintr-un document validat AS-03 pentru același snapshot și respinge o citare din afara dovezilor capitolului. Operațiunile repetate cu același ID și același payload sunt idempotente. |
| Detectarea schimbărilor | `InspectSourcesAsync` compară selecția fixată cu biblioteca actuală. Raportează surse neschimbate, schimbate, dispărute sau indisponibile. Citirea pentru comparație păstrează snapshot-ul inițial. La capturare, sursele rămase valide pot fi folosite cu avertismente. Dacă nu rămâne niciun fragment verificabil, jobul nu primește checkpoint publicabil. |

## RAG și clasificarea dovezilor

- Au fost reutilizate `rag_documents`, `rag_chunks`, `rag_chunks_fts` și clasificarea existentă BM25, cosine și RRF. Candidații vectoriali sunt filtrați după ID-urile documentelor aprobate. Înainte de clasificare, candidații sunt verificați față de versiunea fixată după text și locator, inclusiv segmentele și intervalul pentru transcrieri. FTS primește numai ID-urile fragmentelor verificate. [RagIndexService](../../windows/src/LectureCompanion.Services/RagIndexService.cs)
- În completare, fragmentele fixate pot fi selectate pe baza termenilor comuni și a cosine din `HashedTextEmbedder`, un fallback lexical determinist. Limita este de opt fragmente distincte ca text per temă. O temă fără fragmente eligibile rămâne `De verificat`. Dovezile din capitol sunt salvate la capturare și rămân identice la reluare.
- La pregătirea contextului, fragmentele identice și fragmentele complet incluse în altele sunt deduplicate în același locator. Fragmentele identice din surse sau poziții diferite își păstrează fiecare proveniența în snapshot și intră în calculul acoperirii.

## Teste și dovezi

Testele folosesc documente sintetice PDF, DOCX și PPTX, date SQLite izolate, mutații ale fișierelor și citire dintr-o instanță nouă a store-ului. Acoperă modificarea PDF și SHA-256, ștergerea fizică și din bibliotecă, înlocuirea neconfirmată, reluarea Map-Reduce după reindexare, regenerarea după modificare, editat versus raw, pozițiile reale și locatoarele invalide, surse neaprobate, aliasuri false, validarea citărilor pe capitol, contextul corupt și pornirile concurente. [Teste AS-04](../../windows/tests/LectureCompanion.Tests/StudyGuideContextTests.cs)

Comenzile au fost executate din worktree-ul `codex/ai-studio-recovery`. `$evidence` indică `%LOCALAPPDATA%\LectureCompanionRecovery\AS-04-20261211`. Variabilele opt-in ZimaOS au fost eliminate din mediul shell-ului de test.

~~~powershell
dotnet build windows/LectureCompanion.slnx --no-incremental --no-restore --nologo
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --filter 'FullyQualifiedName~StudyGuideContextTests|FullyQualifiedName~StudyGuideContractTests' --logger 'trx;LogFileName=as04-context.trx' --results-directory $evidence
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --logger 'trx;LogFileName=windows.trx' --results-directory $evidence
~~~

| Probă | Rezultat | Dovezi |
| --- | --- | --- |
| Rebuild Windows | **Exit 0. 216 avertismente, 0 erori, 51,80 s.** Identice cu AS-03 după cale, poziție, cod, mesaj și multiplicitate. | [Jurnal build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/windows-build.log) |
| Context și contracte | **Exit 0. 43/43 trecute**, dintre care 10 AS-04 și 33 AS-03. | [Jurnal test](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/as04-context.log) · [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/as04-context.trx) |
| Suita Windows | **Exit 0. 165 executate cu succes**, inclusiv testele v1 de export și RAG. VSTest raportează 166 `Passed`, inclusiv metoda opt-in. | [Jurnal test](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/windows-tests.log) · [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/windows.trx) |
| ZimaOS opt-in | **`SKIPPED / NOT EXECUTED`**. Metoda a ieșit înainte de contactarea serverului, deși apare `Passed` în sumar. | [TRX Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/windows.trx) |

Comparația jurnalelor a găsit 214 semnături distincte de avertisment pe fiecare parte și zero diferențe. O primă rulare a testului de istoric a fost respinsă la schema wire deoarece fixture-ul folosea un ID de capitol fără sufix numeric. Fixture-ul a fost corectat la `chapter-01`, iar comenzile de mai sus au fost reluate integral. [Comparația buildurilor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/warning-comparison.log) · [Rezultatul inițial](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/initial-fixture-run/as04-context.log)

## Conservare și limite

- HEAD `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Toate cele 80 de căi necomise de la intrarea în AS-04 sunt prezente, inclusiv cele 70 din checkpoint-urile precedente. Staging gol, fără commit și fără push. Din cele 49 de fișiere recuperate, 48 corespund în continuare în worktree. Al 49-lea este `RagIndexService.cs`, extins în AS-04. Originalul și backup-ul corespund cu **49/49** digesturi. Manifestul AS-01R are același SHA-256, iar `codex/phase8-remediation` a rămas curat la același HEAD. [SHA-256](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/recovery-sha256.csv) · [Stare Git înainte](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/git-before.txt) · [Stare Git după](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-04-20261211/git-after.txt)
- Qwen2.5-3B rămâne implicit. Qwen3.5-4B rămâne în profilul izolat. Runtime-ul, NuGet, schema JSON wire, Android, serverul, WinUI și exportul PDF au rămas la configurațiile anterioare. Nu s-au rulat noi probe de inferență. Cele 120,5 s de anulare CPU și eșecul cu patru segmente la ambele modele rămân limitări AS-02.
- Snapshot-ul fixează textul folosit la generare și hash-ul atașamentului original. Atașamentele binare nu sunt arhivate în checkpoint. Un PDF fără text extras, un format nesuportat sau o relație PPTX neverificabilă produce o notificare. Deschiderea originalului la pagină depinde de fișierul disponibil și de viewer. Aliasurile și legăturile interne nu promit un deep link implementat în WinUI.
- Ferestrele AS-04 folosesc o împărțire deterministă în caractere. Pipeline-ul AS-05 trebuie să aplice tokenizer-ul, bugetul de instrucțiuni și ieșire în plafonul de 8.192 și să alimenteze registrul cu rezultatele reale. Nu au fost testate inferența Map-Reduce ori regenerarea prin model în această fază. Testele au verificat reproducerea intrărilor și trasabilitatea ieșirilor validate cu fixture-ul JSON.

**AS-04 a fost acceptată explicit cu verdictul PASS.** Snapshot-ul și proveniența sunt baza oficială pentru conectarea generatorului. [AS-05](AS-05_AI_GENERATION_PIPELINE.md)
