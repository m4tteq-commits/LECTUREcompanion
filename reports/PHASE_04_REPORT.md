# Raport Faza 4 — workspace nativ Windows 11

Data: **24 noiembrie 2026**
Autor: agent (OpenCode), la cererea utilizatorului
Statut: **implementat, construit și testat; acceptare pending**

> Faza 4 a fost executată exclusiv până la capătul ei. AI-ul local, PDF-ul avansat
> și voice chat-ul nu au fost începute. Faza 5 nu a fost pornită.

## 1. Rezumat

| Obiectiv | Rezultat |
|---|---|
| Shell Windows premium, sidebar, layout redimensionabil | ✅ WinUI 3, 6 ecrane |
| Panou: cursuri, sync, înregistrări noi, spațiu, AI „neconfigurat” | ✅ fără stare simulată |
| CRUD semestre, materii, lecții, etichete | ✅ SQLite + UI |
| Bibliotecă: căutare, filtre, sortare, arhivă, restaurare | ✅ FTS5 cu diacritice |
| Detaliu lecție: notițe, marcaje, atașamente, istoric sync | ✅ |
| Import audio/document/imagine cu validare | ✅ extensie + semnătură + 2 GiB, SHA-256 |
| Player: play/pause, seek, viteză, timeline, marcaje, notițe | ✅ audio real M4A |
| Transcriere: doar placeholder, nimic fabricat | ✅ |
| Sincronizare Windows: pairing, changes, download/upload, resume, checksum | ✅ ZimaOS real |
| Conflicte fără pierdere de date | ✅ motor + UI (testat cu server fake) |
| Căutare locală completă | ✅ cursuri, titluri, notițe, atașamente |
| Setări: server, media, sync, temă, limbă, spațiu | ✅ |
| Scurtături de tastatură | ✅ Ctrl+F/N/I, F5, Ctrl+, Alt+←/Esc |
| MVVM, operații non-blocante, stări Empty/Loading/Error | ✅ |
| Persistență după restart | ✅ verificat pe UI |
| Teste unitare/integrare | ✅ 63/63 |
| Documentație | ✅ `docs/WINDOWS_APP.md`, build/test actualizat |

## 2. Mediu

| Element | Valoare |
|---|---|
| OS | Windows 11, ASUS TUF Gaming A15 |
| SDK | .NET SDK 10.0.404 |
| UI | Windows App SDK 2.7.0, WinUI 3, self-contained, unpackaged |
| DB | SQLite prin EF Core 10; migrare `20261124184903_Phase4WindowsWorkspace` |
| Server | ZimaOS `192.168.1.134:18443`, API 0.3.0, PostgreSQL 18 |
| TLS | pin SPKI intermediate `98806733…2c82` |
| Dispozitiv Windows | „Windows — M4TTEQ”, token în DPAPI |

## 3. Implementare

### 3.1 Date și core

- `windows/src/LectureCompanion.Data/Entities.cs` — entități extinse: semestre,
  atașamente, sync meta/outbox/conflicts/blob uploads/events, coloane audio,
  arhivare, etichete, tipuri de notițe/marcaje.
- `LectureCompanionDbContext.cs` — configurare schema aditivă.
- `Migrations/20261124184903_Phase4WindowsWorkspace.cs` — coloane, tabele, FTS5
  `search_fts`, triggere și backfill.
- `LectureCompanion.Core` — `AppSettings` (temă, pin, director media, sync
  automat), `ImportPolicy`, `Result`, DTO-uri sync.

### 3.2 Servicii

| Serviciu | Rol |
|---|---|
| `DpapiSecretStore` | token/secret criptat DPAPI, niciodată în JSON |
| `AudioMetadataReader` | durată WAV, MP4/M4A `mvhd`, MP3, FLAC, ADTS AAC |
| `MediaLibrary` | rădăcină media, căi lecție/atașament, coș, spațiu liber |
| `LibraryService` | CRUD, arhivare, duplicate, FTS, dashboard, atașamente |
| `ImportService` | validare, copiere read-only, SHA-256, duplicate |
| `TlsPinning` | SPKI SHA-256 pe orice certificat din lanț |
| `HttpSyncApi` | pairing, status, push, changes, blob resume, checksum |
| `SyncService` | pull părinte-înainte, push idempotent, conflicte, offline, audio |

### 3.3 UI

- `MainWindow` — sidebar, navigare, scurtături.
- `DashboardPage` — metrici, sync, ultimele lecții, AI neconfigurat.
- `LibraryPage` — căutare, filtre, sortare, arhivă, import, lecție nouă.
- `CoursesPage` — materii + semestre, perioadă opțională.
- `LectureDetailPage` — player, slider, viteză, timeline desenat, notițe,
  marcaje, atașamente, istoric sync.
- `SyncPage` — server/pin, pairing, aprobare, test, sync, conflicte, evenimente.
- `SettingsPage` — server, media, temă, limbă, sync, stocare.
- `AiPage` / `TranscriptViewer` — explicit neconfigurat / indisponibil.
- ViewModels MVVM pentru fiecare ecran.

## 4. Criterii de acceptare

| Criteriu | Dovadă |
|---|---|
| Build verificat | `dotnet build LectureCompanion.slnx` → 0 erori |
| Materii/lecții persistă după restart | materie + lecție + notiță + marcaj create din UI, restart, încă prezente (`after-restart-library.png`) |
| Audio importat redă și timeline-ul funcționează | fișier M4A real de 2 s; buton „Pauză”, slider/playhead avansează; marcaj la 1,5 s, notițe la 0,5/0,9 s |
| Înregistrare Android prin ZimaOS în bibliotecă, fișier intact | lecția `01a20ece-b49a-…`, SHA-256 `294875d0…cbc09`, 17 657 bytes, identic cu serverul |
| Notițe/marcaje corecte | 2 notițe Android preluate; bookmark Windows trimis și confirmat `rev 1` |
| Server offline nu blochează biblioteca | teste fake offline/retry + mesaj UI; biblioteca citește SQLite local |
| Funcții neexistente nu sunt prezentate ca active | AI „neconfigurat”, transcriere placeholder, atașamente marcate local-only |
| Teste | 63/63 xUnit; test real ZimaOS trecut |

## 5. Sincronizare reală — cronologie

1. Cod de pairing generat prin API admin (bearer citit din `.env` pe ZimaOS,
   fără afișare).
2. Client Windows: `Pending`; aprobare **externă** prin API admin; apoi `Paired`
   și token în DPAPI.
3. Pull: 4 schimbări (materie, lecție, 2 notițe) + 1 audio descărcat.
4. Fișierul audio: `%LOCALAPPDATA%\LectureCompanion\media\01a20ece-…\audio\lecture.m4a`,
   SHA-256 verificat înainte de atașare.
5. Redare reală în player și afișare timeline/note/marcaj.
6. Push bookmark Windows → server `rev 1`.
7. CRUD Windows (materie „Seminar Windows Faza 4”, lecție, notiță, marcaj) →
   push → toate `rev 1` pe server.
8. Sincronizare manuală finală: **5 trimise, 4 primite, 0 conflicte, 0 erori**.

### 5.1 Regresie găsită la primul sync real

Primul pull a eșuat cu:

```text
The instance of entity type 'LectureEntity' cannot be tracked because another
instance with the same key value for {'Id'} is already being tracked.
```

Cauza: serverul poate trimite două revizii ale aceleiași entități în același
batch; căutarea `FirstOrDefaultAsync` nu vede entitatea deja adăugată în context.
Corecție: căutare în `DbSet.Local` înainte de interogarea DB, pentru upsert și
delete, la toate tipurile. A fost adăugat testul
`Pull_applies_two_revisions_of_the_same_lecture_in_one_batch`.

## 6. Teste executate

```powershell
cd windows
dotnet build LectureCompanion.slnx
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj
```

Rezultat: **63/63**, 0 eșecuri, ~4 s.

Testul de integrare reală (opt-in, aprobare externă):

```powershell
$env:LC_SERVER="192.168.1.134"; $env:LC_PORT="18443"
$env:LC_PIN="<SPKI hex>"; $env:LC_PAIRING_CODE="<cod admin>"
$env:LC_EXPECT_LECTURE="01a20ece-b49a-75b5-a6c1-d96c11f53d46"
$env:LC_EXPECT_TITLE="Conflict local"
$env:LC_EXPECT_SHA="294875d05d7bce03ce292d3ce005de41f3bf90a47ec1c095a06a62ff2a4cbc09"
$env:LC_EXPECT_SIZE="17657"
$env:LC_USE_APP_PROFILE="1"; $env:LC_KEEP_PAIRED="1"
dotnet test tests\LectureCompanion.Tests\LectureCompanion.Tests.csproj `
  --filter "FullyQualifiedName~SyncApiIntegrationTests" -v:n
```

Rezultat: `Passed` (3 s). Fără variabilele `LC_*`, testul revine imediat.

Verificări UI automate (UI Automation, nu parte din suită):

- toate paginile se deschid fără excepții XAML;
- creare materie/lecție/notiță/marcaj, restart, persistență;
- redare audio: butonul `Redă` → `Pauză`;
- sync din aplicație: 5 trimise / 4 primite;
- screenshot-uri în [`reports/phase4/`](phase4/).

## 7. Limitări și devieri

1. **AI local neconfigurat** — Faza 5; nicio stare live, nicio transcriere.
2. **Atașamente local-only** — serverul Fazei 3 nu are entitate; UI marchează.
3. **Interfața în engleză** — preferință salvată, ecranele rămân în română.
4. **Conflict real pe ZimaOS** — neprovocat intenționat în Faza 4; testat cu
   serverul fake și pe Android în Faza 3.
5. **Fără E2EE v1** — risc acceptat; serverul poate citi metadata/audio.
6. **Fără MSIX** — build unpackaged, self-contained; instalatorul rămâne Faza 8.
7. **Fără dashboard admin** — pairing/revocare prin API bearer.
8. **Notițe fără audio** — afișate „fără timp”; playerul nu modifică originalul.
9. **Backup offsite / GC blob / ștergere permanentă** — rămân din fazele
   anterioare, neexecutate aici.

## 8. Fișiere principale

- `windows/src/LectureCompanion.Data/` — entități, context, migrare FTS5.
- `windows/src/LectureCompanion.Core/` — setări, import policy, DTO-uri.
- `windows/src/LectureCompanion.Services/` — library, import, media, sync, TLS,
  DPAPI, audio probe.
- `windows/src/LectureCompanion.App/` — shell, 6 pagini, ViewModels, controale.
- `windows/tests/LectureCompanion.Tests/` — 63 teste, inclusiv integrarea reală.
- `docs/WINDOWS_APP.md`, `docs/BUILD_AND_TEST.md`, `README.md`,
  `PHASE_TRACKER.md`, `reports/PHASE_04_REPORT.md`.

## 9. Următoarea acțiune

Faza 4 este gata pentru revizuire. **Nu se începe Faza 5** până la acceptarea
explicită. Pentru acceptare, verifică build-ul, cele 63 de teste, sync-ul real și
capturile din `reports/phase4/`.
