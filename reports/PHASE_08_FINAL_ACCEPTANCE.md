# Revizie finală Faza 8 · Lecture Companion 0.8.0

Revizie din 6 decembrie 2026. Utilizatorul a acceptat anterior build-urile, testele automate, generarea PDF, instalarea Windows și restaurarea ZimaOS. Acceptarea finală este încă deschisă. Această rundă păstrează artefactele 0.8.0 și folosește fixture-uri izolate pentru verificări.

Tabelele de mai jos păstrează rezultatele candidatului inițial și clarificarea utilizatorului despre Xiaomi 14. Pentru rezultatele curente ale sincronizării, redării vocale, securității și distribuției, vezi [ultima rundă de remediere](PHASE_08_REMEDIATION.md).

## 1. Xiaomi 14 fizic

| Verificare | Stare | Dovadă |
|---|---|---|
| APK 0.8.0 peste 0.1.0, aceeași cheie | Trecut | Instalarea ADB și lansarea au reușit. Dispozitivul raportează `versionCode=8`, `versionName=0.8.0`. [Versiune](phase8/final/xiaomi-app-version.txt) |
| Captură de peste două ore cu ecranul predominant stins | Trecut | 13 segmente, 2:01:05, oprire din UI la 17:52:06 și M4A de 88.547.197 octeți. Utilizatorul a confirmat că a aprins intenționat ecranul de nouă ori pentru a verifica ora, însumând aproximativ 27 de secunde de interacțiune observată. Captura a continuat în timpul verificărilor. [Jurnal](phase8/final/xiaomi-recording.txt) · [Oprire](phase8/final/xiaomi-stop.txt) |
| Integritate M4A și redare Windows | Trecut | SHA-256 identic pe telefon și în Windows. Decodare integrală Media Foundation de 7.265,344 s, mono 48 kHz, apoi redare Windows. [Dovadă](phase8/final/xiaomi-m4a-integrity.txt) |
| Apel telefonic real | Trecut | Apel activ observat și închis. Android a silențiat microfonul, aplicația a intrat în pauză, un segment a rămas salvat și capturarea a putut fi reluată. [Stări apel](phase8/final/xiaomi-call-states.txt) · [UI](phase8/final/xiaomi-call-ui.txt) |
| Pauză și reluare manuală | Trecut | Cronometrul a rămas la `00:42` în pauză, apoi a avansat la reluare. Înregistrarea a fost salvată cu trei segmente și `00:53`. [Jurnal](phase8/final/xiaomi-pause-resume.txt) |
| Microfon ocupat în timpul capturii | Trecut | Recorderul Xiaomi a preluat microfonul. Lecture Companion a trecut în pauză, a păstrat primul segment și a reluat captura după eliberarea microfonului. Înregistrarea finală are 20 s în două segmente. [UI](phase8/final/xiaomi-mic-busy.txt) · [Jurnal audio Android](phase8/final/xiaomi-mic-busy-audio.txt) |
| Recuperare după oprire forțată | Trecut | După o oprire în timpul scrierii, aplicația a recuperat segmentul AAC de 149.553 octeți, a generat M4A și a afișat lecția ca întreruptă. [Jurnal](phase8/final/xiaomi-recovery.txt) |

## 2. Android → ZimaOS → Windows → Android

Pe emulator Android, cu Windows real și proiect Compose separat pe ZimaOS, asocierea TLS, push-ul, pull-ul, reluarea după pierderea conexiunii, conflictul și revocarea au trecut. Android a produs un M4A de 19.765 octeți. Windows a descărcat și verificat același SHA-256, a primit lecția, două notițe și un marcaj, apoi a trimis o notiță și un marcaj verificate în baza Room de pe Android. Același blob de pe ZimaOS a fost decodat integral și redat în Windows. [Jurnal E2E](phase8/final/roundtrip-emulator.txt) · [Redare Windows](phase8/final/windows-emulator-m4a-playback.txt)

Scenariul instrumentat a trecut și pe Xiaomi 14 fizic, cu aceeași implementare Android de sincronizare și o bază Room de test. Asocierea TLS a primit aprobare explicită în stackul izolat. Windows a importat lecția, două notițe, un marcaj și un M4A de 17.657 octeți. SHA-256 a rămas `247cf5ee2f73dfa2b0c26bccc0f5d770d8c88d26877a79e1f66b8acc047f9bcd`. Notița și marcajul scrise în Windows au fost confirmate ulterior în Room pe Xiaomi. [Jurnal E2E Xiaomi](phase8/final/roundtrip-xiaomi.txt)

| Tip | Rezultat 0.8.0 |
|---|---|
| Materii, metadate lecție, audio M4A, notițe, bookmarks | Trecut pe emulator și Xiaomi 14, cu Windows, ZimaOS și comparație SHA-256 pentru M4A. |
| Transcrieri | Criteriu eșuat ca funcționalitate. Au stocare locală Windows și lipsesc din contractul de sync. |
| Lecții și materiale generate AI | Criteriu eșuat ca funcționalitate. Rămân în biblioteca Windows. |
| Flashcards și quiz-uri | Criteriu eșuat ca funcționalitate. Datele de studiu rămân în SQLite pe Windows. |
| PDF-uri | Criteriu eșuat ca funcționalitate. Exportul local funcționează, iar fișierul nu parcurge sincronizarea 0.8.0. |

Lista de tipuri din `SyncEndpoints.EntityTypes` pe server și `SyncEngine.SUPPORTED_TYPES` pe Android este `course`, `lecture`, `note`, `bookmark`, `recording_segment`. Tipul `lecture` descrie metadatele capturii, nu lecția structurată AI. Testul s-a limitat la datele fictive ale proiectului de verificare.

## 3. Asistent vocal

Whisper Small, `piper-tts` 1.8.0 și Silero VAD erau disponibile local. Calea Piper a fost verificată în setările Windows. Silero a detectat vorbire și a separat două întrebări, a respins liniștea și zgomotul de probă. Prima probă acustică, cu nivel foarte mic, nu a trecut verificarea de răspuns cu sursă. O probă mai clară a fost redată acustic prin Realtek și recaptată de microfonul fizic Realtek. Cele două întrebări în română au primit răspuns cu citare, iar redarea fizică s-a oprit la comandă. [VAD](phase8/final/audio-device-vad.txt) · [Prima probă](phase8/final/voice-physical.txt) · [Măsurători la ieșirea implicită](phase8/final/voice-physical-grounded.txt)

| Tur | ASR | RAG | LLM | TTS | De la eliberare la audio | Total de la apăsare |
|---|---:|---:|---:|---:|---:|---:|
| Redare completă | 8.018 ms | 84 ms | 16.351 ms | 2.222 ms | 26.950 ms | 45.887 ms |
| Redare oprită | 4.818 ms | 14 ms | 18.931 ms | 2.410 ms | 26.238 ms | 33.470 ms |

Aceste două tururi au redat răspunsul prin dispozitivul Windows implicit, adaptorul audio USB. Oprirea dispozitivului a fost observată, iar rezultatul aplicației a păstrat `TtsPlayed=true` în turul întrerupt. Marcajul de finalizare al redării rămâne o limitare a versiunii.

Cu Whisper Large V3 Turbo și un dispozitiv de test WASAPI ales explicit, proba ulterioară a folosit atât microfonul fizic Realtek, cât și difuzoarele fizice Realtek. Primul răspuns a fost redat integral, al doilea a fost întrerupt la comandă. Componenta de test pentru rutarea WASAPI a fost separată de redarea implicită din aplicație. [Jurnal Realtek](phase8/final/voice-realtek-turbo.txt)

| Tur Realtek | ASR | RAG | LLM | TTS | De la eliberare la audio | Total de la apăsare |
|---|---:|---:|---:|---:|---:|---:|
| Redare completă | 22.765 ms | 84 ms | 19.570 ms | 2.735 ms | 46.020 ms | 62.097 ms |
| Redare întreruptă | 24.074 ms | 16 ms | 14.459 ms | 1.827 ms | 41.094 ms | 45.364 ms |

## 4. CUDA și fallback CPU

RTX 2060 are 6.144 MiB VRAM, driver 621.47. Au fost instalate local componentele NVIDIA CUDA Runtime 12.9.79 și cuBLAS 12.9.2.10. Pentru procesul de test, loaderul a primit `CUDA_PATH`, DLL-urile pe `PATH` și `version.json` cu versiunea cuBLAS din metadatele pachetului. Probe cu DLL-uri disponibile, dar fără metadatele de versiune ale loaderului, au ales CPU. [Documentație NVIDIA](https://docs.nvidia.com/cuda/archive/12.9.1/cuda-installation-guide-microsoft-windows/index.html) · [Loader LLamaSharp 0.30.0](https://raw.githubusercontent.com/SciSharp/LLamaSharp/v0.30.0/LLama/Native/Load/SystemInfo.cs)

| Probă Qwen 2.5 3B | Total | Generare | Dovezi |
|---|---:|---:|---|
| CPU | 30,44 s | 15,12 s | Jurnalul arată dispozitivul CPU. [Log](phase8/final/llm-cpu.txt) |
| GPU | 104,94 s | 100,80 s | `offloaded 37/37 layers to GPU`, `CUDA0 model buffer` 1.834,83 MiB și vârf GPU 2.406 MiB. [Log](phase8/final/llm-gpu-confirmation.txt) · [nvidia-smi](phase8/final/gpu-confirmation.csv) |
| CPU, repetare pe stație disponibilă | 12,51 s | 9,55 s | 8,90 tokeni/s. [Log](phase8/final/llm-idle-cpu.txt) |
| GPU, repetare pe stație disponibilă | 5,05 s | 1,86 s | 45,63 tokeni/s și 37/37 layere offload. [Log](phase8/final/llm-idle-gpu.txt) · [nvidia-smi](phase8/final/llm-idle-gpu-device.csv) |

Execuția GPU este demonstrată pentru LLM. Prima rundă a fost mai lentă. În repetarea secvențială, același prompt a avut un timp total de 2,48 ori mai mic pe GPU. Câmpul `runtime=CPU` a fost contrazis de jurnalul nativ și de VRAM-ul GPU, deoarece detectorul versiunii folosește valoarea per proces pentru etichetare. Fallback-ul CPU a fost păstrat și verificat.

Whisper Large V3 Turbo a fost măsurat separat. Runtime-ul CUDA 12 a lăsat Whisper pe CPU, cu VRAM stabilă, iar cu CUDA Runtime 13.0.96 și cuBLAS 13.0.2.14 modelul a raportat backend CUDA pentru arhitectura RTX 2060. `nvidia-smi` a măsurat un vârf de 1.282 MiB față de minimul de 163 MiB. Aceeași probă românească a durat 16,87 s prin API pe CPU și 56,57 s cu CUDA 13. [Control CPU și CUDA 12](phase8/final/asr-cpu-cuda.txt) · [Rezultatul CUDA 13](phase8/final/asr-cuda13-result.txt) · [nvidia-smi](phase8/final/asr-cuda13-gpu.csv)

## 5. Distribuție și securitate

- Cele trei artefacte au corespuns manifestului SHA-256 existent. APK-ul folosește semnătura v2 cu certificatul Android Debug. Installerul Windows are statutul Authenticode `NotSigned`. [Manifest](../release/phase8/SHA256SUMS.txt) · [Hash-uri recalculate](phase8/final/release-sha256-verified.txt) · [Certificat APK](phase8/final/android-apk-signature.txt) · [Actualizare Windows și Android](../docs/USER_GUIDE.md#verificarea-pachetelor-și-actualizarea)
- OSV a verificat 251 de coordonate Maven. Cele 134 de coordonate din classpath-urile runtime debug și release au avut zero alerte raportate. Pentru cele 117 coordonate ale classpath-ului de build, s-au raportat 10 asocieri pachet–alertă în șase pachete, inclusiv Guava, Commons Lang și Bouncy Castle. [Rezultat](phase8/final/android-osv.json) · [API OSV](https://google.github.io/osv.dev/post-v1-querybatch/)
- Trivy 0.77.0 a scanat imaginile efectiv folosite în stackul izolat. API a avut 0 critice și 0 ridicate, Caddy 0 critice și 9 ridicate, PostgreSQL 1 critică și 39 ridicate, unde totalurile sunt potriviri pachet–vulnerabilitate. Alerta critică `CVE-2025-68121` apare în `stdlib` Go `v1.24.6` din binarul `gosu` inclus în imaginea PostgreSQL. [API](phase8/final/trivy-api.json) · [Caddy](phase8/final/trivy-caddy.json) · [PostgreSQL](phase8/final/trivy-db.json) · [Metoda Trivy](https://trivy.dev/docs/latest/docs/scanner/vulnerability/)
- Codurile de pairing și certificatele CA de test au fost tratate ca date temporare. Nu au fost adăugate certificate sau secrete în repository.

## 6. Starea acceptării

### Trecute

- Instalarea APK-ului, captura de peste două ore cu ecranul predominant stins și verificări intenționate ale orei, apelul, concurența pentru microfon, pauza, reluarea, recuperarea, integritatea M4A și redarea Windows.
- Asocierea și sincronizarea metadatelor lecției, audio, notițelor și marcajelor în traseul complet descris la secțiunea 2. Stackul de test ZimaOS a fost oprit după verificare.
- Răspuns cu citări în română prin hardware audio, cu rostire sintetică redată acustic, și întreruperea fizică a redării. Execuția CUDA demonstrată pentru LLM și ASR, cu fallback CPU verificat.
- Hash-urile celor trei pachete, inspecția semnăturilor și scanările Android și containere. La reverificare, xUnit a raportat 110 trecute, inclusiv testul de integrare live condiționat de configurare, executat separat în proba E2E. Cele patru teste de contracte au trecut.

### Eșuate

- Sincronizarea transcrierilor, lecțiilor și materialelor AI, flashcards, quiz-urilor și PDF-urilor.
- Prima probă audio la volum mic, marcajul `TtsPlayed` după întrerupere în fluxul Windows implicit și reducerea latenței ASR pe GPU pentru proba măsurată.
- Distribuția de producție semnată lipsește. Artefactul Android este debug, installerul Windows este nesemnat, iar scanările au alerte deschise în dependențele de build Android, Caddy și PostgreSQL.

### Neexecutate

- Asocierea prin interfața de producție pe Xiaomi și testarea stackului ZimaOS de producție. Proba E2E a folosit clienții reali prin testele de integrare și un stack izolat.
- Pornirea capturii cu un alt recorder care deține deja microfonul, conversația spontană cu voce umană și parcurgerea completă a interfeței Asistent din installer. Probele documentate au folosit serviciile reale și hardware-ul audio.
- Actualizarea Windows de la un installer mai vechi la 0.8.0. Verificarea anterioară a acoperit reinstalarea peste aceeași versiune și păstrarea bazei de date.

Acceptarea finală a versiunii 0.8.0 așteaptă decizia utilizatorului. Nicio fază nouă nu a fost începută.
