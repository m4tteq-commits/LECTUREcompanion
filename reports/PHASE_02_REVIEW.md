# Verificare tehnică — Faza 2

**Data:** 24 noiembrie 2026
**Obiect:** verificarea implementării Fazei 2 înainte de acceptarea utilizatorului
**Concluzie:** implementarea este **completă pentru scope-ul fazei** și a fost verificată pe emulator **și pe Xiaomi 14 real**. Build-ul, testele JVM, testele instrumentate pe emulator, captura reală, ecranul stins 31 min, force-stop, reboot, fotografia și redarea Windows trec. **Faza 2 nu este declarată acceptată**: rămân apelul real/audio focus, microfonul ocupat reprodus și testul de 2–3 h; acceptarea finală aparține utilizatorului.

> Acest document este o verificare tehnică internă, **nu** acceptarea utilizatorului. Acceptarea se face după rularea `docs/XIAOMI14_HYPEROS_CHECKLIST.md`.

---

## 1. Verificări efectuate

| Verificare | Metodă | Rezultat |
|---|---|---|
| Build Android | `:app:assembleDebug --no-daemon` | ✅ `BUILD SUCCESSFUL` |
| Teste JVM | `testDebugUnitTest` | ✅ **41/41** |
| Teste instrumentate | `:core:data:connectedDebugAndroidTest` pe `emulator-5554` | ✅ **9/9** |
| Lint | `:app:lintDebug` | ✅ **0 erori**, 34 avertismente |
| Instalare emulator | `adb install -r app-debug.apk` | ✅ |
| Flux înregistrare emulator | UI Automator + DB + fișiere | ✅ M4A redabil, 114.602 ms |
| Flux înregistrare Xiaomi 14 | UI Automator + DB + fișiere | ✅ M4A redabil, **47,146 s** |
| Pauză/reluare | smoke test + telefon | ✅ segmente separate, fără timp mort |
| Notițe/bookmarks | DB + UI | ✅ emulator `42.453/101.418 ms`; telefon `11.605/12.800 ms` |
| Integritate remux | payload M4A vs ADTS | ✅ identic (emulator și telefon) |
| Ecran stins | telefon, 31 min | ✅ 4 segmente, M4A 23 MB |
| Recuperare force-stop / reboot | telefon | ✅ `.part` recuperat, `INTERRUPTED` |
| Permisiune revocată | telefon | ⚠️ proces omorât de Android; date recuperate la relansare |
| Microfon ocupat | telefon | ⚠️ Android a preemptat Mi Sound Recorder; eroarea nu a fost reprodusă |
| Fotografie / ștergere | emulator + telefon | ✅ copiată; director șters; tombstone DB |
| Redare Windows | Media Foundation | ✅ 47 s, audio, poziția a avansat |
| Teste instrumentate pe telefon | `connectedDebugAndroidTest` | ❌ APK de test blocat de HyperOS |
| Apel real / 2–3 h | telefon | ⏳ neexecutate |

## 2. Criterii de acceptare din prompt

| Criteriu | Stare | Dovadă / observație |
|---|---|---|
| Înregistrarea pornește/se oprește, fișierul e redabil | ✅ pe emulator | M4A 1.400.649 bytes, redat în aplicație |
| Notițele/bookmarks au timestamp corect | ✅ | DB 42.453 / 101.418 ms |
| Datele supraviețuiesc închiderii aplicației | ✅ | Room + recuperare force-stop |
| Pauza/reluarea și erorile sunt gestionate | ✅ | state machine + smoke test + mapare erori |
| Înregistrarea nu depinde de server/internet | ✅ | tot fluxul local; nicio cerere de rețea |
| Build Android verificat | ✅ | `assembleDebug`, lint |
| Test pe Xiaomi 14 documentat separat | ✅ | instalare, captură 47 s, ecran stins 31 min, force-stop, reboot, foto, Windows |

**Verdict:** criteriile funcționale principale sunt îndeplinite pe hardware real. Rămân neexecutate apelul real/audio focus, reproducerea microfonului ocupat și durata de 2–3 h.

## 3. Puncte forte

- Originalul ADTS este păstrat, iar M4A este strict derivat; un eșec de remux nu distruge audio-ul.
- Recuperarea trunchiază la ultimul frame complet și **nu inventează** eșantioane.
- Starea procesuală (`CaptureStore`) este separată de starea persistată (Room), deci navigarea nu pierde cronometrul, iar după proces-death adevărul vine din DB + scanare.
- Permisiunea, spațiul, microfonul ocupat, audio focus și silențierea au mesaje și căi de oprire distincte.
- Fotografia folosește Photo Picker, fără permisiuni largi.
- Migrarea Room v2 este aditivă și testată pe o bază v1 reală.

## 4. Riscuri și observații

| # | Observație | Impact | Recomandare |
|---|---|---|---|
| O1 | APK-ul de test instrumentat este blocat de HyperOS | testele instrumentate nu rulează pe telefon | acceptat: 9/9 pe emulator; nu blochează funcționalitatea |
| O2 | Microfonul real a fost testat, dar calitatea audio nu a fost ascultată de agent | validare auditivă incompletă | ascultă T1/T9 pe telefon |
| O3 | Wake lock-ul are timeout 6 h | o înregistrare peste 6 h ar putea pierde wake lock-ul | documentat; pentru 2–3 h este suficient |
| O4 | Remux-ul folosește `MediaMuxer` | unele ediții Android pot avea bug-uri de remux | payload identic pe 2.210 frame-uri; ADTS rămâne sursa |
| O5 | Notificarea poate fi ascunsă fără `POST_NOTIFICATIONS` | indicatorul microfonului poate lipsi | ghidul HyperOS cere permisiunea |
| O6 | Directorul personalizat nu există | utilizatorul nu poate alege SD card | amânat explicit; documentat |
| O7 | 34 avertismente lint | zgomot, nu blocaj | curățare oportunistă în Faza 8 |
| O8 | `targetSdk 36`, telefon Android 16 | comportament Android 17 nevalidat | actualizare în Faza 8 |
| O9 | Revocarea permisiunii omoară procesul | mesajul în app nu poate apărea | recuperare la relansare; Home cere permisiunea |
| O10 | Microfon ocupat nu a fost reprodus | comportamentul `MICROPHONE_BUSY` nu e dovedit pe HyperOS | test cu apel real sau app cu prioritate |
| O11 | Testul de 2–3 h nu a fost rulat | risc termic/segmentare pe durată lungă | 31 min au trecut; rulează T9 |

## 5. Abateri acceptate pentru Faza 2

1. **Fără dictare locală** — opțională în prompt, ar fi introdus un model ASR.
2. **Stocare în spațiul privat** — SAF amânat; evită permisiuni și copiere suplimentară.
3. **`MigrationTestHelper` înlocuit** — API-ul AGP 9 a crăpat; testul cu bază v1 reală este mai puternic.
4. **Fără oprire după nivelul bateriei** — nu era cerință explicită; HyperOS poate opri, recuperarea acoperă ce e pe disc.
5. **Index segmente de la 0** — consecvent cu `SegmentNaming` și testele.
6. **Bannerul de recuperare ținut în `HomeViewModel`** — defect găsit pe telefon (reapărea la navigare), corectat în `3b46f31`.

## 6. Condiții pentru acceptare

Faza 2 poate fi acceptată după:

- [x] Xiaomi 14 instalează APK-ul.
- [x] T1–T3, T7, T8, T10, T11 trec pe telefon.
- [ ] T4 (apel/audio focus) este rulat sau acceptat ca risc.
- [ ] T5 (microfon ocupat) este reprodus sau acceptat ca risc.
- [ ] T9 (2–3 h) trece sau are remediation plan acceptat.
- [x] Nu apar pierderi de date peste limitele documentate.
- [ ] Utilizatorul confirmă explicit acceptarea.

## 7. Recomandare

**Nu se începe Faza 3** înainte de acceptarea explicită. Implementarea este matură și a trecut testele principale pe hardware real. Blocajul rămas este parțial: testul de 2–3 h și apelul necesită timp/condiții reale, iar APK-ul de test instrumentat este respins de HyperOS. Se poate accepta condiționat, cu T4/T5/T9 și riscurile R-10…R-18 marcate explicit.
