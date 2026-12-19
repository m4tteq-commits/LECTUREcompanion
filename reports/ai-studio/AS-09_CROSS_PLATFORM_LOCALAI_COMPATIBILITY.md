# AS-09 — Cross-platform LocalAI Compatibility

**Verdict al checkpoint-ului fără model · PASS WITH WARNINGS**
**Statut academic · BLOCKED**
**Data · 14 decembrie 2026**
**Bază · `codex/ai-studio-recovery`, `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`**

API-ul LocalAI a pornit pe ZimaOS, a răspuns clientului, a aplicat autentificarea și a redeschis starea persistentă. Biblioteca CPU s-a încărcat după furnizarea dependenței de sistem OpenMP în profilul izolat. Încărcarea unui model și inferența Linux rămân de validat.

## Implementare

| Fază | Implementare și compatibilitate |
| --- | --- |
| Chei | `ILocalAiKeyProvider` este folosit atât de engine, cât și de `LocalAiEngineHost`. Windows păstrează DPAPI în contextul utilizatorului și formatul Base64 al fișierului `engine.key`. Cheia existentă se citește în loc. Crearea Windows pentru un profil nou folosește o scriere atomică fără suprascriere. |
| Credențială Linux | `LC_AI_CREDENTIAL_FILE` indică un fișier explicit, absolut și canonic, deținut de UID-ul efectiv și accesibil numai acestuia. Se acceptă 64 de cifre hexazecimale mici și opțional o singură terminare LF sau CRLF. Citirea este limitată ca dimensiune. Pentru fiecare componentă a căii se refuză symlink-urile, iar tipul, proprietarul și permisiunile se verifică pe descriptorul deschis. Un fișier absent, neprivat sau neconform oprește pornirea. |
| API și client | API-ul ascultă pe loopback. `X-Engine-Key` și compararea în timp constant rămân active pentru endpoint-urile protejate. Clientul folosește apphost-ul Linux fără extensie. Identitatea endpoint-ului se verifică prin PID, executabil și timpul de pornire monoton din `/proc` pe Linux. Windows păstrează timpul UTC al procesului. |
| Hardware | Linux măsoară CPU din afinitatea procesului, topologia disponibilă și cota cgroup v2. RAM este limitată de memorie și consum la nivelurile cgroup relevante. NVIDIA este probat prin driver și sunt necesare bibliotecile încărcabile ale driverului, runtime-ului și backend-ului CUDA. Detectarea Windows prin Registry și Win32 rămâne pe traseul Windows. |
| Căi și stocare | Pe Linux, `--root` are prioritate față de `LC_AI_ROOT`, iar rădăcina trebuie să fie absolută. Subdirectoarele locale sunt private. Rezoluția modelelor respectă majusculele și verifică traversarea și legăturile simbolice. SQLite păstrează WAL și structura joburilor, cu baza Linux creată cu modul 0600. Lock-ul exclusiv al rădăcinii este obținut înainte de expunerea API-ului. Contractul documentului v2 și checkpoint-urile își păstrează formatul. |

### Fișiere modificate sau adăugate

- `windows/src/LectureCompanion.Core/Infrastructure/LocalAiKeys.cs`
- `windows/src/LectureCompanion.Core/Infrastructure/WindowsLocalAiKeyProvider.cs`
- `windows/src/LectureCompanion.Core/Infrastructure/LocalAiProcessIdentity.cs`
- `windows/src/LectureCompanion.LocalAI/EngineKey.cs`
- `windows/src/LectureCompanion.LocalAI/Program.cs`
- `windows/src/LectureCompanion.LocalAI/Hardware/HardwareDetector.cs`
- `windows/src/LectureCompanion.LocalAI/Hardware/LinuxHardware.cs`
- `windows/src/LectureCompanion.LocalAI/AiPaths.cs`
- `windows/src/LectureCompanion.LocalAI/Jobs/AiJobStore.cs`
- `windows/src/LectureCompanion.LocalAI/Models/ModelManager.cs`
- `windows/src/LectureCompanion.Services/LocalAiEngineHost.cs`
- `windows/tests/LectureCompanion.Tests/CrossPlatformLocalAiTests.cs`
- `windows/tests/LectureCompanion.Tests/Phase5LocalAiTests.cs`
- `reports/ai-studio/AS-09_CROSS_PLATFORM_LOCALAI_COMPATIBILITY.md`

## Verificări Windows și Linux

În comenzile următoare, `$r` este directorul local al dovezilor. Build-ul Linux a rulat efectiv pe gazda ZimaOS 1.8.1, kernel 6.18.9 x86_64, în imaginea SDK .NET 10 deja disponibilă. WinUI se construiește în soluția Windows. Build-ul Linux acoperă LocalAI, Core, Data, Services și proiectul de teste.

| Probă | Comandă executată | Rezultat |
| --- | --- | --- |
| Build Windows | `dotnet build windows/LectureCompanion.slnx --no-restore` | Exit 0, 0 erori, 216 avertismente. |
| Teste Windows | `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --logger 'trx;LogFileName=windows-checkpoint.trx' --results-directory $r` | Exit 0, 251 raportate trecute, 0 eșecuri. Șapte verificări strict Linux au ieșit de la verificarea platformei. Sincronizarea Android/ZimaOS opt-in a ieșit înainte de contactarea serverului, **SKIPPED / NOT EXECUTED**. |
| Cheia Windows din profilul existent | `dotnet $r/probe/bin/Debug/net10.0/Probe.Windows.dll legacy "$env:LOCALAPPDATA/LectureCompanion/LocalAI"` | Exit 0. Clientul a decriptat cheia, iar testul a comparat fișierul criptat înainte și după, octet cu octet. |
| Build Linux | `dotnet build windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj` | Exit 0, 0 erori, 5 avertismente. |
| Teste Linux | `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --filter 'FullyQualifiedName~StudyGuide\|FullyQualifiedName~CrossPlatformLocalAiTests\|FullyQualifiedName~Phase5LocalAiTests' --logger 'trx;LogFileName=linux-tests.trx' --results-directory /out` | Exit 0, 141 raportate trecute, 0 eșecuri. Cazul specific DPAPI revine la verificarea platformei pe Linux. Cele 11 regresii ale auditului de precizie au trecut pe ambele sisteme. |
| Revalidare Linux | `dotnet probe/bin/Debug/net10.0/Probe.dll read /audit/archive /audit/probe/checkpoints` | Exit 0. Aceeași revalidare a trecut pe Windows. 24/24 documente citite prin contractul v2 și reevaluate semantic, aceleași hash-uri și aceleași 9 blocaje academice ca la checkpoint-ul anterior. Cele 4 checkpoint-uri istorice s-au reluat cu 0 apeluri de model. |
| API, izolarea Linux și biblioteca CPU | `dotnet /audit/probe/bin/Debug/net10.0/Probe.dll smoke /state/Știință /credentials` | Exit 0 în proba cu dependența `libgomp.so.1` montată read-only. Procesul a rulat cu UID/GID 1654, `--network none --cpus=2 --memory=2g`, credențială pe tmpfs și volum de stare separat. |

### Rezultatul efectiv al API-ului pe ZimaOS

- Trei procese au refuzat pornirea pentru credențială absentă, neconformă și cu permisiuni prea largi. Testele Linux acoperă și legăturile simbolice către fișier și către directorul părinte.
- `/v1/health` a răspuns 200. `/v1/jobs` a răspuns 401 fără cheie și cu cheie greșită. Cheia validă a obținut 200 de la `/v1/jobs` și `/v1/hardware`.
- API-ul a raportat 2 procesoare logice, 2 GiB de RAM și `cudaRuntimePresent=false`. Directorul Unicode a avut 0700, iar `jobs.db` 0600, ambele cu proprietar 1654:1654. SQLite a confirmat WAL. A doua instanță a fost respinsă fără schimbarea endpoint-ului primei instanțe.
- Clientul a oprit și a repornit serviciul cu același profil persistent și aceeași credențială provizionată. Profilul a rămas cu zero modele, zero joburi și fără `engine.key`.
- Prima probă completă a confirmat HTTP și repornirea, apoi a eșuat la încărcarea `libllama.so`. `ldd` a identificat `libgomp.so.1` absentă din imaginea ASP.NET 10. Cea de-a doua probă a extras `libgomp1` amd64 `14.2.0-4ubuntu2~24.04.2` din arhiva Ubuntu într-un volum de test și l-a montat read-only. Biblioteca CPU s-a încărcat fără deschiderea vreunui model. Fișierul pachetului și biblioteca au hash-uri în log. Dotarea profilului real cu această dependență rămâne o condiție pentru prima probă CPU.

## Securitate și integritate

- Linux folosește o credențială furnizată explicit. Permisiunile limitează accesul local al altor utilizatori. Criptarea la stocare și recuperarea după restart trebuie asigurate de mecanismul de provizionare al gazdei. Mecanismul persistent `systemd-creds` rămâne neactivat.
- Proba a transferat numai calea credențialei prin mediu. Valoarea temporară a rămas pe tmpfs și în memorie, iar clienții au trimis-o în header. Verificarea mesajelor de startup din procesele fiu a căutat explicit valoarea de test. Nicio cheie nu a fost stocată în imagine sau în baza de joburi. Profilele temporare și volumele de test etichetate au fost înlăturate după colectarea dovezilor.
- 49/49 fișiere au fost verificate SHA-256 în original și în copia de siguranță. 56/56 artefacte arhivate și 163/163 intrări din pachetul de evaluare independentă corespund manifestelor. Cele patru fișiere checkpoint au aceleași hash-uri ca la validarea anterioară.
- Cele 145 de căi necomise de la intrarea în etapă au rămas în worktree. Pentru cele cinci fișiere deja modificate înainte de AS-09 și extinse aici, octeții inițiali sunt în `before/` și au fost verificați față de inventarul anterior. Branch-ul și HEAD-ul au rămas aceleași. Serviciile de producție au rămas nemodificate. Fără commit sau push.

## Limite la checkpoint

Încărcarea unui GGUF și inferența CPU Linux rămân deschise, împreună cu măsurarea memoriei la inferență, performanța, acceleratorul CUDA și calea audio specifică Windows. Verificarea sincronizării reale Android/ZimaOS rămâne separată de proba HTTP izolată a LocalAI. Qwen2.5-3B rămâne implicit, iar modelele experimentale și configurația lor sunt păstrate.

## Dovezi

- [Build Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/windows-build-checkpoint.log), [teste Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/windows-checkpoint.trx), [DPAPI](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/windows-legacy.log)
- [Build Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/final/linux-build.log), [teste Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/final/linux-tests.trx), [scriptul build-ului Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/linux-build.sh)
- [API și încărcare CPU](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/final/linux-smoke-with-libgomp.log), [permisiuni](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/final/linux-state-with-libgomp.log), [diagnostic ldd](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/final/linux-native-linkage.log), [pachet OpenMP](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/final/linux-libgomp.log), [scriptul probei](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/linux-smoke-with-libgomp.sh)
- [Compararea documentelor și a testelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/comparison.json), [integritate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/integrity-summary.json), [verificări SHA-256](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/protection-after.json), [curățarea volumelor izolate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09-20261214-221404/linux-cleanup.log)
