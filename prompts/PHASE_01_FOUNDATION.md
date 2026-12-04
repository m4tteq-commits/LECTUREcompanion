# FAZA 1 — Fundația repository-ului și a aplicațiilor native

## Instrucțiune de execuție

Execută exclusiv Faza 1, pe baza arhitecturii aprobate în Faza 0. Nu începe înregistrarea reală, sincronizarea completă sau integrarea AI. Construiește fundația verificabilă pe care se vor adăuga aceste funcții.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, `docs/ARCHITECTURE.md`, `docs/TECH_STACK.md`, `docs/DATA_MODEL.md`, `docs/API_CONTRACT.md` și ADR-urile aprobate. Inspectează repository-ul și păstrează orice cod existent care este valid.

## Obiective

1. Creează structura monorepo convenită în arhitectură, fără duplicare inutilă.
2. Inițializează proiectul Android nativ Kotlin/Jetpack Compose.
3. Inițializează aplicația Windows nativă C#/.NET/WinUI 3.
4. Creează scheletul serviciului ZimaOS și configurația Docker Compose, dar fără să pretinzi că sincronizarea este completă.
5. Definește contractele partajate (OpenAPI/JSON Schema sau formatul ales în Faza 0), versionate și validate automat.
6. Creează schemele de migrare SQLite pentru datele locale Android și Windows. Dacă serverul va avea DB proprie, creează și migrarea inițială.
7. Implementează stratul de configurare: adresa serverului, port, preferințe de limbă, cale fișiere, profiluri și opțiuni offline. Valorile implicite trebuie să fie editabile.
8. Creează navigarea de bază și design system-ul comun conceptual: paletă, tipografie, spațiere, componente, stări loading/error/empty. Aplicațiile rămân native și nu împart UI cross-platform.
9. Configurează logging local fără conținutul audio, transcripturilor sau prompturilor.
10. Configurează teste automate minime, formatare/lint și instrucțiuni de build.
11. Creează `.gitignore`, `.env.example` fără secrete și documentația de developer setup.

## Ecrane/structuri minimale

**Android:** Home placeholder funcțional pentru navigare, Bibliotecă, Setări, componente reutilizabile și strat local de date.

**Windows:** fereastră principală, navigare laterală, Dashboard placeholder, Bibliotecă placeholder, AI/Setări placeholder, strat local de date și servicii injectabile.

**Server:** schelet de aplicație, health endpoint, configurație Docker Compose, volume persistente și healthcheck. Nu expune serviciul public.

## Livrabile

- Structura completă a repository-ului.
- Aplicația Android construibilă și pornibilă, cu navigarea inițială.
- Aplicația Windows construibilă și pornibilă, cu shell-ul inițial.
- Serviciul server cu health endpoint și Compose verificabil.
- Contracte partajate și migrații inițiale.
- `docs/DEVELOPER_SETUP.md`, `docs/BUILD_AND_TEST.md` și actualizări ale documentației arhitecturii.
- Teste pentru parsarea/validarea contractelor și inițializarea bazelor de date.

## Criterii de acceptare

- Build-ul Android trece sau limitările mediului sunt demonstrate și documentate.
- Build-ul Windows trece sau limitările mediului sunt demonstrate și documentate.
- `docker compose config` validează configurația serverului.
- Contractele partajate se validează automat.
- Aplicațiile pornesc fără ecrane goale/erori fatale și navigarea de bază funcționează.
- Nu există credențiale reale în repository și nu există apeluri către AI cloud.
- Nicio funcție din fazele următoare nu este prezentată fals ca finalizată.

## Raport și oprire

Actualizează `PHASE_TRACKER.md`, generează raportul și listează exact comenzile și rezultatele de build/test. Nu începe Faza 2.
