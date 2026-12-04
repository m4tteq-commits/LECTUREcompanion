# Înregistrare audio Android — implementare, recuperare și testare

> **Statut:** implementat în Faza 2 (24 noiembrie 2026). Codul real este în `android/app/src/main/kotlin/com/lecturecompanion/capture/` și `android/core/data/`.
> **Regulă:** originalul ADTS rămâne păstrat; M4A este derivat. Nu se promite recuperarea audio-ului care nu a ajuns pe disc.
> **Testare:** emulator API 37 pentru UI/DB/stare și fișiere reale; **Xiaomi 14 real** pentru microfon, ecran blocat 31 min, force-stop, reboot, fotografie și redare Windows (24 nov. 2026). Rămân apelul real, microfonul ocupat și 2–3 h — vezi [XIAOMI14_HYPEROS_CHECKLIST.md](XIAOMI14_HYPEROS_CHECKLIST.md).

## 1. Format și segmentare

| Element | Implementare |
|---|---|
| Sursă | `AudioRecord`, `MIC`, PCM 16-bit, mono, 48 kHz |
| Codec | `MediaCodec` AAC-LC, 96 kbps |
| Container original | **ADTS AAC**, fiecare frame cu header propriu |
| Segment | implicit 10 minute, configurabil 5–30 din Setări |
| Fișier segment | `files/recordings/<lecture_id>/seg-0000.aac.part` → `seg-0000.aac` |
| Derivare | remux **lossless** ADTS → M4A (`lecture.m4a`) pentru player/Windows |
| Checksum | SHA-256 pe fiecare segment finalizat; comparația payload M4A vs ADTS s-a făcut în smoke testul de emulator |
| Metadate | Room v2: `recording_segments` cu `segment_index`, `start_ms`, `end_ms`, `size_bytes`, `sha256`, `file_name`, `state` |

**De ce ADTS:** fiecare frame are header propriu, deci fișierul rămâne decodabil fără un atom final. La crash se pierde cel mult segmentul curent, nu toată înregistrarea. M4A este derivat pentru compatibilitate cu Windows Media Foundation.

**Remux:** `AdtsToM4aRemuxer` parsează frame-urile ADTS, construiește `MediaFormat` (`audio/mp4a-latm`, sample rate, canale, `csd-0` AudioSpecificConfig) și scrie payload-urile în `MediaMuxer`. Nu se decodează și nu se re-encodează. Dacă remux-ul eșuează, ADTS rămâne sursa redabilă, iar UI-ul afișează eroarea.

**Indexare:** primul segment al unei înregistrări este `seg-0000.aac`; numele este contractual pentru recuperare (`SegmentNaming`).

## 2. Componente

| Componentă | Rol |
|---|---|
| `AacRecorder` | Firul de captură: microfon → PCM → encoder AAC → ADTS; rotație segmente, pauză/reluare, flush |
| `AdtsSegmentWriter` | Scrie frame-uri în `.part`, `fsync`, redenumește atomic la `.aac`, calculează SHA-256 |
| `RecordingService` | Foreground service `microphone`, notificare, cronometru, audio focus, wake lock, finalizare |
| `CaptureStore` | Stare procesuală partajată între service și ecrane; nu este persistată |
| `RecordingRepository` | Persistă segmente, calculează durata, derivă M4A, marchează starea lecției |
| `RecordingRecovery` | Recuperare la pornire: `.part`, `.aac` orfan, lecții `RECORDING`, remux |
| `RecordingFiles` | Layout privat, statistici de spațiu, import fotografie |
| `RecorderStateMachine` | Tranziții pure, testabile pe JVM, fără tipuri Android |

## 3. Ciclul de viață

```mermaid
stateDiagram-v2
    [*] --> IDLE
    IDLE --> PREPARING: tap Înregistrează (Activity vizibil)
    PREPARING --> RECORDING: permisiune + spațiu + microfon pornit
    PREPARING --> ERROR: permisiune refuzată / microfon ocupat / spațiu
    RECORDING --> PAUSED: pauză / audio focus pierdut / silențiere
    PAUSED --> RECORDING: reluare
    RECORDING --> FINALIZING: oprire
    PAUSED --> FINALIZING: oprire
    FINALIZING --> READY: segmente + SHA-256 + M4A
    FINALIZING --> ERROR: eroare de scriere/remux
    ERROR --> IDLE: reset
    READY --> [*]
```

- **Pornire:** serviciul este pornit dintr-un Activity vizibil, apelează imediat `startForeground(..., FOREGROUND_SERVICE_TYPE_MICROPHONE)`, verifică `RECORD_AUDIO`, spațiul liber și apoi deschide microfonul. Microfonul ocupat este raportat sincron, nu simulat.
- **Pauză:** se finalizează segmentul curent, se eliberează `AudioRecord` și `MediaCodec`; la reluare se deschide o sesiune nouă și un segment nou. Timpul pauzei nu intră în durată și nici în timestamp-urile notițelor.
- **Oprire:** se cere encoder-ului end-of-stream, se golește coada, se finalizează ultimul segment, se calculează SHA-256, se persistă în Room și se derivează M4A.
- **Flush:** writer-ul face flush periodic (aproximativ la 2 s) și `fsync` la închiderea segmentului. Bytes încă aflate în bufferele `AudioRecord`/`MediaCodec` nu pot fi recuperate.
- **Redare:** playerul folosește M4A; ADTS rămâne arhivă și este afișat în ecranul „După curs”.

## 4. Recuperare

### 4.1 Închidere bruscă / proces omorât / force-stop

La fiecare pornire a aplicației, `RecordingRecovery.recover()` rulează înainte de afișarea bibliotecii:

1. Scanează `recordings/*/seg-*.aac.part`.
2. Parsează frame-urile ADTS și trunchiază la ultimul frame complet; un fișier fără niciun frame este șters și raportat corrupt.
3. Calculează `end_ms` din numărul de frame-uri (1024 samples/frame la 48 kHz).
4. Calculează SHA-256, redenumește atomic `.part` → `.aac`, creează rândul `recording_segments` cu `state=RECOVERED`.
5. Reconciliază și fișierele `.aac` finalizate pentru care insertul Room nu a supraviețuit (rename-ul și insertul nu sunt o singură tranzacție).
6. Marchează lecțiile rămase în `RECORDING` ca `INTERRUPTED` și re-derivă M4A din segmentele existente.

**Nu se promite** recuperarea frame-urilor aflate în bufferul `AudioRecord`/`MediaCodec` în momentul morții procesului. Se recuperează numai datele scrise pe disc.

### 4.2 Întreruperi în timpul înregistrării

| Eveniment | Comportament implementat |
|---|---|
| Apel / audio focus pierdut | `AUDIOFOCUS_LOSS` sau `LOSS_TRANSIENT` → pauză automată, segment finalizat, notificare; reluare manuală |
| Sistemul silenționează microfonul | `AudioRecordingCallback.onRecordingConfigChanged` → pauză automată cu motivul `RECORDING_SILENCED` |
| Microfon ocupat de altă aplicație | `AudioRecord` nu ajunge în starea `RECORDING`; eroare `MICROPHONE_BUSY`, fără înregistrare falsă |
| Permisiune revocată | `SecurityException` → `PERMISSION_DENIED`; oprire controlată, segmentele anterioare rămân |
| Căști/Bluetooth | implicit microfonul telefonului; rutarea nu este forțată și nu este promisă |
| Ecran blocat | serviciul continuă dacă permisiunile și politica HyperOS permit; wake lock parțial cât timp se înregistrează |
| Baterie foarte redusă | nu există oprire automată după nivelul bateriei în această fază; HyperOS poate opri serviciul, iar recuperarea preia ce este pe disc |

### 4.3 Spațiu insuficient

- La start: `StoragePolicy.canStart` cere `max(200 MB, 2 × estimare segment)`.
- În timpul înregistrării: verificare la fiecare segment finalizat și la fiecare 30 s.
- Sub prag: `abort(OUT_OF_SPACE)` → oprire curată, segment finalizat, mesaj clar.
- **Nu se șterge niciun fișier existent** pentru a face loc.
- Spațiul liber este afișat în Home, Setări și înainte de pornire.

## 5. Cerințe Android pentru foreground microphone service

### 5.1 Manifest și permisiuni

```xml
<uses-permission android:name="android.permission.RECORD_AUDIO" />
<uses-permission android:name="android.permission.FOREGROUND_SERVICE" />
<uses-permission android:name="android.permission.FOREGROUND_SERVICE_MICROPHONE" />
<uses-permission android:name="android.permission.POST_NOTIFICATIONS" />
<uses-permission android:name="android.permission.WAKE_LOCK" />

<service
    android:name=".capture.RecordingService"
    android:foregroundServiceType="microphone"
    android:exported="false"
    android:stopWithTask="false" />
```

- `RECORD_AUDIO` este runtime; se cere în context, cu explicație, din Home.
- `POST_NOTIFICATIONS` este runtime pe Android 13+; refuzul nu blochează serviciul, dar notificarea poate fi ascunsă de sistem.
- Serviciul pornește numai din **Activity vizibil** (regula while-in-use Android 14+).
- `startForeground()` este apelat imediat, cu tipul `microphone`.
- Notificarea este `ongoing`, cu acțiuni Pauză/Reluare/Oprire și cronometru; canal `IMPORTANCE_LOW`, fără sunet/vibrație.
- Serviciul este `START_NOT_STICKY`: după un kill nu inventează o înregistrare nouă, ci recuperează bytes-ii de pe disc.
- `stopWithTask=false`: eliminarea task-ului din recents nu oprește înregistrarea.
- Wake lock parțial (`PARTIAL_WAKE_LOCK`) este ținut cât timp se înregistrează, cu timeout de 6 h; este eliberat la pauză/oprire.
- `AudioManager.AudioRecordingCallback` este înregistrat pentru a detecta silențierea de către sistem.

### 5.2 HyperOS / Xiaomi 14

HyperOS poate opri servicii de fundal și poate restricționa autostartul. Aplicația:

1. Afișează ecranul „Configurare HyperOS” cu pași manuali:
   - Setări → Aplicații → Lecture Companion → Economisire baterie → **Fără restricții**;
   - Autostart → **Permite**;
   - Blochează aplicația în lista de aplicații recente (lock);
   - Permite notificările;
   - Permite microfonul când aplicația este în uz.
2. Deschide direct setările aplicației, notificărilor și bateriei.
3. **Nu** încearcă să ocolească protecțiile sistemului și nu promite funcționarea fără aceste setări.
4. Testarea explicită pe telefon real este în [XIAOMI14_HYPEROS_CHECKLIST.md](XIAOMI14_HYPEROS_CHECKLIST.md).

## 6. Note, bookmarks și fotografie

- **Notiță rapidă:** text salvat imediat cu `timestamp_ms` relativ la înregistrare; nu oprește și nu întrerupe captura.
- **Bookmark:** tipuri `IMPORTANT`, `QUESTION`, `UNCLEAR`, `EXAM`, `HOMEWORK`, `FREE_NOTE`; fiecare primește timestamp relativ și apare în timeline.
- **Observație finală:** notă fără timestamp, adăugată după curs.
- **Fotografie:** system Photo Picker (`PickVisualMedia`), fără `READ_MEDIA_IMAGES`; URI-ul selectat este copiat în spațiul privat al aplicației (`photo-<timestamp>.jpg`). Se poate înlocui.
- **Editare:** redare M4A, redenumire, mutare la altă materie, ștergere cu confirmare (inclusiv fișierele audio, nota finală, notițele, marcajele și fotografia).
- **Dictare locală:** opțională în prompt; nu a fost implementată în Faza 2. Notițele rămân text, fără cloud.

## 7. Persistență Room v2

Migrarea `MIGRATION_1_2` este aditivă, cu valori implicite SQL, astfel încât notițele existente rămân intacte:

| Tabel | Coloane adăugate în v2 |
|---|---|
| `courses` | `professor`, `semester` |
| `lectures` | `photo_path`, `playback_path`, `interrupted` |
| `notes` | `kind` (implicit `QUICK`) |
| `bookmarks` | `type` (implicit `FREE_NOTE`) |
| `recording_segments` | tabel nou, cu `state` (implicit `FINALIZED`) |

Schema este exportată în `android/core/data/schemas/.../2.json`. `MigrationTestHelper` nu a fost folosit deoarece API-ul `androidTest` assets al AGP 9 a crăpat; migrarea este verificată printr-o bază SQLite v1 construită manual și deschisă cu Room v2.

## 8. Rezultate reale

### 8.1 Teste automate

| Set | Rezultat |
|---|---|
| JVM (`:core:domain`, `:core:data`) | **41/41** — state machine, ADTS, segment writer, storage policy, settings, schema |
| Instrumentate pe emulator (`:core:data:connectedDebugAndroidTest`) | **9/9** — Room CRUD/persistență, migrare v1→v2 reală, ADTS→M4A, recuperare |
| `:app:lintDebug` | **0 erori**, 34 avertismente (resurse nefolosite, țintă SDK, typo-uri în textul românesc) |

### 8.2 Smoke test end-to-end pe emulator

Emulator `Medium_Phone_API_37.0` (Android 17), microfon virtual:

- înregistrare reală pornită/oprită, pauză/reluare;
- M4A derivat redabil: **1.400.649 bytes**, **5.372 frame-uri AAC**, **114.602 ms**;
- notiță la **42.453 ms** și bookmark la **101.418 ms**, păstrate în Room;
- SHA-256 al segmentului a coincis cu DB; payload-ul M4A a fost **byte-identical** cu payload-urile ADTS (`10932251…f54afe`);
- ecran stins ~75 s cu înregistrare activă;
- force-stop → `seg-0000.aac.part` recuperat la următoarea pornire: **680 frame-uri**, **14.506 ms**, stare `RECOVERED`, lecție `INTERRUPTED`;
- fotografie prin Photo Picker salvată în spațiul privat;
- CRUD materii, mutare/redenumire/ștergere lecție, observație finală.

### 8.3 Xiaomi 14 real

| Test | Rezultat |
|---|---|
| Înregistrare | ✅ **47,146 s**, 2 segmente, M4A **575.630 bytes** |
| Pauză/reluare | ✅ un ciclu: timer înghețat în pauză, reluat corect |
| Notiță / bookmark | ✅ **11,605 s** / **12,800 s** |
| Remux | ✅ **2.210 frame-uri**; payload ADTS/M4A identic (`dba520a4…12957f`) |
| Redare pe telefon | ✅ `00:04 / 00:47` |
| Ecran stins | ✅ **31 min 28 s**, 4 segmente (3 × 10 min + 88,256 s), M4A **23.014.021 bytes** |
| Force-stop | ✅ segment recuperat, lecție `INTERRUPTED` |
| Reboot | ✅ după deblocare, segment **14,165 s** recuperat, `INTERRUPTED` |
| Permisiune revocată | ⚠️ Android a omorât procesul; datele au fost recuperate la relansare, fără mesaj în app |
| Microfon ocupat | ⚠️ Android a preemptat Mi Sound Recorder; eroarea nu a fost reprodusă |
| Fotografie / ștergere | ✅ fotografie copiată; director șters; tombstone DB pentru sync |
| Windows Media Foundation | ✅ durată **47 s**, audio, poziția **2,99 s** |
| Teste instrumentate pe telefon | ✅ **20/20 emulator + 5 pe Xiaomi 14 ↔ ZimaOS** (Faza 3) |

Baterie după 31 min: **68%**, baterie **30,9 °C**, CPU max ~**89,9 °C**; fără crash-uri.

### 8.4 Ce nu a fost testat

Vezi tabelul complet din [BUILD_AND_TEST.md](BUILD_AND_TEST.md) §7 și checklist-ul Xiaomi. Pe scurt: apel real/audio focus, microfon ocupat reprodus, 2-3 ore; testele instrumentate rulează atât pe emulator, cât și pe telefon (Faza 3).

## 9. Limitări cunoscute

- Directorul de stocare personalizat este amânat; captura scrie în spațiul privat al aplicației. Un director SAF ar cere alt model de permisiuni și este documentat ca muncă viitoare.
- Recuperarea acoperă numai datele flush-uite pe disc; nu există garanție pentru ultimele secunde din buffere.
- Remux-ul depinde de `MediaMuxer`; dacă eșuează, fișierele ADTS rămân sursa și UI-ul semnalează lipsa M4A.
- Serviciul nu pornește din fundal și nu ocolește restricțiile HyperOS.
- Dictarea locală nu este implementată (opțională în faza 2).
- Notificarea poate fi ascunsă de sistem dacă utilizatorul refuză `POST_NOTIFICATIONS`, deși serviciul rulează.
- Dacă permisiunea este revocată din Setări în timpul înregistrării, Android omoară procesul; aplicația nu poate afișa un mesaj în acel moment. Datele flush-uite sunt recuperate la următoarea pornire, iar Home cere din nou permisiunea.
- Pe Xiaomi 14, HyperOS a cerut activarea „Instalare via USB”; după aceea APK-ul de test se instalează cu `adb install -r -t`, iar testele instrumentate rulează pe telefon.
- Testul cu microfon ocupat nu a fost reprodus pe Xiaomi 14: Android a oprit cealaltă aplicație și a permis captura noastră.
