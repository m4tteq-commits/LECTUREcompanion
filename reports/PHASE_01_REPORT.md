# Raport de fază — Faza 1: Fundația repository-ului și a aplicațiilor native

**Data:** 24 noiembrie 2026
**Repository:** `C:\Users\matte\Videos\LECTUREcompanion`
**Stare:** implementată, construită, verificată end-to-end pe ZimaOS și **acceptată de utilizator la 24 noiembrie 2026**
**Faza 2:** **autorizată — neîncepută**
**Referință Git:** `dfb3d2e` — `docs: resolve environment blockers (PATH, ZimaOS compose, real PostgreSQL)`; verificare completă: `1f8b4c5`

---

## 1. Rezumat

Faza 1 a livrat și a verificat fundația proiectului:

- monorepo cu build-uri independente pentru Android, Windows și server;
- aplicație Android nativă Kotlin/Compose, cu navigare și bază Room v1;
- aplicație Windows nativă WinUI 3, cu shell, DI și SQLite cu migrare EF Core;
- server ASP.NET Core cu health/ready/version, PostgreSQL 18 și Compose izolat;
- contracte OpenAPI 3.1 + JSON Schema 2020-12, validate automat;
- **40 de teste automate**, toate trecute;
- ambele aplicații pornesc efectiv (Android pe emulator, Windows ca proces desktop);
- **stack-ul complet ZimaOS rulează**: `db`, `api`, `caddy`, cu TLS 1.2/1.3, migrare reală și persistență;
- pinning-ul este proiectat pe **SPKI-ul CA-ului intern**, nu pe certificatul leaf care se rotește.

Nu s-a implementat înregistrare audio, sincronizare, pairing, AI, PDF sau alte funcții din fazele următoare. Testele care necesită Xiaomi 14 fizic au fost mutate explicit în Faza 2 și **nu** sunt criterii de acceptare pentru Faza 1.

---

## 2. Ce s-a construit

### 2.1 Android

| Element | Detaliu |
|---|---|
| Toolchain | AGP 9.3.1, Gradle 9.5.0, built-in Kotlin 2.4.21, KSP 2.3.12, Compose BOM 2026.11.01 |
| SDK | JDK 17, compileSdk **37.1**, targetSdk 36, minSdk 34 |
| Module | `:app`, `:core:domain`, `:core:data`, `:core:designsystem` |
| Navigare | `navigation-compose` 2.10.2: Acasă, Bibliotecă, Setări |
| Design system | temă light/dark, tipografie, `EmptyState`, `ErrorState`, `LoadingState`, `InfoCard`, `StatusPill` |
| Date | Room 2.8.5, schema v1 exportată: `courses`, `lectures`, `notes`, `bookmarks`, `recording_segments` |
| Configurare | adresă server, port, limbă, director, profil AI, offline/Wi-Fi only; persistată în SharedPreferences (fără secrete) |
| Logging | `AppLog` — doar nume de evenimente, fără conținut |
| Teste | 16 teste JVM |

### 2.2 Windows

| Element | Detaliu |
|---|---|
| Stack | .NET 10 (SDK 10.0.404), WinUI 3, Windows App SDK 2.7.0, unpackaged, self-contained |
| Proiecte | `App`, `Core`, `Data`, `Services`, `tests` |
| Shell | `NavigationView` + `Frame`: Panou, Bibliotecă, AI local, Setări |
| DI | `Microsoft.Extensions.Hosting` |
| Date | EF Core 10.0.15 + SQLite, migrare `InitialCreate`, aceleași tabele/coloane ca Android |
| Configurare | `%LOCALAPPDATA%\LectureCompanion\settings.json`, atomic write, fallback la fișier corupt |
| Teste | 17 teste xUnit |

### 2.3 Server

| Element | Detaliu |
|---|---|
| Stack | ASP.NET Core 10, minimal API, EF Core 10.0.15, Npgsql 10.0.4 |
| Endpoint-uri | `GET /healthz`, `GET /readyz`, `GET /api/v1/version` |
| Date | PostgreSQL 18; migrare `InitialCreate`: `devices`, `sync_entities`, `blobs`, `pairing_codes` |
| Securitate | fără port public pentru DB, fără secrete în repo, readiness fără scurgeri de detalii |
| Deployment | `Dockerfile` multi-stage non-root + `docker-compose.yml` + `Caddyfile` + `.env.example` |
| Teste | 3 teste de integrare (WebApplicationFactory) |

### 2.4 Contracte

- `shared/openapi/lecturecompanion.v1.yaml` — OpenAPI 3.1.0;
- `shared/schemas/*.schema.json` — JSON Schema 2020-12 pentru envelope, lecție, notiță;
- `shared/examples/*.json` — exemple validate;
- endpoint-urile de sync/pairing/blob sunt marcate `x-implementation-status: planned` (contractate, neimplementate);
- `scripts/validate_contracts.py` — validare fără dependențe externe în afară de PyYAML;
- `scripts/spki_pin.py` — calcul SPKI SHA-256 fără dependențe externe.

---

## 3. Rezultatele build-urilor și ale verificărilor

| Build / verificare | Comandă | Rezultat |
|---|---|---|
| Android | `gradlew :app:assembleDebug` | ✅ `BUILD SUCCESSFUL`; APK ~35,5 MB |
| Android teste | `gradlew testDebugUnitTest` | ✅ 16 teste |
| Windows | `dotnet build LectureCompanion.slnx -c Debug` | ✅ `0 Warning(s), 0 Error(s)` |
| Windows teste | `dotnet test` | ✅ 17 teste |
| Server | `dotnet build LectureCompanion.Server.slnx -c Debug` | ✅ `0 Warning(s), 0 Error(s)` |
| Server teste | `dotnet test` | ✅ 3 teste |
| Contracte + politici | `pytest shared/tests` | ✅ 4 teste |
| Compose config | `docker-compose config -q` pe ZimaOS | ✅ exit 0 |
| Deployment complet | `docker-compose up -d` pe ZimaOS | ✅ `db`, `api`, `caddy` healthy/up |
| TLS | handshake real pe `18443` | ✅ TLS 1.2 și 1.3, SAN `192.168.1.134` |
| PostgreSQL | migrare + interogare tabele | ✅ `InitialCreate`, 5 tabele |
| Persistență | `down` (fără `-v`) + `up -d` | ✅ datele și CA-ul au persistat |

### 3.1 Rulare reală

| Aplicație | Verificare | Rezultat |
|---|---|---|
| Android | instalare + lansare pe emulator API 37 | ✅ proces activ, fără crash, UI și navigare funcționale |
| Windows | lansare `LectureCompanion.App.exe` | ✅ fereastră activă, DB creată cu migrări |
| Server local | Kestrel pe `127.0.0.1:5199` | ✅ `/healthz` 200, `/version` 200, `/readyz` 503 fără PostgreSQL |
| Server pe ZimaOS | HTTPS prin Caddy | ✅ `/healthz` 200, `/readyz` 200, `/api/v1/version` 200 |

---

## 4. Teste executate

| Suite | Teste | Rezultat |
|---|---|---|
| Android `core:domain` | 10 | ✅ |
| Android `core:data` | 6 | ✅ |
| Windows xUnit | 17 | ✅ |
| Server xUnit | 3 | ✅ |
| Contracte + politici Compose/TLS (pytest) | 4 | ✅ |
| **Total** | **40** | **0 eșecuri** |

Acoperire relevantă:

- UUIDv7 (formă, versiune, variantă, ordonare);
- validare adresă server (HTTPS implicit, port, HTTP marcat nesigur, input invalid);
- roundtrip setări + fallback la date corupte;
- schema Room exportată;
- migrări EF Core aplicate, tabele prezente, fără migrări în așteptare, insert real;
- endpoint-uri health/version/ready și absența scurgerilor de credențiale;
- OpenAPI 3.1 + rezolvare `$ref` + validare exemple JSON Schema;
- politicile de izolare Compose și invarianții TLS (emitere activă, `default_sni`, fără IP hardcodat);
- montajul PostgreSQL 18 la `/var/lib/postgresql`.

Detalii: [BUILD_AND_TEST.md](../docs/BUILD_AND_TEST.md).

---

## 5. Deployment ZimaOS verificat (24 noiembrie 2026)

### 5.1 Mediu

- ZimaCube, ZimaOS 1.8.0, x86_64, 4 nuclee, 11 GiB RAM, `/DATA` 171 GB liberi;
- Docker 27.5.1; Docker Compose standalone v5.8.0 în `/DATA/AppData/lecturecompanion/bin/docker-compose`;
- proiect izolat `lecturecompanion`, rețea proprie `172.18.0.0/16`, volume prefixate `lc_`;
- sursele serverului în `/DATA/AppData/lecturecompanion/app`; `.env` generat pe server, cu parolă aleatoare, **nu** în repo.

### 5.2 Servicii și porturi

| Serviciu | Stare | Porturi |
|---|---|---|
| `lecturecompanion-db-1` | ✅ healthy | `5432/tcp` intern; **fără** port public |
| `lecturecompanion-api-1` | ✅ healthy | `8080/tcp` intern; **fără** port public |
| `lecturecompanion-caddy-1` | ✅ up | `0.0.0.0:18443->8443/tcp`, `[::]:18443->8443/tcp` |

Interfețe de ascultare verificate cu `ss -ltn` și `docker port`:

```text
LISTEN 0.0.0.0:18443   (IPv4, toate interfețele)
LISTEN [::]:18443      (IPv6, toate interfețele)
```

Portul este accesibil pe LAN (`192.168.1.134`) și prin Tailscale; **nu** este expus în internet fără port-forwarding. `api` și `db` nu au mapare publică.

### 5.3 Coexistență cu serviciile existente

- 15 containere existente aveau **aceleași ID-uri** înainte și după deployment;
- niciun container, volum, rețea sau port existent nu a fost oprit/modificat;
- Caddy-ul existent a rămas pe `8443`; proiectul nostru folosește `18443`;
- resurse: caddy 12,6 MiB / 128 MiB, api 37,5 MiB / 512 MiB, db 34,5 MiB / 1 GiB.

### 5.4 Bază de date și persistență

Migrarea este un **pas explicit** (serverul nu migrează la startup; `/readyz` verifică doar conectivitatea):

```bash
dotnet ef database update --project src/LectureCompanion.Server \
  --startup-project src/LectureCompanion.Server \
  --connection "Host=db;Port=5432;Database=...;Username=...;Password=..."
```

Rezultat: `Applying migration '20261124110526_InitialCreate'`; tabele `__EFMigrationsHistory`, `blobs`, `devices`, `pairing_codes`, `sync_entities`.

După `docker-compose down` (fără `-v`) și `up -d`, migrarea, tabelele, datele și CA-ul Caddy au persistat; endpoint-urile au răspuns din nou 200.

### 5.5 TLS și pinning

| Verificare | Rezultat |
|---|---|
| TLS 1.3 | ✅ `TLS_AES_128_GCM_SHA256` |
| TLS 1.2 | ✅ `ECDHE-ECDSA-AES128-GCM-SHA256` |
| SAN certificat | ✅ `IP Address: 192.168.1.134` |
| Lanț verificat cu CA | ✅ handshake cu `root.crt` |
| HTTP simplu pe 18443 | ✅ respins (`400 Client sent an HTTP request to an HTTPS server`) |
| Pin leaf | ⚠️ se schimbă la reemitere (`WJCM…` → `KPiu…` → `d1hc…`) |
| Pin CA | ✅ stabil `0QACz7SdbxtO/l7h3S5+txoGlnGw95Fs8abhyda41t8=` (valid până în 2036) |

Pin-ul de producție este pe **SPKI-ul CA-ului intern**. `scripts/spki_pin.py` calculează amprenta din `root.crt` fără dependențe externe. Pin-ul leaf se schimbă la fiecare reînnoire (~12 h), deci ar fi cerut re-pairing de mai multe ori pe zi. Implementarea pinning-ului în clienții Android/Windows aparține Fazei 3.

Valoarea `0QAC…41t8=` este pentru instanța curentă. Un volum Caddy nou (`down -v`) generează alt CA și alt pin; pin-ul se citește din `root.crt` la fiecare deployment nou.

### 5.6 Construirea imaginii API

CLI-ul Docker de pe ZimaOS nu are `buildx`, iar Compose v5.8 cere buildx ≥ 0.17 pentru `build`. Imaginea `lecturecompanion-api:latest` a fost construită manual din pașii `Dockerfile`:

1. `dotnet publish` în `mcr.microsoft.com/dotnet/sdk:10.0`, cu sursele montate;
2. container `mcr.microsoft.com/dotnet/aspnet:10.0`, `apt-get install curl`, copierea publish-ului în `/app`;
3. `docker commit` cu `USER app`, `WORKDIR /app`, `ENTRYPOINT ["dotnet","LectureCompanion.Server.dll"]`.

`docker-compose up -d` folosește imaginea existentă și nu reconstruiește. Dacă `buildx` va fi instalat, se poate reveni la `docker-compose build`.

---

## 6. Defecte găsite și corectate în timpul verificării

| Defect | Efect | Corecție |
|---|---|---|
| `auto_https off` în Caddyfile | dezactiva **și** emiterea certificatului; fiecare handshake eșua cu `no certificate available` | `auto_https disable_redirects` |
| Lipsea `default_sni` | clienții care se conectează la un IP nu trimit SNI; Caddy nu selecta certificatul | `default_sni {$LC_TLS_HOST}` + site explicit `https://{$LC_TLS_HOST}:8443` |
| Volum PostgreSQL la `/var/lib/postgresql/data` | `postgres:18-alpine` refuza pornirea (layout nou) | montaj la `/var/lib/postgresql` |
| `buildx` absent pe ZimaOS | `docker-compose build` eșua | imagine construită manual din pașii `Dockerfile` |
| Migrare implicită inexistentă | baza pornea goală, deși `/readyz` era 200 | pas explicit `dotnet ef database update`, documentat |

Toate corecțiile au fost validate pe server, nu doar static.

---

## 7. Ce nu s-a implementat / limitări asumate

1. **Teste instrumentate Android** — nu au fost adăugate/rulate; UI-ul a fost verificat manual pe emulator. Se adaugă în Faza 2.
2. **Xiaomi 14 / HyperOS** — netestat fizic; testele sunt programate în Faza 2 și **nu** sunt criterii de acceptare pentru Faza 1.
3. **Pinning în clienți** — infrastructura TLS și pin-ul CA sunt verificate; codul Android/Windows este în Faza 3.
4. **Backup/restore și rotația CA** — Faza 3.
5. **WinUI packaging** — build unpackaged; MSIX se configurează în Faza 8.
6. **Server fără autentificare** — endpoint-urile implementate sunt doar health/version; pairing-ul și tokenurile sunt contractate pentru Faza 3.
7. **Fără E2EE v1** — risc acceptat explicit.
8. **Docker Desktop local** — neinstalat; ar cere WSL2 și repornire. Validarea se face pe ZimaOS.
9. **Benchmark AI** — Faza 5.

Niciuna dintre acestea nu este ascunsă sau prezentată ca rezolvată.

---

## 8. Teste care necesită Xiaomi 14 fizic (Faza 2)

Aceste teste nu fac parte din criteriile de acceptare ale Fazei 1. Sunt dependente de hardware și de funcții care nu există încă:

| Test | Fază |
|---|---|
| `adb devices` + USB debugging | 2 |
| Permisiune microfon + înregistrare reală | 2 |
| Foreground service cu ecranul blocat, 30+ min | 2 |
| Optimizări baterie / autostart HyperOS | 2 |
| Întreruperi: apel, notificare, audio focus | 2 |
| Înregistrare continuă 2–3 h + storage | 2 |
| Recuperare după force-stop / reboot | 2 |
| Calitatea audio și integritatea fișierelor | 2 |
| Pairing + sync prin LAN/VPN | 3 |

Checklist detaliat: [BUILD_AND_TEST.md](../docs/BUILD_AND_TEST.md) §7.1.

---

## 9. Fișiere create și modificate

### 9.1 Cod și configurație

```text
android/…                         aplicația, modulele, testele, schema Room
windows/…                         aplicația, proiectele, testele, migrarea SQLite
server/…                          API, EF Core, migrarea PostgreSQL, teste
server/Dockerfile                 multi-stage, non-root
server/docker-compose.yml         izolare, porturi, volume, limite, LC_TLS_HOST
server/Caddyfile                  TLS intern, disable_redirects, default_sni
server/.env.example               secrete + LC_HTTPS_PORT + LC_TLS_HOST
shared/openapi|schemas|examples   contracte versionate
shared/tests/                     teste contracte + politici
scripts/validate_contracts.py     validator OpenAPI/JSON Schema
scripts/validate_compose.py       politici Compose + TLS + PostgreSQL 18
scripts/spki_pin.py               pin SPKI SHA-256 fără dependențe
scripts/android.ps1               helper de rezervă pentru PATH
```

### 9.2 Documentație actualizată

```text
README.md                    stare, structură, comenzi
PHASE_TRACKER.md             faze, decizii D-001…D-022, blocaje, Git
docs/ARCHITECTURE.md         pinning pe CA, deployment
docs/BUILD_AND_TEST.md       deployment complet, TLS, Xiaomi §7.1
docs/DEVELOPER_SETUP.md      LC_TLS_HOST, buildx, migrare, pin
docs/ENVIRONMENT_AUDIT.md    rezultate, blocaje rezolvate
docs/IMPLEMENTATION_PLAN.md  stare Faza 1/3
docs/RISK_REGISTER.md        R-22 actualizat
docs/SECURITY_DESIGN.md      pinning pe CA, rotație
docs/ZIMAOS_DEPLOYMENT.md    interfețe, TLS, deployment real
docs/API_CONTRACT.md         pinning pe CA
docs/adr/ADR-0010…           pinning pe CA
reports/PHASE_01_REPORT.md   acest raport
reports/PHASE_01_REVIEW.md   checklist de acceptare
reports/PHASE_01_HANDOFF.md  context pentru următorul agent
```

---

## 10. Instrucțiuni pentru verificare manuală

### 10.1 Android

```powershell
cd android
.\gradlew.bat :app:assembleDebug

& "$env:LOCALAPPDATA\Android\Sdk\emulator\emulator.exe" -avd Medium_Phone_API_37.0
adb install -r app\build\outputs\apk\debug\app-debug.apk
adb shell am start -n com.lecturecompanion/.MainActivity
```

Verifică:

1. ecranul Acasă afișează „Offline”;
2. navigarea Bibliotecă → mesaj „Nicio lecție încă”;
3. Setări → introdu `192.168.1.134:18443` → Salvează;
4. revino la Acasă → apare „Server configurat”;
5. repornește aplicația → setarea persistă;
6. `adb logcat -b crash` nu conține intrări.

### 10.2 Windows

```powershell
cd windows
dotnet run --project src\LectureCompanion.App\LectureCompanion.App.csproj
```

Verifică:

1. fereastra se deschide cu navigare stânga;
2. Panou, Bibliotecă, AI local, Setări se deschid fără erori;
3. Setări → schimbă limba/profilul → Salvează → mesaj de confirmare;
4. `%LOCALAPPDATA%\LectureCompanion\settings.json` conține valorile;
5. `%LOCALAPPDATA%\LectureCompanion\lecturecompanion.db` există.

### 10.3 Server local

```powershell
cd server
dotnet run --project src\LectureCompanion.Server\LectureCompanion.Server.csproj --urls http://127.0.0.1:5199
```

```powershell
Invoke-RestMethod http://127.0.0.1:5199/healthz
Invoke-RestMethod http://127.0.0.1:5199/api/v1/version
```

`/readyz` răspunde 503 fără PostgreSQL.

### 10.4 Contracte și politici

```powershell
py scripts\validate_contracts.py
py scripts\validate_compose.py
py -m pytest shared\tests -q
```

### 10.5 Stack-ul ZimaOS (rulează)

```bash
LC=/DATA/AppData/lecturecompanion/bin/docker-compose
cd /DATA/AppData/lecturecompanion/app
"$LC" ps
"$LC" logs --tail=50 api
```

Verificare HTTPS (din LAN):

```powershell
curl.exe -k https://192.168.1.134:18443/healthz
curl.exe -k https://192.168.1.134:18443/readyz
curl.exe -k https://192.168.1.134:18443/api/v1/version
```

Pin-ul CA pentru pairing:

```powershell
docker cp lecturecompanion-caddy-1:/data/caddy/pki/authorities/local/root.crt .\root.crt
py scripts\spki_pin.py .\root.crt
```

Oprire / pornire:

```bash
"$LC" stop
"$LC" start
```

---

## 11. Corespondența cu cerințele Fazei 1

| Cerință | Rezultat |
|---|---|
| Structură monorepo | ✅ |
| Android Kotlin/Compose | ✅ build + rulare |
| Windows C#/.NET/WinUI 3 | ✅ build + rulare |
| Schelet server + Compose | ✅ cod + config + **stack real pe ZimaOS** |
| Contracte partajate versionate | ✅ OpenAPI + JSON Schema + validator |
| Migrații SQLite Android/Windows + DB server | ✅ Room v1, EF SQLite, EF PostgreSQL |
| Strat de configurare editabil | ✅ Android + Windows |
| Navigare + design system | ✅ ambele aplicații |
| Logging fără conținut | ✅ `AppLog` / fără logare de conținut |
| Teste, lint, instrucțiuni build | ✅ **40 teste**; `docs/BUILD_AND_TEST.md`, `docs/DEVELOPER_SETUP.md` |
| `.gitignore`, `.env.example`, setup | ✅ |
| Securitate transport | ✅ TLS 1.2/1.3, DB/API fără port public, pin CA |
| Coexistență ZimaOS | ✅ servicii existente neatinse |

---

## 12. Confirmare și acceptare

- **Commit de referință:** `dfb3d2e` — `docs: resolve environment blockers (PATH, ZimaOS compose, real PostgreSQL)`.
- **Faza 1 este implementată, construită, verificată end-to-end și acceptată de utilizator la 24 noiembrie 2026.**
- **Faza 2 este autorizată, dar nu a fost începută.**
- Nu s-au adăugat funcții de înregistrare, sync, AI sau PDF.
- Nu există credențiale, token-uri sau apeluri către servicii AI cloud în repo.
- Stack-ul ZimaOS rulează (`db`, `api`, `caddy`); `api` și `db` nu au port public.

**Acceptat:**

- [x] **A1** — `compileSdk 37.1` (necesar pentru Compose 1.13).
- [x] **A2** — SharedPreferences pentru preferințe ne-secrete.
- [x] Structura `server/src/...` și soluțiile `.slnx`.
- [x] Acceptarea acestui raport.
- [x] **Autorizarea Fazei 2** (implementarea începe la confirmarea de start).

Detalii suplimentare: [PHASE_01_REVIEW.md](PHASE_01_REVIEW.md) și [BUILD_AND_TEST.md](../docs/BUILD_AND_TEST.md).
