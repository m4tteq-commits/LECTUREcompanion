# AS-10B — Windows AI Worker

**Verdict tehnic · PASS WITH WARNINGS**
**Statut academic · BLOCKED**
**Worktree · `codex/ai-studio-recovery`, HEAD `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`**

Workerul a executat AI Studio v2 cu Qwen2.5-3B pe ASUS TUF A15 și a finalizat un job al cozii PostgreSQL de pe M4tteqServer. Probele au folosit un profil Windows izolat, un API ASP.NET Core de test cu HTTPS pe laptop și PostgreSQL 18.7 într-un container temporar ZimaOS. Suita backend a rulat și separat în Linux. Deploymentul de producție rămâne în afara acestui checkpoint.

## Arhitectură și parcursul unui job

1. WinUI pornește opțional `WindowsAiWorker` în procesul utilizatorului autentificat, prin `LC_ENABLE_AI_HOST_WORKER=1`. Setările locale și pairing-ul determină originea HTTPS, pinul TLS și identitatea. Un lock de profil permite un singur worker. Închiderea WinUI oprește workerul înaintea motorului.
2. Workerul verifică identitatea și permisiunile din răspunsul backendului. Preia un singur job, reînnoiește lease-ul de 90 s prin heartbeat la 8 s și folosește tokenul de generație pentru fiecare tranziție. O preluare fără răspuns se recuperează prin expirare și o generație nouă.
3. Manifestul AS-10B este disponibil numai AI Host-ului configurat, cu `ai:lease` și generația activă. Backendul verifică grantul Android, cursul, lecția și reviziile. Workerul verifică lista exactă, relația cu lecția, SHA-256 al payload-urilor și SHA-256 al bloburilor. PDF-urile cu pagini fără text extractibil sunt respinse. ID-urile segmentelor, timestamp-urile și paginile sunt stocate în snapshot-ul AS-04.
4. Contextul verificat trece prin builderul și workflow-ul AI Studio v2 existente. `LocalAiEngineHost` și `LocalAiClient` pornesc și folosesc LocalAI pe `127.0.0.1`, cu cheia existentă furnizată prin DPAPI. Pipeline-ul păstrează Qwen2.5-3B Q4_K_M implicit și limita de context de 8.192. Serverul transmite date și opțiuni tipizate. Șabloanele de prompt și căile de fișiere sunt locale.
5. SQLite păstrează același ID logic și checkpoint-ul normal al generatorului. Jurnalul din profil leagă jobul, originea, identitatea, generația, hash-ul selecției, snapshot-ul și rezultatul. LocalAI permite rularea remote numai cu o autorizație locală reînnoită după heartbeat, valabilă 25 s și pierdută la restartul procesului. Verificarea se aplică la preluare, la continuare și la scrierea rezultatului.
6. Rezultatul este revalidat structural, verificat față de snapshot și evaluat academic prin logica existentă. Fișierul local `result.json` este un draft, cu `academicApproval=false`. Dacă uploadul se întrerupe, workerul verifică și refolosește fișierul sau rezultatul SQLite. Traseul de upload reluabil și finalizarea AS-10A verifică SHA-256 și generația activă. `completed` denumește starea transportului. Aprobarea academică rămâne explicit umană și sincronizarea editabilă pentru Android aparține AS-10C.
7. După pierderea conexiunii sau anularea din backend, workerul revocă autorizația loopback atunci când este accesibilă. La expirare, motorul cere anularea nativă, păstrează checkpoint-ul și așteaptă o nouă rezervare. Un blob întrerupt poate rămâne temporar în stocarea AS-10A, fără referință de rezultat la job. Backendul validează tranziția `completed`. Inferența rămâne pe laptop.

## Fișiere

| Zonă | Fișiere |
| --- | --- |
| Backend | `server/src/LectureCompanion.Server/Endpoints/AiQueueEndpoints.cs`, `Infrastructure/AiJobQueue.cs` |
| Worker Windows | `windows/src/LectureCompanion.Services/WindowsAiWorker.cs`, `AiHostQueueClient.cs`, `AiHostSources.cs` |
| Captură, verificare și integrare | `windows/src/LectureCompanion.Services/DocumentTextExtractor.cs`, `LocalAiClient.cs`, `StudyGuideSourceReader.cs`, `StudyGuideContextBuilder.cs`, `StudyGuideWorkflow.cs` |
| Motor loopback și sesiune WinUI | `windows/src/LectureCompanion.LocalAI/Jobs/AiJobStore.cs`, `AiJobWorker.cs`, `StudyGuideJobs.cs`, `windows/src/LectureCompanion.App/App.xaml.cs` |
| Regresii | `server/tests/LectureCompanion.Server.Tests/AiQueueApiTests.cs`, `windows/tests/LectureCompanion.Tests/StudyGuidePipelineTests.cs`, `WindowsAiWorkerSourcesTests.cs` |

## Rezultate și comenzi

| Verificare | Comandă și dovadă |
| --- | --- |
| Build Windows | `dotnet build windows/LectureCompanion.slnx --no-restore` · exit 0, 0 erori, 212 avertismente în build-ul incremental. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/windows-build-final.log) |
| Teste Windows | `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-restore --logger 'trx;LogFileName=windows-verified.trx' --results-directory $r` · exit 0, 277 trecute. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/windows-tests-verified.log), [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/windows-verified.trx) |
| Build backend pe Windows | `dotnet build server/LectureCompanion.Server.slnx --no-restore` · exit 0, 0 erori, 0 avertismente. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/server-build-final.log) |
| Backend pe Windows | `dotnet test server/tests/LectureCompanion.Server.Tests/LectureCompanion.Server.Tests.csproj --logger 'trx;LogFileName=server-windows-final.trx' --results-directory $r` · exit 0, 23 trecute, proba exclusiv PostgreSQL a fost sărită aici. [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/server-windows-final.trx) |
| Backend Linux pe ZimaOS | `dotnet build server/LectureCompanion.Server.slnx` și `dotnet test server/tests/LectureCompanion.Server.Tests/LectureCompanion.Server.Tests.csproj --no-build --logger "trx;LogFileName=linux.trx" --results-directory /out` în SDK .NET 10 și PostgreSQL 18.7 izolate · exit 0, 24 trecute, inclusiv migrarea PostgreSQL. [Comenzi](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/linux-verified.sh), [build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/linux-verified/linux-build.log), [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/linux-verified/linux.trx) |
| Regresii portabile pe Linux | `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --filter FullyQualifiedName~Remote_ --logger "trx;LogFileName=linux-local-worker.trx" --results-directory /out` · 4 trecute, fără inferență pe ZimaOS. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/linux-verified/linux-local-worker.log) |
| Probele reale pe laptop și PostgreSQL ZimaOS | `dotnet build $r/harness/WorkerProbe.csproj --no-restore` și `& $r/run-worker-probe.ps1 -Phase recover`, respectiv `-Phase full-final`. Harnessul instanțiază workerul, protejează credențiala de pairing prin DPAPI, pornește LocalAI prin hostul normal și folosește API-urile reale de coadă și blob. [Harness](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/harness/Program.cs), [lansator](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/run-worker-probe.ps1) |

### Reziliență observată

- Sursă PDF cu bytes diferiți de hash-ul declarat · jobul a eșuat cu `source_unavailable` înaintea pornirii motorului. O cerere duplicată a păstrat același ID. Când workerul a fost oprit, jobul a rămas `queued`.
- Preluare abandonată · prima rezervare a fost lăsată fără jurnal la worker. După 91 s avansați în ceasul backendului de test, heartbeat-ul generației vechi a primit HTTP 409. Testele API acoperă separat respingerea unei finalizări cu token expirat.
- Întrerupere în timpul generării · probă cu backend care a răspuns HTTP 503, urmată de oprirea workerului și a procesului LocalAI. `PRAGMA integrity_check` a întors `ok`. Checkpoint-ul pe disc a avut SHA-256 `22a569a0de13cac82656117061d9133fc6a3248dccdc29d418121b024dd265d2`. A treia rezervare a reluat același job din checkpoint și l-a finalizat. Au fost 15 heartbeat-uri confirmate și 117,10 s de la începutul scenariului. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/probe-recover.log)
- Retry după eșec de upload · API-ul a returnat HTTP 503 la primul upload. Workerul a preluat din nou jobul după aproximativ 5 s și a refolosit draftul. Rezultatul final a avut 7.731 bytes și SHA-256 `b08256a27ac306d6d7262a61f102c49a2361496f4460b0460cdca15df85b8bc5`. Backendul a înregistrat două rezervări, iar SQLite o singură execuție locală. Sunt 13 heartbeat-uri confirmate. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/probe-full-final.log)
- Anulare Android · coada a păstrat starea `cancelled`. Următorul heartbeat a respins rezervarea. O anulare în backend invalidează publicarea imediat. Oprirea efectivă a unui apel nativ poate dura cât permite runtime-ul. [Log](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/probe-recover.log)

### Măsurători ale execuției reale

| Indicator | Probă finală CPU pe Ryzen 7 4800H |
| --- | ---: |
| HTTP preluare pentru jobul care a generat documentul | 52,93 ms |
| De la trimiterea probei principale la observarea stării running | 0,80 s |
| Job AI Studio v2 | 71,076 s |
| Încărcare model | 5,183 s |
| Timp până la primul fragment de ieșire | 16,275 s |
| Timp cumulat în model | 64,647 s |
| Ritm raportat de motor | 5,38 fragmente/s |
| Vârf memorie proces raportat | 2.586.816.512 bytes |
| Durata scenariului cu defect injectat și reluare upload | 85,14 s |

Modelul a produs un draft despre energia cinetică, cu o fereastră și un fragment acoperite, o formulă și zero eșecuri structurale. Măsurătorile provin din rezultatul standard al pipeline-ului și din logul workerului. [Draft sintetic](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/host/remote-ai-worker/01a2806b-f2f9-767c-8f48-4ba646a977c9/result.json), [timpi și rezultat](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/probe-full-final.log)

## Securitate și integritate

- Conexiunile cozii sunt inițiate de laptop către originea HTTPS configurată, cu pin SPKI, verificarea numelui și fără redirecturi. Cheia LocalAI este transmisă numai prin bucla locală. Tokenul de pairing folosit pe HTTPS este separat, iar scope-urile se aplică și individual pe server. Jurnalul include ID-ul generației, care singur nu autentifică nicio cerere.
- Toate cele 170 de căi preexistente sunt păstrate. 157 sunt identice la SHA-256, iar cele 13 editate pentru AS-10B au o copie exactă înaintea modificării. S-au verificat 49/49 hash-uri în original și backup, 56 de fișiere din inventarul arhivat de documente și checkpoint-uri și 163 de intrări ale pachetului independent. [Inventar](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/integrity.json), [copii înainte de editare](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/before), [original și backup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/protection-after.json)
- GGUF-ul Qwen2.5-3B Q4_K_M are 2.104.932.768 bytes și SHA-256 `626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d` înainte și după copierea în profilul izolat. Volumele istorice ZimaOS conțin în continuare cele două fișiere de dimensiunea așteptată, confirmate prin montare read-only. API-ul, PostgreSQL și Caddy din producție erau active la verificare. Worktree-ul `codex/phase8-remediation` era curat și la același commit. [Hash-uri model](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/model-proof.json), [inventar server](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/server-inventory.log), [starea worktree-ului](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10B-20261216-213723/remediation-status.txt)

## Limite ale checkpoint-ului

- Recuperarea a fost verificată prin repornirea workerului și a procesului LocalAI pe Windows și redeschiderea SQLite. Un reboot al sistemului de operare și integrarea cu deploymentul ZimaOS de producție rămân neexecutate. Testul real a folosit CPU; CUDA, autoservirea workerului la logon și un client Android fizic nu fac parte din dovezile acestei probe.
- Sursele remote AS-10B suportă notițe, marcaje, transcrieri sincronizate și PDF cu text. Pentru înregistrări brute este necesară o transcriere deja sincronizată și fixată. O selecție care conține doar audio brut sau o pagină PDF fără text eșuează justificat, fără rezultat parțial.
- Testul de regresie al capturii unei transcrieri a eșuat inițial deoarece fixture-ul nu crease directorul temporar. Testul pregătește acum directorul la fel ca workerul și trece pe Windows și Linux. La pornirea în baza PostgreSQL goală, logul probei poate include căutarea inițială a tabelei EF înainte de migrare.
- AS-10C rămâne la checkpoint. Statutul academic este `BLOCKED`.
