# Ultima rundă de remediere · Faza 8 · 0.8.0

6 decembrie 2026. Utilizatorul a acceptat explicit Faza 8 și release-ul 0.8.0 pentru utilizare personală, cu toate limitările și riscurile reziduale din acest raport și din raportul de acceptare. Fazele 0–8 sunt finalizate. [Raportul de acceptare](PHASE_08_FINAL_ACCEPTANCE.md)

## 1. Modificări și commit-uri

| Commit | Conținut |
|---|---|
| `6e2ad79` | Stările de redare TTS și Whisper pe CPU implicit |
| `741a0fe` | Materiale de studiu sincronizate incremental, Room și SQLite, validare server, vizualizare Android și teste |
| `2a2140d` | Dependențe Gradle și imagini Caddy și PostgreSQL remediate |
| `7d64c96` | Ambalare separată a candidatului și verificarea migrării Windows |

Commit-urile sunt pe ramura locală `codex/phase8-remediation`, pornită din `885cb92` al repository-ului original. Originalul de lucru era o arhivă extrasă. Artefactele și cheile de semnare sunt în afara commit-urilor.

## 2. Xiaomi 14

**Trecut.** Captura a durat 2:01:05 în 13 segmente, cu ecranul predominant stins. Utilizatorul a confirmat că a aprins ecranul de nouă ori pentru a verifica ora. Monitorul a măsurat aproximativ 27 de secunde de interacțiune. Captura a continuat. După clarificare, proba a fost reclasificată și serviciul audio a rămas intact. [Jurnal](phase8/final/xiaomi-recording.txt) · [SHA-256 și decodare](phase8/final/xiaomi-m4a-integrity.txt)

## 3. Sincronizare offline-first

Windows publică transcrierile finalizate, lecțiile structurate AI, flashcards și istoricul lor, quiz-urile, rezultatele finalizate și fișierele PDF din istoricul exporturilor. Manifestul cu revizie, identificator de lecție, tip, dată, lungime și SHA-256 circulă prin feed-ul și coada existente. Fișierele sunt adresate după SHA-256 și folosite după verificare. Conflictele rămân în coada de rezolvare de pe Windows, cu opțiunile de păstrare a versiunii locale sau de acceptare a versiunii serverului. Android descarcă și afișează local materialele din detaliile lecției. [Contractul de sincronizare](../docs/SYNC_PROTOCOL.md)

**Trecut.** Windows a publicat șase tipuri către ZimaOS și Android le-a verificat pe emulator. Cele șase SHA-256 și dimensiunile au coincis. Testul a verificat timestamp-ul transcrierii, sursa lecției AI, cardul, întrebarea, rezultatul și deschiderea PDF-ului de o pagină. Sincronizarea fără modificări nu a retransmis fișierele. Corectarea offline a transcrierii a produs o singură revizie și un singur blob nou. Traseul Android → ZimaOS → Windows → Android a verificat și audio, notițele și marcajele. Testul Windows separat a provocat un conflict de material și a repus în coadă versiunea aleasă. [Jurnal E2E](phase8/remediation/study-e2e.txt) · [Teste Windows](phase8/remediation/windows-tests.txt)

APK-ul Release semnat a fost asociat prin interfață, cu aprobare explicită și acces de citire. A afișat toate cele șase categorii în detaliile lecției. Transcrierea revizuită și pagina PDF s-au deschis în modul avion. [Probă în interfața Android](phase8/remediation/android-signed-ui.txt)

Materialele primite de un alt profil Windows sunt descărcate în cache-ul de sincronizare. Proba nu a verificat reintegrarea acelor copii în editorul AI al unui al doilea profil Windows. Un PDF vechi poate fi publicat dacă fișierul original este disponibil și corespunde hash-ului consemnat la export.

## 4. Voce și CUDA

Redarea expune `Pending`, `Playing`, `Completed`, `Interrupted` și `Failed`. `TtsPlayed` este adevărat numai pentru `Completed`. Backendul Windows propagă eroarea dispozitivului și distinge oprirea de sfârșitul natural al fișierului. [Redare fizică verificată](phase8/remediation/voice-interruption-hardware.txt)

**Trecut.** Utilizatorul a formulat spontan o întrebare în română la microfonul fizic. Asistentul a răspuns în română, a citat sursa și a finalizat redarea pe ieșirea audio Windows. Pentru acest tur am măsurat 39.848 ms ASR, 317 ms RAG, 39.867 ms LLM, 3.818 ms TTS, 84.385 ms de la eliberare la începutul audio și 119.785 ms în total. Oprirea efectivă a redării a trecut în proba distinctă cu backendul hardware WaveOut. **Eșuat.** În al doilea tur spontan, ASR a raportat transcriere nesigură înainte de redare. [Conversație reală](phase8/remediation/voice-human-retry.txt)

Qwen păstrează selecția CUDA și fallback-ul CPU. Whisper folosește implicit CPU. GPU poate fi activat explicit pentru Whisper prin `LC_AI_ENABLE_WHISPER_GPU=1`, iar `LC_AI_DISABLE_GPU=1` păstrează prioritatea pentru CPU. Măsurătorile acceptate anterior rămân referința RTX 2060. [Benchmark CUDA și fallback](PHASE_08_FINAL_ACCEPTANCE.md#4-cuda-și-fallback-cpu)

## 5. Distribuție și securitate

- **Android.** APK Release 0.8.0 este semnat v3 cu o cheie dedicată RSA de 3.072 biți. Cheia și parola protejată DPAPI sunt păstrate local, separat de surse și artefacte. Certificatul este diferit de cel Debug. Instalarea și pornirea au trecut pe un emulator curat, care a raportat versiunea 0.8.0, codul 8. [Build](phase8/remediation/android-hardened-release-build.txt) · [Semnătură](phase8/remediation/android-release-signature.txt) · [Instalare](phase8/remediation/android-release-install.txt)
- **Windows.** Installerul personal nesemnat a înlocuit un build 0.8.0 anterior instalat, într-un profil izolat. Baza de date a rămas identică la instalare, apoi aplicația remediată a pornit și a aplicat migrarea. Notița a rămas la timestamp-ul original. Modelul Whisper Small și-a păstrat SHA-256. Profilul migrat a sincronizat notița cu ZimaOS. [Verificarea installerului](phase8/remediation/windows-upgrade.txt) · [Sincronizarea profilului](phase8/remediation/study-e2e.txt)
- **Android OSV.** S-au actualizat șase dependențe ale classpath-ului de build. Rescanarea celor 289 de coordonate Maven a raportat zero alerte pentru configurațiile inspectate. [Rescanare](phase8/remediation/android-osv-after.json)
- **ZimaOS.** Caddy 2.11.9 și PostgreSQL 18.7 au primit actualizările Alpine compatibile. Gosu 1.20 a fost recompilat din același commit upstream cu Go 1.27.3. Verificarea de pornire cu utilizatorul `postgres` și Compose au trecut. Trivy a raportat **0 critice și 0 ridicate** pentru PostgreSQL și API. Caddy are **0 critice și 2 ridicate** din module Go, cu justificarea de neexpunere în Caddyfile-ul verificat. [Inventar per alertă](phase8/remediation/SECURITY_ADVISORIES.md) · [Pornire ZimaOS](phase8/remediation/zimaos-hardened-up.txt)
- **Integritate.** APK-ul, installerul și arhiva ZimaOS sunt în `release/phase8/remediation/`. [Hash-uri recalculate](phase8/remediation/release-sha256.txt)

## 6. Build și teste

| Verificare | Rezultat |
|---|---|
| Android `:app:assembleRelease`, `:app:assembleDebug`, `:core:data:assembleDebugAndroidTest`, `:app:lintDebug`, `testDebugUnitTest` | Build-uri și lint trecute, 46 teste JVM trecute. [Jurnal Debug](phase8/remediation/android-hardened-debug-build.txt) |
| `dotnet test` Windows | 113 trecute. Testul live condiționat a fost executat și separat împotriva ZimaOS. [Jurnal](phase8/remediation/windows-tests.txt) |
| `dotnet test` Server | 14 trecute. [Jurnal](phase8/remediation/server-tests.txt) |
| `py -m pytest shared/tests -q` | 4 trecute. [Jurnal](phase8/remediation/shared-tests.txt) |
| Compose pe ZimaOS, proiect separat | Serviciile au ajuns în stare healthy. Pairing-ul TLS și transferul fișierelor au trecut. [Jurnal](phase8/remediation/zimaos-hardened-up.txt) |

## 7. Stare și limitări rămase

- **Trecute.** Captura Xiaomi clarificată, sincronizarea materialelor și a profilului migrat, proba vocală spontană cu redare completă, oprirea WaveOut, scanările și verificarea artefactelor.
- **Eșuate.** A doua întrebare spontană a fost marcată nesigură de ASR. Primele probe de integrare au identificat două erori ale instrumentării, la comparația JSON și la curățarea profilului migrat. Rularea corectată a trecut. [Rezultat](phase8/remediation/study-e2e.txt)
- **Neexecutate.** Upgrade de la o versiune Windows cu număr mai mic decât 0.8.0, deoarece istoricul disponibil nu conține un installer anterior cu astfel de număr. Candidatul Release nu a fost instalat pe Xiaomi, unde APK-ul Debug existent are o semnătură incompatibilă. Proba de sincronizare a materialelor a rulat pe emulator și pe ZimaOS real.

Au fost folosite date sintetice pentru sincronizare și vocea utilizatorului doar în proba locală. Rapoartele păstrează stările și timpii, fără clipul cu voce umană. Verificările au consultat surse de dependențe și advisories publice. Proiectul de test de pe ZimaOS a fost oprit după probe. [Oprire](phase8/remediation/zimaos-stop.txt)

**Faza 8 ACCEPTATĂ. Release 0.8.0 ACCEPTAT pentru utilizare personală.** Pachetele acceptate sunt identificate în manifestul `release/phase8/remediation/SHA256SUMS.txt`. Arhiva rapoartelor și dovezilor se află în `release/phase8/LectureCompanion-0.8.0-final-evidence.zip`.
