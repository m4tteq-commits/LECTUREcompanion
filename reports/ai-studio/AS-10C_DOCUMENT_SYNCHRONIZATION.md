# AS-10C — Sincronizarea documentelor AI Studio v2

**Checkpoint tehnic · BLOCKED**
**Statut academic · BLOCKED**
**Worktree · `codex/ai-studio-recovery`, bază `41923a2`**

Implementarea conectează joburile finalizate ale fluxului AS-10B la versiunile documentului și la editorul Android. Domeniul implementat folosește ID-ul jobului drept ID stabil al documentului și dispozitivul Android solicitant drept proprietar. Documentele create exclusiv pe Windows necesită asocierea explicită cu un destinatar eligibil înainte de a putea fi sincronizate.

[Contractul de sincronizare v1](../../docs/ai-studio/10C_DOCUMENT_SYNC.md)

## Flux și protecții

- Windows pune documentul, snapshot-ul, planul, sursele cu reviziile și hash-urile lor, citările, clasificările afirmațiilor și constatările validatorului într-o coadă locală persistentă. Workerul deja autorizat reia trimiterea când backendul este disponibil. PDF-ul este asociat numai versiunii eligibile și este revalidat la SHA-256 înainte de transport.
- Serverul verifică proveniența operației din pairing și grantul actual al cursului. Verifică hash-ul exact al payload-ului și al PDF-ului, apoi persistă versiunea și fișierul în aceeași tranzacție. Evaluarea academică rămâne pe laptop. Android poate trimite doar editări de text pentru câmpuri existente și moștenește dovezile din versiunea de bază. Versiunea editată are nevoie de verificare.
- Versiunile au UUID, părinte, număr de revizie și autor. Retransmiterea cu aceiași identificatori și aceleași date păstrează o singură revizie. O editare concurentă rămâne vizibilă ca ramură de conflict. Alegerea explicită a ramurii verifică dacă utilizatorul a văzut ultima versiune curentă.
- Android afișează istoricul, capitolele, câmpurile, citările, formulele, tabelele, relațiile dintre nodurile diagramelor și avertismentele. PDF-ul este disponibil din revizia aprobată. Windows are o acțiune explicită pentru preluarea editărilor Android. Aplicarea acestora folosește validarea v2 existentă și retrage citările afectate.

## Fișiere modificate

| Componentă | Fișiere |
| --- | --- |
| Server | `StudioDocumentEndpoints.cs`, `StudioDocumentVersion.cs`, `ServerDbContext.cs`, `Program.cs`, migrarea `As10cStudioDocumentSync` cu designer și snapshot |
| Windows | `StudioDocumentSync.cs`, `AiHostQueueClient.cs`, `WindowsAiWorker.cs`, `StudyGuideDraftService.cs`, `StudyGuideViewModel.cs`, `StudyGuidePage.xaml` și code-behind, `App.xaml.cs` |
| Android | `StudioDocuments.kt`, `LectureDetailScreen.kt`, `LectureDetailViewModel.kt`, `StudyMaterialList.kt`, `SyncApi.kt`, `SyncEngine.kt` |
| Verificări | `AiQueueApiTests.cs`, contractul de sincronizare și acest raport |

## Probe

| Mediu | Comandă și rezultat |
| --- | --- |
| Windows, aplicație | `dotnet build windows/LectureCompanion.slnx --no-restore` · 0 erori, 212 avertismente. `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build` · 277 trecute. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/windows-build-final.log), [teste](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/windows-tests-final.log) |
| Windows, server | `dotnet test server/tests/LectureCompanion.Server.Tests/LectureCompanion.Server.Tests.csproj --no-restore` · 24 trecute, o probă specifică PostgreSQL sărită aici. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/windows-server.log) |
| Linux, ZimaOS | Build și suită server cu PostgreSQL 18.7 într-un mediu Docker izolat. 25 trecute, inclusiv migrarea și proba de revizii, conflict, PDF și revocare. [Comenzi](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/linux.sh), [rezultate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/linux/linux.trx) |
| Android | `gradlew.bat :app:compileDebugKotlin :core:data:testDebugUnitTest --offline --console=plain` · build și teste unitare trecute. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/android-final.log) |
| Laptop Windows și PostgreSQL ZimaOS | `run-worker-probe.ps1 -Phase document` · Qwen2.5-3B pe CPU a produs un rezultat v2 prin worker. După o eroare de transport a rezultatului AS-10B, aceeași inferență a fost refolosită. Clientul HTTP cu identitate Android a citit revizia 1 din PostgreSQL și a verificat snapshot-ul, starea `draft`, `CanPrint=false` și SHA-256 `2388230e2eedd2a00a569084386cae8b8edf37f7a790876d5351f703ed7b4942`. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/probe-document.log) |

Proba server acoperă SHA-256 greșit, duplicate, draft blocat fără PDF, publicarea și descărcarea PDF-ului aprobat, editarea unei versiuni vechi, alegerea ramurii și revocarea accesului. Datele de test sunt sintetice. Un script verifică manifestul pachetului independent, 49/49 hash-uri pentru original și backup și cele 56 de fișiere arhivate. [Integritate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/protection.json), [arhive](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/archives.log), [pachet](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-20261217-114753/worktree.json)

## Cerințe deschise

- Documentele istorice și cele generate exclusiv din WinUI pot fi deschise în fluxul Windows existent. Importul lor în sincronizare și asocierea autorizată cu dispozitivul destinatar rămân de implementat.
- Uploadul reviziilor este atomic, limitat ca dimensiune și reluat idempotent prin retransmiterea cererii. Reluarea documentului sau a PDF-ului de la offset rămâne o cerință deschisă.
- Redeschiderea după repornirea tuturor dispozitivelor și interacțiunile din UI pe un dispozitiv Android nu au fost verificate integral. Testele de server și compilarea Android sunt dovezi separate. Diagramele sunt prezentate prin etichete și relații textuale.
- Deploymentul de producție rămâne la checkpoint. ASUS TUF A15 este singurul executor AI, cu Qwen2.5-3B implicit. Statutul academic este `BLOCKED`.
