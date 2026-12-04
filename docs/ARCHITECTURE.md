# Arhitectura — Lecture Companion AI

> **Statut:** propunere tehnică pentru Faza 0, supusă aprobării. Nu conține implementare.
> **Legendă:** ✅ verificat în mediu · 🟡 decizie/recomandare · ⚠️ necesită confirmare pe hardware real.

## 1. Obiectiv și principii

Lecture Companion este un sistem personal, **offline-first**, format din două aplicații native și un server self-hosted:

- **Android** (Xiaomi 14, HyperOS): captură rapidă, fiabilă, în fundal; notițe, bookmarks și consultare.
- **Windows 11 (ASUS TUF Gaming A15 FA506IV)**: bibliotecă, player, **stația principală de inferență AI locală**, studio de studiu, PDF.
- **ZimaOS**: sincronizare, stocare, backup și coordonare; **nu** rulează inferență AI.
- **Local AI Engine** (Windows): proces separat, API loopback, modele locale.

### 1.1 Roluri hardware explicite

| Dispozitiv | Rol principal | Ce rulează | Ce nu rulează |
|---|---|---|---|
| **ASUS TUF Gaming A15 FA506IV** (Ryzen 7 4800H, RTX 2060 6 GB, 16 GB RAM) | stație principală de lucru și **inferență AI** | Windows app, Local AI Engine, ASR, LLM, TTS, VAD, embeddings, PDF, bibliotecă | nu este server de sync permanent |
| **Xiaomi 14** (Android/HyperOS) | captură audio, notițe, bookmarks, consultare rapidă | app Android, Room, WorkManager, player local | fără ASR/LLM/TTS greu; fără inferență principală |
| **ZimaOS** (LAN `192.168.1.134`, IP rezervat) | sincronizare, stocare, backup, admin | API, PostgreSQL, volume blob, restic, VPN | fără modele AI, fără GPU, fără inferență |

**Regulă:** dacă laptopul este oprit, Android continuă să înregistreze și să salveze local; ZimaOS continuă sincronizarea și stocarea pentru datele deja existente. Procesarea AI se reia când laptopul revine.

Principii obligatorii:

1. **Local-first.** Datele trăiesc pe dispozitiv; serverul este un mediu de schimb, nu singura sursă de adevăr.
2. **Nicio dependență cloud pentru AI.** Fără telemetrie, fără fallback extern, fără chei API.
3. **Originalul este sacru.** Audio-ul, transcriptul brut și fișierele importate nu sunt suprascrise de conținut generat.
4. **Separare explicită a conținutului.** „Conținut din curs”, „Explicație AI” și „De verificat” sunt câmpuri/statut distincte.
5. **Operații lungi sunt reluabile.** Coadă persistentă, progres, anulare, retry.
6. **Serverul nu este de încredere implicit.** Autentificare obligatorie, TLS, token-uri revocabile.
7. **Fără mock-uri în fluxuri reale.** Fiecare buton/endpoint livrat execută fluxul real sau este marcat explicit „neconfigurat”.

## 2. Contextul sistemului

```mermaid
flowchart LR
    subgraph TEREN["Dispozitive utilizator"]
        A["Xiaomi 14<br/>captură + consultare"]
        W["ASUS A15 / Windows 11<br/>bibliotecă + studio"]
        E["Local AI Engine<br/>ASUS A15, proces separat"]
    end

    subgraph LAN["Rețea locală privată"]
        P["Reverse proxy TLS<br/>opțional: Caddy"]
        S["Server ZimaOS<br/>ASP.NET Core 10"]
        DB[("PostgreSQL 18")]
        B[("Volume blob-uri")]
    end

    A -->|"HTTPS + token de dispozitiv"| P
    W -->|"HTTPS + token de dispozitiv"| P
    P --> S
    S --> DB
    S --> B
    W -->|"HTTP loopback + engine key"| E
    A -.->|"opțional, AI LAN<br/>după asociere explicită"| E
    E -.->|"inferență 100% locală"| L["CPU / RTX 2060"]
```

**Decizie:** aplicațiile nu comunică direct între ele. Orice schimb trece prin server (sau prin engine-ul local, pentru funcția opțională AI LAN). Asta simplifică securitatea, versionarea și recuperarea.

## 3. Containere și responsabilități

| Container | Responsabilitate | Ce NU face |
|---|---|---|
| Android app | captură audio, notițe, bookmarks, bibliotecă offline, coadă de sync | nu transcrie, nu generează lecții, nu stochează chei de server în clar |
| Windows app | bibliotecă, import, player, editor, sincronizare, export | nu rulează inferență în procesul UI |
| Local AI Engine | ASR, LLM, TTS, VAD, embeddings; manager de modele; joburi | nu are UI de produs, nu scrie direct în baza aplicației |
| Server ZimaOS | auth, pairing, sync, blob-uri, admin, backup | nu rulează modele AI, nu expune porturi public implicit |
| Contracte partajate | OpenAPI + JSON Schema + exemple | nu conțin logică |

## 4. Aplicația Android

### 4.1 Module

Structura **implementată** în Fazele 1–2:

```mermaid
flowchart TB
    subgraph ANDROID["android/"]
        APP[":app<br/>UI, navigare, capture, viewmodel-uri"]
        UI[":core:designsystem"]
        DOM[":core:domain"]
        DATA[":core:data"]
    end

    APP --> UI
    APP --> DOM
    APP --> DATA
    DATA --> DOM
```

- `:app` conține ecranele Compose, `RecordingService`, `AacRecorder` și viewmodel-urile.
- `:core:domain` este pur Kotlin/JVM: modele, state machine, ADTS, politici.
- `:core:data` conține Room v2, repository-uri, fișiere, recuperare și remux.
- Separarea în module `:feature:*` rămâne o evoluție posibilă, nu a fost făcută în Faza 2.

- **UI:** Jetpack Compose, Material 3, temă întunecată/luminoasă, navigare cu `navigation-compose`.
- **Arhitectură:** MVVM; `ViewModel` → `Repository` → `Room`/fișiere. Nu există încă un strat separat de `UseCase`.
- **Persistență:** Room (SQLite) pentru metadate; sistemul de fișiere pentru audio și atașamente.
- **Fundal:** `ForegroundService` tip `microphone` pentru înregistrare; `WorkManager` rămâne pentru sync în Faza 3.
- **Stocare securizată:** Android Keystore + AES-GCM pentru token-ul de dispozitiv; nu `SharedPreferences` în clar.
- **Fișiere audio:** în directorul privat al aplicației (`filesDir/recordings/...`); upload-ul vine în Faza 3.

### 4.2 Captura audio — decizie cheie

**Decizie:** `AudioRecord` (PCM 16-bit, mono, 48 kHz) → `MediaCodec` AAC-LC (96 kbps) → fișiere **ADTS AAC** segmentate (implicit 10 minute). ADTS este ales pentru că:

- fiecare segment este decodabil independent, fără un `moov` final;
- o cădere a procesului pierde cel mult segmentul curent, nu toată înregistrarea;
- după oprire, segmentele sunt remuxate **lossless** în M4A cu `MediaExtractor` + `MediaMuxer` pentru redare pe Windows;
- originalul ADTS rămâne păstrat.

Detalii în [ADR-0006](adr/ADR-0006-audio-capture.md).

### 4.3 Starea înregistrării

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Preparing: tap "Înregistrează"
    Preparing --> Recording: permisiuni + serviciu pornit
    Preparing --> Error: permisiune refuzată / microfon ocupat
    Recording --> Paused: pauză / pierdere audio focus
    Paused --> Recording: reluare
    Recording --> Finalizing: oprire
    Paused --> Finalizing: oprire
    Finalizing --> Ready: segmente finalizate + checksum
    Finalizing --> Recoverable: proces întrerupt
    Recoverable --> Ready: scanare + recuperare segmente
    Error --> Idle
    Ready --> [*]
```

## 5. Aplicația Windows

### 5.1 Module

```mermaid
flowchart LR
    subgraph WIN["windows/"]
        APP["LectureCompanion.App<br/>WinUI 3 + MVVM"]
        CORE["LectureCompanion.Core<br/>domeniu + contracte"]
        DATA["LectureCompanion.Data<br/>EF Core + SQLite"]
        SVC["LectureCompanion.Services<br/>import, player, sync, export"]
        AI["LectureCompanion.LocalAI<br/>engine separat"]
        TST["tests/"]
    end

    APP --> CORE
    APP --> SVC
    SVC --> CORE
    SVC --> DATA
    CORE --> DATA
    APP -.->|"HTTP loopback"| AI
    TST --> CORE
    TST --> DATA
    TST --> SVC
```

- **Shell:** fereastră principală cu navigare laterală, `NavigationView`, layout redimensionabil, suport tastatură.
- **MVVM:** `CommunityToolkit.Mvvm`, servicii injectate prin `Microsoft.Extensions.Hosting`.
- **Date:** EF Core 10 + SQLite; migrări versionate; index FTS5 pentru căutare.
- **Player:** `MediaPlayerElement` (Media Foundation) pentru M4A; waveform din peaks precalculați.
- **Import:** validare extensie + MIME + semnătură + dimensiune; copiere în bibliotecă fără modificarea originalului.
- **PDF:** QuestPDF, fonturi OFL cu diacritice românești.
- **Packaging:** MSIX single-project pentru release; build unpackaged pentru dezvoltare, dacă este necesar.

### 5.2 Separarea AI

Engine-ul rulează în **proces separat** (`LectureCompanion.LocalAI.exe`) și expune un API local. Aplicația UI nu încarcă modele, nu blochează thread-ul UI și poate afișa progresul din joburi. Un crash al modelului nu dărâmă aplicația.

## 6. Serverul ZimaOS

### 6.1 Deployment

```mermaid
flowchart TB
    subgraph ZIMA["ZimaOS — Docker Compose"]
        PROXY["Caddy (profil TLS)<br/>:8443"]
        API["API ASP.NET Core 10<br/>:8080 intern"]
        PG[("PostgreSQL 18<br/>volum pgdata")]
        BL[("Blob store<br/>volum blobs")]
        BK[("Backups<br/>volum backups")]
        PROXY --> API
        API --> PG
        API --> BL
        API -.->|"job periodic"| BK
        BK -.->|"pg_dump + tar + SHA-256"| PG
        BK -.-> BL
    end

    PHONE["Android"] -->|"HTTPS"| PROXY
    LAPTOP["Windows"] -->|"HTTPS"| PROXY
```

- **API:** ASP.NET Core 10 minimal API, OpenAPI versionat, Problem Details (RFC 9457).
- **DB:** PostgreSQL 18, o singură bibliotecă personală (single-owner); nu multi-tenant în v1.
- **Blob-uri:** content-addressed după SHA-256, imuabile, pe volum persistent.
- **Admin:** dashboard minimal pentru pairing, dispozitive, status, backup; autentificare cu parolă hash Argon2id din mediu.
- **Fără expunere publică:** compose-ul nu creează port-forwarding; accesul extern este documentat prin VPN (WireGuard/Tailscale), dezactivat implicit. **Remote Access** din ZimaOS (relay prin terț) nu se folosește pentru acest proiect.
- **TLS:** recomandat prin Caddy cu CA internă; aplicațiile fac pinning pe **SPKI-ul CA-ului intern** (leaf-ul se rotește automat). HTTP simplu este permis doar în development explicit.
- **Fără E2EE v1:** serverul poate citi audio, transcripturi, notițe, lecții, atașamente și metadate; lista completă este în [SECURITY_DESIGN.md](SECURITY_DESIGN.md), secțiunea 2.2.
- **Porturi:** API-ul public doar prin Caddy pe un port neutilizat (implicit candidat `18443`); HTTP intern `8080`; PostgreSQL **fără port public**. Porturile se verifică pe server înainte de fixare.
- **Izolare:** proiect Compose separat (`lecturecompanion`), rețea bridge proprie, volume proprii, fără `network_mode: host`, fără `privileged`, fără acces la GPU. Nu se modifică containerele, volumele sau rețelele existente.
- **Resurse:** înainte de configurarea finală se verifică CPU (arhitectură), RAM, disc, swap, Docker și porturile ocupate. Se aplică limite de memorie/CPU pentru a nu afecta serviciile existente.

### 6.2 Adresă stabilă, VPN și coexistență cu serviciile existente

**Adresă stabilă (recomandare):**

1. Se păstrează `192.168.1.134` ca adresă LAN, dar numai ca **valoare de configurare**, nu hardcodată.
2. Prima alegere este **DHCP reservation** pe router pentru MAC-ul interfeței ZimaOS. Este mai puțin riscantă decât un IP static setat pe server, pentru că routerul rămâne sursa de adevăr.
3. Dacă routerul nu permite rezervare, se setează IP static din **ZimaOS → Settings → Network**, cu mască, gateway și DNS. Schimbarea pe alt subnet deconectează sesiunea dashboard; se revine prin monitor/console.
4. Opțional, un nume local (`lecturecompanion.lan`) prin DNS-ul routerului sau mDNS; aplicațiile acceptă hostname sau IP. Nu se folosește un nume public.
5. Aplicațiile salvează URL-ul de bază și amprenta **CA-ului** la pairing; schimbarea adresei cere actualizarea setării, nu rebuild.

**Acces de la distanță:**

- **WireGuard** pe router sau pe un container dedicat, cu chei per dispozitiv; alternativ **Tailscale** cu ACL-uri și dezactivarea exit node.
- Se expune doar portul VPN ales; **nu** se expune PostgreSQL, API-ul intern sau dashboard-ul admin direct pe internet.
- `pg_hba.conf` permite doar rețeaua Docker internă și, dacă este strict necesar, VPN-ul; niciodată `0.0.0.0/0`.
- Se documentează explicit că ZimaOS „Remote Access” este un relay al producătorului și nu înlocuiește un VPN propriu.

**Coexistență:**

- Nu se oprește, nu se reconfigurează și nu se șterge niciun serviciu existent.
- Se inventariază containerele și porturile înainte de instalare; dacă portul implicit este ocupat, se alege altul din `.env`.
- Backup-ul proiectului include doar baza și volumele `lecturecompanion`, nu întregul server.
- Actualizările se fac prin `docker compose pull` + `up -d` doar pentru proiectul nostru.

Detalii operaționale: [ZIMAOS_DEPLOYMENT.md](ZIMAOS_DEPLOYMENT.md).

### 6.3 De ce ASP.NET Core și nu un server Python

- Același limbaj și aceleași tipuri de domeniu ca aplicația Windows.
- Runtime matur, container oficial, fără dependențe native fragile.
- Poate partaja contracte și modele cu clientul Windows.
- Python rămâne relevant doar ca unealtă de testare/validare, nu ca runtime de producție.

## 7. Engine-ul AI local

```mermaid
flowchart LR
    AUD["Audio original<br/>M4A / ADTS"] --> VAD["VAD local<br/>Silero"]
    VAD --> SEG["Segmente 30–60 s"]
    SEG --> ASR["ASR local<br/>whisper.cpp / Whisper.net"]
    ASR --> RAW["Transcript raw<br/>timestamp + încredere"]
    RAW --> EDIT["Corectare manuală"]
    EDIT --> LLM["LLM local<br/>llama.cpp / LLamaSharp"]
    LLM --> LESSON["Lecție structurată<br/>sursă + explicație AI"]
    LESSON --> IDX["Index local<br/>FTS5 + embeddings"]
    LESSON --> PDF["PDF offline<br/>QuestPDF"]
    LESSON --> TTS["TTS local<br/>Piper"]
    IDX --> RAG["RAG / chat cu surse"]
    RAG --> TTS
```

- **Proces separat**, rulează pe **ASUS A15 / Windows**, ascultă implicit doar pe `127.0.0.1`.
- **Cheie de engine** generată local, stocată prin DPAPI; header `X-Engine-Key`.
- **Joburi persistente** în SQLite-ul engine-ului: `queued`, `running`, `paused`, `failed`, `completed`, `cancelled`.
- **Un singur model greu încărcat simultan** (ASR sau LLM), cu descărcare după idle; TTS/VAD pot rula pe CPU.
- **Profiluri:** Eficient, Echilibrat, Calitate; modele concrete în [AI_DESIGN.md](AI_DESIGN.md).
- **Fără descărcare automată** de modele; catalog allowlisted + consimțământ + SHA-256 + licență afișată.
- **Fără cloud**, fără telemetrie, fără crash reporting extern.
- **Android nu rulează inferență grea.** Dictarea locală pe telefon nu este promisă în v1; `SpeechRecognizer` care apelează servicii cloud este interzis. O funcție opțională de dictare prin laptop se decide în Faza 7.

Detalii în [AI_DESIGN.md](AI_DESIGN.md).

## 8. Modelul de sincronizare

### 8.0 Proprietatea datelor

```mermaid
flowchart LR
    subgraph AND["Android"]
        R[("Room<br/>metadate + outbox")]
        FA[("Fișiere<br/>ADTS original")]
    end
    subgraph WIN["Windows"]
        WDB[("SQLite<br/>metadate + FTS5")]
        FW[("Bibliotecă<br/>M4A + atașamente")]
        CA[("Cache AI<br/>artefacte")]
    end
    subgraph SRV["Server ZimaOS"]
        PG[("PostgreSQL<br/>entități + change_log")]
        BL[("Blob-uri<br/>SHA-256")]
    end

    R -->|"outbox"| PG
    FA -->|"upload chunked"| BL
    PG -->|"changes feed"| WDB
    BL -->|"download verificat"| FW
    WDB -->|"job input"| CA
```

Fiecare dispozitiv are o copie locală completă a metadatelor. Serverul este punctul de schimb, nu singura sursă. Fișierele sunt imuabile și identificate prin conținut.

### 8.1 Principii

- Fiecare entitate are **ID UUIDv7** generat pe client, deci poate fi creată offline.
- Fiecare modificare acceptată de server primește un **`rev`** crescător pe entitate și un **`change_seq`** global.
- Clientul păstrează un **cursor** (`last_change_seq`) și o **outbox** persistentă.
- Conflictul nu este rezolvat silent prin last-write-wins; se creează o **copie de conflict**.
- Ștergerea este **logică** (tombstone), cu coș de gunoi și purge controlat.

### 8.2 Fluxul de sincronizare

```mermaid
sequenceDiagram
    autonumber
    participant A as Android
    participant DB as Room + outbox
    participant S as Server ZimaOS
    participant W as Windows

    A->>DB: salvează local (rev=0, op pending)
    A->>S: POST /sync/push (ops + base_rev)
    alt rev curent = base_rev
        S->>S: aplică, incrementează rev + change_seq
        S-->>A: applied + rev
        A->>DB: marchează op trimis
    else conflict
        S-->>A: conflict + current record
        A->>DB: creează copie de conflict + op nou
        A->>S: push copie
    end
    W->>S: GET /sync/changes?since=cursor
    S-->>W: changes + next_since
    W->>W: aplică în SQLite local
```

### 8.3 Upload reluabil

```mermaid
sequenceDiagram
    autonumber
    participant C as Client
    participant S as Server
    C->>S: POST /blobs/uploads {sha256, size, mime}
    alt blob există deja
        S-->>C: already_present
    else sesiune nouă
        S-->>C: upload_id, offset=0, chunk=8 MiB
        loop până la final
            C->>S: PATCH upload {Upload-Offset, chunk}
            S-->>C: offset nou
        end
        C->>S: POST upload/complete
        S->>S: verifică SHA-256 + size
        S-->>C: verified
    end
```

### 8.4 Offline și eșecuri

| Situație | Comportament |
|---|---|
| Server indisponibil | datele rămân local; outbox crește; UI arată „în așteptare” |
| Laptop indisponibil | Android continuă să înregistreze; Windows nu blochează biblioteca |
| Upload întrerupt | reluare de la `offset`; checksum final obligatoriu |
| Conflict metadata | copie de conflict + decizie explicită în UI |
| Ștergere | soft delete + coș 30 zile + tombstone 90 zile |
| Disc plin | oprire controlată înainte de a corupe fișierul; mesaj clar |
| Token revocat | sync se oprește; re-pairing necesar |

## 9. Fluxuri principale

### 9.1 Captură → sincronizare → procesare

```mermaid
sequenceDiagram
    autonumber
    actor U as Utilizator
    participant A as Android
    participant S as Server
    participant W as Windows
    participant E as Local AI Engine

    U->>A: alege materia + tap Înregistrează
    A->>A: foreground service + segmente ADTS
    U->>A: notițe / bookmarks cu timestamp
    U->>A: oprire
    A->>A: finalizează segmentele + SHA-256
    A->>S: push metadate + upload blob-uri
    S-->>A: confirmare checksum
    S-->>W: changes feed
    W->>W: importă în bibliotecă
    U->>W: pornește transcrierea
    W->>E: job ASR
    E-->>W: transcript cu timestamp
    W->>E: job sumarizare
    E-->>W: lecție structurată
    W->>S: push lecție + materiale
    S-->>A: lecția apare pe telefon
```

### 9.2 Generare lecție și PDF

1. Utilizatorul deschide lecția pe Windows.
2. Transcriptul brut este păstrat; editările merg într-o versiune separată.
3. LLM-ul primește doar fragmente din transcript, cu instrucțiuni de grounding.
4. Fiecare afirmație importantă primește referință la segment/timestamp, dacă există.
5. Editorul păstrează versiunea AI și versiunea editată.
6. PDF-ul se generează din **starea curentă** a editorului, cu șablonul ales.

### 9.3 RAG și voce

- Index local: FTS5 + embeddings; chunk-uri legate de document/pagină/timestamp.
- Răspunsurile citează sursa; modul „doar din curs” refuză dacă nu există suport.
- Voce: push-to-talk implicit; ASR → LLM → TTS; microfonul nu pornește automat.
- Comenzile care modifică date cer confirmare vizibilă.

## 10. Limite și non-obiective

- **Fără multi-user.** Serverul deservește o singură persoană; nu există conturi publice.
- **Fără cloud AI.** Nicio funcție principală nu depinde de internet.
- **Fără diarizare obligatorie.** Se evaluează doar dacă rulează rezonabil pe 6 GB VRAM; identitățile reale nu sunt inferate.
- **Fără E2EE în v1.** Serverul este considerat trusted; criptarea end-to-end este documentată ca extensie viitoare, cu consecințe clare.
- **Fără promisiuni de performanță.** Toate cifrele AI sunt estimate până la benchmark real.

## 11. Observabilitate și loguri

- Loguri locale rotative, doar metadate tehnice: `job_id`, `entity_type`, `duration_ms`, `error_code`, `device_id` pseudonimizat.
- **Interzis în loguri:** text de curs, audio, transcript, prompturi, token-uri, căi cu nume de fișiere personale.
- Server: request log cu metodă, rută, status, durată, `request_id`; fără body.
- Metrici simple: dimensiune outbox, ultimul sync, spațiu liber, stare DB, joburi eșuate.
- Audit local pentru acțiuni importante: pairing, revocare, ștergere, export, backup.

## 12. Riscuri de arhitectură

Vezi [RISK_REGISTER.md](RISK_REGISTER.md). Cele mai importante:

1. Restricțiile HyperOS pot opri serviciul de înregistrare → test obligatoriu pe telefon real.
2. 6 GB VRAM pot limita LLM-ul de calitate → încărcare secvențială și CPU fallback.
3. Conflictul de metadate poate genera duplicate → copii explicite, nu LWW.
4. Lipsa Docker/.NET SDK în mediu → pași manuali înainte de Fazele 1/3.
5. Sincronizarea fișierelor mari poate eșua → chunking, checksum, resume, teste de întrerupere.

## 13. Matrice de acoperire a specificației

| Funcție din `MASTER_SPEC.md` | Unde este acoperită | Fază |
|---|---|---|
| Înregistrare fundal, pauză/reluare, recuperare | Android + ADR-0006 | 2 |
| Notițe rapide, bookmarks, foto tablă | Android + DATA_MODEL | 2 |
| Bibliotecă mobilă offline | Android | 2 |
| Dashboard, bibliotecă, CRUD, arhivare | Windows | 4 |
| Import audio/documente/imagini | Windows + SECURITY_DESIGN | 4 |
| Player cu timeline, bookmarks, transcript | Windows | 4 |
| Pairing, sync incremental, upload reluabil, checksum | Server + ADR-0005 | 3 |
| Coș de gunoi, tombstone, restaurare | Server + DATA_MODEL | 3, 8 |
| ASR local, timestamp-uri, corectare | Local AI Engine | 5 |
| Lecție structurată, capitole, definiții, formule, exemple | Local AI Engine + Windows | 5 |
| Editor, versionare, regenerare secționată | Windows | 6 |
| Flashcards, repetare spațiată, quiz, statistici | Windows + SQLite | 6 |
| Task-uri, deadline-uri, reminder local | Windows | 6 |
| PDF offline, 3 șabloane, preview, diacritice | Windows + ADR-0009 | 6 |
| Căutare full-text locală | SQLite FTS5 | 4, 7 |
| RAG, chat cu surse, „doar din curs” | Local AI Engine + ADR-0012 | 7 |
| Voce ASR + LLM + TTS, push-to-talk | Local AI Engine | 7 |
| Acces opțional Android → AI laptop | Server/engine LAN + ADR-0010 | 7 |
| OCR/extracție documente | Windows + engine | 7 |
| Backup/restore, export complet, ștergere | Server + Windows | 8 |
| Instalatoare APK/MSIX, Compose final | Toate | 8 |
| Securitate, token-uri, TLS, audit | Cross-cutting | 1–8 |
| Accesibilitate, diacritice, teme | Android + Windows | 1–6 |
| Fără cloud/telemetrie | Cross-cutting | toate |

## 14. Stare de verificare

| Element | Stare |
|---|---|
| Separarea componentelor | ✅ implementată în Faza 1 (module separate, build-uri independente) |
| Android SDK / JDK / emulator | ✅ verificate; build real, **41 JVM + 9 instrumentate** |
| .NET SDK | ✅ 10.0.404 instalat; build și 17 teste trecute |
| Docker | ✅ stack complet pe ZimaOS (`db`, `api`, `caddy`); Docker Desktop local lipsește |
| Telefon Xiaomi 14 | ✅ instalat, testat funcțional și cu **5 teste instrumentate** împotriva ZimaOS (24 nov. 2026) |
| Versiuni biblioteci | ✅ build real Android/Windows/server |
| Performanță AI | ⚠️ nebenchmarkuită |
| Fluxurile end-to-end | 🟡 captură/notițe/bookmarks/recuperare ✅ pe emulator; sync/AI nu sunt implementate |
| ZimaOS hardware/containere | ✅ inventariate; Compose v5.8.0 instalat; stack pornit |
| Review arhitectură | ✅ Faza 0 aprobată; Faza 1 acceptată; Faza 2 în review tehnic (`reports/PHASE_02_REVIEW.md`) |

## 15. Structura implementată în Fazele 1–2

```text
android/
  app/                    MainActivity, navigare, Home/Înregistrare/Bibliotecă/Materii/Setări/HyperOS
                          capture/ (AacRecorder, RecordingService, CaptureStore)
  core/domain/            modele, UUIDv7, setări, RecorderStateMachine, ADTS, politici storage
  core/data/              Room v2, migrare 1→2, DAO-uri, repository-uri, fișiere, recuperare, remux
  core/designsystem/      temă, tipografie, EmptyState/ErrorState/LoadingState
windows/
  LectureCompanion.slnx
  src/LectureCompanion.App/        WinUI 3 shell + pagini
  src/LectureCompanion.Core/       domeniu, UUIDv7, parser adresă
  src/LectureCompanion.Data/       EF Core SQLite + migrare InitialCreate
  src/LectureCompanion.Services/   IAppPaths, JsonSettingsService
  tests/LectureCompanion.Tests/
server/
  LectureCompanion.Server.slnx
  src/LectureCompanion.Server/     minimal API, EF Core Npgsql, migrare
  tests/LectureCompanion.Server.Tests/
  Dockerfile, docker-compose.yml, Caddyfile
shared/                            OpenAPI 3.1, JSON Schema, exemple
scripts/                           validatoare, helper Android
```

Reguli respectate:

- Android și Windows nu partajează cod UI.
- `shared/` conține doar contracte și exemple.
- Fiecare platformă se compilează independent.
- Nicio funcție din Fazele 2–8 nu este implementată sau afișată ca finalizată.
