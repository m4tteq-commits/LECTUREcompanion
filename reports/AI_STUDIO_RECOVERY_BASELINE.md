# AS-01R — Recovery Baseline

**Verdict `PASS WITH WARNINGS`** · 10 decembrie 2026, Europe/Bucharest

Baseline-ul Windows a fost reprodus în worktree-ul desemnat oficial de utilizator. Cele 49 de fișiere Windows recuperate și ambele copii de conservare corespund manifestului. Build-ul are 216 avertismente, toate reproduse în comparatorul AS-01. Suita a verificat efectiv 122 de cazuri, iar cazul ZimaOS opt-in a ieșit înainte de contactarea serverului. Checkpoint-ul așteaptă acceptarea explicită. AS-02 rămâne neîncepută.

## 1. Identitatea checkout-ului și starea Git

Worktree-ul oficial este `C:/Users/matte/.codex/worktrees/lc-ai-studio-recovery/LECTUREcompanion`. Branch-ul activ este `codex/ai-studio-recovery`. Atât `HEAD`, cât și baza recuperării indică `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`, „Include remaining accepted 0.8.0 project files”, 6 decembrie 2026, 19:27:29 +02:00.

Am verificat `git branch --show-current`, `git rev-parse HEAD`, `git status --porcelain=v1 --branch --untracked-files=all` și `git diff --cached --name-only`. Înainte de raport erau 68 de căi necomise, 49 de fișiere urmărite modificate și 19 fișiere noi. Lista de mai jos include și raportul curent, pentru un total de **69** de căi, **49 modificate, 20 noi și zero în staging**.

```text
## codex/ai-studio-recovery
 M docs/AI_MODELS.md
 M docs/PDF_EXPORT.md
 M docs/RAG_AND_SEARCH.md
 M windows/src/LectureCompanion.App/App.xaml.cs
 M windows/src/LectureCompanion.App/Audio/PiperSpeechSynthesizer.cs
 M windows/src/LectureCompanion.App/Audio/WaveInMicrophoneCapture.cs
 M windows/src/LectureCompanion.App/Pages/AiPage.xaml
 M windows/src/LectureCompanion.App/Pages/AiPage.xaml.cs
 M windows/src/LectureCompanion.App/Pages/LectureDetailPage.xaml
 M windows/src/LectureCompanion.App/Pages/LectureDetailPage.xaml.cs
 M windows/src/LectureCompanion.App/ViewModels/AiPageViewModel.cs
 M windows/src/LectureCompanion.App/ViewModels/AssistantViewModel.cs
 M windows/src/LectureCompanion.App/ViewModels/LectureDetailViewModel.cs
 M windows/src/LectureCompanion.App/ViewModels/StudyViewModel.cs
 M windows/src/LectureCompanion.Core/Domain/AiContracts.cs
 M windows/src/LectureCompanion.Core/Domain/AppSettings.cs
 M windows/src/LectureCompanion.Core/Domain/ChatContracts.cs
 M windows/src/LectureCompanion.Data/Entities/Entities.cs
 M windows/src/LectureCompanion.Data/LectureCompanionDbContext.cs
 M windows/src/LectureCompanion.Data/Migrations/LectureCompanionDbContextModelSnapshot.cs
 M windows/src/LectureCompanion.Data/Sync/SyncPayloadMapper.cs
 M windows/src/LectureCompanion.LocalAI/Asr/AudioSegmenter.cs
 M windows/src/LectureCompanion.LocalAI/Asr/VoiceAsr.cs
 M windows/src/LectureCompanion.LocalAI/Asr/WhisperTranscriber.cs
 M windows/src/LectureCompanion.LocalAI/Llm/ChatGenerator.cs
 M windows/src/LectureCompanion.LocalAI/Llm/LessonGenerator.cs
 M windows/src/LectureCompanion.LocalAI/Llm/LessonPrompt.cs
 M windows/src/LectureCompanion.LocalAI/Llm/LlamaRunner.cs
 M windows/src/LectureCompanion.LocalAI/Llm/StudyGenerator.cs
 M windows/src/LectureCompanion.LocalAI/Models/ModelCatalog.cs
 M windows/src/LectureCompanion.LocalAI/Models/ModelManager.cs
 M windows/src/LectureCompanion.LocalAI/Program.cs
 M windows/src/LectureCompanion.Services/ImportService.cs
 M windows/src/LectureCompanion.Services/LocalAiClient.cs
 M windows/src/LectureCompanion.Services/LocalAiEngineHost.cs
 M windows/src/LectureCompanion.Services/LocalAiWorkflow.cs
 M windows/src/LectureCompanion.Services/MediaLibrary.cs
 M windows/src/LectureCompanion.Services/PdfExportModels.cs
 M windows/src/LectureCompanion.Services/PdfExportService.cs
 M windows/src/LectureCompanion.Services/RagIndexService.cs
 M windows/src/LectureCompanion.Services/RagText.cs
 M windows/src/LectureCompanion.Services/SyncService.cs
 M windows/src/LectureCompanion.Services/VoiceAssistantService.cs
 M windows/tests/LectureCompanion.Tests/LibraryAndImportTests.cs
 M windows/tests/LectureCompanion.Tests/Phase5LocalAiTests.cs
 M windows/tests/LectureCompanion.Tests/Phase6PdfTests.cs
 M windows/tests/LectureCompanion.Tests/Phase7RagChatTests.cs
 M windows/tests/LectureCompanion.Tests/Phase7VoiceTests.cs
 M windows/tests/LectureCompanion.Tests/SyncEngineTests.cs
?? docs/ai-studio/00_PRODUCT_CONTEXT_AND_RULES.md
?? docs/ai-studio/01_BASELINE_AUDIT.md
?? docs/ai-studio/02_MODEL_RUNTIME_COMPATIBILITY.md
?? docs/ai-studio/03_CONTRACTS_AND_VERSIONING.md
?? docs/ai-studio/04_SOURCE_CONTEXT_AND_PROVENANCE.md
?? docs/ai-studio/05_AI_GENERATION_PIPELINE.md
?? docs/ai-studio/06_PDF_RENDERING_ENGINE.md
?? docs/ai-studio/07_WINUI_AI_STUDIO.md
?? docs/ai-studio/08_TESTING_ACCEPTANCE_AND_RELEASE.md
?? docs/ai-studio/09_FINAL_HANDOFF_TEMPLATE.md
?? docs/ai-studio/MANIFEST.md
?? docs/ai-studio/README_START_HERE.md
?? docs/ai-studio/REFERENCE_MASTER_SPEC.md
?? docs/ai-studio/schemas/AI_STUDIO_STUDY_GUIDE_V2.schema.json
?? reports/AI_STUDIO_AS_01R_RECOVERY.md
?? reports/AI_STUDIO_RECOVERY_BASELINE.md
?? reports/ai-studio/AS-01_BASELINE_AUDIT.md
?? windows/src/LectureCompanion.Data/Migrations/20261208121643_SemanticRagEmbeddings.cs
?? windows/src/LectureCompanion.Data/Migrations/20261208121643_SemanticRagEmbeddings.Designer.cs
?? windows/src/LectureCompanion.LocalAI/Asr/RoomAudioEnhancer.cs
```

## 2. Inventarul celor 49 de fișiere Windows recuperate

Inventarul AS-01R conține **46 `modified_local` și 3 `local_only`**. Setul de căi coincide cu toate intrările Windows din `git status`. Am comparat din nou dimensiunea și SHA-256-ul din inventarul AS-01R cu manifestul original și am recalculat SHA-256 pentru fiecare dintre cele 49 din worktree. Rezultat **49/49**, zero abateri. Cele trei fișiere locale sunt cele două fișiere ale migrării `20261208121643_SemanticRagEmbeddings` și `RoomAudioEnhancer.cs`. În raportul AS-01R sunt calea, dimensiunea și SHA-256-ul fiecărei intrări. [Inventarul AS-01R](./AI_STUDIO_AS_01R_RECOVERY.md#3-inventarul-celor-49-de-diferențe-windows)

Celelalte 19 căi din recuperarea inițială includ trei documente Windows modificate, pachetul AI Studio cu 14 fișiere și două rapoarte. Am verificat fișierele față de manifest și raportul AS-01R față de originalul lui, creat după backup.

## 3. Build și teste Windows

SDK folosit prin `dotnet --version` este **10.0.404**. Comparatorul a fost copia temporară AS-01 `%TEMP%/LC-AS01-7d88ea19`. Înainte de build i-am reverificat 154 de fișiere de cod, soluție și configurație Windows față de backup. Am rulat aceeași comandă de rebuild în comparator și în worktree-ul oficial, schimbând doar numele logului. Comanda de test a rulat numai în worktree-ul oficial.

```powershell
$logDir = Join-Path $env:LOCALAPPDATA 'LectureCompanionRecovery\AS-01R-Final-20261210'

# Comparator AS-01
$logFile = Join-Path $logDir 'as01-comparator-build.log'
$warningFile = Join-Path $logDir 'as01-comparator-warnings.log'
dotnet build windows/LectureCompanion.slnx --no-incremental --nologo "-flp1:LogFile=$warningFile;WarningsOnly;Encoding=UTF-8" *> $logFile

# Worktree oficial
$logFile = Join-Path $logDir 'recovery-build.log'
$warningFile = Join-Path $logDir 'recovery-warnings.log'
dotnet build windows/LectureCompanion.slnx --no-incremental --nologo "-flp1:LogFile=$warningFile;WarningsOnly;Encoding=UTF-8" *> $logFile

# Suita Windows, cu integrările reale dezactivate în shell-ul de verificare
Remove-Item Env:LC_SERVER,Env:LC_PAIRING_CODE,Env:LC_PHASE6_OUT -ErrorAction SilentlyContinue
$testLog = Join-Path $logDir 'recovery-tests.log'
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=recovery-tests.trx' --results-directory $logDir *> $testLog
```

În execuția efectivă, variabilele de mediu au fost eliminate înaintea ambelor build-uri și a testului. Cele două rebuild-uri au generat numai artefacte de build. Logurile sunt păstrate local în afara worktree-ului.

| Execuție | Exit code | Rezultat | Dovezi |
| --- | ---: | --- | --- |
| Rebuild comparator AS-01 | 0 | 216 avertismente, 0 erori, 1 min 53,89 s | [Build complet](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-Final-20261210/as01-comparator-build.log) · [Avertismente](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-Final-20261210/as01-comparator-warnings.log) |
| Rebuild worktree Recovery | 0 | 216 avertismente, 0 erori, 2 min 31,50 s | [Build complet](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-Final-20261210/recovery-build.log) · [Avertismente](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-Final-20261210/recovery-warnings.log) |
| Teste Windows Recovery | 0 | VSTest a raportat 123 `Passed`, 0 eșecuri, 24,3355 s în sumarul runnerului | [Log detaliat](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-Final-20261210/recovery-tests.log) · [TRX cu rezultate individuale](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-Final-20261210/recovery-tests.trx) |

### Comparația celor 216 avertismente

Am comparat toate aparițiile din logurile dedicate MSBuild după eliminarea prefixului nodului de build și a căii absolute către checkout. Cheia păstrează fișierul, linia, coloana, codul, mesajul și proiectul, inclusiv numărul de apariții. Rezultat **216 comune, 0 noi, 0 dispărute și zero linii de avertisment neclasificate**. „Preexistente” se referă la sursele auditate în AS-01. Nu am măsurat care avertismente existau deja în sursele curate ale commit-ului `ac577b1`.

| Cod | AS-01 | Recovery | Semnificație și exemplu |
| --- | ---: | ---: | --- |
| `MVVMTK0045` | 195 | 195 | Câmpuri `[ObservableProperty]` și compatibilitate AOT/WinRT, de exemplu `AiPageViewModel.cs:100`. |
| `CA1416` | 15 | 15 | API-uri Windows accesibile din cod cu țintă multiplatformă. 3 în LocalAI, inclusiv `HardwareDetector.cs:69`, și 12 în utilitarul Phase7Acceptance. |
| `CS9124` | 4 | 4 | Parametru capturat și folosit și la inițializarea unui membru, de exemplu `AssistantViewModel.cs:40`. |
| `CS9113` | 1 | 1 | Parametrul `logger` este necitit în `ChatGenerator.cs:19`. |
| `CS0067` | 1 | 1 | Eveniment nefolosit într-un substitut de test la `Phase7VoiceTests.cs:416`. |

### Testul ZimaOS și evidența celor 123 de cazuri

În TRX există 123 de rezultate individuale. VSTest numără și `LectureCompanion.Tests.SyncApiIntegrationTests.Real_zimaos_pull_imports_android_audio_and_notes` ca `Passed` deoarece metoda revine normal când lipsesc `LC_SERVER` și `LC_PAIRING_CODE`. TRX păstrează mesajul testului `Opt-in test skipped.` Conform ramurii de la `windows/tests/LectureCompanion.Tests/SyncApiIntegrationTests.cs:25–34`, metoda iese înainte de contactarea serverului. În bilanțul auditului, acest caz este **SKIPPED / NOT EXECUTED**. **122** de cazuri au parcurs verificările lor, zero au eșuat, iar integrarea cu serverul real rămâne nevalidată.

| Clasă | Cazuri raportate de VSTest | Clasificare în audit |
| --- | ---: | --- |
| `AudioMetadataReaderTests` | 3 | Trecute |
| `DatabaseTests` | 3 | Trecute |
| `DpapiSecretStoreTests` | 3 | Trecute |
| `ImportPolicyTests` | 9 | Trecute |
| `ImportServiceTests` | 5 | Trecute |
| `LibraryServiceTests` | 9 | Trecute |
| `Phase5LocalAiTests` | 13 | Trecute |
| `Phase6PdfTests` | 2 | Trecute |
| `Phase6StudyTests` | 3 | Trecute |
| `Phase7RagChatTests` | 14 | Trecute |
| `Phase7RagEvidenceTests` | 7 | Trecute |
| `Phase7VoiceTests` | 11 | Trecute |
| `ServerAddressParserTests` | 16 | Trecute |
| `SettingsServiceTests` | 3 | Trecute |
| `SyncApiIntegrationTests` | 1 | **SKIPPED / NOT EXECUTED** pentru integrarea cu serverul |
| `SyncEngineTests` | 10 | Trecute |
| `SyncPayloadTests` | 5 | Trecute |
| `TlsPinningTests` | 4 | Trecute |
| `UuidV7Tests` | 2 | Trecute |

## 4. Conservarea originalului, a backup-ului și a referințelor

- Manifestul are **18.963** intrări și **20.754.019.386** de octeți logici. SHA-256-ul manifestului corespunde digestului consemnat anterior, `e68c40f8279a14e5cb46f7388675048f26017d403b2987d439169368d92dab03`. Am citit din nou toate cele 18.963 de fișiere din original și toate cele 18.963 din backup, confirmând pentru fiecare calea, dimensiunea și SHA-256-ul. Zero nepotriviri. Singurul fișier suplimentar din original este raportul anterior AS-01R, deja prezent după crearea backup-ului și verificat separat cu digestul consemnat. [Backup verificat](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-b432dfcb/AuditedProject) · [Manifest original](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-b432dfcb/SHA256.tsv)
- Zonele Android și server au fost verificate integral în original și backup. Manifestul cuprinde 6.807 fișiere Android și 724 fișiere server. Toate corespund digesturilor originale. `git status` în checkout-ul oficial confirmă zero modificări necomise în `android/` și `server/`.
- Worktree-ul `codex/phase8-remediation` a rămas curat, cu `HEAD` la `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Ramura locală `main` din registrul Git comun a rămas la `885cb92a40fcb30ab508fb76979b45f0bfe35c58`. Verificarea worktree-ului curat se bazează pe HEAD și starea Git, fără a compara artefactele ignorate. Nu au avut loc commit-uri sau push-uri.

## 5. Limite și oprire

- Build-ul commit-ului curat `ac577b1` nu a fost rulat. Comparația avertismentelor stabilește continuitatea față de AS-01 și nu stabilește când a apărut fiecare avertisment în istoricul Git.
- ZimaOS real a fost exclus prin configurația shell-ului, iar cazul opt-in confirmă ieșirea timpurie. Testele de hardware, inferență pe modele reale, UI interactiv, instalator și build-urile Android/server nu fac parte din checkpoint-ul de conservare Windows.
- Integritatea copiei este demonstrată pentru inventarul de fișiere, dimensiuni și conținut. Nu au fost comparate ACL-urile NTFS și directoarele goale.
- Raportul curent este singurul fișier adăugat în checkout la acest checkpoint. Implementarea, runtime-ul AI și modelele au rămas intacte.

**Checkpoint închis tehnic, cu verdict `PASS WITH WARNINGS`.** Acceptarea AS-01R este rezervată utilizatorului. Lucrul se oprește înainte de AS-02.
