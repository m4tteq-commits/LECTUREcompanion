# Faza 8 — Stabilizare și livrare 0.8.0

Verificări executate la 6 decembrie 2026 în Windows 11, pe emulator Android 17 și într-un proiect Compose izolat pe ZimaOS. Faza 7 a primit acceptarea utilizatorului. Candidatul Fazei 8 rămâne în verificare pentru criteriile care cer fluxul pe dispozitive fizice și sincronizarea materialelor generate.

## Livrabile

| Componentă | Artefact |
|---|---|
| Android | `release/phase8/LectureCompanion-Android-0.8.0-debug.apk`, semnătură APK v2, cheie de debug |
| Windows 11 x64 | `release/phase8/LectureCompanion-Windows-0.8.0-x64-setup.exe`, Inno Setup per utilizator, runtime-uri incluse, fără Authenticode |
| ZimaOS | `release/phase8/LectureCompanion-ZimaOS-0.8.0.tar.gz`, Compose, Caddy, exemplu `.env`, sursa API, backup și test de restaurare |

Hash-urile fișierelor sunt în `release/phase8/SHA256SUMS.txt`.

## Build, teste și măsurători

| Verificare | Rezultat |
|---|---|
| Android `:app:assembleDebug testDebugUnitTest :app:lintDebug` | Build reușit, 46 teste JVM, 0 erori lint, 39 avertismente și 2 sugestii. APK-ul din livrare este semnat v2, instalat și pornit pe emulator, `versionCode=8`, `versionName=0.8.0`. |
| Android `:core:data:connectedDebugAndroidTest :app:connectedDebugAndroidTest` | 27 teste instrumentate trecute, 4 opționale sărite. Testul E2E Android a folosit serverul Kestrel și SQLite pe loopback. |
| `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj` | xUnit a raportat 110 trecute. 109 au exercitat fluxuri locale, inclusiv migrare SQLite din Faza 6, PDF de cel puțin zece pagini cu diacritice, formulă și conținut de tabel redat ca text. Testul de sincronizare live ZimaOS a ieșit fără conectare. |
| `scripts/test-windows-installer.ps1` | `WINDOWS_INSTALLER_SMOKE_OK`. Instalare și pornire WinUI pe un profil izolat, motor AI local funcțional cu autentificare și catalog corect, reinstalare peste aceeași versiune, apoi dezinstalare cu baza de date păstrată. |
| `dotnet test server/tests/LectureCompanion.Server.Tests/LectureCompanion.Server.Tests.csproj` | 14 trecute. Testul nou folosește clientul HTTP Windows și Kestrel pentru asociere, reluare upload și download, verificare octet cu octet și revocare. |
| `py -m pytest shared/tests -q` și scripturile de validare | 4 teste trecute, contracte OpenAPI/JSON Schema și politici Compose validate. |
| `dotnet list … package --vulnerable --include-transitive` | NuGet nu a raportat alerte pentru soluțiile Windows și Server. Rezultatul acoperă sursa NuGet configurată și nu include bibliotecile Maven sau imaginile Docker. |
| `sh scripts/test-zimaos-release.sh` pe ZimaOS | Build imagine din sursă, toate serviciile healthy, `/readyz` prin HTTPS cu CA verificată. `restic 0.20.0` a creat și verificat snapshotul. Dumpul a fost restaurat într-o bază curată, fișierele au trecut SHA-256, rândul sintetic a reapărut și blobul recuperat era identic octet cu octet. |
| `dotnet run --project windows/tools/LectureCompanion.Phase7Bench -c Release -- --chat` | Rebuild RAG 8,4 s pentru 450 fragmente, căutare mediană 52,4 ms. Qwen 3B pe CPU a răspuns în 42,8 s, cu aproximativ 2.486 MiB RAM vârf. Măsurarea a rulat concomitent cu alte verificări. |
| Voce cu date sintetice | API-ul real a recunoscut proba românească și chatul a citat fragmentul dat. Binarul Piper vechi a respins configurația vocii. Componenta Windows, retestată cu `piper-tts` 1.8.0 și UTF-8, a sintetizat un WAV de 150.572 de octeți în 2,7 s. |

## Remedieri și confidențialitate

- HTTPS este publicat implicit pe loopback. Accesul LAN se configurează explicit. PostgreSQL primește numai setările sale, iar contextul imaginii API exclude mediul și datele locale. Verificarea Caddy din container ascultă pe loopback.
- Backupul creează un director temporar separat cu permisiuni restrânse și folosește volumul identificat din proiectul Compose curent. Pentru consistența snapshotului, ghidul cere o fereastră de mentenanță când API-ul este oprit.
- Catalogul afișează termenii Qwen Research License pentru modelul 3B. Pachetele nu încorporează greutăți AI. UTF-8 este configurat la pornirea Piper pentru textul românesc.
- Nu s-au încărcat înregistrări, transcrieri sau prompturi către servicii externe. Verificările au folosit date sintetice și modele deja instalate. Au fost accesate surse publice pentru dependențe, compilator și documentație. Testul ZimaOS a rulat separat de instalarea curentă.
- În timpul validării, configurația anterioară a testului Android lipsea de calea SDK, două build-uri Gradle paralele au concurat pentru aceleași directoare, iar prima sondă Caddy a eșuat. După setarea `ANDROID_HOME`, rularea secvențială și schimbarea sondei Caddy, verificările relevante au trecut. Prima instalare Windows a scos la iveală resursele WinUI omise de `dotnet publish`. Pipeline-ul copiază și verifică acum fișierele XBF și PRI, iar build-ul publicat a pornit cu un profil izolat.

## Criterii deschise la prima verificare

- Xiaomi 14 nu a fost conectat. Înregistrarea de 2–3 ore, ecranul blocat, apelul, microfonul ocupat și întregul flux fizic Android → ZimaOS → Windows au nevoie de verificare la dispozitive.
- Nu au fost măsurate inferența CUDA pe RTX 2060, întregul flux vocal de la microfon real până la difuzor și traficul dintr-o captură completă de rețea la inferență. Tabelele Markdown rămân text în PDF.
- Sincronizarea lecțiilor AI, flashcard-urilor, quiz-urilor și PDF-urilor către Android și exportul complet unificat rămân criterii deschise. Fișierele generate se pot exporta separat.
- Urmează [checklistul de acceptare](../docs/ACCEPTANCE_CHECKLIST.md). Documentația operațională include [ghidul de utilizare](../docs/USER_GUIDE.md), [depanare](../docs/TROUBLESHOOTING.md), [backup și restaurare](../docs/BACKUP_RESTORE.md), [securitate](../docs/SECURITY.md) și [notele de versiune](../docs/RELEASE_NOTES.md).

Faza 8 nu este marcată ca acceptată. Nu există o fază ulterioară începută.

## Rezultatele reviziei finale din 6 decembrie 2026

Revizia a confirmat captura de 2:01:05 pe Xiaomi 14 cu ecranul predominant stins. Utilizatorul a confirmat că a aprins ecranul intenționat de nouă ori pentru a verifica ora. Captura a continuat în timpul verificărilor. Revizia a confirmat și sincronizarea cap-coadă a tipurilor suportate, conversația în română prin hardware audio, execuția CUDA și SHA-256 pentru cele trei artefacte. Sincronizarea transcrierilor, materialelor AI, flashcards, quiz-urilor și PDF-urilor rămâne neîndeplinită. Scanările au raportat alerte în dependențele de build Android, Caddy și PostgreSQL. [Dovezi și stări de acceptare](PHASE_08_FINAL_ACCEPTANCE.md)

Runda de remediere a adăugat sincronizarea acelor materiale, a corectat starea redării vocale, a actualizat dependențele și imaginile și a pregătit APK-ul Release semnat. Candidatul a trecut verificarea de instalare peste buildul 0.8.0 anterior și testul de sincronizare a profilului migrat. Acceptarea rămâne în așteptare. [Dovezile candidatului remediat](PHASE_08_REMEDIATION.md)
