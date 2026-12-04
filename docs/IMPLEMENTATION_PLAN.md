# Plan de implementare pe faze (1–8)

> **Statut:** plan propus în Faza 0. Fiecare fază se încheie cu build/teste reale, raport și oprire.
> **Regulă:** nu se începe faza următoare fără acceptarea explicită a utilizatorului.

## 1. Dependențe între faze

```mermaid
flowchart LR
    F0["Faza 0<br/>Arhitectură"] --> F1["Faza 1<br/>Fundație"]
    F1 --> F2["Faza 2<br/>Android capture"]
    F1 --> F3["Faza 3<br/>Server + sync"]
    F3 --> F4["Faza 4<br/>Windows workspace"]
    F2 --> F4
    F4 --> F5["Faza 5<br/>AI local"]
    F5 --> F6["Faza 6<br/>Studio + PDF"]
    F6 --> F7["Faza 7<br/>RAG + voce"]
    F7 --> F8["Faza 8<br/>Hardening + release"]
    F3 -.->|"blob-uri + auth"| F7
```

- Fazele 2 și 3 pot fi dezvoltate în paralel, dar agentul lucrează secvențial.
- Faza 4 are nevoie de date reale din Faza 2 și de API-ul din Faza 3.
- Faza 5 poate începe cu fixtures după Faza 4, dar testele finale folosesc înregistrări reale.

## 2. Precondiții de mediu

| ID | Precondiție | Faze afectate | Acțiune |
|---|---|---|---|
| G1 | .NET SDK **10.0.404** (sau 10.0.x mai nou) | 1, 3, 4, 5, 6, 7, 8 | `winget install Microsoft.DotNet.SDK.10` (cu acord) |
| G2 | Docker Desktop + WSL2 **sau** SSH/Docker pe ZimaOS | 1, 3, 8 | instalare sau acces la server |
| G3 | Xiaomi 14 cu USB debugging | 2, 8 | acțiune fizică |
| G4 | Certificat TLS / pinning | 3, 4, 7 | Caddy CA internă sau certificat local |
| G5 | Descărcare modele AI | 5, 7 | acord explicit, multi-GB |
| G6 | Licență QuestPDF Community | 6 | acord explicit |

Fără G1, build-ul Windows/server rămâne „blocat de mediu”, nu „trecut”.
Fără G2, `docker compose config` nu poate fi declarat rulat; se poate valida pe ZimaOS dacă există acces SSH.

### 2.1 Baseline Git înainte de Faza 1

1. Se inițializează repository-ul o singură dată: `git init -b main`.
2. Primul commit conține **numai documentația** Fazei 0 + review-ul: `README.md`, `PHASE_TRACKER.md`, `docs/`, `reports/`, `templates/`, `prompts/`, `MASTER_SPEC.md`, `EXECUTION_RULES.md`.
3. Nu se adaugă cod, modele, audio, backup-uri, `.env` sau artefacte de build.
4. `.gitignore` complet se adaugă în Faza 1, înainte de primul build.
5. Commit-ul de baseline se creează **înainte** de orice cod de produs, ca punct de revenire pentru review.

## 3. Faza 1 — Fundația repository-ului

### Obiective

1. Monorepo conform arhitecturii, fără duplicare.
2. Android shell compilabil (AGP 9.3.1, Gradle 9.5.0, built-in Kotlin 2.4.21, KSP 2.3.12, compileSdk 37): Home, Bibliotecă, Setări, design system, Room inițial.
3. Windows shell compilabil: fereastră, navigare, Dashboard/Bibliotecă/Setări placeholder, DI, SQLite inițial.
4. Server shell: health/ready, configurare, Docker Compose, volume, fără sync complet.
5. Contracte OpenAPI 3.1 + JSON Schema + exemple, validate automat.
6. Migrații inițiale Android/Windows/server.
7. Configurare: server URL, port, limbă, directoare, profil, offline.
8. Logging local fără conținut; `.gitignore`, `.env.example`, developer setup.
9. Teste minime: contracte, inițializare DB, config.

### Structură minimă

```text
android/        app + core + feature shells
windows/        App, Core, Data, Services, LocalAI (shell), tests
server/         API, tests, Dockerfile, docker-compose.yml, .env.example
shared/         contracts/openapi, contracts/schemas, contracts/examples
docs/           arhitectură, setup, build, ADR-uri
scripts/        validare contracte, build, backup (schelet)
samples/        fixture-uri mici, fără date personale
reports/        rapoarte de fază
```

### Comenzi de verificare

```powershell
# Android
cd android
./gradlew --version
./gradlew :app:assembleDebug
./gradlew test
# verifică în output: Gradle 9.5.0, AGP 9.3.1, KGP 2.4.21, KSP 2.3.12

# Windows (după G1)
dotnet build windows/LectureCompanion.slnx
dotnet test windows/LectureCompanion.slnx

# Server (după G1)
dotnet build server/LectureCompanion.Server.slnx
dotnet test server/LectureCompanion.Server.slnx

# Contracte
py scripts/validate_contracts.py

# Docker (după G2)
docker compose -f server/docker-compose.yml config
```

### Criterii de acceptare

- Build Android trece sau limitarea este demonstrată cu output.
- Build Windows trece sau lipsește SDK-ul și este documentat.
- `docker compose config` trece sau Docker lipsește și este documentat.
- Contractele se validează automat.
- Aplicațiile pornesc fără erori fatale; navigarea de bază funcționează.
- Nu există credențiale, token-uri sau apeluri AI cloud.
- `PHASE_TRACKER.md` și raportul reflectă exact rezultatele.

### Ieșire

Se oprește. Utilizatorul verifică shell-urile, structura și contractele.

### Stare Faza 1 — implementată (24 noiembrie 2026)

| Criteriu | Rezultat |
|---|---|
| Build Android | ✅ `assembleDebug`, 16 teste |
| Build Windows | ✅ `dotnet build LectureCompanion.slnx`, 17 teste |
| Build server | ✅ `dotnet build LectureCompanion.Server.slnx`, 3 teste |
| `docker compose config` | ✅ rulat real pe ZimaOS (plugin Compose 2.32.4, exit 0) |
| Deployment complet ZimaOS | ✅ `db`+`api`+`caddy`, TLS 1.2/1.3, migrare, persistență |
| Contracte validate | ✅ OpenAPI 3.1 + JSON Schema + **4 teste pytest** |
| Aplicațiile pornesc | ✅ Android (emulator) și Windows (fereastră) |
| Fără credențiale / AI cloud | ✅ |
| Raport și tracker | ✅ `reports/PHASE_01_REPORT.md`, `PHASE_TRACKER.md` |

Detalii complete: [BUILD_AND_TEST.md](BUILD_AND_TEST.md). **Faza 1 acceptată; Faza 2 implementată și testată pe emulator și pe Xiaomi 14, cu acceptarea finală pending.**

## 4. Faza 2 — Android capture

### Obiective

1. Home cu buton dominant, materie rapidă, cursuri recente.
2. CRUD materii/lecții cu Room și migrații.
3. Motor real de înregistrare: `AudioRecord` + `MediaCodec` AAC + ADTS, segmente 10 min.
4. Foreground service `microphone`, notificare persistentă cu pauză/oprire.
5. Recuperare după crash/restart; scanare segmente.
6. Detectare spațiu, permisiuni, microfon ocupat, apeluri, audio focus.
7. Notițe rapide + bookmarks cu timestamp; opțional dictare locală (fără cloud).
8. Atașare fotografie cu permisiune la cerere.
9. Bibliotecă mobilă offline.
10. Ecran „După curs” cu stare locală și sync pending.
11. Instrucțiuni HyperOS pentru baterie/autostart.

### Teste

- Unitare: recorder state machine, segmentare, checksum, validări.
- Room: migrări, DAO, timestamp-uri, ștergere/restaurare.
- Emulator: pornire/oprire, pauză/reluare, UI, persistență după kill.
- Telefon real (manual): ecran blocat, 30+ min, apel, notificare, battery saver, restart, 2–3 h.

### Criterii de acceptare

- Fișier audio redabil, original păstrat.
- Notițele/bookmarks au timestamp corect și supraviețuiesc restartului.
- Înregistrarea nu depinde de server/internet.
- Build Android verificat; testele reale documentate separat.
- `docs/ANDROID_RECORDING.md` complet.

### Stare Faza 2 (24 noiembrie 2026)

| Element | Rezultat |
|---|---|
| Motor real | ✅ `AudioRecord` PCM 16-bit mono 48 kHz → `MediaCodec` AAC-LC 96 kbps → ADTS; remux lossless M4A |
| Foreground service | ✅ tip `microphone`, pornire din Activity, notificare cu Pauză/Reluare/Oprire, `START_NOT_STICKY` |
| Persistență | ✅ Room v2 + `MIGRATION_1_2`, repository-uri pentru materii, lecții, notițe, bookmarks, segmente |
| Recuperare | ✅ `.part` trunchiat/redenumit, segmente orfane reconciliate, lecții `RECORDING`→`INTERRUPTED`, M4A re-derivat |
| UI | ✅ Home, ecran înregistrare, notițe/bookmarks, bibliotecă offline, „După curs”, materii, HyperOS, Setări |
| Teste | ✅ **41 JVM + 9 instrumentate** (emulator); lint 0 erori |
| Xiaomi 14 | ✅ instalat și testat: 47 s captură, ecran stins **31 min 28 s**, force-stop, reboot, foto, Windows; rămân T4/T5/T9 |
| Test APK pe telefon | ❌ HyperOS respinge APK-ul de test instrumentat |

**Faza 2 nu este declarată acceptată** până când T4 (apel), T5 (microfon ocupat) și T9 (2–3 h) nu sunt închise sau acceptate explicit.

## 5. Faza 3 — Server ZimaOS și sincronizare

### Obiective

1. API ASP.NET Core conform contractului.
2. Docker Compose cu PostgreSQL 18, volume, healthcheck, `.env.example`; proiect izolat `lecturecompanion`.
3. Inventar ZimaOS înainte de instalare: arhitectură, RAM, disc, porturi, containere existente.
4. Adresă stabilă prin DHCP reservation; IP static doar ca fallback; porturi configurabile.
5. Pairing cu cod + aprobare + revocare + rotație token.
6. Sync feed, push idempotent, conflicte, tombstone.
7. Upload reluabil chunked + SHA-256 + Range download.
8. Admin dashboard minimal.
9. Client Android: setări server, test conexiune, pairing, coadă outbox, upload în fundal, retry/backoff, doar Wi-Fi.
10. TLS/pinning documentat și testat; pinning pe SPKI-ul CA, reînnoire leaf transparentă, rotație CA cu re-pairing.
11. Backup criptat (restic) + copie offline + restaurare documentată.
12. VPN (WireGuard/Tailscale) documentat; PostgreSQL fără port public; ZimaOS Remote Access respins.

### Teste

- Unitare: validare scheme, rev/conflict, hash, path traversal, token.
- Integrare: Postgres real în Docker; pairing complet; push/pull; upload întrerupt/reluat; checksum mismatch; revocare.
- Android: sync offline → online, reluare după kill, fără duplicate.
- Manual: ZimaOS install, restart, volume persistence.

### Criterii de acceptare

- `docker compose config` valid.
- Server pornește, datele persistă după restart.
- Dispozitiv asociat/revocat.
- Fișier audio test transferat integral, checksum corect, fără duplicate.
- Server oprit → Android păstrează local și reia.
- Fără acces public implicit, fără secrete în cod.
- PostgreSQL nu are port public; serviciile existente de pe ZimaOS nu sunt afectate.
- Backup criptat și restaurare de test reușită.

## 6. Faza 4 — Windows workspace

### Obiective

1. Shell premium, navigare laterală, redimensionare, tastatură.
2. Dashboard cu date reale (fără status AI simulat).
3. CRUD semestre/materii/lecții/etichete.
4. Bibliotecă: căutare, filtre, sortare, arhivare/restaurare.
5. Detalii lecție: notițe, bookmarks, atașamente, stare sync.
6. Import audio/documente/imagini cu validare; originalul nu se modifică.
7. Player: play/pause, seek, viteză, timeline, bookmarks/notițe.
8. Transcript viewer placeholder onest (fără text fabricat).
9. Client sync Windows: pairing, changes feed, download/upload, resume, checksum.
10. Conflicte vizuale fără pierderi.
11. Căutare full-text locală.
12. Setări: server, directoare, sync, temă, limbă, stocare.
13. Shortcut-uri.

### Teste

- Unitare: servicii, view models, sync state, import validation.
- Integrare: SQLite, API, playback metadata.
- Manual: restart persistence, player cu fișiere reale, layout la 100/125/150%.

### Criterii de acceptare

- Build Windows verificat.
- Materii/lecții persistă după restart.
- Audio importat se redă; timeline funcțional.
- Înregistrare Android apare în bibliotecă cu fișier intact.
- Notițe/bookmarks corecte.
- Server offline nu blochează biblioteca.
- Funcțiile inexistente sunt marcate clar.

## 7. Faza 5 — AI local

### Obiective

1. Engine separat, API loopback, cheie, joburi persistente.
2. Model manager: catalog, licență, hash, instalare cu consimțământ, ștergere.
3. Detectare hardware + profiluri Eficient/Echilibrat/Calitate.
4. ASR local cu segmentare, timestamp-uri, limbă auto/RO.
5. Transcript editor cu păstrare raw + edited.
6. LLM local pentru rezumat, capitole, definiții, formule, exemple, concluzii, întrebări, glosar.
7. Separare „Din curs” / „Explicație AI” / „De verificat”.
8. Regenerare pe secțiune, niveluri și stiluri.
9. Progres, anulare, retry, reluare după restart.
10. Fără apeluri externe; loguri fără conținut.

### Teste

- Unitare: chunking, schema output, validare citări, job state.
- Integrare: fixtures audio RO/EN, restart job, model missing, OOM simulat.
- Benchmark real pe RTX 2060: RTF, tokens/s, RAM/VRAM, încărcare.

### Criterii de acceptare

- Audio test transcris fără internet.
- Timestamp-uri coerente cu playerul.
- Job oprit/reluat fără duplicate.
- Lecția separă sursa de explicațiile AI.
- Modelul nu se descarcă fără acord.
- Performanța raportată este măsurată, nu estimată.

## 8. Faza 6 — Studio de învățare și PDF

### Obiective

1. Editor de lecții cu secțiuni reordonabile, versionare, revenire.
2. Regenerare selectivă fără pierderea editărilor.
3. Inserare imagini, formule, tabele, casete.
4. Link la timestamp din editor.
5. Flashcards + repetare spațiată.
6. Quiz-uri (grilă, A/F, răspuns scurt) + explicații + statistici.
7. Task-uri/teme + reminder local.
8. PDF offline: A4, copertă, cuprins, antet/subsol, paginare, metadate, diacritice, fonturi OFL.
9. Trei șabloane: notițe, material, fișă examen.
10. Preview + selecție secțiuni + transcript opțional.
11. Istoric exporturi.

### Teste

- PDF scurt/lung, diacritice `ă â î ș ț`, formule, tabele, imagini, page breaks.
- Versionare, regenerare secțiune, persistență după restart.
- Export fără internet (monitorizare rețea).

### Criterii de acceptare

- Editările persistă; regenerarea nu suprascrie alte secțiuni.
- Flashcards/quiz salvate și study flow funcțional.
- PDF corect vizual și lingvistic.
- Exportul reflectă ultima versiune salvată.

## 9. Faza 7 — RAG, chat și voce

### Obiective

1. Index local: FTS5 + embeddings, incremental, reconstruibil.
2. Extracție locală PDF/DOCX/PPTX/TXT/MD cu pagini/slide-uri.
3. Căutare hibridă + filtre de context.
4. Chat cu istoric, surse, mod „doar din curs” și „cunoștințe generale”.
5. Refuz explicit când nu există sursă.
6. ASR + LLM + TTS local; push-to-talk; indicator microfon; întrerupere TTS.
7. Comenzi vocale cu confirmare pentru modificări.
8. API local opțional Android → laptop, dezactivat implicit.
9. Fără microfon automat, fără ascultare în fundal.

### Teste

- Retrieval pe corpus fixture; citări verificabile.
- Mod „doar din curs” fără sursă → refuz.
- Voce: latență, text afișat, oprire, barge-in (dacă e stabil).
- Android offline când laptopul lipsește.

### Criterii de acceptare

- Căutarea returnează fragmente relevante cu sursă.
- Răspunsurile din curs au citări; fără sursă → declară lipsa.
- Chat/voce funcționează offline după instalarea modelelor.
- Microfonul nu pornește automat.
- Comenzile sensibile cer confirmare.
- Fără fallback cloud.

## 10. Faza 8 — Hardening și release

### Obiective

1. Audit funcțional pe toate fluxurile.
2. Teste complete: unitare, integrare, UI, contracte, E2E.
3. Teste 2–3 h, fișiere mari, spațiu redus, restart.
4. Securitate: auth, token, rate limit, path traversal, loguri, dependențe.
5. Backup/restore demonstrat.
6. Performanță: CPU/RAM/VRAM, timp ASR/LLM, UI responsiveness.
7. APK, MSIX, Docker Compose final, `.env.example`.
8. Documentație: USER_GUIDE, TROUBLESHOOTING, BACKUP_RESTORE, SECURITY, RELEASE_NOTES.
9. Licențe și atribuiri; fără modele mari în pachet.
10. Checklist final de acceptanță.

### Test end-to-end obligatoriu

1. Materie nouă pe Android.
2. Înregistrare sample audio RO.
3. Două notițe + trei bookmarks.
4. Salvare locală.
5. Sync prin ZimaOS.
6. Checksum + redare Windows.
7. Transcriere locală cu timestamp.
8. Lecție generată.
9. Flashcards + quiz.
10. Întrebare chat cu sursă.
11. Voce + TTS.
12. Editare + PDF.
13. Verificare pe telefon.
14. Server oprit → offline → reluare.
15. Backup + restore.

### Criterii de acceptare

- Fluxul complet funcționează sau blocajele de hardware sunt raportate transparent.
- Build-uri instalabile create și verificate.
- Testele critice trec; eșecurile sunt listate.
- Backup/restore demonstrat.
- Fără AI cloud, secrete sau acces public accidental.
- Documentația permite instalarea și operarea.

## 11. Strategia de testare

| Nivel | Android | Windows | Server | Contracte |
|---|---|---|---|---|
| Unitare | JUnit, coroutines test | xUnit v3 | xUnit v3 | validator scheme |
| Persistență | Room in-memory + migrări | SQLite temp + migrări | Postgres Testcontainer | exemple JSON |
| UI | Compose UI, Espresso | WinUI UI tests (dacă fezabil) | — | — |
| Integrare | WorkManager, sync | sync client, player metadata | API + DB + blob | OpenAPI ↔ modele |
| E2E | emulator + telefon | Windows + server | Docker/ZimaOS | end-to-end |
| Manual | HyperOS, microfon, 2–3 h | layout, audio real | backup/restore | — |

**Regulă:** testele care necesită hardware real sunt marcate `manual` și nu sunt raportate ca trecute automat.

## 12. Definition of Done (fiecare fază)

1. Codul compilează sau blocajul de mediu este demonstrat cu output.
2. Testele relevante au fost rulate și rezultatele sunt în raport.
3. Funcțiile sunt reale, nu mock-uri; stările goale/erorile sunt tratate.
4. Documentația și `PHASE_TRACKER.md` sunt actualizate.
5. Nu există secrete, telemetrie sau apeluri cloud.
6. Faza următoare **nu** a fost începută.
7. Raportul folosește șablonul și listează limitările.
8. Utilizatorul are pași manuali clari.

## 13. Riscuri de plan

| Risc | Faza | Mitigare |
|---|---|---|
| .NET SDK lipsește | 1 | instalare cu acord; build-ul rămâne blocat până atunci |
| Docker lipsește | 1, 3 | validare pe ZimaOS sau instalare Docker |
| HyperOS oprește serviciul | 2 | teste reale, instrucțiuni baterie, foreground service corect |
| Pierdere audio la crash | 2 | ADTS segmente, recuperare, teste kill |
| Conflict sync complex | 3 | copii de conflict, teste, fără LWW |
| WinUI 3 packaging | 1, 4 | build unpackaged mai întâi, MSIX la release |
| 6 GB VRAM | 5 | profiluri, offload, benchmark, fallback CPU |
| Calitate RO | 5 | eșantioane reale, modele mai mari, corectare |
| PDF diacritice | 6 | fonturi OFL, teste automate |
| Timp de implementare | toate | MVP incremental, fără funcții avansate înainte de bază |

## 14. Ce urmează imediat după Faza 0

1. Utilizatorul revizuiește documentele și ADR-urile.
2. Utilizatorul aprobă sau cere modificări.
3. Se instalează .NET SDK 10 (G1) și, dacă se dorește validare locală, Docker (G2).
4. Abia apoi se trimite promptul pentru Faza 1.

**Faza 1 nu începe în această sesiune.**
