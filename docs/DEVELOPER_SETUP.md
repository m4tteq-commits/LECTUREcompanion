# Developer setup — Lecture Companion

> **Stare:** valabil pentru Fazele 1–2. Toate comenzile de mai jos au fost rulate pe această stație, cu excepția celor marcate explicit „blocat”.

## 1. Cerințe verificate

| Unealtă | Versiune | Verificare |
|---|---|---|
| Windows | 11 `10.0.26300` | `Get-CimInstance Win32_OperatingSystem` |
| JDK | Temurin **17.0.20.1** | `java -version` |
| Android SDK | platforme 34–37.0, **37.1** instalat, build-tools 36.0.0 | `sdkmanager --list` |
| Gradle | **9.5.0** (wrapper) | `gradlew --version` |
| AGP | **9.3.1** | `android/build.gradle.kts` |
| Kotlin | **2.4.21** prin built-in Kotlin | build output |
| KSP | **2.3.12** | build output |
| .NET SDK | **10.0.404** | `dotnet --list-sdks` |
| EF Core / Npgsql | 10.0.15 / 10.0.4 | `PackageReference` |
| Python | 3.14, PyYAML 6.0.4, pytest 9.2.0 | `py -c "import yaml"` |
| Docker | **lipsește local** | `Get-Command docker` |

## 2. Structura repository-ului

```text
android/                 aplicația Android (AGP 9.3.1, built-in Kotlin)
  app/                   shell + navigare + setări
  core/domain/           modele, UUIDv7, validare adresă server
  core/data/             Room, DAO-uri, setări, container manual
  core/designsystem/     temă, componente, stări
windows/                 soluția .NET 10 (LectureCompanion.slnx)
  src/LectureCompanion.App        WinUI 3 shell
  src/LectureCompanion.Core       domeniu + UUIDv7 + validare
  src/LectureCompanion.Data       EF Core + SQLite + migrări
  src/LectureCompanion.Services   configurare, căi aplicație
  tests/LectureCompanion.Tests    xUnit
server/                  ASP.NET Core 10 (LectureCompanion.Server.slnx)
  src/LectureCompanion.Server     minimal API, EF Core, migrări
  tests/LectureCompanion.Server.Tests
  Dockerfile, docker-compose.yml, Caddyfile, .env.example
shared/                  OpenAPI 3.1 + JSON Schema + exemple
  openapi/, schemas/, examples/, tests/
scripts/                 validatoare + helper de build Android
docs/                    sursa de adevăr
reports/                 rapoarte de fază
```

Fiecare platformă are build independent. Nu există un build unic care să compileze tot.

## 3. Android

### 3.1 Pregătire

1. `android/local.properties` conține `sdk.dir=...` (nu se comite).
2. Platforma **android-37.1** este necesară: Compose 1.13 (BOM 2026.11.01) cere `compileSdk 37.1`.
3. Nu se aplică `org.jetbrains.kotlin.android`; AGP 9 folosește built-in Kotlin.

### 3.2 Comenzi

```powershell
cd android
.\gradlew.bat :app:assembleDebug
.\gradlew.bat testDebugUnitTest
```

Sau, pe această stație, prin helper-ul care sanitizează `PATH`:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\android.ps1 :app:assembleDebug
powershell -ExecutionPolicy Bypass -File scripts\android.ps1 testDebugUnitTest
```

### 3.3 Problemă de mediu rezolvată: `PATH` cu ghilimele

`PATH`-ul mașinii conținea ghilimele literale (`"C:\Program Files\dotnet"` și un `"` orfan după `C:\Program Files\nodejs\`). JDK copiază `PATH` în `java.library.path`, iar Gradle îl transmite worker-ului de test; ghilimelele rupeau linia de comandă:

```text
Error: Could not find or load main class Files\dotnet;...
```

**Stare: rezolvat permanent la 24 noiembrie 2026.** Ambele valori `PATH` (utilizator și sistem) au fost curățate de ghilimele, duplicatele au fost eliminate, iar valorile originale au fost salvate înainte de modificare. `gradlew.bat testDebugUnitTest` rulează acum direct, fără helper.

`scripts/android.ps1` rămâne disponibil ca soluție de rezervă (sanitizează `PATH` și pornește fără daemon), dar nu mai este necesar.

Notă: procesele deja deschise (inclusiv acest terminal) păstrează `PATH`-ul vechi până la repornire; deschide un terminal nou pentru a prelua valoarea curată.

### 3.4 Emulator

```powershell
& "$env:LOCALAPPDATA\Android\Sdk\emulator\emulator.exe" -avd Medium_Phone_API_37.0
adb -s emulator-5554 install -r android\app\build\outputs\apk\debug\app-debug.apk
adb -s emulator-5554 shell am start -n com.lecturecompanion/.MainActivity
```

Teste instrumentate (necesită emulatorul pornit):

```powershell
$env:ANDROID_SERIAL = "emulator-5554"
cd android
.\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon
```

`ANDROID_SERIAL` este obligatoriu când sunt conectate mai multe dispozitive; altfel UTP încearcă instalarea pe fiecare și eșuează.

### 3.5 Dispozitive conectate și blocajul Xiaomi

| Serial | Dispozitiv | Android | Observație |
|---|---|---|---|
| `emulator-5554` | AVD `Medium_Phone_API_37.0` | 17 / SDK 37 | folosit pentru teste instrumentate și smoke test |
| `f3b6d9f0` | Xiaomi 14 `23127PN0CG` | 16, HyperOS `OS3.0.305.0.WNCEUXM` | aplicația se instalează și a fost testată; APK-ul de test instrumentat este respins de HyperOS (`INSTALL_FAILED_USER_RESTRICTED`) |
| `6RGUN26102G00169` | Huawei | 12 / SDK 31 | nu poate instala aplicația (`minSdk 34`) |

Pentru Xiaomi 14, utilizatorul a activat **Opțiuni dezvoltator → Instalare via USB**; aplicația și APK-ul de test se instalează cu `adb install -r -t`. Pașii de test: [XIAOMI14_HYPEROS_CHECKLIST.md](XIAOMI14_HYPEROS_CHECKLIST.md).

### 3.6 Lint

```powershell
cd android
.\gradlew.bat :app:lintDebug --no-daemon
```

Rezultat curent: 0 erori, 34 avertismente. Raport: `android/app/build/reports/lint-results-debug.html`.

## 4. Windows

```powershell
cd windows
dotnet build LectureCompanion.slnx -c Debug
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
dotnet run --project src\LectureCompanion.App\LectureCompanion.App.csproj
```

- Shell-ul este WinUI 3, unpackaged, cu Windows App SDK self-contained.
- Baza locală: `%LOCALAPPDATA%\LectureCompanion\lecturecompanion.db`.
- Migrări: `dotnet dotnet-ef migrations add <Nume> --project src\LectureCompanion.Data --output-dir Migrations`.
- `dotnet-ef` este fixat în `windows/dotnet-tools.json`; se restaurează cu `dotnet tool restore`.

## 5. Server

### 5.1 Local, fără Docker

```powershell
cd server
dotnet run --project src\LectureCompanion.Server\LectureCompanion.Server.csproj --urls http://127.0.0.1:5199
```

- `GET /healthz` → 200 `{"status":"ok"}`
- `GET /api/v1/version` → 200
- `GET /readyz` → 503 fără PostgreSQL (comportament corect)

### 5.2 Migrări

```powershell
cd windows
dotnet dotnet-ef migrations add <Nume> --project ..\server\src\LectureCompanion.Server --startup-project ..\server\src\LectureCompanion.Server --output-dir Migrations
```

### 5.3 Docker Compose (pe ZimaOS)

Pe ZimaOS, CLI-ul Docker **nu are pluginul Compose** (imaginea de sistem este read-only). S-a instalat binarul standalone, verificat SHA256, în `/DATA/AppData/lecturecompanion/bin/docker-compose` (Compose **v5.8.0**). CLI-ul Docker nu are nici `buildx`, deci `docker-compose build` nu poate rula; imaginea API a fost construită manual din pașii `Dockerfile` și este disponibilă ca `lecturecompanion-api:latest`.

```bash
export LC_COMPOSE=/DATA/AppData/lecturecompanion/bin/docker-compose
cd /DATA/AppData/lecturecompanion/app
cp .env.example .env      # înlocuiește parola ȘI setează LC_TLS_HOST
"$LC_COMPOSE" config -q   # ✅ exit 0
"$LC_COMPOSE" up -d       # ✅ stack-ul rulează; folosește imaginea existentă
```

`.env` trebuie să conțină `LC_TLS_HOST` (IP-ul sau hostname-ul folosit de clienți), de exemplu `LC_TLS_HOST=192.168.1.134`. Valoarea intră în SAN-ul certificatului; dacă lipsește, Caddy emite pentru `localhost`.

Migrarea bazei de date este un pas separat (serverul nu migrează la startup):

```bash
# dintr-un container SDK efemer, atașat la rețeaua internă
dotnet ef database update --project src/LectureCompanion.Server \
  --startup-project src/LectureCompanion.Server \
  --connection "Host=db;Port=5432;Database=...;Username=...;Password=..."
```

Pin-ul de pairing se calculează din CA, nu din leaf:

```bash
docker cp lecturecompanion-caddy-1:/data/caddy/pki/authorities/local/root.crt ./root.crt
py scripts/spki_pin.py root.crt
```

Dacă `docker compose` sau `buildx` devin disponibile oficial pe ZimaOS, se poate reveni la comenzile standard; binarul standalone rămâne o alternativă validă.

Local, Docker Desktop **nu este instalat**: pe Windows 11 Home ar cere WSL2 (neinstalat) și o repornire. Validarea reală a configurației și a PostgreSQL se face pe ZimaOS; `scripts/validate_compose.py` rămâne verificarea statică.

## 6. Contracte

```powershell
py scripts\validate_contracts.py
py -m pytest shared\tests -q
```

Fără dependențe externe în afara PyYAML. Scriptul verifică OpenAPI 3.1, rezolvarea `$ref`-urilor și validarea exemplelor JSON Schema 2020-12.

## 7. Secrete

- `.env`, chei, certificate, token-uri: **niciodată** în Git (vezi `.gitignore`).
- Token-uri de dispozitiv: Android Keystore / DPAPI, nu în `SharedPreferences` sau JSON.
- Fișierele de configurare conțin doar valori editabile, fără parole.
- Modelele AI și fișierele audio nu se comit.

## 8. Verificare rapidă înainte de commit

```powershell
powershell -ExecutionPolicy Bypass -File scripts\android.ps1 testDebugUnitTest
cd windows; dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
cd ..\server; dotnet test tests\LectureCompanion.Server.Tests\LectureCompanion.Server.Tests.csproj
cd ..; py scripts\validate_contracts.py; py scripts\validate_compose.py; py -m pytest shared\tests -q
```
