# Raport Faza 2 — captură audio Android

**Data:** 24 noiembrie 2026
**Scop:** implementarea exclusivă a experienței Android de captură, notițe, bookmarks, bibliotecă offline și ecran „După curs”, conform `prompts/PHASE_02_ANDROID_CAPTURE.md`.
**Stare:** **implementată și testată pe emulator și pe Xiaomi 14 real; acceptarea finală este în așteptare** pentru apel/audio focus, microfon ocupat și 2–3 h. Faza 3 nu a fost începută.

---

## 1. Rezumat

| Obiectiv din prompt | Stare | Dovadă |
|---|---|---|
| Home cu buton dominant, materie rapidă, cursuri recente | ✅ | `HomeScreen.kt`, `HomeViewModel.kt` |
| CRUD materii și lecții cu Room + migrații | ✅ | `CoursesScreen.kt`, repository-uri, `MIGRATION_1_2` |
| Motor real de înregistrare | ✅ | `AacRecorder.kt`: `AudioRecord` + `MediaCodec` AAC + ADTS |
| Foreground service cu ecran blocat | ✅ testat pe telefon 31 min 28 s | `RecordingService.kt`, tip `microphone` |
| Pornire/pauză/reluare/oprire, cronometru, notificare | ✅ | ecran înregistrare + notificare cu acțiuni |
| Segmente sigure, metadate, checksum, original păstrat | ✅ | `AdtsSegmentWriter`, SHA-256, `.part` → `.aac`, M4A derivat |
| Recuperare după kill/restart | ✅ | `RecordingRecovery.kt`; force-stop, revocare permisiune și reboot pe telefon |
| Erori: spațiu, permisiune, microfon ocupat, întreruperi | ✅ | `RecordingError`, `StoragePolicy`, audio focus, silencing callback |
| Notițe rapide fără oprirea înregistrării | ✅ | `RecordingScreen.kt`, `NoteRepository` |
| Bookmarks cu 6 tipuri și timestamp | ✅ | `BookmarkType`, `BookmarkRepository` |
| Fotografie fără permisiuni excesive | ✅ | system Photo Picker, copie în spațiul privat |
| Bibliotecă mobilă offline | ✅ | `LibraryScreen.kt`, `LibraryViewModel.kt` |
| Ecran „După curs” | ✅ | `LectureDetailScreen.kt` |
| Instrucțiuni HyperOS | ✅ | `HyperOsScreen.kt`, `docs/XIAOMI14_HYPEROS_CHECKLIST.md` |

**Livrabile:** cod Android real (fără mock), Room v2 cu migrare, repository-uri, UI complet, 41 teste JVM + 9 instrumentate pe emulator, teste funcționale pe Xiaomi 14, checklist Xiaomi, documentație actualizată.

## 2. Ce s-a implementat

### 2.1 Domeniu și persistență

- `RecorderStateMachine`: tranziții pure `IDLE → PREPARING → RECORDING ↔ PAUSED → FINALIZING → READY/ERROR`, timp injectat, fără tipuri Android.
- `StoragePolicy`: segment implicit 10 min (5–30), prag `max(200 MB, 2× segment)`, bitrate 96 kbps, fără ștergerea înregistrărilor existente.
- `Adts`: parser/header/scanner, durată din numărul de frame-uri (1024 samples/frame la 48 kHz), segment naming `seg-0000.aac`.
- Room **v2**: `courses` (+`professor`, `semester`), `lectures` (+`photo_path`, `playback_path`, `interrupted`), `notes` (+`kind`), `bookmarks` (+`type`), tabel nou `recording_segments`.
- `MIGRATION_1_2` aditivă, cu valori implicite SQL; schema exportată `schemas/.../2.json`.
- Repository-uri: `CourseRepository`, `LectureRepository`, `NoteRepository`, `BookmarkRepository`, `RecordingRepository`.
- `RecordingRecovery`: recuperare `.part`, reconciliere `.aac` orfan, marcare `INTERRUPTED`, re-derivare M4A.

### 2.2 Captură audio reală

- `AudioRecord` cu sursa `MIC`, PCM 16-bit, mono, 48 kHz; buffer `max(2 × minBuffer, 16 KB)`.
- `MediaCodec` AAC-LC, 96 kbps, `AACObjectLC`.
- Fiecare frame AAC este învelit în header ADTS și scris în `seg-NNNN.aac.part`.
- `AdtsSegmentWriter`: flush periodic (~2 s), `fsync`, redenumire atomică, SHA-256.
- Rotație la durata configurată; pauza închide microfonul și encoder-ul, reluarea deschide o sesiune nouă.
- Oprirea face end-of-stream, golește encoder-ul, finalizează ultimul segment.
- `AdtsToM4aRemuxer`: `MediaMuxer` lossless, fără re-encode; eșecul remux-ului nu șterge ADTS.

### 2.3 Foreground service

- `RecordingService` pornit din Activity vizibil, `startForeground(..., FOREGROUND_SERVICE_TYPE_MICROPHONE)` imediat.
- `START_NOT_STICKY`, `stopWithTask=false`.
- Canal `IMPORTANCE_LOW`, notificare ongoing cu Pauză/Reluare/Oprire și cronometru.
- Wake lock parțial cât timp se înregistrează (timeout 6 h), eliberat la pauză/oprire.
- Audio focus `GAIN_TRANSIENT` + `AudioRecordingCallback`; pierderea focusului sau silențierea produc `PauseReason`.
- Verificări: permisiune, spațiu la start, spațiu la fiecare segment și la 30 s.

### 2.4 UI

- **Home:** buton dominant „Înregistrează cursul”, selector materie, titlu opțional, spațiu liber, banner recuperare, cursuri recente.
- **Înregistrare:** cronometru, puls microfon, pauză/reluare/oprire, notiță rapidă, bookmark cu tip, timeline live.
- **După curs / detaliu:** metadate, stare locală, redare M4A, fotografie, redenumire, mutare, ștergere, observație finală, listă segmente cu SHA-256.
- **Bibliotecă:** căutare în titluri/materii, filtru materie, pluralizare corectă, stare offline.
- **Materii:** creare/editare/ștergere cu confirmare; lecțiile rămân la ștergerea materiei.
- **HyperOS:** pași manuali și butoane către setările aplicației/notificărilor/bateriei.
- **Setări:** lungime segment 5–30 min, spațiu liber, limbă, profil AI, privacy notice.

### 2.5 Fotografie

- `ActivityResultContracts.PickVisualMedia` (system Photo Picker).
- Fișierul selectat este copiat în `files/recordings/<lectureId>/photo-<timestamp>.jpg`.
- Nu se cere `READ_MEDIA_IMAGES`; nu se păstrează URI-ul extern după copiere.

## 3. Teste și rezultate reale

### 3.1 Build și lint

```powershell
cd android
.\gradlew.bat :app:assembleDebug testDebugUnitTest --no-daemon
.\gradlew.bat :app:lintDebug --no-daemon
```

| Verificare | Rezultat |
|---|---|
| `:app:assembleDebug` | ✅ `BUILD SUCCESSFUL` |
| Teste JVM | ✅ **41/41** |
| Teste instrumentate | ✅ **9/9** pe emulator |
| Lint | ✅ **0 erori**, 34 avertismente |

Distribuție JVM: `:core:domain` 29 (Adts 11, RecorderStateMachine 8, ServerAddress 7, UuidV7 3), `:core:data` 12 (AdtsSegmentWriter 4, SchemaExport 3, SettingsCodec 5).

### 3.2 Teste instrumentate

```powershell
$env:ANDROID_SERIAL = "emulator-5554"
.\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon
```

- persistență Room pentru curs/lecție/notiță/bookmark/segment;
- migrare reală v1→v2 (bază v1 construită manual, deschisă cu Room v2);
- ADTS→M4A: structură validă (100 access units, 48 kHz, mono); comparația payload byte-identical este în smoke test, nu în testul instrumentat;
- recuperare: `.part` trunchiat/redenumit, `RECOVERED`, `INTERRUPTED`, remux.

Pe Xiaomi 14, APK-ul de test **nu se instalează**: HyperOS returnează `INSTALL_FAILED_USER_RESTRICTED` pentru `data-debug-androidTest.apk`, deși APK-ul aplicației se instalează. Testele instrumentate rămân valide pe emulator (9/9).

### 3.3 Smoke test end-to-end pe emulator

Emulator `Medium_Phone_API_37.0`, Android 17, aplicație instalată cu `adb install -r`.

| Pas | Rezultat |
|---|---|
| Înregistrare reală | ✅ M4A **1.400.649 bytes**, **5.372 frame-uri**, **114.602 ms** |
| Pauză/reluare | ✅ segmente separate, durata fără pauză |
| Notiță la 00:42 | ✅ `timestamp_ms = 42.453` |
| Bookmark „Important” la 01:41 | ✅ `timestamp_ms = 101.418` |
| Integritate | ✅ SHA-256 segment = DB; payload M4A byte-identical cu ADTS (`10932251…f54afe`) |
| Ecran stins ~75 s | ✅ înregistrare continuă |
| Force-stop | ✅ `.part` recuperat: **680 frame-uri**, **14.506 ms**, `RECOVERED`, lecție `INTERRUPTED` |
| Fotografie | ✅ Photo Picker, fișier copiat în spațiul privat |
| CRUD materii | ✅ creare, editare, ștergere cu lecții păstrate |
| Ștergere lecție | ✅ fișiere + notițe + marcaje + foto eliminate |
| Observație finală | ✅ salvată fără timestamp |
| Pluralizare | ✅ „1 notiță • 0 marcaje”, „0 notițe • 1 marcaj” |

Capturile UI au fost salvate în afara repository-ului; nu s-au adăugat date reale.

### 3.4 Teste pe Xiaomi 14 real

Telefon `23127PN0CG`, Android 16, HyperOS `OS3.0.305.0.WNCEUXM`, instalat după activarea „Instalare via USB”.

| Test | Rezultat |
|---|---|
| Înregistrare reală | ✅ **47,146 s**, 2 segmente, M4A **575.630 bytes** |
| Pauză/reluare | ✅ un ciclu: timer înghețat în pauză, reluat corect |
| Notiță / bookmark | ✅ **11,605 s** / **12,800 s** |
| Remux | ✅ **2.210 frame-uri**; payload ADTS/M4A identic (`dba520a4…12957f`) |
| Redare pe telefon | ✅ `00:04 / 00:47` |
| Redare Windows (Media Foundation) | ✅ durată **47 s**, audio, poziția **2,99 s** |
| Ecran stins 30+ min | ✅ **31 min 28 s**, 4 segmente (3 × 10 min + 88,256 s), M4A **23.014.021 bytes** |
| Force-stop | ✅ segment recuperat, lecție `INTERRUPTED` |
| Reboot | ✅ după deblocare, segment **14,165 s** recuperat, `INTERRUPTED` |
| Permisiune revocată | ⚠️ Android a omorât procesul; datele au fost recuperate la relansare, fără mesaj în app |
| Microfon ocupat | ⚠️ Android a preemptat Mi Sound Recorder; `MICROPHONE_BUSY` nu a fost reprodus |
| Fotografie / ștergere | ✅ fotografie copiată; director șters; tombstone DB pentru sync |
| Teste instrumentate pe telefon | ❌ APK de test blocat de HyperOS |

Baterie după 31 min: **68%**, baterie **30,9 °C**, CPU max ~**89,9 °C**; fără crash-uri în `logcat -b crash`.

## 4. Abateri și decizii

| # | Decizie | Motiv |
|---|---|---|
| A1 | Directorul de stocare rămâne spațiul privat al aplicației | SAF ar cere un model de permisiuni și persistare suplimentar; documentat ca muncă viitoare |
| A2 | Dictarea locală nu a fost implementată | Opțională în prompt; ar fi adăugat un model ASR în afara scopului Fazei 2 |
| A3 | Migrarea este testată fără `MigrationTestHelper` | API-ul `androidTest` assets din AGP 9 a crăpat; s-a construit o bază v1 reală |
| A4 | Wake lock ținut pe toată durata înregistrării, nu doar la scriere | Necesar pentru ca `AudioRecord` să ruleze cu ecranul stins; timeout 6 h |
| A5 | Al doilea segment este `seg-0001`, primul `seg-0000` | Indexarea începe de la 0; numele este contractual pentru recuperare |
| A6 | Fotografia este copiată, nu referită | URI-ul Photo Picker nu este stabil pe termen lung |
| A7 | Captura și ecranele sunt în `:app`, nu în module `:feature:*` | Livrarea mai rapidă și fără cicluri de dependențe; separarea în module rămâne o evoluție, nu o cerință a fazei |
| A8 | Bannerul de recuperare este ținut în `HomeViewModel`, nu în `remember` | Testul pe telefon a arătat că bannerul reapărea la fiecare revenire pe Home; corectat în `3b46f31` |

## 5. Blocaje și limitări

### 5.1 Xiaomi 14 / HyperOS

Telefonul (`f3b6d9f0`, `23127PN0CG`, Android 16, HyperOS `OS3.0.305.0.WNCEUXM`) a fost instalat după activarea **Instalare via USB** și testat funcțional. Blocajul `INSTALL_FAILED_USER_RESTRICTED` a fost rezolvat de utilizator.

Rămân deschise:

- **APK-ul de test instrumentat** — HyperOS îl respinge cu `INSTALL_FAILED_USER_RESTRICTED`, deși aplicația normală se instalează. Testele instrumentate rămân 9/9 pe emulator.
- **Apel real / audio focus** — neexecutat.
- **Microfon ocupat** — Android a preemptat Mi Sound Recorder; eroarea `MICROPHONE_BUSY` nu a fost reprodusă.
- **2–3 h continuu** — testul de 31 min a trecut, dar durata maximă nu a fost rulată.

### 5.2 Ce nu a fost validat

- calitatea audio percepută (agentul nu poate asculta);
- apeluri reale și audio focus real;
- 2–3 ore continuu, termică de durată;
- scenariul `MICROPHONE_BUSY` cu o aplicație care păstrează microfonul;
- comportamentul HyperOS cu battery saver/autostart modificate;
- testele instrumentate pe telefon.

Emulatorul a validat UI, Room, starea, fluxul de fișiere, remux-ul structural și recuperarea; telefonul a validat microfonul, ecranul stins 31 min, force-stop, reboot, fotografia și redarea Windows.

### 5.3 Limitări de cod

- Recuperarea nu poate include bytes-ii din bufferele `AudioRecord`/`MediaCodec` la momentul morții.
- Remux-ul depinde de `MediaMuxer`; dacă eșuează, ADTS rămâne sursa și UI-ul semnalează eroarea.
- Serviciul nu pornește din fundal și nu ocolește restricțiile HyperOS.
- Notificarea poate fi ascunsă dacă `POST_NOTIFICATIONS` este refuzat.
- Nu există oprire automată după nivelul bateriei în această fază.
- Revocarea permisiunii din Setări omoară procesul; mesajul în aplicație nu poate apărea în acel moment, dar datele flush-uite sunt recuperate.
- Pe Xiaomi 14, APK-ul de test instrumentat este blocat de HyperOS.

## 6. Fișiere principale

| Zonă | Fișiere |
|---|---|
| Domeniu | `core/domain/.../Capture.kt`, `Adts.kt`, `Models.kt` |
| Persistență | `core/data/.../db/Entities.kt`, `Migrations.kt`, `Daos.kt`, `Mappers.kt` |
| Fișiere/recuperare | `core/data/.../files/RecordingFiles.kt`, `recovery/RecordingRecovery.kt` |
| Audio | `core/data/.../audio/AdtsSegmentWriter.kt`, `AdtsFileScanner.kt`, `AdtsToM4aRemuxer.kt` |
| Captură | `app/.../capture/AacRecorder.kt`, `RecordingService.kt`, `CaptureStore.kt` |
| UI | `app/.../screens/HomeScreen.kt`, `RecordingScreen.kt`, `LectureDetailScreen.kt`, `LibraryScreen.kt`, `CoursesScreen.kt`, `HyperOsScreen.kt` |
| Navigare | `app/.../LectureCompanionApp.kt`, `MainActivity.kt` |
| Teste | `core/domain/src/test/...`, `core/data/src/test/...`, `core/data/src/androidTest/...` |

## 7. Ce trebuie să facă utilizatorul

1. ✅ Xiaomi 14 este instalat și testat funcțional.
2. Rulează testele rămase din `docs/XIAOMI14_HYPEROS_CHECKLIST.md`: **T4** (apel real), **T5** (microfon ocupat) și **T9** (2–3 h).
3. Confirmă setările HyperOS: baterie fără restricții, autostart, lock în recents, notificări, microfon.
4. Completează tabelul de rezultate din checklist.
5. Acceptă explicit Faza 2 după rezultate.

**Faza 3 nu începe** până la acceptarea explicită a Fazei 2.
