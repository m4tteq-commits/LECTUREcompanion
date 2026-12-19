# AS-09B — Prima inferență LocalAI pe ZimaOS

**Data · 15 decembrie 2026**
**Statut academic · BLOCKED**

**Verdict · PASS WITH WARNINGS**

Qwen2.5-3B Q4_K_M a fost încărcat de LocalAI nativ pe ZimaOS și a generat primul răspuns în română pe CPU. Formula este corectă. Ultima propoziție s-a oprit în mijlocul unui cuvânt la limita de 64 de tokeni. Proba s-a oprit după acest singur job.

## Rezultatul primei inferențe

Promptul trimis a fost „Explică în limba română, în maximum trei propoziții, de ce energia cinetică depinde de pătratul vitezei. Folosește formula Ec = mv²/2.”

> Energiea cinetică Ec depinde de pătratul vitezei v, conform formulei Ec = mv²/2. Această relație indică că o mică schimbare a vitezei poate duce la o mare schimbare a energiei cin

Răspunsul conține formula corectă `Ec = mv²/2` și afirmă dependența de pătratul vitezei. Explicația suplimentară a rămas incompletă. Rezultatul este dovadă de inferență tehnică, cu statutul academic BLOCKED.

Clientul `LocalAiEngineHost` a pornit procesul și a citit credențiala temporară. API-ul a returnat 401 fără cheie și 202 pentru trimiterea jobului autentificat. Workerul a trecut din `running` în `completed`, a persistat rezultatul în SQLite și l-a returnat la cererea clientului. După oprire și repornire pe același volum, rezultatul a fost identic, `PRAGMA integrity_check` a returnat `ok`, iar oprirea finală a lăsat containerul în `Exited (0)`. Repornirea a verificat stocarea fără a genera din nou.

## Măsurători

| Metrică | Rezultat |
| --- | --- |
| CPU gazdă | Intel Core i3-7020U la 2,30 GHz, 4 procesoare logice. Test la 2 fire și cotă de 2 procesoare |
| Încărcare GGUF în runner | 3,914 s, zero straturi offload din 36, fără fallback |
| Constructor executor | 73 ms, separat de măsurarea TTFT |
| TTFT | 9,689 s de la începutul enumerării inferenței la prima bucată de text |
| Generare | 19,953 s, cu 64 de fragmente nevidate raportate de runner, cu limita nativă de 64 configurată |
| Debit | ≈3,21 fragmente/s pentru toată generarea; ≈6,14 fragmente/s după prima bucată de text. Numărătoarea runnerului este un proxy pentru tokeni, iar TTFT include evaluarea promptului. |
| Job până la detectarea stării completed | 23,984 s, include polling |
| CPU utilizat | 34,858 s CPU cumulat de proces în job, aproximativ 1,46 nuclee în medie; 39,610 s CPU cumulat în container, inclusiv porniri și opriri |
| RAM maximă | Vârf de 2.246,1 MiB RSS pentru proces și 2.222,7 MiB pentru cgroup. RSS și cgroup au contabilizări diferite pentru paginile mapate și partajate. |
| RAM disponibilă gazdă | 9.033,8 MiB chiar înainte, minimum eșantionat 6.826,6 MiB, 9.018,0 MiB după |
| Cgroup înainte de încărcare | Limită 5.120 MiB, consum aproximativ 1,5 MiB la preflight, swap 0 |
| Temperatură CPU | 37 °C înainte, maximum eșantionat 50 °C, 47 °C după |
| OOM / erori native | 0 evenimente OOM, container `OOMKilled=false`, exit 0. Nicio eroare nativă în job. |

### Dependențe și limite

Prima verificare `ldd` a oprit pornirea înaintea inferenței. Distribuția Whisper includea fișierele `.so`, iar trei dependențe solicitau numele `.so.0`. Am adăugat doar aliasurile lipsă în distribuția izolată și am inclus directorul lor în calea loaderului pentru probă. Verificarea finală a apphost-ului și a bibliotecilor Linux x64 din distribuția testată a trecut fără dependențe nerezolvate. Încărcarea Whisper sau transcrierea nu au fost testate. [Preflight inițial](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/preflight-first.log), [aliasuri](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/native-layout.log)

A fost testat un singur prompt și un singur job CPU. Debitul măsurat se aplică acestei configurații. UI-ul WinUI, inferența GPU, contextul extins, încărcările concurente și producția rămân în afara probei. Am păstrat imaginea și profilul izolat oprit ca dovezi reproductibile. Credențiala a fost pe tmpfs și nu a fost păstrată. Niciun serviciu de producție nu a fost repornit. [Starea finală](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/final-server-state.log), [măsurători](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/measurements.json), [log LocalAI](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/out/engine.log), [log client și cgroup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/out/inference.log)

## Mediu și reproducere

- Gazda de test este M4tteqServer, ZimaOS 1.8.1 pe Linux x86_64. Imaginea de test pornește din `mcr.microsoft.com/dotnet/aspnet@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21`. Imaginea construită are ID-ul `sha256:4e3f1e46634b0b650009e89314b9b74f1a96a9781fbd29da30c9e4dfaec59c88`.
- Dockerfile-ul fixează `libgomp1=14.2.0-4ubuntu2~24.04.2`, amd64. SHA-256 al pachetului este `cfbb598141bdb90dfb7a76bd15de5c8997d555a77bee979fb3c3081d945c27d4`. SHA-256 al `libgomp.so.1` este `9764c1d108d206ca681320d9111fbba20797e85e021198354dbc75a256dd1402`.
- Proba folosește un volum Docker separat, UID/GID 1654, `--network none`, credențială temporară pe tmpfs și 2 procesoare din cele 4 ale gazdei. Cgroup v2 limitează memoria la 5 GiB și dezactivează swap pentru container. Pornirea cere cel puțin 7 GiB MemAvailable pe gazdă. Monitorul oprește proba dacă marja scade sub 2,5 GiB.
- Model unic `qwen2.5-3b-instruct-q4_k_m.gguf`, GGUF v3 arhitectură qwen2, 36 straturi, 2.104.932.768 bytes. SHA-256 sursă și copie `626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d`. La contextul de 2.048, cache-ul KV F16 estimat din topologie are 72 MiB. Bugetul include aproximativ 1,96 GiB greutăți, plus până la aproximativ 1,5 GiB rezervă pentru scratch, native și procesele auxiliare. Directorul Docker avea 158 GiB disponibili înainte de transfer.
- Pentru promptul liber cu maximum 64 de tokeni, copia temporară include ruta `/_as09b/cpu-probe` și tipul de job aferent. Se folosesc autentificarea, coada SQLite, workerul unic, resolverul modelului și `LlamaRunner` din LocalAI. Clientul folosește instanța reală `LocalAiEngineHost`. Proba pornește explicit în modul CPU, fără CUDA/Vulkan și cu zero straturi GPU. Extensia nu face parte din worktree-ul aplicației.

## Teste și conservare

| Probă | Comandă | Rezultat |
| --- | --- | --- |
| Windows build | `dotnet build windows/LectureCompanion.slnx --no-restore` | Exit 0, 0 erori, 6 avertismente în build-ul incremental. |
| Windows tests | `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --logger 'trx;LogFileName=windows.trx' --results-directory $r` | 251 raportate, zero eșecuri. Șapte verificări strict Linux au ieșit la verificarea platformei. Sincronizarea ZimaOS opt-in **SKIPPED / NOT EXECUTED**. |
| Linux build | `dotnet build windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj` | Exit 0, 0 erori, 5 avertismente. |
| Linux tests | `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --filter 'FullyQualifiedName~StudyGuide\|FullyQualifiedName~CrossPlatformLocalAiTests\|FullyQualifiedName~Phase5LocalAiTests' --logger 'trx;LogFileName=linux.trx' --results-directory /out` | 141 raportate, zero eșecuri. Cazul specific DPAPI a ieșit la verificarea platformei. |
| Build extensie izolată | `dotnet build probe/Probe.csproj` | Exit 0 pe ZimaOS. |

Verificările SHA-256 au reconfirmat cele 49 de fișiere în original și backup, 56 de artefacte arhivate și 163 de intrări ale pachetului de evaluare independentă. Toate cele 154 de căi necomise de la intrare au rămas cu aceleași hash-uri înainte de adăugarea acestui raport. Niciun document arhivat nu a fost regenerat. Qwen2.5-3B rămâne modelul implicit, iar serviciile de producție și configurația modelelor experimentale au rămas intacte.

## Dovezi

- [Dockerfile](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/Dockerfile), [build imagine](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/image.log), [verificarea ldd și cgroup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/out/preflight.log)
- [Identitatea GGUF](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/gguf-metadata.json), [SHA-256 înainte](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/model-before.log), [transfer verificat](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/transfer.log)
- [Build și teste Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/build.sh), [testele Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/windows.trx), [testele Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/out/linux.trx)
- [Script probă](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/run.sh), [client](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/Program.cs), [extensie locală de test](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/overlay.py), [job test](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/CpuProbe.cs)
- [Integritatea originalului și backupului](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/protection-after.json), [inventarul worktree-ului](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09B-20261215-212723/worktree-before-report.json)
