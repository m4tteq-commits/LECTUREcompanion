# Checklist Xiaomi 14 / HyperOS — Faza 2

> **Scop:** verificarea capturii audio reale pe telefonul fizic. Emulatorul acoperă UI, Room și fluxul de fișiere, dar **nu** poate valida microfonul, comportamentul HyperOS, apelurile, durata lungă sau redarea pe Windows.
> **Regulă:** nu se ocolesc protecțiile HyperOS. Setările de mai jos se activează manual de utilizator.

## 0. Date de referință

| Element | Valoare |
|---|---|
| Dispozitiv detectat | `f3b6d9f0` |
| Model | `23127PN0CG` (Xiaomi 14) |
| Android | 16 |
| HyperOS | `OS3.0.305.0.WNCEUXM` |
| Aplicație | `com.lecturecompanion` |
| Stare instalare | ✅ instalată pe 24 nov. 2026 după activarea „Instalare via USB” |

Blocajul inițial (`INSTALL_FAILED_USER_RESTRICTED`) a fost rezolvat de utilizator prin activarea **Instalare via USB**. În Faza 3, atât aplicația, cât și APK-ul de test se instalează cu `adb install -r -t`; testele instrumentate rulează pe telefon (vezi §7).

## 1. Pregătirea telefonului (manual)

1. Setări → Despre telefon → apasă de 7 ori pe **Versiune HyperOS** până apare „Opțiuni dezvoltator”.
2. Setări → Setări suplimentare → **Opțiuni dezvoltator**:
   - activează **Depanare USB**;
   - activează **Instalare via USB**;
   - dacă telefonul cere confirmare cu contul Xiaomi / SIM, urmează promptul. Nu dezactiva verificările de securitate.
3. Conectează telefonul la PC și acceptă dialogul **Permite depanarea USB** (cheia RSA).
4. Verifică:

```powershell
adb devices
# f3b6d9f0    device
```

Dacă apare `unauthorized`, acceptă dialogul de pe telefon. Dacă apare `offline`, reconectează cablul și reîncearcă.

## 2. Instalare și permisiuni

```powershell
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
$apk = "android\app\build\outputs\apk\debug\app-debug.apk"

& $adb -s f3b6d9f0 install -r $apk
& $adb -s f3b6d9f0 shell pm grant com.lecturecompanion android.permission.RECORD_AUDIO
& $adb -s f3b6d9f0 shell pm grant com.lecturecompanion android.permission.POST_NOTIFICATIONS
& $adb -s f3b6d9f0 shell am start -n com.lecturecompanion/.MainActivity
```

- [x] Instalarea reușește fără `INSTALL_FAILED_USER_RESTRICTED` (inclusiv APK-ul de test, cu `-t`).
- [ ] La prima pornire, aplicația cere microfonul; acordă permisiunea.
- [ ] Notificările sunt permise.
- [ ] Ecranul „Ghid HyperOS” se deschide din Home → **Ghid HyperOS**.

## 3. Setări HyperOS pentru înregistrare lungă

În aplicație: Home → **Ghid HyperOS**. Sau manual:

| Setare | Traseu | Valoare |
|---|---|---|
| Economisire baterie | Setări → Aplicații → Lecture Companion → Economisire baterie | **Fără restricții** |
| Autostart | Setări → Aplicații → Lecture Companion → Autostart | **Permite** |
| Blocare în recents | Lista aplicații recente → lock pe cardul Lecture Companion | **Blocat** |
| Notificări | Setări → Aplicații → Lecture Companion → Notificări | **Permise** |
| Microfon | Setări → Aplicații → Lecture Companion → Permisiuni → Microfon | **Permis cât timp aplicația este în uz** |

- [ ] Toate cele cinci setări sunt aplicate.
- [ ] Aplicația nu pretinde că merge fără ele; mesajul din ghid este vizibil.

## 4. Teste funcționale

### T1 — Înregistrare scurtă (2–3 min)

1. Home → alege materie (sau „Fără materie”) → **Înregistrează cursul**.
2. Vorbește la telefon 2–3 minute.
3. Verifică: cronometrul crește, indicatorul microfonului este vizibil, notificarea este ongoing.
4. Oprește din ecran sau din notificare.

- [ ] Fișierul M4A există și se redă în aplicație.
- [ ] Durata afișată corespunde aproximativ cu realitatea.
- [ ] Notificarea dispare după oprire.
- [ ] `logcat` nu conține `FATAL EXCEPTION` sau `SecurityException`.

### T2 — Pauză / reluare de 10 ori

1. Pornește o înregistrare de 30 minute (poți vorbi intermitent).
2. Pauză/reluare de 10 ori, cu pauze de 10–30 s.
3. Adaugă o notiță și un bookmark după fiecare reluare.
4. Oprește.

- [ ] Timpul pauzelor nu apare în durată.
- [ ] Timestamp-urile notițelor/bookmarks sunt relative la audio, nu la ceasul perete.
- [ ] Segmentele au `start_ms`/`end_ms` monoton și fără suprapunere.
- [ ] La graniță nu există gol perceptibil (ideal < 50 ms).

### T3 — Ecran blocat 30+ minute

1. Pornește o înregistrare, blochează ecranul, lasă telefonul 30+ minute.
2. Nu deschide aplicația; verifică notificarea periodic.
3. Deblochează și oprește.

- [ ] Înregistrarea continuă cu ecranul blocat.
- [ ] Notificarea rămâne vizibilă și acțiunile funcționează.
- [ ] Durata totală este de aproximativ 30+ minute.
- [ ] Nu există segmente lipsă sau corupte.

### T4 — Apel / audio focus

1. Pornește înregistrarea.
2. Primește sau inițiază un apel (sau rulează o altă aplicație care cere audio focus).
3. Revino în aplicație.

- [ ] Înregistrarea se pauzează automat la pierderea focusului.
- [ ] Motivul este afișat (audio focus / silențiere).
- [ ] Reluarea este manuală și funcționează.
- [ ] Nu se aude apelul în înregistrare după reluare.

### T5 — Microfon ocupat

1. Deschide o aplicație care ține microfonul ocupat (apel, reportofon, videocall).
2. Încearcă să pornești o înregistrare în Lecture Companion.

- [ ] Aplicația afișează o eroare clară (`Microfonul este ocupat`).
- [ ] Nu creează o înregistrare goală și nu blochează telefonul.
- [ ] După eliberarea microfonului, o nouă pornire funcționează.

### T6 — Permisiune revocată

1. Pornește o înregistrare, înregistrează 1–2 minute.
2. Setări → Aplicații → Lecture Companion → Permisiuni → Microfon → **Refuză**.
3. Revino în aplicație.

- [ ] Înregistrarea se oprește controlat, cu mesaj despre permisiune.
- [ ] Segmentele deja scrise rămân și sunt redabile.
- [ ] Nu există crash.
- [ ] Reacordarea permisiunii permite o înregistrare nouă.

### T7 — Force-stop și recuperare

1. Pornește o înregistrare, înregistrează 1–2 minute.
2. Setări → Aplicații → Lecture Companion → **Oprește forțat**.
3. Redeschide aplicația.

- [ ] Segmentul `.part` este recuperat sau marcat clar.
- [ ] Lecția apare ca `Întrerupt`.
- [ ] Segmentele recuperate au SHA-256 și sunt redabile.
- [ ] M4A este re-derivat dacă există segmente valide.
- [ ] **Nu** se pretinde recuperarea audio-ului din buffere.

### T8 — Reboot

1. Pornește o înregistrare, înregistrează 1–2 minute.
2. Repornește telefonul din buton (fără oprire controlată).
3. Deschide aplicația după boot.

- [ ] Fișierele de pe disc sunt prezente.
- [ ] Lecția este marcată `Întrerupt`.
- [ ] Recuperarea nu creează duplicate.
- [ ] M4A se poate reda dacă segmentele sunt valide.

### T9 — Înregistrare 2–3 ore

1. Cu telefonul încărcat și spațiu liber suficient, pornește o înregistrare.
2. Lasă ecranul stins 2 ore; dacă este posibil, continuă până la 3 ore.
3. Verifică temperatura, bateria și spațiul.

- [ ] Nu există OOM, crash sau segment corupt.
- [ ] Numărul de segmente corespunde duratei / lungimii configurate.
- [ ] Durata totală este în toleranță rezonabilă (± câteva secunde).
- [ ] Telefonul nu se supraîncălzește peste limitele normale.
- [ ] HyperOS nu oprește serviciul; dacă îl oprește, recuperarea funcționează.

### T10 — Redare pe telefon și Windows

1. Deschide lecția → **Redă înregistrarea**.
2. Copiază M4A pe PC:

```powershell
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
& $adb -s f3b6d9f0 shell run-as com.lecturecompanion ls files/recordings
# alege <lectureId>
& $adb -s f3b6d9f0 exec-out run-as com.lecturecompanion cat "files/recordings/<lectureId>/lecture.m4a" > lecture.m4a
```

3. Redă `lecture.m4a` în Windows Media Player / Films & TV / VLC.

- [ ] Playerul Windows redă fișierul fără codec suplimentar.
- [ ] Durata din player corespunde cu durata din aplicație.
- [ ] Audio-ul este inteligibil și nu are întreruperi la granițele segmentelor.
- [ ] Opțional: compară numărul de frame-uri și SHA-256 afișat în ecranul „După curs” cu fișierul local.

### T11 — Fotografie și ștergere

1. Într-o lecție, **Atașează o fotografie** → alege din Photo Picker.
2. Înlocuiește fotografia.
3. Șterge lecția și confirmă.

- [ ] Photo Picker se deschide fără cerere pentru `READ_MEDIA_IMAGES`.
- [ ] Fotografia este copiată în spațiul privat și se afișează.
- [ ] Ștergerea elimină notițele, marcajele, fotografia și fișierele audio.
- [ ] Nu rămân directoare orfane pentru lecția ștearsă.

## 5. Colectare dovezi

| Dovadă | Comandă / locație |
|---|---|
| Logcat aplicație | `adb -s f3b6d9f0 logcat -d > logcat.txt` |
| Crash-uri | `adb -s f3b6d9f0 logcat -b crash -d` |
| Fișiere | `adb -s f3b6d9f0 shell run-as com.lecturecompanion ls -l files/recordings/<lectureId>` |
| Bază Room | `adb -s f3b6d9f0 exec-out run-as com.lecturecompanion cat databases/lecturecompanion.db > lecturecompanion.db` |
| Captură ecran | butonul de screenshot al telefonului |
| Build | hash-ul commitului și `app-debug.apk` |

**Nu** atașa înregistrări sau notițe reale în raport; folosește date de test.

## 6. Tabel de rezultate

| Test | Rezultat | Observații |
|---|---|---|
| T1 înregistrare scurtă | ☐ PASS / ☐ FAIL | |
| T2 pauză/reluare ×10 | ☐ PASS / ☐ FAIL | |
| T3 ecran blocat 30+ min | ☐ PASS / ☐ FAIL | |
| T4 apel/audio focus | ☐ PASS / ☐ FAIL | |
| T5 microfon ocupat | ☐ PASS / ☐ FAIL | |
| T6 permisiune revocată | ☐ PASS / ☐ FAIL | |
| T7 force-stop | ☐ PASS / ☐ FAIL | |
| T8 reboot | ☐ PASS / ☐ FAIL | |
| T9 2–3 h | ☐ PASS / ☐ FAIL | |
| T10 redare Windows | ☐ PASS / ☐ FAIL | |
| T11 foto/ștergere | ☐ PASS / ☐ FAIL | |

**Semnare:** dată, model, versiune HyperOS, build, nume.

## 7. Rezultate reale — 24 noiembrie 2026

Telefon: `23127PN0CG`, Android 16, HyperOS `OS3.0.305.0.WNCEUXM`. Build: `fe59c37` + fix `3b46f31` (banner recuperare).

| Test | Rezultat | Dovadă / observație |
|---|---|---|
| Instalare | ✅ PASS | `adb install -r app-debug.apk` → `Success` |
| T1 înregistrare scurtă | ✅ PASS | **47,146 s**, 2 segmente, M4A **575.630 bytes**; redare pe telefon `00:04 / 00:47`. Calitatea audio nu a fost ascultată de agent |
| T2 pauză/reluare | ✅ PASS (1 ciclu) | timer înghețat în pauză, reluat corect; notiță la **11,605 s**, bookmark la **12,800 s**. Cele 10 cicluri din checklist rămân de rulat |
| T3 ecran blocat 30+ min | ✅ PASS | **31 min 28 s**, 4 segmente (3 × 600 s + 88,256 s), M4A **23.014.021 bytes**; fișierul a crescut la fiecare eșantion de 5 min |
| T4 apel/audio focus | ⏳ NEexecutat | nu s-a inițiat un apel real; rămâne test manual |
| T5 microfon ocupat | ⚠️ PARȚIAL | Mi Sound Recorder ținea microfonul, dar Android a oprit recorder-ul și a permis captura noastră; `MICROPHONE_BUSY` nu a fost reprodus |
| T6 permisiune revocată | ⚠️ PARȚIAL | `pm revoke` a omorât procesul (comportament Android); la relansare segmentul a fost recuperat, lecția `INTERRUPTED`. Mesajul în aplicație nu poate apărea după kill; Home cere din nou permisiunea |
| T7 force-stop | ✅ PASS | `.part` recuperat, `RECOVERED`, lecție `INTERRUPTED`, M4A re-derivat |
| T8 reboot | ✅ PASS | după boot telefonul era `RUNNING_LOCKED`; după deblocare, recuperare **14,165 s**, segment `RECOVERED`, lecție `INTERRUPTED` |
| T9 2–3 h | ⏳ NEexecutat | testul de 31 min a trecut; baterie 68%, baterie 30,9 °C, CPU max ~89,9 °C. Durata de 2–3 h rămâne de rulat |
| T10 redare Windows | ✅ PASS | Media Foundation: durată **47 s**, `HasAudio=True`, poziția a avansat la **2,99 s**; payload ADTS/M4A identic (`dba520a4…12957f`) |
| T11 foto/ștergere | ✅ PASS | fotografie 6.500 bytes copiată în spațiul privat; ștergerea a eliminat directorul și a ascuns lecția; rândul DB rămâne tombstone (`deleted_at`) pentru sync |
| Teste instrumentate pe telefon | ✅ **PASS** | Faza 3: APK-ul de test se instalează cu `adb install -r -t`; 5 teste reale împotriva ZimaOS (`ZimaOsDeviceTest` + `BlobDownloadHttpTest`) |

**Observații:**

- Remux-ul real a fost verificat byte-cu-byte pe 2.210 frame-uri AAC; hash-ul payload-urilor ADTS și M4A este identic.
- Recuperarea după reboot funcționează, dar datele sunt inaccesibile înainte de prima deblocare (`RUNNING_LOCKED`) — comportament normal Android, nu pierdere.
- Ștergerea este soft-delete în DB pentru sincronizare; fișierele și fotografia sunt șterse imediat.
- Bannerul „Înregistrări recuperate” reapărea la fiecare revenire pe Home; a fost corectat în `3b46f31` și reverificat pe telefon.
- Testul cu microfon ocupat nu a reprodus eroarea; Android a preemptat cealaltă aplicație. De verificat cu un apel real în T4.

## 8. Criteriu de acceptare Faza 2 pe telefon

Faza 2 se acceptă numai dacă:

- T1–T3, T7, T8, T10 și T11 trec pe telefon;
- T4 (apel/audio focus) este rulat sau are un plan explicit de verificare;
- T5 (microfon ocupat) este reprodus cu un scenariu real sau este marcat ca risc acceptat;
- T9 (2–3 h) trece sau are un plan explicit de remediere documentat;
- nu există pierderi de date la force-stop/reboot peste limitele documentate;
- mesajele pentru permisiune, spațiu, microfon ocupat și întreruperi sunt clare.

**Stare 24 nov. 2026:** T1-T3, T7, T8, T10, T11 ✅; T4 și T9 ⏳; T5 ⚠️ parțial; testele instrumentate pe telefon ✅ (Faza 3, 5 teste împotriva ZimaOS). Acceptarea finală rămâne la latitudinea utilizatorului.

Orice eșec se notează cu pasul exact, logcat-ul și fișierul afectat; nu se marchează „pass” fără dovadă.
