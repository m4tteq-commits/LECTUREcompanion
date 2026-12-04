# Raport de revizuire — Faza 0

> **Notă ulterioară (24 noiembrie 2026):** adresa serverului folosită în acest raport, `192.168.11.34`, era **incorectă**. Serverul ZimaOS este la **`192.168.1.134`** și răspunde în rețea. Paragrafele despre „altă subrețea” descriu doar runda istorică; starea actuală este în `docs/ZIMAOS_DEPLOYMENT.md` §1.1.

**Data:** 24 noiembrie 2026
**Repository:** `C:\Users\matte\Videos\LECTUREcompanion`
**Obiect:** verificarea și corectarea documentației Fazei 0, înainte de orice aprobare pentru Faza 1
**Stare:** documentație revizuită, **neacceptată**; Faza 1 **neîncepută**

---

## 1. Scop și metodă

Runda de revizuire a urmărit patru lucruri:

1. să elimine afirmațiile neverificate sau false din documentația inițială;
2. să fixeze combinații de versiuni **oficial compatibile**, nu doar „publicate”;
3. să documenteze explicit ce rămâne neverificat și de ce;
4. să pregătească un baseline Git curat, cu documentație și fără cod.

Metoda:

- citirea integrală a documentației existente și a specificației;
- interogarea surselor oficiale (Android/Google, JetBrains, Microsoft, QuestPDF, restic, age);
- probe read-only în mediul local (versiuni, rețea, acces la ZimaOS);
- verificare automată a linkurilor locale, fence-urilor Markdown și numărului de ADR-uri.

**Nu s-a scris cod de produs, nu s-a descărcat niciun model, nu s-a modificat niciun serviciu de pe ZimaOS.**

---

## 2. Sinteza corecțiilor față de raportul inițial

| # | Afirmație inițială | Corecție | Motiv |
|---|---|---|---|
| C1 | AGP 9.5.2 + Kotlin 2.4.21 + Gradle 9.6.0 | **AGP 9.3.1 + Gradle 9.5.0 + KGP 2.4.21 + KSP 2.3.12** | KGP 2.4.21 suportă oficial AGP 8.5.2–9.3.1 și Gradle 7.6.3–9.7.0; AGP 9.5.2 iese din interval |
| C2 | „plugin Kotlin Android 2.4.21” aplicat în build | AGP 9 folosește **built-in Kotlin**; `org.jetbrains.kotlin.android` **nu se aplică** | AGP 9 integrează compilatorul Kotlin; aplicarea pluginului separat intră în conflict |
| C3 | KSP 2.3.14 | **KSP 2.3.12** | versiunea de referință pentru Kotlin 2.4.21 și built-in Kotlin |
| C4 | AI rulat „unde este nevoie” | **ASUS A15 (RTX 2060 6 GB, 16 GB RAM) = inferență principală**; Xiaomi 14 = captură/consultanță; ZimaOS = sync/stocare/backup | VRAM/RAM insuficiente pe telefon și server pentru modelele țintă |
| C5 | Modele AI generice | Modele concrete + trei profile (Eficient/Echilibrat/Calitate) | decizie verificabilă, fără promisiuni de performanță |
| C6 | ZimaOS „se configurează” | Adresă stabilă, porturi candidate, izolare Compose, VPN, inventar obligatoriu | serverul nu a fost accesibil; configurația nu putea fi declarată verificată |
| C7 | Securitate la nivel de principiu | Listă explicită a datelor citibile de server fără E2EE, backup criptat, Keystore/DPAPI, rotație certificate, pinning | riscul trebuie acceptat conștient, nu implicit |
| C8 | „PDF cu QuestPDF” | **QuestPDF Community 3.0**, eligibil pentru proiect personal, dar **necesită acord explicit**; alternativă PDFsharp 6.5.0 (MIT) | licența nu este OSI și are praguri de venit |
| C9 | .NET SDK „10.0.1xx” | **10.0.404** prin winget; LTS până la 14 nov. 2028 | versiunea curentă a canalului 10.0 |
| C10 | Git „la începutul Fazei 1” | baseline Git **înainte** de Faza 1, doar documentație | punct de revenire pentru review |
| C11 | 13 ADR-uri | **15 ADR-uri** (ADR-0014 ZimaOS, ADR-0015 backup criptat) | decizii care lipseau |

---

## 3. Android — toolchain

### 3.1 Constatarea problemei

Combinația inițială (AGP 9.5.2, Gradle 9.6.0, Kotlin 2.4.21) era formată din versiuni **publicate**, dar nu **compatibile oficial**:

- KGP 2.4.21 declară suport pentru **AGP 8.5.2 – 9.3.1**;
- KGP 2.4.21 declară suport pentru **Gradle 7.6.3 – 9.7.0**;
- AGP 9.5.2 cere **Gradle minim 9.6.0** și are în afara intervalului KGP acceptat.

„Publicat” nu înseamnă „suportat”. Un build care pornește nu garantează un toolchain suportat.

### 3.2 Decizia

| Element | Valoare | Sursă de adevăr |
|---|---|---|
| AGP | **9.3.1** | release notes AGP |
| Gradle | **9.5.0** (minim cerut de AGP 9.3.1) | release notes AGP |
| Kotlin | **2.4.21**, prin **built-in Kotlin** | documentația AGP despre Kotlin |
| KSP | **2.3.12** | release-uri KSP |
| Compose BOM | **2026.11.01** | Google Maven |
| JDK | **17** | cerință AGP |
| compileSdk | **37** | Compose 1.12+ |
| targetSdk | **36** | decizie de produs |
| minSdk | **34** | decizie de produs |

### 3.3 Built-in Kotlin vs plugin separat

AGP 9 include compilatorul Kotlin. Consecințe practice:

- **nu** se aplică `org.jetbrains.kotlin.android`;
- versiunea KGP se fixează prin `buildscript { dependencies { classpath("org.jetbrains.kotlin:kotlin-gradle-plugin:2.4.21") } }`;
- pluginul Compose (`org.jetbrains.kotlin.plugin.compose`) rămâne necesar, cu aceeași versiune Kotlin;
- KSP se aplică normal, la versiunea 2.3.12.

Documentul complet: [`docs/adr/ADR-0002-android-stack.md`](../docs/adr/ADR-0002-android-stack.md).

### 3.4 Ce rămâne de demonstrat

Combinația este în intervalele oficiale, dar **nu a fost compilată**. În Faza 1, primul pas este:

```powershell
cd android
.\gradlew --version
.\gradlew :app:assembleDebug
```

Output-ul trebuie să confirme Gradle 9.5.0, AGP 9.3.1, Kotlin 2.4.21, KSP 2.3.12. Dacă apare orice avertisment de compatibilitate, se oprește și se revizuiște ADR-0002 — nu se „merge mai departe”.

---

## 4. AI local — hardware, modele, profile

### 4.1 Roluri hardware

| Dispozitiv | Hardware | Rol | Ce **nu** face |
|---|---|---|---|
| ASUS A15 | RTX 2060 **6 GB VRAM**, 16 GB RAM, Windows 11 | inferență principală: ASR, LLM, embeddings, TTS, VAD | nu găzduiește serverul sau baza de date |
| Xiaomi 14 | telefon | captură audio, notițe, consultanță rapidă | nu rulează modele mari; fără antrenare |
| ZimaOS | necunoscut (neinspectat) | sync, stocare blob, backup | **fără inferență AI** |

Justificare: 6 GB VRAM permit modele 7B în Q4 cu context moderat, dar nu modele 14B concomitent cu ASR. Telefonul nu are memorie termică/energetică pentru inferență continuă. Serverul are rol de storage; inferența acolo ar concura cu serviciile existente.

### 4.2 Modele concrete

| Componentă | Eficient | Echilibrat | Calitate |
|---|---|---|---|
| ASR | `whisper-small` (multilingual) | `whisper-large-v3-turbo` | `whisper-large-v3` |
| LLM | Qwen2.5-3B-Instruct Q4_K_M | Qwen2.5-7B-Instruct Q4_K_M | Qwen2.5-14B-Instruct Q4_K_M, fallback 7B Q6_K |
| Embeddings | `multilingual-e5-small` | `bge-m3` | `bge-m3` |
| VAD | Silero VAD | Silero VAD | Silero VAD |
| TTS | Piper `ro_RO/mihai/medium` | Piper `ro_RO/mihai/medium` | Piper `ro_RO/mihai/medium` |

### 4.3 Reguli

- Toate modelele sunt locale; nicio cerere către servicii cloud.
- Descărcarea se face **la cerere**, cu hash și licență verificate înainte de utilizare.
- Nu se promite nicio cifră de viteză, latență sau acuratețe; acestea se măsoară în Faza 5.
- Dacă VRAM este insuficientă, aplicația degradează la profilul inferior, nu blochează.
- Modelul 14B este opțional și nu se încarcă simultan cu ASR large.

Documentul complet: [`docs/AI_DESIGN.md`](../docs/AI_DESIGN.md); decizia: [`docs/adr/ADR-0007-local-ai-engine.md`](../docs/adr/ADR-0007-local-ai-engine.md).

---

## 5. ZimaOS — adresă, porturi, izolare, acces

### 5.1 Ce s-a putut verifica

| Element | Rezultat |
|---|---|
| IP laptop în mediul agentului | `192.168.1.135/24` |
| IP server declarat atunci | `192.168.11.34` (adresă incorectă; corect `192.168.1.134`) |
| `ping 192.168.11.34` | **request timed out** |
| Porturi 22/80/443/3000/5000/8080/8443/9000 | **closed/filtered** |
| SSH | indisponibil; nicio cheie/configurație |
| CPU, RAM, disc, Docker, containere | **neinspectate** |

**Concluzie onestă:** serverul este în altă subrețea. Nu se poate afirma nimic despre resursele lui și nu se poate garanta că porturile candidate sunt libere. Toată configurația rămâne „propusă, condiționată de inventar”.

### 5.2 Adresă stabilă

- **Recomandat:** DHCP reservation pe router pentru MAC-ul interfeței ZimaOS.
- **Fallback:** IP static configurat în ZimaOS.
- Opțional: DNS local `lecturecompanion.lan`.
- IP-ul este **valoare de configurare**, nu constantă în cod, contracte sau teste.

### 5.3 Porturi

| Serviciu | Intern | Public |
|---|---|---|
| Caddy HTTPS | 8443 | **18443** (candidat) |
| API | 8080 | — |
| PostgreSQL | 5432 | **niciunul** |

Dacă `18443` este ocupat, se schimbă prin `.env`; nu se oprește serviciul existent.

### 5.4 Izolare

- proiect Compose separat, nume unic `lecturecompanion`;
- fără `network_mode: host`, `privileged`, `pid: host`, device-uri GPU;
- fără `ports:` pe PostgreSQL;
- limite `mem_limit`/`cpus` pentru a nu concura cu serviciile existente;
- backup-ul atinge doar volumele proiectului;
- nicio operație distructivă asupra containerelor/volumelor existente.

### 5.5 VPN

- WireGuard (router sau container) sau Tailscale, cu ACL-uri;
- acces doar la `192.168.11.0/24` și portul HTTPS;
- **respins:** ZimaOS Remote Access (relay terț), UPnP, DMZ, port-forwarding către 5432/8080.

Documentul complet: [`docs/ZIMAOS_DEPLOYMENT.md`](../docs/ZIMAOS_DEPLOYMENT.md); decizia: [`docs/adr/ADR-0014-zimaos-deployment.md`](../docs/adr/ADR-0014-zimaos-deployment.md).

---

## 6. Securitate

### 6.1 Fără E2EE în v1 — ce înseamnă concret

Serverul este „trusted”. El **poate citi**:

- fișierele audio sincronizate (ADTS/M4A) și metadatele lor;
- transcripturile și segmentele cu timestamp;
- notițele, bookmark-urile, rezumatele, întrebările;
- lecțiile, cursurile, etichetele;
- atașamentele și numele fișierelor;
- metadatele de dispozitiv și jurnalele de sync.

Serverul **nu** vede: permisiunile locale ale aplicațiilor, cheile Keystore/DPAPI, datele neverificate încă nesincronizate.

Această listă este în [`docs/SECURITY_DESIGN.md`](../docs/SECURITY_DESIGN.md), secțiunea 2.2, și în [`docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md).

### 6.2 Backup criptat

- **restic 0.20.0** (BSD-2-Clause) pentru backup criptat, incremental, cu verificare;
- parola stă local, accesibilă doar contului care rulează backup-ul;
- **copie offline** cu parolă separată, păstrată în afara serverului;
- **age** (BSD-3) opțional pentru export manual;
- restaurarea de test este obligatorie înainte de a considera backup-ul valid.

### 6.3 Stocare de secrete

| Platformă | Mecanism |
|---|---|
| Android | Android Keystore (chei non-exportabile) |
| Windows | DPAPI (per utilizator) |
| Server | variabile de mediu / secrete Docker, nu în imagine |

Token-urile de pairing sunt opace, stocate hash-uit pe server și revocabile individual.

### 6.4 Certificate și pinning

- Caddy cu CA internă sau certificat local;
- pinning pe **SPKI SHA-256**, nu pe certificatul brut;
- **reînnoire cu aceeași cheie** → pinning-ul rămâne valid;
- **rotație de cheie** → pin nou, distribuit prin re-pairing sau actualizare semnată;
- expirare monitorizată cu 30 de zile înainte;
- la eroare de pinning nu există „continuă oricum”.

Document: [`docs/adr/ADR-0010-auth-and-tls.md`](../docs/adr/ADR-0010-auth-and-tls.md), [`docs/adr/ADR-0015-encrypted-backups.md`](../docs/adr/ADR-0015-encrypted-backups.md).

---

## 7. Înregistrare audio

| Element | Decizie |
|---|---|
| Sursă | PCM 16-bit, mono, 48 kHz |
| Codec | AAC-LC, 96 kbps |
| Container original | **ADTS AAC**, segmentat (implicit 10 min) |
| Derivare | remux **lossless** ADTS → M4A |
| Scriere | `.part` → redenumire atomică după SHA-256 |

### 7.1 Recuperare

- la pornire se scanează `seg-*.aac.part`;
- se trunchiază la ultimul frame ADTS complet;
- se calculează `end_ms` din numărul de frame-uri;
- se redenumește atomic și se actualizează Room;
- **nu se promite** recuperarea datelor rămase în bufferul `AudioRecord`/`MediaCodec`.

### 7.2 Foreground service

- `foregroundServiceType="microphone"`, `exported="false"`;
- pornire dintr-o Activity vizibilă, `startForeground()` imediat;
- notificare `ongoing` cu Pauză/Reluare/Oprire;
- fără `START_STICKY`;
- `AudioRecordingCallback` pentru a detecta silențierea de către sistem.

### 7.3 HyperOS

Se afișează pași manuali (battery „Fără restricții”, autostart, lock în recents). Aplicația **nu** ocolește protecțiile și **nu** promite funcționare fără ele.

### 7.4 Teste obligatorii

- **2 h** continuu, ecran stins;
- **3 h** continuu;
- pauză/reluare de 10 ori;
- kill proces, force-stop, reboot;
- apel telefonic, microfon ocupat, permisiune revocată, spațiu plin;
- remux lossless verificat prin hash PCM;
- continuitate: fără gap > 50 ms la graniță.

Emulatorul nu poate valida microfonul real, HyperOS sau duratele lungi. Document: [`docs/ANDROID_RECORDING.md`](../docs/ANDROID_RECORDING.md), [`docs/adr/ADR-0006-audio-capture.md`](../docs/adr/ADR-0006-audio-capture.md).

---

## 8. PDF și licențe

### 8.1 QuestPDF Community 3.0

| Aspect | Detaliu |
|---|---|
| Licență | Community License 3.0, efectivă **6 iulie 2026** |
| Gratuită pentru | persoane fizice, firme < 1.000.000 USD venit brut anual, academii non-profit, caritate, OSS eligibil |
| **Nu** este eligibilă | sector public, companii listate public |
| Redistribuire | doar ca componentă compilată |
| OSI | **nu** |

**Pentru acest proiect personal este eligibilă**, dar este o licență non-OSI cu praguri. De aceea:

- rămâne **condiționată de acordul explicit** al utilizatorului;
- alternativa **PDFsharp 6.5.0 (MIT)** este documentată și funcțională;
- nu se adaugă QuestPDF în build până la confirmare.

### 8.2 Alte licențe verificate

| Pachet | Licență |
|---|---|
| restic 0.20.0 | BSD-2-Clause |
| age | BSD-3-Clause |
| .NET 10 SDK | MIT |
| Whisper.net / whisper.cpp | MIT |
| LLamaSharp / llama.cpp | MIT |
| Piper | MIT |
| Silero VAD | MIT |
| bge-m3 | MIT |

Document: [`docs/adr/ADR-0009-pdf-engine.md`](../docs/adr/ADR-0009-pdf-engine.md), [`docs/DEPENDENCIES.md`](../docs/DEPENDENCIES.md).

---

## 9. Infrastructură și Git

### 9.1 .NET

- **.NET 10 LTS**, suport până la **14 noiembrie 2028**;
- SDK candidat **10.0.404**: `winget install --id Microsoft.DotNet.SDK.10 --exact`;
- .NET 11 este STS și nu se adoptă;
- SDK-ul **nu este instalat** în mediul curent → build Windows/server rămâne blocat.

### 9.2 Ce se poate valida fără Docker local

| Verificare | Fără Docker | Pe ZimaOS/SSH |
|---|---|---|
| Build Android | da | — |
| Build Windows/server | da, după .NET SDK | — |
| Validare OpenAPI/JSON Schema | da | — |
| `docker compose config` | nu | da |
| PostgreSQL integration | nu | da |
| Backup/restore | nu | da |
| Pairing/sync real | nu | da |
| Inventar ZimaOS | nu | da |

### 9.3 Baseline Git

Creat **înainte de Faza 1**, cu documentație:

```powershell
git init -b main
git add README.md PHASE_TRACKER.md MASTER_SPEC.md EXECUTION_RULES.md MESAJE_DE_TRIMIS.md prompts templates docs reports
git commit -m "docs: baseline phase 0 architecture and review"
```

Reguli: fără cod, fără modele, fără audio, fără `.env`, fără chei, fără artefacte de build. `.gitignore` complet se adaugă în Faza 1, înainte de primul build.

### 9.4 Baseline creat

| Element | Valoare |
|---|---|
| Branch | `main` |
| Commit baseline | **`e7c425faa8104ed57fb9668505ca130f392b0d75`** (`e7c425f`) |
| Mesaj | `docs: baseline phase 0 architecture and review` |
| Conținut | 47 fișiere: specificații, prompturi, template-uri, `docs/`, `reports/`, tracker, README |
| Cod / modele / audio / `.env` | **niciunul** |
| Stare working tree | clean |

Un commit ulterior, strict de metadate, înregistrează acest hash în documentație (un commit nu își poate conține propriul hash).

---

## 10. Verificări automate ale documentației

| Verificare | Rezultat |
|---|---|
| Fișiere Markdown | **47** |
| Linkuri locale verificate | **53** |
| Linkuri locale rupte | **0** |
| Blocuri de cod neînchise | **0** |
| Diagrame Mermaid | **17** |
| ADR-uri | **15** |
| Cuvinte total (documentație) | ~50.500 |

Diagramele Mermaid sunt sintactic complete, dar **nu au fost randate** într-un renderer în această rundă. Validarea vizuală se face în Faza 1/CI.

---

## 11. Comenzi executate și rezultate reale

### 11.1 Mediu local

| Comandă | Rezultat |
|---|---|
| `dotnet --list-sdks` | **gol** |
| `dotnet --list-runtimes` | 8.0.30, 9.0.12, 10.0.10 |
| `java -version` | Temurin 17.0.20.1 |
| `adb devices` | niciun dispozitiv |
| `Get-Command docker` | lipsă |
| `wsl --status` | neinstalat |
| `git --version` | 2.56.0.windows.4 |
| `git status` | `fatal: not a git repository` (înainte de baseline) |
| `nvidia-smi` | RTX 2060, 6144 MiB, driver 621.24 |
| `emulator -accel-check` | WHPX utilizabil |

### 11.2 Rețea / ZimaOS

| Comandă | Rezultat |
|---|---|
| `ipconfig` | laptop `192.168.1.135/24` |
| `Test-Connection 192.168.11.34` | timeout |
| `Test-NetConnection 192.168.11.34 -Port 22/80/443/...` | eșec (closed/filtered) |

### 11.3 Verificări oficiale (fără descărcări)

| Subiect | Rezultat |
|---|---|
| KGP 2.4.21 → interval AGP/Gradle | AGP 8.5.2–9.3.1; Gradle 7.6.3–9.7.0 |
| AGP 9.3.1 → cerințe | Gradle ≥ 9.5.0, JDK 17, build-tools 36.0.0, API ≤ 37 |
| AGP 9 → built-in Kotlin | confirmat; plugin separat nu se aplică |
| KSP 2.3.12 | versiune de referință pentru Kotlin 2.4.21 |
| .NET 10 LTS | suport până la 14 nov. 2028 |
| `winget show Microsoft.DotNet.SDK.10` | `10.0.404`, MIT |
| QuestPDF Community 3.0 | termeni citiți și rezumați |
| restic 0.20.0 / age | licențe BSD confirmate |

**Niciun build, niciun `docker compose`, niciun test de cod nu a fost executat** — nu există cod.

### 11.4 Surse oficiale consultate

- Android Gradle Plugin — release notes: <https://developer.android.com/build/releases/gradle-plugin>
- Android — suport Kotlin / built-in Kotlin: <https://developer.android.com/build/kotlin-support>
- Kotlin — configurarea proiectului Gradle și compatibilitatea: <https://kotlinlang.org/docs/gradle-configure-project.html>
- KSP — release-uri: <https://github.com/google/ksp/releases>
- Compose — compilator și maparea versiunilor: <https://developer.android.com/jetpack/compose/compiler>
- .NET — politica de suport: <https://dotnet.microsoft.com/platform/support/policy/dotnet-core>
- .NET — instalare pe Windows: <https://learn.microsoft.com/dotnet/core/install/windows>
- QuestPDF — licență: <https://www.questpdf.com/license/>
- restic — release-uri: <https://github.com/restic/restic/releases>
- age — release-uri: <https://github.com/FiloSottile/age/releases>

---

## 12. Fișiere create și modificate în această rundă

### 12.1 Create

| Fișier | Conținut |
|---|---|
| `docs/ZIMAOS_DEPLOYMENT.md` | adresă stabilă, porturi, izolare, VPN, backup, inventar |
| `docs/ANDROID_RECORDING.md` | ADTS, recuperare, FGS, HyperOS, teste 2–3 h |
| `docs/adr/ADR-0014-zimaos-deployment.md` | decizia ZimaOS |
| `docs/adr/ADR-0015-encrypted-backups.md` | decizia backup criptat |
| `reports/PHASE_00_REVIEW.md` | acest raport |

### 12.2 Rescrise sau actualizate

| Fișier | Modificare |
|---|---|
| `docs/adr/ADR-0002-android-stack.md` | rescris: AGP 9.3.1, Gradle 9.5.0, built-in Kotlin, KSP 2.3.12, surse |
| `docs/adr/ADR-0004-server-stack.md` | actualizat: izolare ZimaOS, fără port public DB |
| `docs/adr/ADR-0006-audio-capture.md` | actualizat: recuperare, remux lossless, teste |
| `docs/adr/ADR-0007-local-ai-engine.md` | actualizat: roluri hardware, modele concrete |
| `docs/adr/ADR-0009-pdf-engine.md` | actualizat: termenii QuestPDF Community 3.0 |
| `docs/adr/ADR-0010-auth-and-tls.md` | actualizat: E2EE, rotație, pinning |
| `docs/adr/README.md` | index extins la 15 ADR-uri |
| `docs/TECH_STACK.md` | versiuni corectate, instalare .NET, baseline Git, validare fără Docker |
| `docs/AI_DESIGN.md` | modele concrete și profile |
| `docs/SECURITY_DESIGN.md` | date citibile de server, backup, rotație |
| `docs/ARCHITECTURE.md` | roluri hardware, ZimaOS, stare review |
| `docs/ENVIRONMENT_AUDIT.md` | dovezi actualizate + secțiunea 10 |
| `docs/IMPLEMENTATION_PLAN.md` | precondiții, baseline Git, faze |
| `docs/DEPENDENCIES.md` | versiuni și licențe corectate |
| `docs/API_CONTRACT.md` | URL configurabil, exemplu ZimaOS |
| `README.md` | index extins, stare actualizată |
| `PHASE_TRACKER.md` | 15 ADR-uri, blocaje, următoarea acțiune |
| `reports/PHASE_00_REPORT.md` | notă de supersedare |
| `reports/PHASE_00_HANDOFF.md` | rescris pentru contextul revizuit |

---

## 13. Limitări rămase

1. **Android combo necompilat** — versiunile sunt în intervale oficiale, dar build-ul real este dovada finală.
2. **Fără .NET SDK** — build Windows/server imposibil.
3. **Fără Docker local** — `docker compose config` nu poate fi rulat aici.
4. **ZimaOS inaccesibil** — resurse, arhitectură CPU, disc, porturi și containere **neverificate**.
5. **Fără telefon** — înregistrarea reală și HyperOS netestate.
6. **Fără benchmark AI** — nicio cifră de performanță nu este promisă.
7. **Mermaid nerandat** — validare vizuală amânată.
8. **Fără E2EE** — risc acceptat explicit; serverul poate citi conținutul sincronizat.
9. **QuestPDF neaprobat** — nu se adaugă în build până la confirmare.
10. **Baseline Git** — creat: `e7c425f` pe `main`, doar documentație.

---

## 14. Decizii care necesită aprobarea explicită

Bifează fiecare punct. Orice „nu” oprește implementarea pe zona respectivă.

### 14.1 Toolchain și platformă

- [ ] **D-002** — Android: AGP 9.3.1, Gradle 9.5.0, built-in Kotlin 2.4.21, KSP 2.3.12, Compose BOM 2026.11.01, JDK 17, compileSdk 37, targetSdk 36, minSdk 34.
- [ ] **D-003** — Windows: .NET 10 LTS + WinUI 3 / Windows App SDK 2.7; SDK 10.0.404.
- [ ] **D-004** — Server: ASP.NET Core 10 + PostgreSQL 18 + blob volume, izolat pe ZimaOS.

### 14.2 AI

- [ ] **D-007** — ASUS A15 = inferență principală; Xiaomi 14 = captură; ZimaOS = fără inferență.
- [ ] Modelele din secțiunea 4.2 și cele trei profile (Eficient/Echilibrat/Calitate).
- [ ] Descărcarea modelelor se face **la cerere**, cu hash și licență verificate.

### 14.3 ZimaOS

- [ ] **D-014** — DHCP reservation pentru `192.168.11.34`; port HTTPS candidat `18443`; PostgreSQL fără port public; proiect Compose izolat; WireGuard/Tailscale; ZimaOS Remote Access respins.
- [ ] Inventarul serverului (CPU/RAM/disc/porturi/containere) se face **înainte** de configurația finală.

### 14.4 Securitate

- [ ] **D-010** — pairing cu aprobare, token opac, TLS + pinning pe SPKI, rotație, **fără E2EE v1**.
- [ ] Lista datelor citibile de server (secțiunea 6.1) este acceptată conștient.
- [ ] **D-015** — backup criptat restic + copie offline + restaurare testată.

### 14.5 Audio

- [ ] **D-006** — AAC ADTS segmentat + remux lossless M4A; recuperare `.part`; foreground microphone service; teste 2–3 h pe telefon real.

### 14.6 PDF

- [ ] **D-009** — QuestPDF Community 3.0 (non-OSI), **sau** PDFsharp 6.5.0 (MIT).
- [ ] Confirmare că proiectul este personal și sub pragul de 1.000.000 USD venit brut anual.

### 14.7 Infrastructură

- [ ] **G1** — instalare .NET SDK 10.0.404.
- [ ] **G2** — Docker Desktop + WSL2 **sau** acces SSH/Docker la ZimaOS.
- [ ] **G3** — Xiaomi 14 cu USB debugging (pentru Faza 2).
- [ ] Baseline Git cu documentația Fazei 0, fără cod.

### 14.8 Confirmare finală

- [ ] Am citit `reports/PHASE_00_REVIEW.md` și deciziile respinse/corectate sunt clare.
- [ ] **Autorizez începerea Fazei 1.**

---

## 15. Confirmare

- **Faza 1 nu a fost începută.**
- Nu s-a scris cod de produs, nu s-au creat proiecte, scheme, endpoint-uri sau migrări.
- Nu s-a descărcat niciun model AI și nu s-a modificat niciun serviciu de pe ZimaOS.
- Documentația este coerentă, linkurile locale sunt valide, iar deciziile deschise sunt enumerate explicit mai sus.

**Următoarea acțiune:** utilizatorul aprobă sau corectează punctele din secțiunea 14. Abia după aprobare și după îndeplinirea G1 (și, opțional, G2) se poate trimite promptul pentru Faza 1.
