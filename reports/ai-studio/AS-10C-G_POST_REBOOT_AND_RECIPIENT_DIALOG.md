# AS-10C-G — Dovada post-reboot și dialogul destinatarului

**AS-10C · BLOCKED**
**Statut academic · BLOCKED**

## Reboot fizic ASUS TUF A15

**PASS.** Ora de boot Windows s-a schimbat de la `2026-12-17 18:01:00Z` la `18:12:47Z`. Taskul QA de autentificare a lansat aplicația din worktree la `19:09:10Z`, PID 8356. La `19:09:19Z`, observatorul independent de pe ZimaOS a văzut același job în starea `running`, la încercarea 2. Backendul a înregistrat apoi starea `completed` și o singură revizie publicată. [Lansator](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/launcher.log), [observator extern](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/observer-after.log), [verificare](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/reboot-verification.json)

| Dovadă | Înainte | După |
| --- | --- | --- |
| Job | `01a28530-5ca7-7d26-81aa-7e47b47869e6` | Același ID |
| Generație de lease | `9bf6790e-e24a-48e5-af21-17c65f5f27a5` | `660dfdaf-816f-4407-945d-d75dad5ca652` |
| SHA-256 snapshot | `8e0951a9e13c0c5c141394681b157c1a41bc4ca253ec1dcc8ce2792ec3e9b8be` | Identic |
| SHA-256 intrare SQLite | `deb777f8fbc6f40f6ffafed1e18eef0297fa8e0364bab085827b13817553c0f8` | Identic |
| SHA-256 checkpoint | `e25a6fbe333fef147cc56cfcbdbbe85f3c6111664bf4c63b64937e740d810ea4` | `17ba1aa2d28398f3fc6356c32b6ea869202cdca1bd124868878c367ce5cd3701` |
| SHA-256 rezultat | Nepublicat | `ff9df7134b33e7b223e2dd8d8b55cc4e1c55f586054956a2d43b73f778311bea` |
| SHA-256 payload sincronizat | Nepublicat | `4912b1ca16f3d0ba5d27bc593388761fdd1eac506945a57267f73dfb79176eb8` |

Noua rezervare a primit o generație nouă după expirarea celei vechi. Motorul SQLite raportează două încercări ale aceluiași job. Execuția după reboot a avut o fereastră deja mapată și un singur apel la model pentru etapa rămasă. Checkpoint-ul final include progresul suplimentar, deci hash-ul lui diferă. Rezultatul a fost publicat ca `draft`, cu `CanPrint=false`. SHA-256 al rezultatului local corespunde hash-ului observat pe ZimaOS, iar hash-ul payload-ului a fost verificat prin HTTPS. [Metrici](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/resume-metrics.json), [payload post-reboot](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/after-reboot.json)

Comenzile sunt în `Restart-QA.ps1`, `Launch-QA.ps1`, `Collect-After.ps1` și `verify-reboot.py`. Colectorul automat a avut o eroare de separare a două linii în lansator. Aceasta a fost corectată, apoi colectorul a rulat manual și a confirmat payload-ul. Lansarea aplicației și observatorul independent au funcționat în proba originală. [Lansator](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/Launch-QA.ps1), [colector](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/Collect-After.ps1), [verificare SHA-256](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/verify-reboot.py)

## Dialog WinUI

Dialogul încarcă dispozitivele Android împerecheate și active de la backend. Afișează cursul și, pentru destinatarul selectat, grantul și eligibilitatea. Publicarea cere o confirmare explicită, disponibilă doar pentru un destinatar eligibil. Anularea închide dialogul înaintea salvării sau publicării. Ruta de scriere verifică din nou grantul, inclusiv dacă acesta a fost revocat după afișarea listei.

Pe backendul QA din ZimaOS, ruta de previzualizare a afișat dispozitivul de test eligibil și tableta fără grant ca ineligibilă. Testul server verifică și refuzul unui client Android de a enumera destinatarii, refuzul unei lecții din alt curs, absența unei asocieri după citirea listei și refuzul scrierii după revocarea grantului. [Răspuns API](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/recipient-preview.json), [teste backend](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/server-dialog-tests.log)

**Interacțiune WinUI · SKIPPED / NOT EXECUTED.** Build-ul izolat cu identitate proprie a reușit. Politica automată de execuție a respins comanda de lansare cu `blocked by policy` și nu a oferit un motiv mai detaliat. Au fost pregătite profilul și lansatorul manual, cu backendul QA separat. Nu există capturi ale noului dialog sau dovezi UI pentru selecție, anulare și confirmare. Rezultatele API sunt consemnate separat. [Build QA](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/isolated-build.log), [lansator manual](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/Launch-Dialog-QA.ps1)

## Verificări și fișiere

- Windows · build cu 0 erori, 277 teste trecute. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/windows-dialog-final.log), [teste](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/windows-tests-final.log)
- Backend Windows · 26 de teste trecute. Proba specifică PostgreSQL a fost sărită aici. [Teste](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/server-dialog-tests.log)
- Linux/ZimaOS · 27 de teste backend trecute, cu PostgreSQL 18.7 real și bază izolată. [Rezultate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/linux/linux.trx)
- Integritate · 49/49 hash-uri pentru original și backup, 56 de fișiere arhivate și 163 de intrări ale pachetului independent. [Original și backup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/protection-final.json), [arhive](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/archives-final.log), [inventar](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10C-G-20261217-200441/worktree-final.json)

Fișierele produsului modificate sunt `StudioDocumentEndpoints.cs`, `StudioDocumentTransfers.cs`, `AiHostQueueClient.cs`, `StudioDocumentSync.cs`, `StudyGuideViewModel.cs` și `StudyGuidePage.xaml.cs`. Regresia este în `AiQueueApiTests.cs`. Validarea a folosit doar profilurile și serviciile QA. Qwen2.5-3B rămâne modelul implicit pe laptop.
