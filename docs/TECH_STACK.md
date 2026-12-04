# Tech stack — alegeri, versiuni și licențe

> **Statut:** propunere pentru Faza 0. Versiunile marcate „publicată” au fost verificate în metadata publică, nu prin build.
> **Politică:** versiuni exacte, fixate în version catalogs / lockfiles. Fără `latest` în producție.

## 1. Principii de selecție

1. Tehnologie **nativă** acolo unde fiabilitatea contează (Android, Windows).
2. Dependențe mature, active, cu licențe permise și mentenanță previzibilă.
3. Fără servicii cloud, fără SDK-uri de telemetrie, fără „AI as a service”.
4. Fiecare alegere are o alternativă documentată și un motiv de respingere.
5. Compatibilitatea se demonstrează prin build/test, nu prin presupuneri.

## 2. Toolchain local

| Unealtă | Versiune țintă | Stare în mediu | Notă |
|---|---|---|---|
| Git | 2.56.x | ✅ instalat | repo-ul nu este încă inițializat |
| JDK (build Android) | **17** (Temurin) | ✅ instalat | AGP 9.3.1 cere minim JDK 17 |
| Gradle | **9.5.0** | ✅ în cache | AGP 9.3.1 cere minim 9.5.0; KGP 2.4.21 suportă până la 9.7.0 |
| Android SDK Platform | **37** (compileSdk) | ✅ instalat | API 37 este SDK de bază, nu preview; cerut de Compose 1.12+ |
| Android Build Tools | **36.0.0** | ✅ instalat | cerință AGP 9.3.1 |
| Android Emulator | 37.3.10 | ✅ instalat | AVD API 37, WHPX funcțional |
| .NET SDK | **10.0.1xx (LTS)** | ❌ lipsește | runtime 10.0.10 există; SDK trebuie instalat |
| Windows SDK | 10.0.26100 | ✅ instalat | pentru WinUI 3 |
| MSBuild | 18.12.3 | ✅ instalat (VS Build Tools 2026) | util ca fallback |
| Docker + Compose | Docker Engine 2x + Compose v2 | ❌ lipsește | necesar pentru validare locală server |
| Python | 3.14.7 | ✅ instalat | doar pentru validări/scripturi, nu runtime de produs |

**Decizie:** proiectul Android fixează JDK 17, chiar dacă Android Studio folosește JBR 25. Build-ul trebuie să fie reproductibil pe orice mașină cu JDK 17.

## 3. Android

| Componentă | Alegere | Versiune candidată | Licență | Alternativă respinsă / motiv |
|---|---|---|---|---|
| Limbaj | Kotlin | **2.4.21** | Apache-2.0 | Java pur — prea verbose, fără coroutine/Compose idiomatic |
| Integrare Kotlin | **Built-in Kotlin AGP** | AGP 9.3.1 | Apache-2.0 | pluginul separat `kotlin-android` — legacy, eliminat în AGP 10 |
| Build | Android Gradle Plugin | **9.3.1** | Apache-2.0 | 9.5.2 — în afara intervalului AGP suportat de KGP 2.4.21 |
| Build tool | Gradle | **9.5.0** | Apache-2.0 | 9.6.0 — cerut de AGP 9.5, nu de combinația aleasă |
| UI | Jetpack Compose (BOM) | **2026.11.01** | Apache-2.0 | XML Views — mai lent de dezvoltat, fără avantaj aici |
| Design | Material 3 | din BOM | Apache-2.0 | — |
| Arhitectură | MVVM + Clean | — | — | MVP fără straturi — greu de testat |
| Persistență | Room | **2.8.5** | Apache-2.0 | SQLDelight — bun, dar Room are integrare WorkManager/KSP |
| Procesare simboluri | KSP | **2.3.12** | Apache-2.0 | KAPT — incompatibil cu built-in Kotlin; KSP 2.3.14 nu e necesar |
| Fundal | WorkManager | **2.12.0** | Apache-2.0 | serviciu custom — mai fragil la doze |
| Navigare | navigation-compose | **2.10.2** | Apache-2.0 | navigare manuală — greu de testat |
| Preferințe | SharedPreferences (fără secrete) | API 34 | — | DataStore 1.3.0 — amânat până când apare nevoia de Flow; tokenurile nu stau aici |
| Media | Media3 | **1.11.1** | Apache-2.0 | player custom — risc mare |
| Securitate | Android Keystore + AES-GCM | API 34 | — | `security-crypto` — suport limitat/deprecated; se folosește Keystore direct |
| Teste | JUnit 4 + Compose UI/Espresso (instrumentate) | 4.13.2 / BOM / 3.7.0 | Apache-2.0 | Robolectric — amânat; testele DB sunt acoperite de schema exportată |
| minSdk | **34** (Android 14) | — | — | 31 ar lărgi compatibilitatea, dar targetul este Xiaomi 14 |
| targetSdk | **36** (Android 16) | — | — | 37 se adoptă după test pe HyperOS |
| compileSdk | **37.1** (minor 1) | — | — | Compose 1.13 (BOM 2026.11.01) cere 37.1; platforma a fost instalată |

**Compatibilitate verificată în surse oficiale:**

| Pereche | Interval oficial | Sursă |
|---|---|---|
| KGP 2.4.21 → Gradle | 7.6.3–9.7.0 | tabelul JetBrains de compatibilitate |
| KGP 2.4.21 → AGP | 8.5.2–9.3.1 | tabelul JetBrains de compatibilitate |
| AGP 9.3.1 → Gradle | minim 9.5.0 | notele AGP 9.3 |
| AGP 9.3.1 → JDK | minim 17 | notele AGP 9.3 |
| AGP 9.3.1 → compileSdk | maxim 37 | notele AGP 9.3 |
| Compose 1.12+ → AGP/compileSdk | AGP 9 / compileSdk 37 | documentația Compose compiler |

**Decizie:** combinația **AGP 9.3.1 + Gradle 9.5.0 + KGP 2.4.21 + KSP 2.3.12** este aleasă pentru că este integral în intervalele oficiale. AGP 9.5.2 + KGP 2.4.21 **nu** este în intervalul declarat de JetBrains și nu se folosește. Detalii în `docs/adr/ADR-0002-android-stack.md`.

**Verificat în Faza 1 (build real):**

- `gradlew --version` → Gradle 9.5.0, JVM 17.0.20.1;
- `:app:assembleDebug` → `BUILD SUCCESSFUL`, APK generat;
- `testDebugUnitTest` → 16 teste, 0 eșecuri;
- `compileSdk 37.1` a fost necesar pentru Compose 1.13; platforma a fost instalată cu `sdkmanager`.

Notă de mediu: `PATH`-ul stației conținea ghilimele literale, care rupeau worker-ul de test (`java.library.path`). **Rezolvat permanent la 24 noiembrie 2026**; `gradlew.bat` rulează direct. `scripts/android.ps1` rămâne ca rezervă. Detalii în [DEVELOPER_SETUP.md](DEVELOPER_SETUP.md).

## 4. Windows

| Componentă | Alegere | Versiune candidată | Licență | Alternativă respinsă / motiv |
|---|---|---|---|---|
| Runtime | **.NET 10 LTS** | SDK **10.0.404** | MIT | .NET 11 (STS, fără avantaj aici); .NET 9 (EOL din 10 nov. 2026) |
| UI | **WinUI 3** / Windows App SDK | **2.7.0** | MIT | WPF — matur, dar nu respectă cerința WinUI 3; Avalonia — cross-platform, nu nativ |
| MVVM | CommunityToolkit.Mvvm | **8.4.2** | MIT | MVVM manual — boilerplate |
| DI/Host | Microsoft.Extensions.Hosting | 10.0.x | MIT | container manual |
| DB | EF Core + SQLite | **10.0.15** | MIT | Dapper + SQL manual — mai mult cod, mai puțin sigur |
| SQLite | Microsoft.Data.Sqlite | **10.0.15** | MIT | System.Data.SQLite — mai vechi |
| Logging | Serilog.AspNetCore | 11.0.0 | Apache-2.0 | logging custom — rotație și structurare slabe |
| PDF | QuestPDF | **2026.9.2** | **Community License** (nu OSI) | PDFsharp 6.5.0 (MIT) — layout mai sărac |
| Teste | xUnit v3 | **4.0.3** | Apache-2.0 | NUnit — bun, dar xUnit e standardul echipei |
| Assertions | built-in xUnit | — | — | FluentAssertions 8+ — licență comercială |
| Packaging | MSIX single-project | Windows App SDK 2.7 | MIT | installer custom — întreținere mare |

**Notă QuestPDF:** versiunea oficială **Community License 3.0** (6 iulie 2026) este gratuită pentru persoane fizice, proiecte comerciale sub **1.000.000 USD venit brut anual**, instituții academice non-profit, organizații caritabile și proiecte open-source eligibile. Permite utilizare comercială și redistribuire **doar ca componentă compilată** a aplicației; nu este OSI și nu permite redistribuirea codului sursă QuestPDF. Entitățile din sectorul public și companiile listate public nu sunt eligibile. Dacă eligibilitatea se pierde, există 90 de zile pentru achiziția unei licențe sau oprirea utilizării. Pentru acest proiect personal este potrivită, dar utilizatorul trebuie să confirme explicit; altfel se folosește PDFsharp 6.5.0 (MIT). Sursă: <https://questpdf.com/license/community.html>.

**Instalare .NET 10 (când utilizatorul aprobă):**

```powershell
winget install --id Microsoft.DotNet.SDK.10 --exact --accept-source-agreements
dotnet --list-sdks    # trebuie să afișeze 10.0.404 sau o versiune 10.0.x mai nouă
```

Alternativă oficială fără winget: `dotnet-install.ps1` de la `https://dot.net/v1/dotnet-install.ps1` cu `-Channel 10.0`. Nu se instalează .NET 11: este STS și nu oferă avantaj pentru proiect. .NET 10 LTS este suportat până la **14 noiembrie 2028** conform politicii Microsoft.

**Fonturi PDF:** Noto Sans / Noto Serif (SIL OFL 1.1), incluse în aplicație, suport complet pentru `ă â î ș ț`.

## 5. Server ZimaOS

| Componentă | Alegere | Versiune candidată | Licență | Alternativă respinsă / motiv |
|---|---|---|---|---|
| Runtime | ASP.NET Core | **10.0 (LTS)** | MIT | FastAPI — al doilea limbaj, fără partajare de tipuri; Ktor — ecosistem mai mic |
| API | Minimal API + OpenAPI | 10.0 | MIT | MVC complet — overhead inutil |
| ORM | EF Core | **10.0.15** | MIT | Dapper — control mai bun, dar migrări mai slabe |
| DB | PostgreSQL | **18** (imagine pinned) | PostgreSQL License | SQLite pe server — backup/concurrency mai slab; MySQL — fără avantaj |
| Driver | Npgsql EF Core | **10.0.4** | PostgreSQL License | — |
| TLS | Caddy 2 (profil opțional) | 2.x | Apache-2.0 | nginx — configurație mai complexă; self-signed direct — fără rotație |
| Container | Docker Compose v2 | — | Apache-2.0 | Kubernetes — nejustificat |
| Admin | pagini server-rendered minimale | — | — | SPA separat — suprafață inutilă |
| Backup | restic + copie offline age | restic 0.20.0 / age 1.3+ | BSD-2 / BSD-3 | `pg_dump` simplu — fără criptare/retention |
| Rețea | LAN + VPN (WireGuard/Tailscale) | — | — | ZimaOS Remote Access relay — respins (trafic prin terț) |
| Adresă | DHCP reservation + IP static opțional | `192.168.1.134` rezervat | — | IP hardcodat — interzis |

**De confirmat:** versiunea exactă a imaginii PostgreSQL, arhitectura CPU (amd64/arm64), resursele libere și containerele existente pe ZimaOS. Se fixează prin tag + digest, nu `latest`, după verificarea de pe server. Detalii: `docs/ZIMAOS_DEPLOYMENT.md`.

## 6. Local AI Engine

| Componentă | Alegere | Versiune candidată | Licență | Alternativă respinsă / motiv |
|---|---|---|---|---|
| Host | .NET 10 console/hosted service | 10.0 | MIT | Python sidecar — packaging fragil pe Windows |
| ASR | Whisper.net + whisper.cpp | **1.9.1** | MIT | faster-whisper — necesită Python + CTranslate2; bun, dar al doilea runtime |
| ASR fallback | whisper.cpp direct (proces) | — | MIT | — |
| LLM | LLamaSharp + llama.cpp | **0.30.0** | MIT | Ollama — serviciu extern, mai greu de controlat; llama-cpp-python — runtime Python |
| ONNX | Microsoft.ML.OnnxRuntime | **1.32.0** | MIT | — |
| VAD | Silero VAD (ONNX) | model v5+ | MIT | VAD simplu pe energie — mai puțin robust |
| TTS | Piper CLI | 1.5+ | MIT | Windows SAPI — calitate/voci românești slabe; Coqui — licență/mentenanță |
| Voce RO | `ro_RO/mihai/medium` | — | cod MIT, date CC0 | voice cloning — risc etic și juridic |
| Embeddings | bge-m3 (Echilibrat/Calitate), multilingual-e5-small (Eficient) | — | MIT | embeddings OpenAI — interzis cloud |
| Vector search | SQLite + FTS5 + cosine în proces | — | — | FAISS — dependență nativă suplimentară |
| Modele | Whisper, Qwen2.5, Piper | vezi AI_DESIGN | modele separate | nu se includ în repo |

**Notă:** LLamaSharp și Whisper.net au nevoie de binare native (CUDA sau CPU). Compatibilitatea CUDA cu driverul 621.24 / CUDA 13.5 se verifică în Faza 5; fallback CPU este obligatoriu.

## 7. Contracte și standarde

| Element | Standard | Motiv |
|---|---|---|
| API | OpenAPI **3.1** | suportă JSON Schema 2020-12, validare și generare |
| Scheme | JSON Schema 2020-12 | validare independentă de limbaj |
| ID-uri | UUIDv7 (RFC 9562) | sortabile temporal, generabile offline |
| Timestamp | ISO-8601 UTC, milisecunde, `Z` | fără ambiguitate de fus orar |
| Erori | RFC 9457 Problem Details | standard, extensibil |
| Checksum | SHA-256 | integritate fișiere |
| Auth | Bearer token opac + pairing | simplu, revocabil, fără JWT complicat |
| TLS | 1.2+ (țintă 1.3) | confidențialitate în LAN |
| Semver | MAJOR.MINOR.PATCH | versionare API și scheme |
| Compatibilitate | `/api/v1`, `X-Protocol-Version` | schimbări breaking doar în v2 |

## 8. Licențe — regulă de acceptare

**Permise fără discuție:** MIT, Apache-2.0, BSD-2/3, ISC, PostgreSQL, OFL-1.1, CC0, MS-PL.

**Permise cu justificare:** LGPL doar pentru binare separate, cu notice și posibilitate de relink (ex. ffmpeg, dacă va fi nevoie).

**Nepermise:** GPL/AGPL în procesele aplicației, licențe comerciale fără acord, licențe de model care interzic utilizarea personală.

**Excepții documentate:** QuestPDF Community (necesită acordul utilizatorului).

Fiecare dependență nouă trebuie înregistrată în `docs/DEPENDENCIES.md` la faza în care este adăugată, cu versiune, licență și motiv.

## 9. Ce nu folosim

- Firebase, Sentry, Application Insights, Google Analytics, orice telemetrie.
- OpenAI/Anthropic/Azure/Google AI APIs.
- Electron, React Native, Flutter — cerința este aplicații native.
- `latest` în Docker/Compose sau versiuni flotante în Gradle/NuGet.
- Stocarea token-urilor în `localStorage`, `SharedPreferences` în clar sau fișiere necriptate.

## 10. Verificări obligatorii în Faza 1

1. `./gradlew :app:assembleDebug` cu JDK 17, Gradle 9.5.0, AGP 9.3.1, KGP 2.4.21, KSP 2.3.12.
2. `dotnet build windows/LectureCompanion.slnx` după instalarea .NET SDK 10.
3. `dotnet build server/LectureCompanion.Server.slnx`.
4. `docker compose config` (local sau pe ZimaOS).
5. Validare OpenAPI/JSON Schema cu un validator independent.
6. Test că nicio dependență nu conține SDK-uri cloud sau telemetrie.

## 11. Baseline Git

Repository-ul nu era inițializat Git la începutul Fazei 0. Înainte de Faza 1 se creează un baseline cu documentația revizuită:

```powershell
git init -b main
git add README.md PHASE_TRACKER.md MASTER_SPEC.md EXECUTION_RULES.md MESAJE_DE_TRIMIS.md prompts templates docs reports
git commit -m "docs: baseline phase 0 architecture and review"
```

Baseline creat: **`e7c425f`** pe `main`.

Reguli:

- primul commit conține **numai documentație**, fără cod, modele, audio, backup-uri sau `.env`;
- `.gitignore` complet se adaugă în Faza 1, înainte de primul build;
- nu se comit `*.keystore`, `*.pfx`, token-uri, parole, chei private;
- nu se comit modele AI, fișiere audio de curs sau directoare de date;
- fiecare fază acceptată primește un commit propriu.

## 12. Ce poate fi validat fără Docker Desktop local

| Verificare | Fără Docker local | Pe ZimaOS / SSH |
|---|---|---|
| Build Android | da | — |
| Build Windows/server | da, după .NET SDK | — |
| Validare OpenAPI/JSON Schema | da (Python) | — |
| `docker compose config` | nu | **da — rulat 24 nov. 2026** |
| PostgreSQL integration | nu | **da — migrare + readiness 200** |
| Backup/restore | nu | da |
| Pairing/sync real | nu | da |
| ZimaOS resource inventory | nu | da |

**Regulă:** dacă Docker Desktop nu este instalat, validarea serverului se face pe ZimaOS cu acordul utilizatorului; nu se declară „docker compose config trecut” fără output real.
