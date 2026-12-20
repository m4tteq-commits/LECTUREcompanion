# Lecture Companion

**Lecture Companion** este un sistem personal, self-hosted și local-first pentru capturarea cursurilor, organizarea materialelor, transcriere, studiu și asistență AI. Proiectul este construit în jurul a două aplicații native — Android și Windows — conectate opțional printr-un server propriu.

Ideea centrală este simplă: **telefonul înregistrează, laptopul procesează AI, iar serverul personal sincronizează și păstrează datele între dispozitive.** Inferența nu depinde de un serviciu AI din cloud.

> Documentația de mai jos descrie codul de pe ramura `main` inspectat la commit-ul `18cfbaf855617967cc63ac39df6c3c5405f76512` (20 decembrie 2026). Funcționalitățile din AI Studio v2 sunt în lucru și nu trebuie confundate cu release-ul 0.8.0 acceptat anterior.

## Cuprins

- [Prezentare](#prezentare)
- [Funcționalități](#funcționalități)
- [Arhitectură și fluxul datelor](#arhitectură-și-fluxul-datelor)
- [Tehnologii](#tehnologii)
- [Cerințe](#cerințe)
- [Build și teste](#build-și-teste)
- [Modele AI](#modele-ai)
- [Confidențialitate și securitate](#confidențialitate-și-securitate)
- [Starea actuală și limitări](#starea-actuală-și-limitări)
- [Documentație](#documentație)
- [Licență](#licență)

## Prezentare

| Componentă | Rol |
|---|---|
| **Android** | Înregistrarea cursurilor, notițe, marcaje temporale, bibliotecă offline și sincronizare în fundal. |
| **Windows** | Workspace pentru cursuri și lecții, redare audio, transcriere, AI local, materiale de studiu, căutare, chat și export PDF. |
| **ZimaOS / server propriu** | Pairing și autorizarea dispozitivelor, sincronizarea datelor, stocarea fișierelor și coada pentru joburile AI remote. |

Aplicațiile pot păstra și folosi date locale atunci când serverul nu este disponibil. Serverul este o componentă opțională pentru sincronizarea între dispozitive; nu este motorul de inferență.

## Funcționalități

### Android

- Captură audio reală prin **AudioRecord** și **MediaCodec**, cu encodare AAC-LC.
- Înregistrare segmentată în fișiere ADTS independente. Pauza închide sesiunea de microfon și reluarea începe un segment nou.
- Serviciu foreground pentru captură, notificare persistentă cu acțiuni de pauză/reluare/oprire și gestionarea pierderii accesului la microfon.
- Recuperarea înregistrărilor întrerupte la repornirea aplicației. Sunt recuperați numai octeții scriși pe disc; cadrele ADTS incomplete de la final sunt eliminate, nu reconstruite artificial.
- Remux ADTS în M4A fără decodare și re-encodare; fișierele ADTS rămân arhiva originală.
- Materii, cursuri, lecții, notițe și bookmark-uri cu timestamp.
- Persistență locală cu Room, coadă offline și sincronizare WorkManager.
- Pairing cu serverul, stare de sincronizare, conflicte și descărcarea materialelor de studiu.

### Windows

Aplicația desktop este construită cu WinUI 3 și include:

- Organizarea bibliotecii în semestre, materii și lecții.
- Import local de înregistrări și atașamente, cu validarea fișierelor și verificarea SHA-256.
- Redare audio, timeline, notițe și bookmark-uri.
- Transcriere Whisper cu segmentare pentru fișiere lungi, timestamp-uri raportate la fișierul original și checkpoint-uri pentru reluarea joburilor.
- Corectarea transcrierii și generarea de lecții structurate pe baza surselor selectate.
- Flashcards și quiz-uri, repetare spațiată de tip SM-2 simplificat, progres și evaluare lexicală a răspunsurilor.
- Export PDF offline, cu diacritice românești, cuprins, surse și istoric de export.
- Index local FTS5 și căutare hibridă; chat cu citări, scope pe curs/lecție și refuz atunci când dovezile recuperate sunt insuficiente.
- Asistent vocal push-to-talk. Modul hands-free este opțional; sinteza Piper este opțională și depinde de instalarea binarului și a vocii compatibile.

### AI local și AI Host

Motorul AI este un proces separat de interfața WinUI:

- **Whisper.net / whisper.cpp** pentru recunoașterea vorbirii.
- **LLamaSharp / llama.cpp** pentru inferență GGUF.
- Coada locală de joburi este persistentă, iar joburile pot fi puse în pauză, reluate, anulate sau reîncercate acolo unde fluxul respectiv implementează aceste operații.
- Un scheduler serializează operațiile AI grele pentru a evita încărcarea simultană a mai multor modele.
- Sunt incluse backend-uri CPU și CUDA pentru Windows; folosirea GPU necesită un runtime și drivere compatibile. CPU rămâne calea de fallback.

Pentru joburile remote, serverul doar coordonează coada și accesul la surse. Workerul **Windows AI Host** rulează în sesiunea utilizatorului autentificat, preia jobul și materialele autorizate prin HTTPS, apoi execută inferența pe laptop. Nu este o funcție de inferență executată pe ZimaOS.

### AI Studio v2 — suport de curs structurat

Pe ramura curentă există o evoluție a generatorului de lecții, numită AI Studio v2:

- Selectarea surselor pentru o lecție: transcriere, pagini PDF, slide-uri, secțiuni de atașamente, notițe și bookmark-uri.
- Snapshot al surselor selectate, cu hash-uri, revizii, identificatori și localizatori.
- Pipeline în etape și ferestre de context, cu generare structurată de capitole.
- Conținut tipizat: rezumat, obiective, capitole, definiții, formule, exemple, tabele, diagrame, concluzii, glosar și elemente care necesită verificare.
- Proveniență afișată distinct: **„Din curs”**, **„Explicație AI”** și **„De verificat”**.
- Contract versionat, validare JSON Schema, verificarea aliasurilor de sursă și reguli de grounding pentru anumite afirmații și relații recunoscute.
- Editor și previzualizare în Windows; exportul PDF final este permis numai dacă documentul trece condițiile de validare și aprobare.
- Sincronizarea documentelor și a reviziilor către Android, unde materialele pot fi consultate, iar anumite câmpuri de text pot fi editate. O editare necesită reverificare; nu reprezintă o aprobare academică automată.

**Important:** AI Studio v2 este încă în validare. Corectitudinea academică a suporturilor generate nu este garantată, iar starea actuală este detaliată în [Starea actuală și limitări](#starea-actuală-și-limitări).

### Server self-hosted

Serverul ASP.NET Core oferă:

- Pairing prin cod temporar și aprobare explicită de către administrator.
- Tokenuri individuale pentru dispozitive, scope-uri, revocare și rotație.
- Feed de modificări pentru sincronizare și tratarea conflictelor prin revizii.
- Blob storage content-addressed, upload și download pe fragmente, reluare și verificarea SHA-256.
- Coada AI remote, lease-uri, heartbeat, progres, anulare și raportarea rezultatului.
- Istoric versionat pentru documentele AI Studio și controlul accesului la documente/PDF-uri.
- PostgreSQL și deployment containerizat prin Docker Compose, cu Caddy pentru HTTPS.

## Arhitectură și fluxul datelor

~~~text
┌──────────────────────────┐
│       Android            │
│ Captură AAC / ADTS       │
│ Room / offline queue     │
│ Notițe / bookmark-uri    │
└────────────┬─────────────┘
             │ sincronizare HTTPS
             ▼
┌──────────────────────────┐
│    Server self-hosted    │
│ ASP.NET Core API         │
│ PostgreSQL + blob store  │
│ Pairing / sync / AI queue│
└────────────┬─────────────┘
             │ job + surse autorizate
             ▼
┌──────────────────────────┐
│       Windows            │
│ WinUI 3 workspace        │
│ LocalAI: Whisper / LLM   │
│ RAG / Study / AI Studio  │
│ PDF / editare / istoric  │
└────────────┬─────────────┘
             │ documente și materiale sincronizate
             └──────────────────────────────► Android
~~~

### Structura repository-ului

~~~text
LECTUREcompanion/
├── android/
│   ├── app/                         # aplicația Jetpack Compose
│   └── core/
│       ├── domain/                  # modele și reguli de domeniu
│       ├── data/                    # Room, repository, fișiere, sync
│       └── designsystem/            # temă și componente UI
├── windows/
│   ├── src/
│   │   ├── LectureCompanion.App/    # WinUI 3 și ViewModels
│   │   ├── LectureCompanion.Core/   # contracte și logică de domeniu
│   │   ├── LectureCompanion.Data/   # EF Core și SQLite
│   │   ├── LectureCompanion.Services/ # servicii, sync, RAG, PDF
│   │   └── LectureCompanion.LocalAI/  # engine separat ASR/LLM
│   └── tests/
├── server/
│   ├── src/LectureCompanion.Server/ # API ASP.NET Core
│   ├── tests/                       # teste server
│   ├── docker-compose.yml
│   └── Caddyfile
├── shared/
│   ├── openapi/                     # contract OpenAPI
│   ├── schemas/                     # JSON Schema
│   └── examples/
├── docs/                            # documentație tehnică și ghiduri
├── prompts/                         # prompturi și instrucțiuni de lucru
├── reports/                         # rapoarte de fază și validare
├── scripts/                         # validatoare și utilitare
├── PHASE_TRACKER.md
├── PROGRESS_TRACKER.md
└── LICENSE
~~~

Fiecare platformă are propriul proces de build și propria suită de teste. Nu există un singur build care să compileze toate componentele.

## Tehnologii

| Zonă | Tehnologii principale |
|---|---|
| Android | Kotlin, Jetpack Compose, Room, WorkManager, MediaCodec |
| Windows UI | C#, .NET 10, WinUI 3, Windows App SDK 2.7 |
| Persistență Windows | SQLite, EF Core 10, FTS5 |
| AI local | Whisper.net 1.9.1, LLamaSharp 0.30.0, whisper.cpp, llama.cpp |
| PDF | QuestPDF 2025.12.4, PdfPig |
| Server | ASP.NET Core 10, EF Core 10, PostgreSQL 18 |
| Deployment | Docker Compose, Caddy, volume persistente |
| Contracte | OpenAPI 3.1, JSON Schema |

## Cerințe

### Android

- Android 14 sau mai nou (**minSdk 34**).
- JDK 17.
- Android SDK Platform 37.1.
- Gradle Wrapper 9.5.0, Android Gradle Plugin 9.3.1, Kotlin 2.4.21 și KSP 2.3.12.

### Windows

- Windows 11 x64 pentru aplicația desktop.
- .NET 10 SDK.
- Windows App SDK 2.7.0.
- Pentru accelerare AI NVIDIA: GPU compatibil, driver și runtime CUDA potrivite. Fără acestea, engine-ul poate folosi CPU.

### Server

- Linux sau ZimaOS cu Docker Engine și Docker Compose v2.
- PostgreSQL 18 în stack-ul Compose.
- Volum persistent pentru baza de date și blob-uri.
- Nume/IP și configurare TLS potrivite rețelei în care vor fi asociate dispozitivele.

Cerințele detaliate, pașii pentru certificate și pairing sunt în [Instalare pe ZimaOS](docs/SETUP_ZIMAOS.md) și [Deployment ZimaOS](docs/ZIMAOS_DEPLOYMENT.md).

## Build și teste

Comenzile de mai jos sunt punctul de pornire pentru fiecare componentă. Testele care folosesc hardware real, un server ZimaOS sau credențiale de integrare pot necesita configurare separată și nu sunt executate automat în toate mediile.

### Android

Din PowerShell:

~~~powershell
cd android
.\gradlew.bat :app:assembleDebug
.\gradlew.bat testDebugUnitTest
~~~

Teste instrumentate (necesită un emulator sau dispozitiv conectat):

~~~powershell
$env:ANDROID_SERIAL = "emulator-5554"
.\gradlew.bat :core:data:connectedDebugAndroidTest
~~~

### Windows

~~~powershell
cd windows
dotnet build LectureCompanion.slnx -c Debug
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
~~~

### Server

~~~powershell
cd server
dotnet build LectureCompanion.Server.slnx
dotnet test tests\LectureCompanion.Server.Tests\LectureCompanion.Server.Tests.csproj
~~~

Testele PostgreSQL reale au nevoie de un mediu configurat separat; testele locale cu SQLite nu substituie verificarea deployment-ului pe PostgreSQL.

### Contracte

Din directorul rădăcină:

~~~powershell
py scripts/validate_contracts.py
~~~

Pentru detalii despre medii, variabile și teste opt-in, consultă [Developer setup](docs/DEVELOPER_SETUP.md) și [Build and test](docs/BUILD_AND_TEST.md).

## Modele AI

Modelele nu sunt incluse în repository și nu se descarcă automat. Instalarea se face explicit din aplicație, iar fișierele sunt verificate prin SHA-256.

Catalogul implementat include familii precum:

| Rol | Modele din catalog |
|---|---|
| Transcriere | Whisper small, Whisper large-v3-turbo, Whisper large-v3 |
| Generare / chat | Qwen2.5 3B, 7B și 14B Instruct GGUF |
| Embeddings | MiniLM multilingv GGUF |
| Sinteză vocală | Piper, opțional, cu model și voce instalate separat |

Profilurile diferă prin consumul de RAM/VRAM și compromisurile de viteză/calitate. Modelul de 14B nu încape integral în 6 GB VRAM și poate rula hibrid sau pe CPU, cu viteză mai redusă. Performanța reală depinde de hardware, context, backend și modelul selectat.

Licențele modelelor diferă de licența aplicației. În special, verifică termenii modelului Qwen2.5 3B înainte de utilizare; nu presupune că toate modelele Qwen au aceeași licență. Vezi [catalogul, licențele și benchmark-urile](docs/AI_MODELS.md).

## Confidențialitate și securitate

- Inferența AI este locală. Engine-ul Windows ascultă implicit numai pe **127.0.0.1:8765**, nu este expus direct în LAN.
- API-ul local AI folosește o cheie aleatorie protejată cu DPAPI pentru utilizatorul Windows curent.
- Nu există fallback către un API extern de inferență și nu este implementată telemetrie de conținut.
- Descărcarea modelelor este separată de inferență: folosește sursele aprobate din catalog și cere confirmare.
- Comunicarea cu serverul folosește HTTPS, pairing aprobat, tokenuri per dispozitiv și scope-uri.
- Caddy termină TLS; API-ul și PostgreSQL nu publică porturi direct în configurația Compose implicită. Bind-ul HTTPS este implicit pe loopback și poate fi configurat pentru interfața LAN aleasă.

**Limitare importantă de confidențialitate:** versiunea actuală nu implementează end-to-end encryption (E2EE). Serverul self-hosted poate citi metadatele și fișierele audio sincronizate; documentele și PDF-urile AI Studio publicate sunt accesibile serverului și dispozitivelor autorizate conform permisiunilor. Datele nu sunt trimise unui furnizor AI extern, dar nici nu sunt criptate astfel încât serverul propriu să nu le poată citi.

Pentru acces din afara rețelei locale, documentația recomandă VPN și evitarea expunerii directe pe internet. Consultă [Security](docs/SECURITY.md), [Security design](docs/SECURITY_DESIGN.md) și [Backup & restore](docs/BACKUP_RESTORE.md).

## Starea actuală și limitări

Proiectul are două borne de stare diferite:

1. **Release 0.8.0:** fazele istorice 0–8 au fost acceptate pentru utilizare personală la 6 decembrie 2026. Această acceptare se referă la release-ul respectiv și la limitările documentate în raportul său.
2. **AI Studio v2 / AI Host:** este o evoluție ulterioară prezentă în ramura curentă, dar **nu are acceptare tehnică și academică finală**.

La ultimul checkpoint documentat:

- Raportul AS-08 marchează acceptarea tehnică/academicǎ drept **BLOCKED**. Testele pe materiale românești sintetice au identificat erori de conținut, inclusiv relații, formule și valori prezentate incorect, chiar în documente care treceau validările structurale.
- AS-09D a adăugat verificări suplimentare de grounding și este evaluat **PASS WITH WARNINGS**, însă statutul academic rămâne **BLOCKED**; sunt documentate și afirmații problematice care scapă încă regulilor automate.
- AS-10C pentru sincronizarea documentelor a fost închis administrativ fără verdict tehnic PASS. Unele probe de transfer și recuperare au trecut, dar validarea publicării prin dialogul WinUI și a reviziilor în backendul QA nu a putut fi confirmată integral.
- Distribuirea AI Studio v2 nu este autorizată de rapoartele de acceptanță curente.

Prin urmare, documentele generate de AI Studio trebuie tratate ca **drafturi pentru verificare umană**, nu ca suporturi de curs garantat corecte. Exportul PDF final este condiționat de poarta de aprobare din aplicație; previzualizarea unui draft nu înseamnă aprobare academică.

Alte limitări documentate includ lipsa E2EE, lipsa unui dashboard administrativ complet, dependența TTS de instalarea separată Piper și faptul că unele teste de integrare necesită hardware sau servicii externe de test. Rapoartele de fază și checkpoint-urile descriu exact ce a fost testat, ce a fost sărit și ce rămâne deschis.

## Documentație

### Pentru utilizatori

- [Ghid de utilizare](docs/USER_GUIDE.md)
- [Înregistrare Android](docs/ANDROID_RECORDING.md)
- [Aplicația Windows](docs/WINDOWS_APP.md)
- [Modele AI](docs/AI_MODELS.md)
- [Materiale de studiu](docs/STUDY_STUDIO.md)
- [RAG și căutare](docs/RAG_AND_SEARCH.md)
- [Asistent vocal](docs/VOICE_ASSISTANT.md)
- [Export PDF](docs/PDF_EXPORT.md)

### Pentru dezvoltare și administrare

- [Arhitectură](docs/ARCHITECTURE.md)
- [Developer setup](docs/DEVELOPER_SETUP.md)
- [Tech stack și dependențe](docs/TECH_STACK.md)
- [Protocol de sincronizare](docs/SYNC_PROTOCOL.md)
- [Contract API](docs/API_CONTRACT.md)
- [Local AI Engine](docs/LOCAL_AI_ENGINE.md)
- [Instalare ZimaOS](docs/SETUP_ZIMAOS.md)
- [Deployment ZimaOS](docs/ZIMAOS_DEPLOYMENT.md)
- [Securitate](docs/SECURITY.md)
- [Backup și restore](docs/BACKUP_RESTORE.md)
- [Build și test](docs/BUILD_AND_TEST.md)

### AI Studio v2

- [Punct de pornire și reguli](docs/ai-studio/README_START_HERE.md)
- [Specificația de referință](docs/ai-studio/REFERENCE_MASTER_SPEC.md)
- [Contractul de sincronizare a documentelor](docs/ai-studio/10C_DOCUMENT_SYNC.md)
- [Tracker AI Studio](PROGRESS_TRACKER.md)
- [Rapoarte AI Studio](reports/ai-studio/)

### Rapoarte de proiect

- [Tracker faze 0–8](PHASE_TRACKER.md)
- [Acceptarea și remedierea release-ului 0.8.0](reports/PHASE_08_REMEDIATION.md)
- [Acceptarea finală a release-ului 0.8.0](reports/PHASE_08_FINAL_ACCEPTANCE.md)

## Licență

Codul proiectului este publicat sub **GNU Affero General Public License v3.0 (AGPL-3.0)**. Vezi fișierul [LICENSE](LICENSE).

Bibliotecile, fonturile, runtime-urile și modelele terțe pot avea licențe diferite. AGPL-3.0 pentru codul proiectului nu înlocuiește obligația de a verifica termenii fiecărei dependențe sau ai fiecărui model instalat. Inventarul dependențelor este în [DEPENDENCIES.md](docs/DEPENDENCIES.md).
