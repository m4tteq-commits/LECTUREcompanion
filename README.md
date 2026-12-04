# Lecture Companion AI — pachet de implementare pe faze

Acest pachet este destinat unui agent AI de coding care va construi aplicația nativă pentru **Xiaomi 14 (Android)** și **Windows 11**, cu procesare AI locală și sincronizare prin serverul personal **ZimaOS**.

## Cum folosești pachetul

**Nu trimite toate fazele agentului deodată.** Deschide repository-ul/proiectul în agentul de coding și lucrează astfel:

1. Extrage arhiva ZIP într-un folder de lucru.
2. Deschide acel folder ca workspace în agentul de coding.
3. Trimite agentului mesajul de pornire de mai jos.
4. Agentul trebuie să execute doar faza cerută, să ruleze verificările disponibile și să se oprească.
5. După ce verifici raportul și rezultatul, trimite promptul fazei următoare.
6. Păstrează același repository/workspace pe tot parcursul proiectului. Nu crea câte un proiect separat pentru fiecare fază.

## Mesajul inițial pe care îl trimiți agentului

Copiază și trimite exact acest mesaj:

> Citește integral `README.md`, `MASTER_SPEC.md` și `EXECUTION_RULES.md`. Apoi citește `prompts/PHASE_00_ARCHITECTURE.md` și execută exclusiv Faza 0. Nu începe Faza 1 sau alte faze. Lucrează în repository-ul deschis, păstrează toate deciziile și documentele în proiect, verifică mediul disponibil și raportează ce ai putut valida efectiv. La final oprește-te și așteaptă instrucțiunea mea pentru faza următoare.

## Ordinea fazelor

| Fază | Fișier prompt | Rezultat principal |
|---|---|---|
| 0 | `prompts/PHASE_00_ARCHITECTURE.md` | Audit, arhitectură, decizii tehnice și plan executabil |
| 1 | `prompts/PHASE_01_FOUNDATION.md` | Monorepo, contracte comune, baze de date, shell-uri native și build-uri de bază |
| 2 | `prompts/PHASE_02_ANDROID_CAPTURE.md` | Înregistrare audio robustă, notițe și bookmarks pe Xiaomi 14 |
| 3 | `prompts/PHASE_03_ZIMA_SYNC.md` | Server ZimaOS, asociere dispozitive și sincronizare sigură |
| 4 | `prompts/PHASE_04_WINDOWS_WORKSPACE.md` | Biblioteca Windows, player, import și integrarea sincronizării |
| 5 | `prompts/PHASE_05_LOCAL_AI.md` | ASR local, transcriere, sumarizare și lecții generate local |
| 6 | `prompts/PHASE_06_STUDY_STUDIO_PDF.md` | Editor de lecții, flashcards, quiz-uri și PDF-uri profesionale |
| 7 | `prompts/PHASE_07_RAG_VOICE.md` | Căutare semantică, chat cu surse și asistent vocal local |
| 8 | `prompts/PHASE_08_HARDENING_RELEASE.md` | Securitate, teste end-to-end, backup, optimizare și instalatoare |

## Ce îi spui agentului la fiecare fază

Înainte de fiecare fază, trimite mesajul de mai jos, înlocuind numărul și numele fișierului:

> Continuăm în același repository. Citește din nou `EXECUTION_RULES.md` și `MASTER_SPEC.md`, apoi citește `prompts/PHASE_XX_....md`. Execută exclusiv această fază, verifică implementarea și actualizează documentația și `PHASE_TRACKER.md`. Nu începe faza următoare. La final prezintă livrabilele, fișierele modificate, comenzile de build/test executate, rezultatele reale, limitările și pașii manuali pe care trebuie să îi fac eu. Oprește-te și așteaptă următoarea instrucțiune.

Prompturile individuale sunt deja scrise complet, iar `MESAJE_DE_TRIMIS.md` conține instrucțiunea exactă de trimis pentru fiecare fază. Agentul trebuie să poată accesa fișierele din workspace.

## Regula importantă: fază închisă înainte de următoarea

Nu trece la faza următoare doar pentru că agentul spune că a terminat. Verifică:

- aplicația/proiectul chiar compilează acolo unde mediul permite;
- testele au fost executate, iar rezultatele sunt raportate;
- funcțiile sunt implementate, nu butoane demonstrative sau mock-uri;
- nu există date sau funcții trimise către cloud;
- documentația și `PHASE_TRACKER.md` reflectă realitatea.

Dacă o fază nu trece criteriile, trimite agentului un prompt de corectare înainte să continui:

> Nu trece la faza următoare. Rezolvă problemele identificate în ultima verificare, fără să elimini funcționalități existente. Rulează din nou testele relevante și actualizează raportul. Oprește-te după remediere.

## Context hardware și infrastructură

- Telefon: Xiaomi 14, Android/HyperOS.
- Laptop: ASUS TUF Gaming A15 FA506IV, Ryzen 7 4800H, RTX 2060 6 GB VRAM, aproximativ 16 GB RAM, Windows 11.
- Server: ZimaOS, adresă LAN inițială `192.168.1.134`.
- Adresa și portul serverului trebuie să fie configurabile din aplicații; IP-ul nu trebuie hardcodat.
- AI-ul principal rulează pe laptop. Serverul ZimaOS este pentru sincronizare și stocare, nu este presupus a avea GPU sau capacitate de inferență.
- Funcțiile principale trebuie să poată rula offline, iar înregistrările să rămână pe telefon până la restabilirea sincronizării.

## Pachetul conține

- `MASTER_SPEC.md` — specificația integrală a produsului.
- `EXECUTION_RULES.md` — reguli comune obligatorii pentru toate fazele.
- `PHASE_TRACKER.md` — jurnal de progres și criterii de ieșire.
- `MESAJE_DE_TRIMIS.md` — mesajele gata de copiat pentru fiecare fază.
- `prompts/` — prompturi detaliate, câte unul pentru fiecare fază.
- `templates/` — șabloane pentru raportul de fază și predarea contextului.

**Recomandare:** păstrează arhiva ZIP ca plan de lucru, iar repository-ul în care agentul scrie codul separat, într-un folder stabil. Fă commit Git după fiecare fază acceptată.

---

## Stadiu proiect — Faza 7 implementată și testată; acceptare pending

Faza 1 (fundația repository-ului și a aplicațiilor native) este implementată, construită și **acceptată la 24 noiembrie 2026**. Faza 2 (captură audio Android) este **acceptată** cu riscuri reziduale T4/T5/T9. Faza 3 (server self-hosted + sincronizare) este **implementată, deployment-uită pe ZimaOS și testată pe hardware real**. Faza 4 (workspace Windows) este **implementată, construită și verificată pe Windows 11**: bibliotecă, materii/semestre, import validat, player cu marcaje și notițe pe timeline, atașamente locale, căutare FTS5, sincronizare reală cu ZimaOS. Faza 5 (AI local) este **implementată, construită și testată pe Windows 11**: engine ASP.NET Core separat pe loopback, ASR Whisper.net, coadă persistentă, generare de lecții cu Qwen2.5 și LLamaSharp, model manager cu hash/licență/descărcare confirmată, UI de transcriere și lecție. Toate inferențele rulează local; nu există cloud, API extern sau telemetrie de conținut. **Faza 6 (studio & PDF)** este implementată, construită și testată: flashcards și quiz-uri generate local din lecție, repetare programată, notare tolerantă la formulări, progres, plus export PDF offline cu trei șabloane, cuprins cu numere reale de pagină, diacritice românești și istoric. **Faza 7 (RAG & voce)** este implementată, construită și testată: index hibrid FTS5 + embeddings lexicale locale, chat cu citări și refuz explicit, conversații multiple, comenzi contextuale cu confirmare și asistent vocal push-to-talk cu Whisper, Qwen2.5 și Piper opțional; indexul și conversațiile rămân în SQLite, iar engine-ul rămâne pe loopback. Detalii: [`reports/PHASE_05_REPORT.md`](reports/PHASE_05_REPORT.md), [`reports/PHASE_06_REPORT.md`](reports/PHASE_06_REPORT.md), [`reports/PHASE_07_REPORT.md`](reports/PHASE_07_REPORT.md), [`docs/RAG_AND_SEARCH.md`](docs/RAG_AND_SEARCH.md), [`docs/VOICE_ASSISTANT.md`](docs/VOICE_ASSISTANT.md), [`docs/STUDY_STUDIO.md`](docs/STUDY_STUDIO.md), [`docs/PDF_EXPORT.md`](docs/PDF_EXPORT.md), [`docs/LOCAL_AI_ENGINE.md`](docs/LOCAL_AI_ENGINE.md) și [`docs/AI_MODELS.md`](docs/AI_MODELS.md).

### Ce există acum

| Componentă | Stare |
|---|---|
| `android/` | AGP 9.3.1, Gradle 9.5.0, built-in Kotlin 2.4.21, KSP 2.3.12; 4 module; captură audio reală, foreground service, notițe/bookmarks, bibliotecă offline, **Room v3 cu sync outbox/conflicte/blob uploads**, ecran sync și coș |
| `windows/` | .NET 10 + WinUI 3 + Windows App SDK 2.7; bibliotecă, materii/semestre, import validat, player cu timeline, notițe/marcaje, atașamente locale, FTS5, sync ZimaOS real; **engine AI local separat (ASR/LLM), transcriere editabilă, lecție structurată, model manager**; **Studiu (flashcards, quiz, repetare, progres) și export PDF offline cu 3 șabloane**; **RAG local (FTS5 + embeddings), chat cu citări, asistent vocal push-to-talk, comenzi contextuale**; EF Core SQLite + migrare Faza 7 |
| `server/` | ASP.NET Core 10; health/ready/version, pairing/scoped tokens, sync feed/push, blob resume+checksum, admin bearer; PostgreSQL 18 + migrare Phase 3; Compose izolat + Caddy; stack ZimaOS Phase 3 verificat |
| `shared/` | OpenAPI 3.1 + JSON Schema 2020-12 + exemple validate |
| `scripts/` | validatoare contracte/compose/TLS, `spki_pin.py`, helper build Android |

### Comenzi rapide

```powershell
cd android; .\gradlew.bat :app:assembleDebug; .\gradlew.bat testDebugUnitTest
cd ..\windows; dotnet build LectureCompanion.slnx; dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
cd ..\server; dotnet build LectureCompanion.Server.slnx
cd ..; py scripts\validate_contracts.py
```

Pentru teste instrumentate: `$env:ANDROID_SERIAL = "emulator-5554"; .\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon`.

Detalii: [`docs/BUILD_AND_TEST.md`](docs/BUILD_AND_TEST.md) și [`docs/DEVELOPER_SETUP.md`](docs/DEVELOPER_SETUP.md).

### Documentație

- [`docs/ENVIRONMENT_AUDIT.md`](docs/ENVIRONMENT_AUDIT.md) — ce există efectiv în mediul de dezvoltare și ce lipsește.
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — arhitectura componentelor, fluxuri Mermaid, offline-first.
- [`docs/TECH_STACK.md`](docs/TECH_STACK.md) — versiuni, licențe, alternative, politici de dependențe.
- [`docs/DEPENDENCIES.md`](docs/DEPENDENCIES.md) — inventar de dependențe și licențe.
- [`docs/DATA_MODEL.md`](docs/DATA_MODEL.md) — entități, relații, IDs, revizii, ștergere/recuperare.
- [`docs/API_CONTRACT.md`](docs/API_CONTRACT.md) — contract API v1.
- [`docs/SYNC_PROTOCOL.md`](docs/SYNC_PROTOCOL.md) — protocolul real de sync, conflicte, blob-uri, offline.
- [`docs/SETUP_ZIMAOS.md`](docs/SETUP_ZIMAOS.md) — quickstart Faza 3 pe ZimaOS.
- [`docs/SECURITY.md`](docs/SECURITY.md) — securitatea operațională Faza 3 (pinning, admin, limitări).
- [`docs/AI_DESIGN.md`](docs/AI_DESIGN.md) — ASR/LLM/TTS/VAD/RAG local, profiluri hardware.
- [`docs/LOCAL_AI_ENGINE.md`](docs/LOCAL_AI_ENGINE.md) — engine-ul AI local: securitate, API, coadă, ASR, grounding, profiluri.
- [`docs/AI_MODELS.md`](docs/AI_MODELS.md) — modele, licențe, dimensiuni, hash-uri și benchmark-uri măsurate.
- [`docs/SECURITY_DESIGN.md`](docs/SECURITY_DESIGN.md) — threat model, token-uri, TLS, backup, decizia E2EE.
- [`docs/IMPLEMENTATION_PLAN.md`](docs/IMPLEMENTATION_PLAN.md) — plan concret pentru fazele 1–8.
- [`docs/ANDROID_RECORDING.md`](docs/ANDROID_RECORDING.md) — implementarea ADTS/M4A, recuperare, foreground service, limitări.
- [`docs/WINDOWS_APP.md`](docs/WINDOWS_APP.md) — aplicația Windows: ecrane, import, player, sincronizare, teste, limitări.
- [`docs/XIAOMI14_HYPEROS_CHECKLIST.md`](docs/XIAOMI14_HYPEROS_CHECKLIST.md) — pași manuali și teste obligatorii pe telefon.
- [`docs/ZIMAOS_DEPLOYMENT.md`](docs/ZIMAOS_DEPLOYMENT.md) — adresă stabilă, porturi, izolare, VPN, backup.
- [`docs/DEVELOPER_SETUP.md`](docs/DEVELOPER_SETUP.md) — instalare, build, probleme cunoscute.
- [`docs/BUILD_AND_TEST.md`](docs/BUILD_AND_TEST.md) — rezultatele reale ale build-urilor și testelor.
- [`docs/RAG_AND_SEARCH.md`](docs/RAG_AND_SEARCH.md) — indexul local, căutarea hibridă, citările și limitele embedding-ului lexical.
- [`docs/VOICE_ASSISTANT.md`](docs/VOICE_ASSISTANT.md) — push-to-talk, hands-free, Piper, erori și confidențialitate.
- [`docs/LOCAL_NETWORK_AI.md`](docs/LOCAL_NETWORK_AI.md) — de ce engine-ul AI rămâne loopback-only.
- [`docs/RISK_REGISTER.md`](docs/RISK_REGISTER.md) — riscuri, impact, mitigare.
- [`docs/adr/`](docs/adr/README.md) — 16 ADR-uri aprobate.
- [`reports/PHASE_03_REPORT.md`](reports/PHASE_03_REPORT.md) — raportul Fazei 3 (local, SQLite + emulator).
- [`reports/PHASE_04_REPORT.md`](reports/PHASE_04_REPORT.md) — raportul Fazei 4 (Windows, sync real ZimaOS).
- [`reports/PHASE_05_REPORT.md`](reports/PHASE_05_REPORT.md) — raportul Fazei 5 (AI local, modele, benchmark-uri).
- [`reports/PHASE_07_REPORT.md`](reports/PHASE_07_REPORT.md) — raportul Fazei 7 (RAG, chat, voce, benchmark-uri, limitări).
- [`reports/PHASE_02_REPORT.md`](reports/PHASE_02_REPORT.md) — raportul Fazei 2.
- [`reports/PHASE_02_REVIEW.md`](reports/PHASE_02_REVIEW.md) — verificarea tehnică (acceptare pending).
- [`reports/PHASE_02_HANDOFF.md`](reports/PHASE_02_HANDOFF.md) — context pentru Faza 3.
- [`reports/PHASE_01_REPORT.md`](reports/PHASE_01_REPORT.md) — raportul Fazei 1.
- [`reports/PHASE_01_REVIEW.md`](reports/PHASE_01_REVIEW.md) — review-ul Fazei 1.
- [`reports/PHASE_01_HANDOFF.md`](reports/PHASE_01_HANDOFF.md) — context pentru Faza 2.

**Stare mediu:** .NET SDK 10.0.404, JDK 17, Android SDK 37.1 și emulatorul sunt pregătite. `PATH` a fost curățat; comenzile Gradle au rulat cu `--no-daemon` și `PATH` sanitizat. Docker Desktop local nu este instalat; comenzile Docker au rulat pe ZimaOS. ZimaOS (`192.168.1.134`) are Docker 27.5.1 + Compose 2.32.4, iar stack-ul Fazei 3 rulează API 0.3.0 pe PostgreSQL 18. Caddy ascultă pe `18443`; pin-ul de pairing este acum pe certificatul **intermediate** (`98806733…2c82` după rotația CA din 24 nov. 2026).

**Pentru acceptarea Fazei 7:** revizuirea ta. Windows 11 construiește cu 0 erori, cele **94** teste xUnit trec, iar benchmark-ul local arată rebuild index 3,9 s și căutare mediană 24,0 ms pe 450 fragmente; chat-ul Qwen2.5 3B pe CPU a răspuns în 14,2 s (2,8 s încărcare + 9,9 s generare, 2 498 MiB RAM). Motorul real pornește, răspunde la `/v1/health` și se oprește prin `/v1/shutdown` în test. Vocea a fost validată cu implementări false pentru microfon/TTS (asset-urile Piper și VAD lipsesc), iar limitările sunt documentate. Dovezile sunt în [`reports/PHASE_07_REPORT.md`](reports/PHASE_07_REPORT.md) și [`reports/phase7/`](reports/phase7/). Faza 8 nu începe până la acceptarea explicită.
