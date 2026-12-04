# Auditul mediului de dezvoltare — Faza 0

> **Statut:** audit executat pe 24 noiembrie 2026, ora 12:11 (Europe/Bucharest), pe laptopul Windows de dezvoltare.
> **Regulă:** tot ce apare la „Verificat” a fost obținut prin comenzi rulate efectiv. Tot ce apare la „De confirmat” nu a fost dovedit în acest mediu.

## 1. Rezumat executiv

Mediul permite **documentația, build-ul Android și testele JVM/Android pe emulator**, dar **nu permite încă build-ul Windows/.NET, validarea Docker Compose sau testarea pe telefonul real**.

| Componentă | Poate fi construită/testată acum? | Motiv |
|---|---|---|
| Android (Kotlin/Compose) | **Da, probabil** — de confirmat la primul build din Faza 1 | SDK Android, JDK 17, Gradle wrapper și emulator există; distribuția Gradle **9.5.0** este deja în cache |
| Windows (WinUI 3 / .NET) | **Nu** | Nu există .NET SDK instalat; există doar runtime-uri .NET 8/9/10 |
| Server ZimaOS (ASP.NET Core) | **Nu local** | Nu există .NET SDK și nici Docker |
| Docker Compose | **Nu local** | Docker Desktop/CLI lipsește; WSL nu este instalat |
| AI local (engine) | **Nu încă** | Necesită .NET SDK pentru engine; modelele nu sunt descărcate (corect, necesită acord) |
| Telefon Xiaomi 14 real | **Nu** | `adb devices` nu listează niciun dispozitiv |
| Emulator Android | **Da** | AVD `Medium_Phone_API_37.0`, accelerare WHPX disponibilă |

## 2. Hardware și sistem de operare

| Element | Valoare verificată | Sursă |
|---|---|---|
| OS | Windows 11 Home, versiune `10.0.26300` (x64) | `Get-CimInstance Win32_OperatingSystem` |
| RAM totală | `16.556.576.768` bytes ≈ **15,4 GiB** | `Win32_ComputerSystem.TotalPhysicalMemory` |
| RAM liberă la audit | `7.686.612` KiB ≈ **7,3 GiB** | `Win32_OperatingSystem.FreePhysicalMemory` |
| CPU | AMD Ryzen 7 4800H with Radeon Graphics | `Win32_Processor` |
| GPU discret | NVIDIA GeForce RTX 2060, **6.144 MiB VRAM** | `nvidia-smi` |
| Driver GPU | NVIDIA 621.24, CUDA UMD 13.5 | `nvidia-smi` |
| GPU integrat | AMD Radeon(TM) Graphics | `Win32_VideoController` |
| Display-uri virtuale | Parsec Virtual Display Adapter, SudoMaker Virtual Display Adapter | `Win32_VideoController` |
| Disc liber pe `C:` | `311.662.342.144` bytes ≈ **290 GiB** | `Get-PSDrive C` |
| Fus orar | `+02:00`, data `2026-11-24T12:11:12` | `Get-Date -Format o` |

**Observație:** RAM liberă de ~7,3 GiB la momentul auditului este relevantă pentru profilurile AI. Bugetul de memorie trebuie calculat pe memoria liberă reală, nu pe cea totală.

## 3. Toolchain verificat

### 3.1 Prezent

| Instrument | Versiune / locație | Observații |
|---|---|---|
| Git | `2.56.0.windows.4` | `C:\Program Files\Git\cmd\git.exe` |
| JDK | Eclipse Temurin **17.0.20.1** | `JAVA_HOME` este setat; `javac 17.0.20.1` |
| Android Studio | **2026.2.2.10** | `C:\Program Files\Android\Android Studio` |
| JBR inclus în Studio | **OpenJDK 25.0.4** | Poate fi folosit ca JDK pentru Gradle, dar proiectul va fixa JDK 17 |
| Android SDK | `C:\Users\matte\AppData\Local\Android\Sdk` | `ANDROID_HOME` / `ANDROID_SDK_ROOT` **nu sunt setate** |
| Android platforms | `android-34`, `android-35`, `android-36`, `android-37.0` | API 37 este marcat ca SDK de bază, nu preview |
| Android build-tools | `36.0.0` | Cerința AGP 9.5 este tot 36.0.0 |
| Android platform-tools | `adb.exe` prezent | Niciun dispozitiv conectat |
| Android NDK | `28.2.13676358` | Necesar doar dacă apar dependențe native |
| Android Emulator | `37.3.10.0` | Accelerare WHPX instalată și utilizabilă |
| AVD | `Medium_Phone_API_37.0` | Imagine `google_apis_playstore` x86_64, API 37 |
| Gradle (cache wrapper) | `8.11.1`, `9.5.0` | Distribuțiile sunt deja în cache; combinația aleasă folosește **Gradle 9.5.0**, deci nu cere descărcare |
| MSBuild | **18.12.3.55912** | Visual Studio Build Tools 2026 |
| Visual C++ tools | MSVC **14.52.37025** | Prezent |
| Windows SDK | **10.0.26100.0** | Prezent |
| Python | **3.14.7** (managed) | `py` funcțional; `python` din WindowsApps este doar stub |
| pip | `26.2.1` | Pachete: `pytest 9.2.0`, `fastapi`, `onnxruntime 1.32.0`, `numpy`, `huggingface_hub` |
| Node.js | `26.10.0` | npm `11.19.1` |
| winget | `1.29.380` | Permite instalarea SDK-urilor cu acordul utilizatorului |

### 3.2 Lipsă

| Instrument | Stare | Impact |
|---|---|---|
| **.NET SDK** | **Lipsă** (`dotnet --list-sdks` nu returnează nimic) | Blochează build-ul Windows, serverul și engine-ul AI |
| .NET runtimes | 8.0.30, 9.0.12, **10.0.10** (inclusiv WindowsDesktop) | Suficiente pentru rularea unor artefacte, nu pentru compilare |
| Docker / Docker Compose | **Lipsă** | Nu putem valida local `docker compose config` sau integrarea PostgreSQL |
| WSL | **Neinstalat** (`Wsl/Install/REGDB_E_CLASSNOTREG`) | Docker Desktop ar necesita activarea WSL2 |
| Podman | Lipsă | Alternativă neexplorată |
| CMake | Lipsă | Nu blochează proiectul C#; relevant doar dacă se compilează runtime-uri native |
| FFmpeg / ffprobe | Lipsă | Playerul Windows va folosi API-uri native/.NET, nu FFmpeg implicit |
| sqlite3 CLI | Lipsă | Nu e necesar; SQLite este încorporat în aplicații |
| ADB device | Niciunul | Testarea reală pe Xiaomi 14 nu este posibilă acum |

### 3.3 Rețea și acces

| Destinație | Port | Rezultat |
|---|---|---|
| `api.nuget.org` | 443 | accesibil |
| `services.gradle.org` | 443 | accesibil |
| `dl.google.com` | 443 | accesibil |
| `gradle-9.6.0-bin.zip` | 443 | HTTP 200 (distribuția există; nu este necesară pentru combinația aleasă) |

Nu s-a descărcat nicio distribuție Gradle, pachet NuGet, model AI sau imagine Docker în timpul Fazei 0.

## 4. Starea repository-ului

- Directorul de lucru există și conține **doar pachetul de specificații și prompturi**.
- **Nu este repository Git**: `git status` returnează `fatal: not a git repository`.
- Nu există cod de aplicație, contracte, scheme sau configurații de build.
- Nu au fost modificate fișierele existente în afara documentației de fază.

**Recomandare:** inițializarea Git și primul commit se fac la începutul Fazei 1, după crearea `.gitignore`.

## 5. Versiuni candidate verificate ca publicate

Aceste versiuni au fost verificate în metadata publică (Maven Central / Google Maven / NuGet), **nu** prin compilare. Compatibilitatea lor exactă se validează în Faza 1.

| Ecosistem | Pachet | Ultima versiune stabilă observată |
|---|---|---|
| Android | Android Gradle Plugin | `9.3.1` (ales; 9.5.2 există, dar nu e compatibil oficial cu KGP 2.4.21) |
| Android | Kotlin Gradle Plugin | `2.4.21` |
| Android | Compose BOM | `2026.11.01` |
| Android | Room | `2.8.5` |
| Android | WorkManager | `2.12.0` |
| Android | Lifecycle | `2.11.1` |
| Android | Navigation Compose | `2.10.2` |
| Android | DataStore | `1.3.0` |
| Android | Media3 | `1.11.1` |
| Android | core-ktx | `1.19.1` |
| Android | KSP | `2.3.12` (ales; 2.3.14 există, dar nu e necesar) |
| .NET | Microsoft.WindowsAppSDK | `2.7.0` |
| .NET | CommunityToolkit.Mvvm | `8.4.2` |
| .NET | EF Core / Microsoft.Data.Sqlite | `10.0.15` |
| .NET | Npgsql EF Core Provider | `10.0.4` |
| .NET | LLamaSharp | `0.30.0` |
| .NET | Whisper.net | `1.9.1` |
| .NET | ONNX Runtime | `1.32.0` |
| .NET | QuestPDF | `2026.9.2` |
| .NET | xUnit v3 | `4.0.3` |

**Notă:** AGP 9.3.1 declară oficial Gradle minim **9.5.0**, JDK minim **17**, build-tools **36.0.0** și suport maxim **API 37**. KGP 2.4.21 declară oficial Gradle 7.6.3–9.7.0 și AGP 8.5.2–9.3.1. Combinația aleasă este AGP 9.3.1 + Gradle 9.5.0 + KGP 2.4.21 + KSP 2.3.12; AGP 9.5.2 + KGP 2.4.21 este în afara intervalului oficial. Sursele sunt listate în `docs/adr/ADR-0002-android-stack.md`.

## 6. Ce poate fi validat efectiv în fiecare fază

| Fază | Validabil în acest mediu | Necesită alt mediu/hardware |
|---|---|---|
| 0 | Documentație, audit, verificări de versiuni | — |
| 1 | Build Android, teste JVM, validare contracte cu Python, validare YAML | Build Windows (necesită .NET SDK); `docker compose config` (necesită Docker) |
| 2 | Build Android, teste unitare, emulator pentru UI și Room | Înregistrare reală, microfon, ecran blocat, HyperOS, apeluri, 2–3 ore |
| 3 | Teste server pe ZimaOS sau cu Docker după instalare | Docker local sau acces la ZimaOS; test de rețea reală |
| 4 | Build Windows după instalarea .NET SDK, teste unitare | Player cu audio real, MSIX signing |
| 5 | Build engine, teste cu fixtures audio mici | Descărcare modele (acord), benchmark pe RTX 2060, calitate ASR română |
| 6 | Build Windows, teste PDF, verificare diacritice | Preview vizual pe scalări Windows |
| 7 | Teste RAG pe corpus fixture, TTS/ASR local | Microfon real, model embeddings, benchmark |
| 8 | Build-uri, teste automate, scripturi | Test end-to-end pe Xiaomi 14 + ZimaOS + laptop, backup/restore real |

## 7. Constrângeri confirmate și consecințe

1. **Nu putem declara build-ul Windows trecut** până nu este instalat .NET SDK 10.
2. **Nu putem declara `docker compose config` rulat** până nu există Docker sau acces la ZimaOS.
3. **Nu putem valida înregistrarea reală** fără Xiaomi 14; emulatorul poate testa UI, starea și persistarea, dar nu fiabilitatea microfonului în fundal.
4. **Nu putem promite performanță AI** fără descărcarea modelelor și benchmark pe RTX 2060. Documentația folosește estimări marcate explicit.
5. **Distribuția prin Play Store nu este necesară**; aplicația este personală, instalată prin APK. Totuși, targetSdk și permisiunile rămân importante pentru HyperOS.

## 8. Precondiții pentru fazele următoare

| ID | Precondiție | Blochează | Necesită acordul utilizatorului |
|---|---|---|---|
| G1 | Instalare .NET SDK **10.0.404** (sau 10.0.x mai nou) | Fazele 1, 3, 4, 5, 6, 7, 8 | Da (winget, MIT) |
| G2 | Docker Desktop + WSL2 **sau** SSH/Docker pe ZimaOS | Validarea serverului, teste de integrare | Da (instalare sau acces SSH) |
| G3 | Xiaomi 14 cu USB debugging și microfon funcțional | Testarea reală a înregistrării | Da (acțiune fizică) |
| G4 | Certificat TLS pentru LAN sau decizie de pinning | Asocierea sigură a dispozitivelor | Da (configurare) |
| G5 | Descărcare modele AI (Whisper, LLM, TTS) | Fazele 5 și 7 | Da (multi-GB, licențe) |
| G6 | Confirmare licență QuestPDF Community | Faza 6 | Da |

## 9. Concluzie

Faza 0 este **completă documentar**. Mediul actual este suficient pentru arhitectură și pentru începerea Fazei 1 pe partea Android, dar **nu** pentru build-ul Windows sau pentru validarea serverului. Raportul de fază listează exact aceste limitări și pașii manuali necesari.

## 10. Actualizare — runda PHASE_00_REVIEW (24 noiembrie 2026)

### 10.1 Android toolchain

Verificare oficială:

- KGP 2.4.20–2.4.21: Gradle 7.6.3–9.7.0, AGP 8.5.2–9.3.1 (JetBrains).
- AGP 9.3.1: Gradle minim 9.5.0, JDK 17, build-tools 36.0.0, API maxim 37 (Google).
- AGP 9.5.2: Gradle minim 9.6.0; nu este în intervalul KGP 2.4.21.
- AGP 9 activează **built-in Kotlin**; pluginul `org.jetbrains.kotlin.android` nu se aplică.
- AGP 9.3.1 are dependență implicită KGP 2.2.10; upgrade la 2.4.21 se face prin `buildscript` classpath.
- Compose 1.12+ cere AGP 9 și compileSdk 37.
- KSP 2.3.12 este exemplul oficial JetBrains pentru Kotlin 2.4.21; include fix-uri built-in Kotlin.

**Decizie:** AGP **9.3.1**, Gradle **9.5.0**, KGP **2.4.21**, KSP **2.3.12**, Compose BOM **2026.11.01**, JDK 17, compileSdk 37, targetSdk 36, minSdk 34. Detalii: `docs/adr/ADR-0002-android-stack.md`.

### 10.2 ZimaOS

- Laptopul este în `192.168.1.135/24`; serverul declarat a fost `192.168.11.34` — **adresă incorectă**, corectată ulterior la `192.168.1.134` (vezi §11.5).
- `ping` → request timed out.
- Porturile 22/80/443/3000/5000/8080/8443/9000 → closed/filtered.
- Nu există acces SSH/cheie configurată în mediul curent.
- **Nu s-au putut verifica** CPU, arhitectura, RAM, stocarea, Docker și containerele existente.
- Planul operațional și comenzile read-only sunt în `docs/ZIMAOS_DEPLOYMENT.md`.
- Configurația finală rămâne condiționată de inventarul de pe server.

### 10.3 .NET

- `winget show Microsoft.DotNet.SDK.10` → versiunea **10.0.404**, licență MIT, installer oficial Microsoft.
- .NET 10 LTS este suportat până la **14 noiembrie 2028** (politica Microsoft).
- .NET 11 este STS; nu se adoptă.
- SDK-ul **nu este instalat**; build-ul Windows/server rămâne blocat până la G1.

### 10.4 QuestPDF

- Licența oficială **Community 3.0**, efectivă 6 iulie 2026.
- Gratuită pentru persoane fizice, firme sub 1.000.000 USD venit brut anual, academii non-profit, caritate, OSS eligibil.
- Sector public și companii listate public **nu sunt eligibile**.
- Redistribuire doar ca componentă compilată; nu este OSI.
- Pentru proiectul personal este potrivită, condiționat de acordul utilizatorului; alternativă PDFsharp 6.5.0 (MIT).

### 10.5 Git

- Repository-ul nu era inițializat Git la începutul rundei.
- Se creează un baseline Git **înainte de Faza 1**, cu documentația Fazei 0 și această revizuire; nu se adaugă cod de produs.
- `.gitignore` complet (build, `.gradle`, `.kotlin`, `bin`, `obj`, `.env`, modele, audio, backup-uri) se adaugă în Faza 1, când apar artefacte de build.

### 10.6 Ce rămâne neverificat

- Build Android real cu combinația aleasă.
- Build Windows/server fără .NET SDK.
- `docker compose config` fără Docker/ZimaOS.
- Înregistrare reală pe Xiaomi 14/HyperOS.
- Benchmark AI pe RTX 2060.
- Randarea diagramelor Mermaid.

## 11. Actualizare — Faza 1 (24 noiembrie 2026)

### 11.1 Ce s-a schimbat în mediu

| Element | Înainte | Acum |
|---|---|---|
| .NET SDK | **lipsă** | ✅ **10.0.404** (`C:\Program Files\dotnet\sdk`) |
| Android platform | 37.0 | ✅ 37.0 + **37.1** (necesar pentru Compose 1.13) |
| Docker | lipsă | ❌ tot lipsește |
| WSL | neinstalat | ❌ tot neinstalat |
| Emulator | disponibil | ✅ pornit și folosit pentru verificarea UI |
| Telefon Xiaomi 14 | neconectat | ℹ️ un dispozitiv ADB a apărut în sesiune, dar nu a fost folosit |

### 11.2 Defect de mediu rezolvat: `PATH` cu ghilimele

`PATH`-ul mașinii conținea intrarea literală `"C:\Program Files\dotnet"` (cu ghilimele) și un `"` orfan după `C:\Program Files\nodejs\`. JDK copiază `PATH` în `java.library.path`, iar Gradle transmite valoarea worker-ului de test fără escape:

```text
Error: Could not find or load main class Files\dotnet;...
```

**Rezolvat la 24 noiembrie 2026**, cu aprobarea utilizatorului: ambele valori `PATH` (utilizator și sistem) au fost curățate de ghilimele și duplicate, cu backup prealabil. Verificat: `gradlew.bat --no-daemon testDebugUnitTest` rulează direct, fără helper, iar cele 16 teste trec. `scripts/android.ps1` rămâne ca rezervă.

### 11.3 Rezultate de build

| Componentă | Rezultat |
|---|---|
| Android `assembleDebug` | ✅ |
| Android `testDebugUnitTest` | ✅ 16 teste |
| Windows `dotnet build LectureCompanion.slnx` | ✅ 0 warnings |
| Windows `dotnet test` | ✅ 17 teste |
| Server `dotnet build` | ✅ |
| Server `dotnet test` | ✅ 3 teste |
| Contracte + Compose/TLS policy | ✅ 4 teste pytest |
| Aplicația Windows pornește | ✅ fereastră activă, DB creată |
| Aplicația Android pornește | ✅ fără crash, navigare și setări funcționale |
| `docker compose config` | ✅ rulat real pe ZimaOS (plugin Compose 2.32.4, exit 0); corectat în Faza 3 față de nota istorică „v5.8.0” |
| PostgreSQL real (ZimaOS + tunel SSH) | ✅ migrare aplicată, 5 tabele, `/readyz` 200 |
| Deployment complet pe ZimaOS | ✅ `db`, `api`, `caddy` healthy; Caddy `0.0.0.0/[::]:18443` |
| TLS 1.2 / 1.3 + lanț CA | ✅ SAN `192.168.1.134`, verificat cu `root.crt` |
| Pin SPKI CA | ✅ `0QAC…41t8=` stabil după restart/recreare |
| Migrare explicită în stack | ✅ `InitialCreate`; datele persistă după `down`/`up` |

Detalii: [BUILD_AND_TEST.md](BUILD_AND_TEST.md).

### 11.4 Ce rămâne blocat

- **Docker Desktop local** — nu este instalat; pe Windows 11 Home ar cere WSL2 și o repornire. Validarea Docker se face pe ZimaOS.
- **`buildx` lipsește pe ZimaOS** — `docker-compose build` nu poate rula; imaginea API a fost construită manual din pașii `Dockerfile`. `up -d` folosește imaginea existentă.
- **Pinning în clienți** — infrastructura TLS și pin-ul CA sunt verificate, dar implementarea în Android/Windows aparține Fazei 3 (pairing).
- Testarea pe Xiaomi 14/HyperOS — Faza 2; nu este criteriu de acceptare pentru Faza 1.
- Benchmark AI — Faza 5.

### 11.5 Verificare ZimaOS cu adresa corectă (24 noiembrie 2026)

Adresa `192.168.11.34` era greșită; serverul este la **`192.168.1.134`**, în aceeași subrețea cu laptopul.

| Verificare | Rezultat |
|---|---|
| `Test-Connection 192.168.1.134` | ✅ răspunde |
| Port 22 (SSH) | ✅ deschis |
| Port 80 (HTTP) | ✅ deschis — răspunde „ZimaOS” |
| Port 443 (HTTPS) | ✅ deschis — certificat self-signed |
| Port 8443 | ✅ deschis (serviciu existent) |
| Port 18443 | ✅ liber înainte de deployment; după deployment ascultă Caddy pe `0.0.0.0` și `[::]` |
| Port 5432 (PostgreSQL) | ❌ închis (DB nu este expusă) |
| SSH `m4tteq` (parolă) | ✅ funcțional |

**Inventar inițial, înainte de deployment (24 nov. 2026):** ZimaCube, ZimaOS 1.8.0, x86_64, 4 nuclee, 11 GiB RAM, `/DATA` 171 GB liberi, disc extern 642 GB liberi, Docker 27.5.1, Tailscale instalat, 26 de aplicații în `/DATA/AppData`. **Pluginul `docker compose` lipsește**; binarul standalone a fost instalat ulterior. Portul 18443 era liber; 443 și 8443 erau ocupate de reverse-proxy-urile existente. Detalii: `docs/ZIMAOS_DEPLOYMENT.md` §1.3.

Concluzie: blocajul de rețea și de autentificare este închis.

### 11.6 Blocaje rezolvate (24 noiembrie 2026)

| Blocaj | Rezolvare | Dovadă |
|---|---|---|
| 1 — Docker/compose nevalidat | Compose real pe ZimaOS + PostgreSQL real prin tunel SSH; apoi stack complet pornit | `config -q` exit 0; `up -d`; migrare `InitialCreate`; 5 tabele; `/readyz` 200 |
| 2 — Compose lipsește pe ZimaOS | Binar standalone v5.8.0, SHA256 verificat, în `/DATA/AppData/lecturecompanion/bin/docker-compose` | `docker-compose version` → v5.8.0 |
| 3 — `PATH` cu ghilimele | Curățat în registry (utilizator + sistem), cu backup | `gradlew.bat --no-daemon testDebugUnitTest` → BUILD SUCCESSFUL, 16 teste |
| 4 — `auto_https off` oprea emiterea TLS | `auto_https disable_redirects` + `default_sni` + `LC_TLS_HOST` | handshake TLS 1.2/1.3, SAN IP, lanț verificat |
| 5 — PostgreSQL 18 cu volum la `.../data` | Montaj corect la `/var/lib/postgresql` | `db` healthy; migrarea aplicată |
| 6 — `buildx` lipsește | Imagine API construită manual din pașii `Dockerfile` | `lecturecompanion-api:latest`, `USER app`; `up -d` OK |

Docker Desktop local rămâne neinstalat (necesită WSL2 + repornire); nu blochează validarea, care se face pe ZimaOS.
