# Registru de riscuri

> **Statut:** actualizat în Faza 2 (24 noiembrie 2026). Probabilitate/impact: scăzut, mediu, ridicat. „Emulator ✅” înseamnă verificat pe emulator, nu pe telefon real.

## 1. Riscuri de mediu și toolchain

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-01 | .NET SDK 10 lipsește | build Windows/server blocat | ridicată | instalare cu acord (G1) | `dotnet --list-sdks` |
| R-02 | Docker Desktop lipsește local | validare Docker doar pe ZimaOS | scăzută | Compose 2.32.4 + PostgreSQL 18 real pe ZimaOS (✅ 24 nov. 2026); Docker Desktop opțional | `docker compose config -q` pe ZimaOS |
| R-03 | AGP/Kotlin/KSP incompatibile | build Android eșuat | medie | pin versiuni, fallback la combinație anterioară, build imediat în Faza 1 | `./gradlew assembleDebug` |
| R-04 | Gradle 9.5.0 indisponibil în alt mediu | primul build lent/eșuat offline | scăzută | distribuția e deja în cache local; wrapper cu checksum în repo | `gradlew --version` |
| R-05 | WindowsAppSDK 2.7 incompatibil cu .NET 10 | build WinUI eșuat | medie | build spike în Faza 1, fallback 1.8 LTS | `dotnet build` |
| R-06 | MSIX signing/certificat | release installer blocat | medie | certificat self-signed pentru test; documentare | build MSIX |

## 2. Android / HyperOS

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-10 | HyperOS oprește foreground service | înregistrare întreruptă | ridicată | tip `microphone`, notificare, instrucțiuni autostart/baterie; fără ocolire; recuperare din segmente | ✅ **31 min 28 s** cu ecran stins; 2–3 h pending |
| R-11 | Permisiune microfon revocată în timpul cursului | pierdere audio | medie | verificare la start; `SecurityException` → `PERMISSION_DENIED`; segmente anterioare păstrate | ⚠️ Android omoară procesul; datele au fost recuperate la relansare |
| R-12 | Apel/întrerupere audio focus | segment pierdut | medie | pauză automată la `AUDIOFOCUS_LOSS`; notificare; reluare manuală | emulator ✅; **apel real pending** |
| R-13 | Crash în timpul înregistrării | ultimul segment pierdut | medie | ADTS, segmente 10 min, `.part` + recuperare la pornire | ✅ force-stop și reboot pe telefon |
| R-14 | Spațiu insuficient | corupere fișier | medie | rezervă 200 MB / 2× segment, verificare la 30 s și la segment, oprire controlată, fără ștergere | logică ✅; disc plin real pending |
| R-15 | Microfon ocupat de altă aplicație | start eșuat | medie | `AudioRecord` nu pornește → `MICROPHONE_BUSY`, mesaj clar | ⚠️ Android a preemptat cealaltă aplicație; eroarea nu a fost reprodusă |
| R-16 | Emulatorul nu reflectă microfonul real | validare falsă | ridicată | teste reale obligatorii, emulator doar UI/DB; checklist separat | ✅ **parțial** — microfon real testat, calitatea auditivă pending |
| R-17 | Format ADTS incompatibil cu playerul Windows | audio neredabil | medie | remux lossless M4A; payload comparat byte-identical; Windows Media Foundation | ✅ telefon + Windows |
| R-18 | Înregistrări 2–3 h | memorie/spațiu/segmentare | medie | segmentare, stream pe disc, wake lock, teste lungi | ⚠️ **31 min** ✅; 2–3 h pending |

## 3. Server / ZimaOS

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-20 | ZimaOS Docker version/compose diferit | instalare eșuată | medie | compose minimal, documentație, test pe server | `docker compose config` + up |
| R-21 | PostgreSQL volumes nu persistă | pierdere date | scăzută | volume numite, backup, test restart | restart + date |
| R-22 | TLS self-signed/pinning | pairing eșuat | medie | CA internă Caddy; pin pe **SPKI CA** (leaf-ul se rotește la ~12 h); fingerprint în QR; Android implementat (hex, testat local); Windows în Faza 4 | `scripts/spki_pin.py`, test handshake |
| R-23 | Upload mare întrerupt | fișier incomplet | medie | chunk 8 MiB, offset, checksum, reluare | ✅ test E2E cu întrerupere + retry |
| R-24 | Conflict de metadata | duplicate/pierdere | medie | rev + copie conflict, fără LWW | ✅ teste `SyncEngineTest` + server |
| R-25 | Backup neverificat | restaurare eșuată | medie | restore drill obligatoriu în Faza 8 | backup/restore |
| R-26 | Expunere accidentală în LAN/internet | date private accesibile | scăzută | fără port-forwarding, auth, TLS, firewall | audit rețea |
| R-27 | Rate limit/DoS | server indisponibil | medie | limite, timeouts, reverse proxy | teste load |
| R-28 | Admin cu bearer token din mediu (fără dashboard/Argon2id) | compromitere admin dacă tokenul scapă | medie | token lung, doar în `.env`, comparație constantă, fără UI public; dashboard cu sesiune în faza următoare | review securitate |
| R-29 | Cod Faza 3 netestat pe PostgreSQL/ZimaOS | diferențe de provider/deployment | medie | migrare + smoke test pe ZimaOS înainte de acceptare | deployment real |

## 4. Windows

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-30 | WinUI 3 layout/DPR | UI inutilizabil | medie | teste 100/125/150%, layout flexibil | manual |
| R-31 | Media Foundation nu redă unele fișiere | player eșuat | medie | M4A standard, validare codec, fallback documentat | fișiere reale |
| R-32 | SQLite locking | UI blocat/corupere | medie | un singur writer, tranzacții scurte, WAL | teste concurente |
| R-33 | DPAPI și migrare profil | token pierdut | scăzută | re-pairing, mesaj clar | test |
| R-34 | MSIX packaging | instalare eșuată | medie | build unpackaged mai întâi, apoi MSIX | build |
| R-35 | Căi lungi Windows | fișiere inaccesibile | scăzută | căi scurte sub `%LOCALAPPDATA%`, long path awareness | test |

## 5. AI local

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-40 | 6 GB VRAM insuficienți pentru 7B | OOM/lent | ridicată | profil Eficient, GPU layers, offload CPU, un model odată | benchmark |
| R-41 | CUDA incompatibil | engine nu pornește | medie | build CPU fallback, verificare runtime | test |
| R-42 | Calitate ASR română slabă | transcript greșit | medie | modele mai mari, benchmark, corectare manuală | WER manual |
| R-43 | Halucinații LLM | materiale false | ridicată | grounding, schema, citări, „De verificat” | review eșantioane |
| R-44 | Job întrerupt | progres pierdut | medie | coadă persistentă, reluare segment | test restart |
| R-45 | Model corupt/lipsă | job eșuat | medie | hash, mesaj, reinstalare | test |
| R-46 | Diarizare nesigură | atribuiri greșite | medie | opțional, etichete neutre | evaluare |
| R-47 | Timp de procesare mare | frustrare | medie | progres, anulare, segmentare, profiluri | benchmark |
| R-48 | Licență model neclară | problemă legală | scăzută | allowlist, verificare la instalare | audit |

## 6. Produs și UX

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-50 | Prea multe câmpuri înainte de înregistrare | utilizator ocolește aplicația | medie | materie implicită, un tap | test UX |
| R-51 | Funcții marcate „active” fără implementare | încredere pierdută | medie | stări „neconfigurat” explicite | review UI |
| R-52 | Confuzie sursă vs AI | materiale false percepute ca reale | ridicată | marcaje vizuale obligatorii | review conținut |
| R-53 | PDF aglomerat/ilizibil | material nefolosit | medie | șabloane, preview, teste vizuale | review PDF |
| R-54 | Localizare/diacritice | text incorect | medie | fonturi OFL, teste `ă â î ș ț` | teste |

## 7. Securitate și confidențialitate

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-60 | Token furat | acces la date | medie | Keystore/DPAPI, revocare, rotație | audit |
| R-61 | Loguri cu conținut | scurgere | medie | logging structurat fără text, review | grep logs |
| R-62 | Path traversal | acces fișiere server | scăzută | stocare după hash, validare | teste |
| R-63 | Server compromis (fără E2EE) | citire totală | medie | declarat explicit, backup, hardening, VPN | threat review |
| R-64 | Dependență compromisă | execuție/date | scăzută | lockfiles, audit, licențe | `dotnet list package --vulnerable` |
| R-65 | Telemetrie accidentală | încălcare privacy | scăzută | fără SDK-uri cloud, review dependențe | audit rețea |

## 8. Plan și proces

| ID | Risc | Impact | Prob. | Mitigare | Verificare |
|---|---|---|---|---|---|
| R-70 | Faze suprapuse | cod instabil | medie | o fază pe rând, gate de acceptare | tracker |
| R-71 | Mock-uri ajung în producție | funcții false | medie | teste reale, marcare clară | review |
| R-72 | Documentație divergentă | implementare greșită | medie | contracte + docs actualizate în aceeași fază | review |
| R-73 | Lipsa hardware real | teste amânate | ridicată | checklist manual, raport transparent | Faza 8 |
| R-74 | Timp estimat greșit | întârzieri | medie | MVP incremental, fără promisiuni de date | tracker |

## 9. Riscuri acceptate explicit în v1

1. Serverul este trusted; **nu** există E2EE.
2. Nu există multi-user sau roluri complexe.
3. Nu există aplicație iOS/web.
4. Nu există garanție de calitate ASR/LLM până la benchmark.
5. Nu există diarizare obligatorie.
6. Nu există cloud backup automat; backup-ul este local/VPN.

Aceste riscuri sunt comunicate în UI/documentație și pot fi revizuite la fiecare fază.
