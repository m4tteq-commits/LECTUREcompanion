# Aplicația Windows 11 — Fazele 4–6

> **Stare:** implementată, construită și testată pe Windows 11 (29 noiembrie 2026).
> Acceptarea utilizatorului este pending. Faza 6 adaugă studiul și exportul PDF.

Aplicația nativă Windows este biblioteca de lucru pentru lecțiile înregistrate pe
Xiaomi 14. Rulează local, fără cont și fără cloud, și sincronizează prin serverul
ZimaOS din rețeaua locală.

## 1. Stack și pornire

| Element | Valoare |
|---|---|
| Runtime | .NET 10 (`net10.0-windows10.0.26100.0`) |
| UI | WinUI 3 / Windows App SDK 2.7, self-contained, unpackaged |
| Arhitectură | MVVM cu `CommunityToolkit.Mvvm`; servicii injectate prin `Microsoft.Extensions.Hosting` |
| Stocare | EF Core 10 + SQLite; migrări `20261124184903_Phase4WindowsWorkspace`, `20261124195603_Phase5LocalAi`, `20261128225444_Phase6StudyMaterialsAndPdf` |
| Teste | xUnit 2.9; **74 teste** (Fazele 4–6) |

```powershell
cd windows
dotnet build LectureCompanion.slnx
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
dotnet run --project src\LectureCompanion.App\LectureCompanion.App.csproj
```

Executabil: `windows\src\LectureCompanion.App\bin\Debug\net10.0-windows10.0.26100.0\win-x64\LectureCompanion.App.exe`.

### 1.1 Date locale

| Date | Locație implicită |
|---|---|
| Bază SQLite | `%LOCALAPPDATA%\LectureCompanion\lecturecompanion.db` |
| Audio și atașamente | `%LOCALAPPDATA%\LectureCompanion\media\<lectureId>\` |
| Token dispozitiv | `%LOCALAPPDATA%\LectureCompanion\secrets`, criptat cu DPAPI (current user) |
| Preferințe | `%LOCALAPPDATA%\LectureCompanion\settings.json` |
| Coș logic | `%LOCALAPPDATA%\LectureCompanion\trash` |

Directorul media este configurabil din **Setări**. Tokenul de dispozitiv nu este
scris niciodată în `settings.json` sau în loguri.

## 2. Ecrane

### 2.1 Panou

Materii active, număr de lecții și notițe, spațiu liber, starea sincronizării,
ultimele lecții, conflicte și starea AI. Serverul indisponibil este afișat ca
informare, fără să blocheze biblioteca.

### 2.2 Bibliotecă

- listă cu materie, dată, durată, audio local/în așteptare, notițe, marcaje,
  etichete, stare sync și marcaj „posibil duplicat”;
- căutare full-text locală (FTS5, `unicode61 remove_diacritics 2`) în materii,
  titluri, notițe și metadatele atașamentelor;
- filtre: materie, arhivă, audio în așteptare; sortare: recent, vechi, titlu,
  durată;
- acțiuni: lecție nouă, import audio, deschidere, arhivare, restaurare, ștergere
  logică cu confirmare.

### 2.3 Lecție

- player audio: redare/pauză, ±10 s, slider, viteză 0.75×–2×, poziție și durată;
- timeline cu marcaje (albastru = bookmark) și notițe cu timestamp (verde);
  click pe timeline sau pe un marcaj sare la momentul respectiv;
- notițe cu tip (`important`, `întrebare`, `nu am înțeles`, `examen`, `temă`,
  `notiță liberă`), editare, ștergere, salt la timestamp;
- marcaje cu tip și poziție, ștergere, salt;
- atașamente: import document/imagine, deschidere cu aplicația asociată,
  ștergerea referinței; fișierul original rămâne neatins;
- istoric de sincronizare pe lecție;
- tab **Transcriere**: pornește ASR local cu limbă automată sau manuală și model
  instalat, arată progresul pe segmente, metadate (model, limbă, RTF, runtime),
  segmente cu timestamp și încredere; click pe segment sare în player; corectarea
  unui segment păstrează textul ASR brut și nu modifică audio-ul;
- tab **Lecție AI**: generează lecția local (nivel scurt/echilibrat/aprofundat,
  stil notițe/ghid/fișă), afișează rezumat, obiective, capitole cu timestamp și
  chip-uri de sursă, idei, definiții, formule, exemple, întrebări, concluzii,
  glosar și „De verificat”; fiecare secțiune poate fi regenerată independent;
- starea AI este actualizată prin polling la 2 s; jobul continuă în engine dacă
  fereastra este închisă;
- tab **Flashcards**: numărul de carduri, quiz-uri și carduri scadente; scurtătură
  către pagina Studiu și generare directă din lecția AI;
- tab **Quiz**: aceleași statistici, generare directă și scurtătură către Studiu;
- tab **PDF**: alegerea șablonului, titlu/subtitlu copertă, secțiuni, transcriere,
  flashcards și quiz; butoane **Exportă PDF** și **Previzualizează**; istoric
  exporturi cu pagini, dimensiune, cale și **Deschide**.

### 2.4 Studiu

- alegerea materiei și lecției din panoul stânga; lista se reîncarcă la schimbarea
  materiei, fără a pierde lecția cerută la navigare;
- generare flashcards/quiz cu model LLM instalat, număr, concentrare și dificultate;
- flashcards: întrebare/răspuns, categorie, dificultate, sursă cu timestamp,
  marcare dificil, editare, ștergere;
- repetare: coadă scadentă, afișare răspuns, evaluare *Nu știu/Greu/Bine/Ușor*,
  progres salvat local;
- quiz: grilă, adevărat/fals și răspuns liber; rezultat cu răspuns corect,
  explicație și surse; istoric încercări;
- progres: total, scadente, noi, stăpânite, acuratețe carduri, media quiz-urilor;
- dacă engine-ul AI nu rulează, materialele existente rămân utilizabile; doar
  generarea este indisponibilă.

### 2.5 PDF

Vezi `docs/PDF_EXPORT.md`. Exportul este local, A4, cu copertă, cuprins cu numere
reale de pagină, antet/subsol, diacritice românești, trei șabloane și istoric.
Antetul unei secțiuni este ținut pe aceeași pagină cu primul card, iar cardurile
nu se fracturează între pagini.

### 2.6 Materii și semestre

- CRUD materii: titlu, cod, profesor, semestru, etichete, arhivare, ștergere;
- semestre locale: nume, perioadă opțională (checkpoint „Semestru cu perioadă”),
  arhivare implicită prin lista de materii;
- semestrul este o organizare locală Windows; numele lui este trimis în payload-ul
  materiei, astfel încât Android și serverul îl pot afișa fără o entitate nouă.

### 2.7 Sincronizare

- server, port, pin TLS SPKI SHA-256;
- asociere cu cod generat de administrator și aprobare **externă** (API admin);
  aplicația nu se auto-aprobă;
- verificare aprobare, test conexiune, sincronizare manuală, deconectare,
  rotație token;
- contoare pentru operații în coadă, audio de descărcat, conflicte și respingeri;
- conflicte: versiunea locală și cea de pe server sunt păstrate; utilizatorul
  alege explicit „Păstrează local” sau „Folosește serverul”;
- istoric recent de evenimente.

### 2.8 Asistent

- conversații multiple cu titlu automat, arhivare și ștergere;
- context selectabil: toate materiile, o materie sau o lecție; opțiunea „doar din
  materialele mele” blochează răspunsurile din cunoștințe generale;
- răspunsuri cu marcaje de proveniență (din curs / explicație AI / cunoștințe
  generale / de verificat) și citări clicabile care deschid lecția la timestamp;
- refuz explicit când nu există dovezi în index;
- reconstrucția indexului și statistici (documente, fragmente, dimensiune);
- voce push-to-talk, hands-free opțional, volum, oprire imediată a redării;
- comenzile care modifică date cer confirmare, iar cele ambigue cer reformulare.
  Detalii: `docs/RAG_AND_SEARCH.md`, `docs/VOICE_ASSISTANT.md`.

### 2.9 Setări

Server/port/pin, director media, temă (system/întunecat/luminos), limbă, sync
automat, doar Wi-Fi/LAN, doar offline, spațiu folosit și liber, note de
confidențialitate. Interfața în engleză este salvată ca preferință, dar ecranele
rămân în română și este afișat explicit „în pregătire”.

## 3. Import local

Politica este în `windows/src/LectureCompanion.Core/Domain/ImportPolicy.cs`.

| Tip | Extensii |
|---|---|
| Audio | `.m4a`, `.aac`, `.mp3`, `.wav`, `.flac` |
| Document | `.pdf`, `.docx`, `.pptx`, `.txt`, `.md` |
| Imagine | `.jpg`, `.jpeg`, `.png`, `.webp`, `.gif`, `.bmp`, `.heic` |

Se verifică extensia, semnătura reală a fișierului, dimensiunea (max. 2 GiB) și
că fișierul nu este link simbolic. Fișierul sursă este deschis doar pentru citire,
apoi copiat în bibliotecă și verificat prin SHA-256. Originalul nu este modificat,
mutat sau șters. Duplicatele sunt detectate prin SHA-256 și confirmate în UI.

Durata audio este citită fără ffmpeg pentru WAV, MP4/M4A (`mvhd`), MP3, FLAC și
ADTS AAC.

## 4. Sincronizare cu ZimaOS

- asocierea folosește codul + aprobarea admin, apoi token opac păstrat cu DPAPI;
- TLS: hostname, lanț și valabilitate verificate; pinul SPKI SHA-256 este comparat
  cu orice certificat din lanț. Sunt tolerate doar erorile de lanț intern de
  încredere; pin greșit sau certificat invalid este respins;
- pull-ul aplică părintele înaintea copilului și vede și entitățile nou-adăugate
  dar nesalvate (`DbSet.Local`);
- audio este descărcat în `<lecture>/audio/lecture.m4a`, cu fișier `.part`,
  reluare și verificare SHA-256 înainte de atașare;
- push-ul este idempotent (`op_id`), păstrează coada locală la eroare și nu
  șterge niciodată date locale când serverul este offline;
- sincronizarea manuală ignoră backoff-ul, astfel încât „Sincronizează acum”
  funcționează imediat după revenirea serverului.

Atașamentele sunt **local-only**: serverul Fazei 3 nu are entitate pentru
atașamente. UI marchează acest lucru; nu sunt afișate ca sincronizate.

## 5. Schema Fazei 4–6

Migrările sunt aditive:

- Faza 4: coloane noi pe lecții (`synced_rev`, `audio_sha256`, `audio_size_bytes`,
  `audio_mime_type`, `playback_path`, `tags`, `archived_at`, `is_duplicate`,
  `pending_audio_download`), tabele `semesters`, `attachments`, `sync_meta`,
  `sync_outbox`, `sync_conflicts`, `blob_uploads`, `sync_events`, plus FTS5
  `search_fts` cu triggere și backfill;
- Faza 5: `ai_transcripts`, `ai_transcript_segments`, `ai_lesson_generations`,
  `ai_lesson_section_versions`;
- Faza 6: `ai_study_generations`, `study_flashcards`, `study_flashcard_reviews`,
  `study_quizzes`, `study_quiz_questions`, `study_quiz_attempts`,
  `study_quiz_answers`, `pdf_exports`.

Migrările au fost aplicate pe o bază nouă și pe baza reală a aplicației; toate
câmpurile existente au fost păstrate.

## 6. Scurtături de tastatură

| Scurtătură | Acțiune |
|---|---|
| `Ctrl+F` | caută în bibliotecă |
| `Ctrl+N` | materie nouă |
| `Ctrl+I` | importă audio |
| `F5` | sincronizează acum |
| `Ctrl+,` | deschide Setări |
| `Alt+←` / `Esc` | înapoi |

`Ctrl+,` este înregistrat programatic cu `VirtualKey` 188 (VK_OEM_COMMA), deoarece
`Windows.System.VirtualKey` nu expune un nume pentru virgulă.

## 7. Teste

```powershell
cd windows
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
```

Rezultat real: **74/74**, 0 eșecuri. Acoperire:

- politică de import (extensii, semnături, limită, link simbolic);
- durată audio WAV/M4A/MP3/FLAC/AAC;
- persistență SQLite, FTS5, duplicate, arhivare, semestre, atașamente;
- payload-uri canonice Android ↔ Windows;
- push/pull, reluare `.part`, checksum, conflict + keep-local/use-server,
  offline + retry, pairing, revocare;
- aplicarea a două revizii ale aceleiași entități în același batch (regresie
  găsită la primul sync real);
- TLS pinning pe SPKI, DPAPI;
- Faza 5: transcriere, segmente, lecție, regenerare de secțiune;
- Faza 6: import idempotent flashcards/quiz, programare repetare, notare
  grilă/adevărat-fals/răspuns liber, istoric, progres, export PDF cu diacritice,
  cuprins, surse, transcriere, quiz și istoric.

### 7.1 Test de integrare real ZimaOS

`windows/tests/LectureCompanion.Tests/SyncApiIntegrationTests.cs` este opt-in și
nu are token de admin; aprobarea se face din exterior.

```powershell
$env:LC_SERVER = "192.168.1.134"
$env:LC_PORT = "18443"
$env:LC_PIN = "<SPKI SHA-256 hex>"
$env:LC_PAIRING_CODE = "<cod generat de admin>"
$env:LC_EXPECT_LECTURE = "01a20ece-b49a-75b5-a6c1-d96c11f53d46"
$env:LC_EXPECT_TITLE = "Conflict local"
$env:LC_EXPECT_SHA = "294875d05d7bce03ce292d3ce005de41f3bf90a47ec1c095a06a62ff2a4cbc09"
$env:LC_EXPECT_SIZE = "17657"
$env:LC_USE_APP_PROFILE = "1"   # folosește baza reală a aplicației
$env:LC_KEEP_PAIRED = "1"
cd windows
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj `
  --filter "FullyQualifiedName~SyncApiIntegrationTests" -v:n
```

Testul scrie `pairing_id` în `%TEMP%\lc-pairing-id.txt`; aprobarea se face din
API-ul admin (bearer din `.env`-ul serverului) în timp ce testul așteaptă. Fără
variabilele de mediu, testul revine imediat și este raportat ca trecut.

Rezultat real pe 24 noiembrie 2026:

- lecția Android „Conflict local” a fost preluată cu audio, 2 notițe și marcaj;
- SHA-256 și dimensiunea fișierului au fost identice cu serverul;
- un bookmark Windows a fost trimis și confirmat cu `rev > 0`;
- materiile/lecțiile/notițele create în aplicație au fost urcate (`rev 1`).

## 8. Limitări asumate

- AI/ASR/LLM rulează local; modelul și GPU-ul depind de stație. CUDA nu a fost
  activat în testele Fazei 5, deci totul a rulat pe CPU.
- Fără diarizare; transcrierea poate conține typo-uri, păstrate explicit.
- Fără editor complet de lecție, task-uri/teme, imagini sau tabele în PDF.
- Notarea răspunsurilor libere este lexicală, nu semantică.
- Transcripturile, lecțiile, materialele de studiu și PDF-urile sunt local-only.
- Atașamentele nu sunt sincronizate (lipsă entitate în serverul Fazei 3).
- Interfața în engleză nu este implementată; preferința este salvată cu notă.
- Fără E2EE v1: serverul poate citi metadata, notițele și audio.
- Dashboard admin, GC blob-uri, ștergere permanentă automată și MSIX rămân
  pentru fazele următoare.
- Conflictul a fost testat cu serverul fake (păstrare locală / folosire server) și
  pe Android în Faza 3; în Faza 4 UI-ul de rezolvare este implementat, dar nu s-a
  provocat intenționat un conflict nou pe ZimaOS.
- Notițele fără audio local au „fără timp”; playerul nu modifică fișierul audio.

## 9. Dovezi

Imaginile sunt în [`reports/phase4/`](../reports/phase4/):

- `library-synced.png` — lecțiile Android preluate în bibliotecă;
- `lecture-detail.png` — notițe, marcaj și timeline pentru lecția reală;
- `lecture-playing.png` — redare audio la 1 s din 2 s;
- `sync-success.png` — 5 operații trimise, 4 primite, 0 conflicte;
- `courses-semester.png` — materie Windows legată de semestrul local;
- `dashboard-metrics.png` — panoul cu cinci metrici, inclusiv „Înregistrări noi”;
- `after-restart-library.png` — lecția, notița și marcajul persistă după restart.

Raport complet: [`reports/PHASE_04_REPORT.md`](../reports/PHASE_04_REPORT.md).
