# Review — Faza 1

**Data:** 24 noiembrie 2026
**Obiect:** verificarea implementării Fazei 1 înainte de acceptare
**Concluzie:** implementarea este completă pentru scopul fazei, cu **4 abateri minore documentate** mai jos; stack-ul ZimaOS a fost pornit și verificat real (TLS, migrare, persistență, coexistență). **Faza 1 este acceptată (24 nov. 2026); Faza 2 este autorizată, dar nu a fost începută.**

---

## 1. Verificări efectuate

| Verificare | Metodă | Rezultat |
|---|---|---|
| Build Android | `gradlew :app:assembleDebug` | ✅ |
| Teste Android | `testDebugUnitTest` | ✅ 16/16 |
| Build Windows | `dotnet build LectureCompanion.slnx` | ✅ 0 warnings |
| Teste Windows | `dotnet test` | ✅ 17/17 |
| Build server | `dotnet build LectureCompanion.Server.slnx` | ✅ 0 warnings |
| Teste server | `dotnet test` | ✅ 3/3 |
| Contracte | `scripts/validate_contracts.py` + pytest | ✅ |
| Politici Compose + TLS | `scripts/validate_compose.py` | ✅ |
| Rulare Android | emulator API 37, UI Automator | ✅ fără crash |
| Rulare Windows | proces + fișier DB | ✅ |
| Rulare server | Kestrel + HTTP | ✅ |
| `docker compose config` | ZimaOS, Compose v5.8.0 | ✅ exit 0 |
| ZimaOS | inventar read-only pe `192.168.1.134` | ✅ inventariat; Compose instalat (binar standalone) |
| PostgreSQL real | container temporar + tunel SSH | ✅ migrare + 5 tabele + `/readyz` 200 |
| `PATH` Gradle | `gradlew.bat` direct | ✅ 16 teste, fără helper |
| Stack complet ZimaOS | `docker-compose up -d` | ✅ `db`, `api`, `caddy` healthy/up |
| Porturi | `ss -ltn`, `docker ps` | ✅ Caddy `0.0.0.0/[::]:18443`; api/db fără port public |
| TLS | handshake real | ✅ 1.2 și 1.3, SAN IP, lanț CA |
| Pin CA | `spki_pin.py` + restart/recreare | ✅ stabil `0QAC…41t8=` |
| Migrare în stack | `dotnet ef database update` | ✅ `InitialCreate`, 5 tabele |
| Persistență | `down` + `up` | ✅ date + CA păstrate |
| Coexistență | ID-uri containere înainte/după | ✅ 15 existente neschimbate |

---

## 2. Abateri de la plan (și justificare)

### A1. `compileSdk 37` → **37.1**

Compose BOM 2026.11.01 aduce Compose 1.13, care cere `compileSdk 37.1`. Platforma a fost instalată cu `sdkmanager`. Este o versiune minoră în familia API 37, nu o schimbare de target: `targetSdk` rămâne 36, `minSdk` 34.

**Decizie necesară:** confirmă `compileSdk 37.1` sau coborâm BOM-ul la 2026.09.00 (Compose 1.12) pentru a păstra 37.0.

### A2. SharedPreferences în loc de DataStore

Tabelul din `TECH_STACK.md` propunea DataStore. Implementarea folosește `SharedPreferences` pentru preferințe **fără secrete**, cu un codec pur testabil. DataStore ar adăuga un dependency și asincronizare pentru un câștig mic în Faza 1.

**Regulă respectată:** tokenurile nu intră niciodată aici; ele vor folosi Keystore în Faza 3.

**Decizie necesară:** acceptă SharedPreferences pentru preferințe sau migrăm la DataStore în Faza 2.

### A3. Server în `server/src/LectureCompanion.Server`

Proiectul a fost mutat în subfolder pentru a evita globbing-ul fișierelor de test în proiectul Web și pentru a respecta layout-ul .NET standard. `docs/ARCHITECTURE.md` a fost actualizat.

### A4. Soluții `.slnx`

SDK-ul .NET 10 creează implicit `.slnx`, nu `.sln`. Documentația și comenzile folosesc `.slnx`.

### Neabateri notabile

- `LocalAI` nu are încă proiect shell; este introdus în Faza 5, când există contractul engine-ului. Nu este necesar pentru criteriile Fazei 1.
- Modulele Android `feature/capture`, `feature/notes`, `feature/sync` nu există încă; apar în fazele 2–3. Structura `core` este pregătită.
- `samples/` nu a fost creat; nu există fixture-uri necesare încă.

---

## 3. Ce este demonstrat vs. doar proiectat

| Element | Stare |
|---|---|
| Build-uri Android/Windows/server | **demonstrate** |
| Teste unitare/integrare | **demonstrate** |
| Pornirea aplicațiilor | **demonstrată** |
| UI navigare + setări persistente | **demonstrate pe emulator** |
| DB locală creată cu migrări | **demonstrată** (Android schema export, Windows fișier real) |
| Contracte validate | **demonstrat** |
| Compose validat de Docker | **demonstrat** — `config -q` real pe ZimaOS (Compose v5.8.0) |
| PostgreSQL real | **demonstrat** — migrare `InitialCreate`, 5 tabele, `/readyz` 200 |
| Deployment complet | **demonstrat** — `db`, `api`, `caddy` healthy; persistență după `down`/`up` |
| TLS 1.2/1.3 + SAN + lanț CA | **demonstrat** — handshake real, verificat cu `root.crt` |
| Pin SPKI CA | **demonstrat** — stabil la restart/recreare; pinning-ul în clienți este Faza 3 |
| Înregistrare audio | **neîncepută** (Faza 2) |
| Sync/pairing | **neînceput** (Faza 3) |
| Backup/restore | **neînceput** (Faza 3) |
| AI/PDF | **neîncepute** (Fazele 5–6) |

Nicio funcție viitoare nu este afișată ca finalizată în UI sau documentație.

---

## 4. Riscuri tehnice rămase

| Risc | Impact | Mitigare |
|---|---|---|
| `PATH` cu ghilimele rupe testele Gradle | mediu local | ✅ rezolvat permanent (curățat în registry); helper păstrat ca rezervă |
| Compose cere 37.1 | build blocat pe altă stație | documentat; `sdkmanager` poate instala platforma |
| Docker/Compose nevalidat | deployment eșuat | ✅ eliminat: stack real pe ZimaOS, `up -d`, TLS, migrare, persistență |
| Certificat leaf se rotește cu cheie nouă | pinning pe leaf ar cere re-pairing des | ✅ pin pe **CA**; `spki_pin.py`; documentat în SECURITY_DESIGN |
| `buildx` lipsește pe ZimaOS | `docker-compose build` eșuează | imagine construită manual din pașii `Dockerfile`; `up -d` folosește imaginea |
| PostgreSQL 18 cu volum greșit | DB nu pornește | ✅ montaj la `/var/lib/postgresql`; verificat de validator |
| WinUI unpackaged | fără instalare MSIX | packaging în Faza 8 |
| `List` icon deprecated | warning eliminat | s-a folosit `AutoMirrored` |

### 4.1 Defecte găsite în timpul deployment-ului (și corectate)

1. `auto_https off` dezactiva și emiterea certificatului → `auto_https disable_redirects`.
2. Clienții pe IP nu trimit SNI → `default_sni {$LC_TLS_HOST}` + site explicit.
3. `postgres:18-alpine` refuza volumul la `/var/lib/postgresql/data` → montaj la `/var/lib/postgresql`.
4. Serverul nu migrează la startup → pas explicit `dotnet ef database update`, documentat.
5. `buildx` absent → imagine API construită manual, `up -d` folosește imaginea existentă.

### 4.2 Teste mutate explicit în Faza 2 (Xiaomi 14 fizic)

Testele cu microfon real, foreground service, ecran blocat, HyperOS battery/autostart, întreruperi, durată 2–3 h și recuperare după reboot **nu** sunt criterii de acceptare pentru Faza 1. Sunt documentate în `docs/BUILD_AND_TEST.md` §7.1 și programate pentru Faza 2. Pairing-ul și sync-ul real rămân în Faza 3.

---

## 5. Verificare manuală recomandată

1. Deschide aplicația Windows și parcurge toate cele 4 pagini.
2. Salvează setări și verifică `%LOCALAPPDATA%\LectureCompanion\settings.json`.
3. Rulează emulatorul, instalează APK-ul, parcurge navigarea și salvează o adresă de server.
4. Rulează serverul local și verifică cele 3 endpoint-uri.
5. Rulează cele 4 comenzi de test din `docs/BUILD_AND_TEST.md`.
6. Verifică stack-ul ZimaOS: `https://192.168.1.134:18443/healthz`, `/readyz`, `/api/v1/version`.
7. Calculează pin-ul CA cu `py scripts\spki_pin.py root.crt` și compară cu `0QAC…41t8=`.

---

## 6. Decizii acceptate

- [x] **A1** — `compileSdk 37.1` (necesar pentru Compose 1.13).
- [x] **A2** — SharedPreferences pentru preferințe ne-secrete.
- [x] Structura `server/src/...` și soluțiile `.slnx`.
- [x] Acceptarea raportului `reports/PHASE_01_REPORT.md`.
- [x] **Autorizarea Fazei 2** (acordată 24 nov. 2026; implementarea începe la confirmarea de start).

**Acceptat de utilizator:** 24 noiembrie 2026.

Blocajele 1–3 au fost **confirmate de utilizator** pe 24 noiembrie 2026. D-019 (Compose pe ZimaOS), D-020 (TLS Caddy), D-021 (volum PostgreSQL 18) și D-022 (pinning pe CA) sunt aplicate și documentate.

---

## 7. Confirmare

**Faza 1 este acceptată (24 noiembrie 2026). Faza 2 este autorizată, dar nu a fost începută.** Nu s-a scris cod de captură audio, sync, AI sau PDF. Repository-ul este într-o stare buildabilă, testată (40 de teste) și cu stack-ul ZimaOS verificat.

**Stare Git:** `dfb3d2e` rămâne commitul de referință pentru blocajele de mediu; verificarea completă este în `1f8b4c5`. Niciun secret nu a fost adăugat în repo.
