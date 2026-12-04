# Predare de context — după Faza 1

- **Faza încheiată:** 1 — Fundația repository-ului și a aplicațiilor native
- **Commit Git:** `8227492` (`feat: phase 1 foundation`); `dfb3d2e` (blocaje de mediu — referință); `1f8b4c5` (verificare deployment/TLS/pinning). Baseline Faza 0: `e7c425f`.
- **Structura adăugată:** `android/`, `windows/`, `server/`, `shared/`, `scripts/`
- **Decizii noi:** vezi `reports/PHASE_01_REVIEW.md` (compileSdk 37.1, SharedPreferences, `server/src`, `.slnx`) și `PHASE_TRACKER.md` D-020…D-022 (TLS Caddy, volum PostgreSQL 18, pin pe CA).
- **Contracte:** `shared/openapi/lecturecompanion.v1.yaml`, `shared/schemas/`, `shared/examples/`
- **Comenzi verificate:** build Android/Windows/server, **40 teste**, rulare aplicații, stack ZimaOS complet
- **Deployment ZimaOS:** rulează `lecturecompanion-db-1`, `-api-1`, `-caddy-1`; Caddy `0.0.0.0/[::]:18443`; api/db fără port public; TLS 1.2/1.3; pin CA `0QAC…41t8=`; migrare `InitialCreate`; persistență verificată
- **Probleme nerezolvate:** teste instrumentate Android și Xiaomi 14 fizic — Faza 2; pinning în clienți, backup/restore și rotația CA — Faza 3; Docker Desktop local opțional
- **Blocaje rezolvate (confirmate de utilizator, 24 nov. 2026):** `PATH` curățat permanent; Compose v5.8.0 pe ZimaOS; stack complet + PostgreSQL real + TLS
- **Pași manuali efectuați:** emulator Android, aplicația Windows, server local, deployment ZimaOS
- **Următoarea fază autorizată:** Faza 2 — **acceptată de utilizator 24 nov. 2026**, implementarea începe la confirmarea de start

## Stare deployment ZimaOS

- Director: `/DATA/AppData/lecturecompanion/app` (surse server + `.env` generat, nu în repo).
- Compose: `/DATA/AppData/lecturecompanion/bin/docker-compose` (v5.8.0).
- Imagine API: `lecturecompanion-api:latest`, construită manual fiindcă lipsește `buildx`; `up -d` o folosește direct.
- Migrarea nu este automată: `dotnet ef database update` dintr-un container SDK atașat la `lecturecompanion_lc_internal`.
- Pin-ul de pairing se ia din **CA**, nu din leaf:
  `docker cp lecturecompanion-caddy-1:/data/caddy/pki/authorities/local/root.crt ./root.crt`
  apoi `py scripts/spki_pin.py root.crt`.
- Oprire/pornire: `"$LC" stop` / `"$LC" start`; `down` fără `-v` păstrează datele și CA-ul.

## Fișiere de citit de următorul agent

1. `EXECUTION_RULES.md`
2. `MASTER_SPEC.md`
3. `docs/ARCHITECTURE.md`
4. `docs/TECH_STACK.md`
5. `docs/DATA_MODEL.md`
6. `docs/ANDROID_RECORDING.md`
7. `docs/SECURITY_DESIGN.md`
8. `docs/BUILD_AND_TEST.md`
9. `docs/DEVELOPER_SETUP.md`
10. `reports/PHASE_01_REPORT.md`
11. `reports/PHASE_01_REVIEW.md`
12. `prompts/PHASE_02_ANDROID_CAPTURE.md`
13. `PHASE_TRACKER.md`

## Note pentru Faza 2

- Nu modifica arhitectura aprobată; adaugă module `:feature:capture`, `:feature:notes` și migrări Room versionate.
- Înregistrarea rămâne AAC ADTS segmentat + remux lossless M4A; originalul ADTS se păstrează.
- Foreground service `microphone`, pornire din Activity vizibilă, fără `START_STICKY`.
- Testele de 2 h și 3 h se fac pe Xiaomi 14 real, nu pe emulator.
- Nu porni sincronizarea și nu adăuga AI.
- Rulează testele Android direct: `cd android; .\gradlew.bat testDebugUnitTest` (problema `PATH` a fost rezolvată); `scripts/android.ps1` rămâne ca rezervă.
- Păstrează `.gitignore` actualizat pentru fișiere audio și exporturi.
