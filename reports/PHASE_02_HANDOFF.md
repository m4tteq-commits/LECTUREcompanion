# Predare de context — după Faza 2

- **Faza încheiată:** 2 — captură audio Android, notițe, bookmarks, bibliotecă offline
- **Stare:** implementată și testată pe emulator **și pe Xiaomi 14 real**; **acceptarea finală este în așteptare** pentru T4/T5/T9
- **Commit:** `fe59c37` (`feat: phase 2 android capture`), `3b46f31` (`fix: recovery banner`), `010b04b` (`docs: Xiaomi 14 test results`)
- **Faza anterioară:** 1 acceptată la 24 noiembrie 2026
- **Faza următoare:** 3 — **neîncepută**; nu porni sincronizarea/pairing-ul până la acceptarea explicită a Fazei 2

## Ce s-a livrat

| Zonă | Stare |
|---|---|
| Captură reală | `AudioRecord` PCM 16-bit mono 48 kHz → `MediaCodec` AAC-LC 96 kbps → ADTS |
| Remux | ADTS → M4A lossless cu `MediaMuxer`; originalul rămâne |
| Foreground service | tip `microphone`, notificare cu Pauză/Reluare/Oprire, `START_NOT_STICKY`, `stopWithTask=false` |
| Persistență | Room v2 + `MIGRATION_1_2`, repository-uri pentru materii, lecții, notițe, bookmarks, segmente |
| Recuperare | `.part` trunchiat/redenumit, `.aac` orfan reconciliat, lecții `RECORDING` → `INTERRUPTED`, M4A re-derivat |
| UI | Home, ecran înregistrare, „După curs”, bibliotecă, materii, HyperOS, Setări |
| Notițe/bookmarks | 6 tipuri de bookmark, timestamp relativ, notiță finală |
| Fotografie | system Photo Picker, copie în spațiul privat |
| Teste | **41 JVM + 9 instrumentate** (emulator); teste funcționale pe Xiaomi 14; lint 0 erori |
| Rezultate telefon | 47 s captură, ecran stins **31 min 28 s**, force-stop, reboot, foto, Windows |

## Comenzi verificate

```powershell
$env:PATH = (($env:PATH -split ';') | ForEach-Object { $_.Trim('"') } | Where-Object { $_ -ne '' }) -join ';'
cd android
.\gradlew.bat :app:assembleDebug testDebugUnitTest --no-daemon
.\gradlew.bat :app:lintDebug --no-daemon

$env:ANDROID_SERIAL = "emulator-5554"
.\gradlew.bat :core:data:connectedDebugAndroidTest --no-daemon
```

- Emulator: `emulator-5554`, AVD `Medium_Phone_API_37.0`, Android 17/SDK 37.
- Telefon: `f3b6d9f0`, Xiaomi 14 `23127PN0CG`, Android 16, HyperOS `OS3.0.305.0.WNCEUXM`.
- Al treilea dispozitiv: Huawei `6RGUN26102G00169`, Android 12/SDK 31 — nu poate instala aplicația (`minSdk 34`).
- Din cauza `PATH`-ului moștenit malformat, comenzile Gradle au rulat cu `--no-daemon` și `PATH` sanitizat. Pentru teste instrumentate este obligatoriu `ANDROID_SERIAL`, altfel UTP încearcă instalarea pe toate cele 3 dispozitive.

## Blocaje rămase

1. **APK-ul de test instrumentat** — HyperOS returnează `INSTALL_FAILED_USER_RESTRICTED` pentru `data-debug-androidTest.apk`, deși aplicația normală se instalează. Testele instrumentate rămân **9/9 pe emulator**.
2. **T4 apel/audio focus** — neexecutat; necesită un apel real.
3. **T5 microfon ocupat** — Android a preemptat Mi Sound Recorder, deci `MICROPHONE_BUSY` nu a fost reprodus.
4. **T9 2–3 h** — testul de 31 min a trecut; durata maximă nu a fost rulată.

## Ce nu este validat

- calitatea audio percepută (agentul nu poate asculta);
- apeluri reale / audio focus real;
- 2–3 ore continuu, termică de durată;
- scenariul `MICROPHONE_BUSY` cu o aplicație care păstrează microfonul;
- comportamentul HyperOS cu battery saver/autostart modificate;
- testele instrumentate pe telefon.

Emulatorul a validat UI, Room, starea, fișierele, remux-ul structural și recuperarea; telefonul a validat microfonul, ecranul stins 31 min, force-stop, reboot, fotografia și Windows Media Foundation.

## Fișiere de citit de următorul agent

1. `EXECUTION_RULES.md`
2. `MASTER_SPEC.md`
3. `prompts/PHASE_02_ANDROID_CAPTURE.md`
4. `reports/PHASE_02_REPORT.md`
5. `reports/PHASE_02_REVIEW.md`
6. `docs/ANDROID_RECORDING.md`
7. `docs/XIAOMI14_HYPEROS_CHECKLIST.md`
8. `docs/BUILD_AND_TEST.md`
9. `docs/DATA_MODEL.md`
10. `docs/RISK_REGISTER.md`
11. `PHASE_TRACKER.md`

## Note pentru Faza 3

- Nu porni sync/pairing până la acceptarea explicită a Fazei 2.
- Nu modifica schema Room fără o migrare nouă; v2 este deja exportată.
- Păstrează originalul ADTS; M4A este derivat.
- Nu adăuga AI, Windows sau PDF în Faza 3.
- Tokenurile vor folosi Keystore, nu `SharedPreferences`.
- Pin-ul TLS este pe **SPKI-ul CA**, nu pe leaf.
- Stack-ul ZimaOS rulează (`lecturecompanion-db-1`, `-api-1`, `-caddy-1`); Caddy `18443`; api/db fără port public.
- Nu hardcoda adresa serverului; `192.168.1.134` este configurabilă.

## Dovezi

- `reports/PHASE_02_REPORT.md` §3 — build, teste, smoke test, cifre.
- `docs/ANDROID_RECORDING.md` §8 — rezultate și limitări.
- `docs/XIAOMI14_HYPEROS_CHECKLIST.md` — testele rămase și tabelul de rezultate.
- `android/core/data/build/reports/androidTests/connected/debug/index.html` — raportul instrumentat local (nu este commitat).
- Fișierele audio de test au rămas doar pe emulator, în spațiul privat al aplicației; nu s-au adăugat în repository.
