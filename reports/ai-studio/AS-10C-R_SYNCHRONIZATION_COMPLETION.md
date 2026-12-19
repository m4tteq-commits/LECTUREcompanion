# AS-10C-R — Sincronizare și verificare end-to-end

**Verdict AS-10C · BLOCKED**
**Statut academic · BLOCKED**
**Worktree · `codex/ai-studio-recovery`, bază `41923a2`**

## Documente WinUI și istorice

Comanda **Sincronizează cu Android** cere ID-ul explicit al dispozitivului împerecheat. Backendul păstrează AI Host-ul ca proprietar al documentului WinUI, verifică destinatarul Android, grantul actual al cursului și apartenența lecției. Același document păstrează ID-ul local și respinge reasocierea implicită către alt destinatar. Documentele fără destinatar rămân locale.

WinUI adaugă în outbox rezultatul original și versiunile locale disponibile pentru același snapshot. Salvările noi păstrează versiunea precedentă înainte de înlocuire. Un document istoric este eligibil dacă profilul conține rezultatul original și snapshot-ul verificabil. Versiunile pe care stocarea veche le-a suprascris deja nu pot fi reconstituite. Importul unui pachet extern fără document și snapshot local verificabil rămâne deschis.

## Transfer reluabil

Windows și Android folosesc ID-ul versiunii drept ID al transferului. Un fragment are cel mult 256 KiB. Serverul stochează offsetul în PostgreSQL și verifică fragmentele duplicate față de bytes deja primiți. Finalizarea verifică dimensiunea, hash-ul pachetului, hash-ul documentului și, după caz, eligibilitatea și hash-ul PDF-ului. Datele incomplete nu intră în istoric. Retrimiterea finalizării întoarce aceeași revizie.

Rezervările și fragmentele cer pairing și grant activ la fiecare apel. Pachetul poate include documentul și PDF-ul. Actualizarea academică și reconcilierea citărilor rămân în validatorul de pe laptop. Editările Android rămân de verificat.

[Contractul de sincronizare](../../docs/ai-studio/10C_DOCUMENT_SYNC.md)

## Fișiere AS-10C-R

| Componentă | Fișiere |
| --- | --- |
| Server | `Data/StudioDocumentTransfer.cs`, `Data/ServerDbContext.cs`, `Endpoints/StudioDocumentTransfers.cs`, `Endpoints/StudioDocumentEndpoints.cs`, migrarea `As10crResumableStudioSync`, designerul și snapshot-ul EF |
| Windows | `Services/AiHostQueueClient.cs`, `Services/StudioDocumentSync.cs`, `Services/StudyGuideDraftService.cs`, `ViewModels/StudyGuideViewModel.cs`, `Pages/StudyGuidePage.xaml` și code-behind |
| Android | `core/data/.../sync/SyncApi.kt`, `SyncEngine.kt`, `app/.../screens/StudioDocuments.kt`, `StudioSyncUiTest.kt` |
| Verificări și documentație | `AiQueueApiTests.cs`, `docs/ai-studio/10C_DOCUMENT_SYNC.md` și raportul curent |

## Dovezi

- **PostgreSQL 18.7 pe ZimaOS** · 26 de teste, fără eșecuri. Proba nouă a înregistrat un document fără job pe server, a verificat grantul și refuzul schimbării destinatarului, a reluat la offsetul de 8 bytes printr-o a doua instanță API, a testat revocarea grantului între fragmente și a confirmat o singură revizie cu PDF identic. [Comenzi](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/linux.sh), [rezultate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/linux-final/linux.trx)
- **Backend pe Windows** · 25 de teste trecute, o probă specifică PostgreSQL sărită aici. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/server-windows-final.log)
- **Windows** · build cu 0 erori și 212 avertismente. 277 de teste trecute. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/windows-build.log), [teste](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/windows-tests.log)
- **Inferență și publicare** · Qwen2.5-3B pe laptop a generat o singură dată. Workerul a publicat draftul în PostgreSQL, iar clientul cu identitate Android a verificat revizia 1, snapshot-ul și hash-ul `979534c8158b9c2f98a21015082311298fc7400085500d92981854d3135e83d3`. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/probe-document.log)
- **Android** · Android 17 API 37 x86_64, AVD `LC_080_Release_Validation` în instanța izolată `emulator-5570`, cu HTTPS prin ADB reverse. Interfața a listat și deschis documentul testat. A trimis editarea și a redeschis revizia 2 după oprirea și repornirea procesului Android. Proba finală a folosit payload-ul generat pe laptop, publicat pe un PostgreSQL separat drept document explicit asociat, fără job pe server. Prima rulare a trimis editarea, dar aserțiunea căuta revizia în afara zonei vizibile a listei. Testul final revine la începutul listei înainte de aserțiune. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/android-instrument-final.log), [editare](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/android-ui-final-edit.log), [redeschidere](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/android-ui-final-reopen.log), [backend](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/probe-ui-replay.log)
- **Integritate** · 49/49 hash-uri pentru original și backup, 56 de fișiere arhivate și 163 de intrări ale pachetului independent. [Original și backup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/protection.json), [arhive](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/archives.log), [inventar](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-R-20261217-121115/worktree.json)

## Cerințe deschise

- Lipsește o singură probă în care laptopul, API-ul, PostgreSQL și Android sunt toate oprite și redeschid același document după restart. Probele existente demonstrează separat reluarea transferului prin altă instanță API, repornirea procesului Android și publicarea rezultatului din worker. Nu s-a oprit workerul Windows la mijlocul unui transfer real de document.
- Probele UI au acoperit lista, deschiderea, editarea, publicarea și redeschiderea. Navigarea prin mai multe capitole, afișarea formulelor, tabelelor, diagramelor, citărilor și avertismentelor, rezolvarea conflictelor și descărcarea PDF-ului mai cer verificare în interfața Android. Backendul a verificat istoricul conflictelor și descărcarea PDF-ului.
- Butonul WinUI de asociere este compilat. Proba de document fără job a folosit API-ul și un document generat prin worker, iar interacțiunea din dialogul WinUI și importul unui profil istoric complet rămân de verificat. Exporturile PDF istorice nu sunt reatașate automat la prima asociere.

Deploymentul de producție rămâne în afara probei. ASUS TUF A15 este singurul executor AI, cu Qwen2.5-3B implicit. Statutul academic este `BLOCKED`.
