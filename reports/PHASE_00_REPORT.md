# Raport de fază — Faza 0: Audit, arhitectură și plan de implementare

> **Notă:** acesta este raportul inițial. Runda ulterioară de verificare și ajustare este documentată în [`PHASE_00_REVIEW.md`](PHASE_00_REVIEW.md); acolo se află deciziile revizuite (Android toolchain, ZimaOS, licența QuestPDF etc.).

**Data:** 24 noiembrie 2026
**Repository:** `C:\Users\matte\Videos\LECTUREcompanion`
**Stare:** Finalizată tehnic, **neacceptată** până la revizia utilizatorului

## 1. Rezumat

Faza 0 a produs un pachet de arhitectură coerent pentru aplicația Android, aplicația Windows, serverul ZimaOS și engine-ul AI local. Au fost inspectate mediul real, versiunile SDK disponibile și constrângerile hardware, apoi au fost fixate decizii tehnice, modelul de date, contractul API, strategia de securitate, designul AI și planul fazelor 1–8.

**Nu s-a scris cod de produs.** Nu au fost create aplicații, server, scheme SQL sau modele AI. Faza 1 nu a fost începută.

## 2. Livrabile

| Element | Stare | Locație |
|---|---|---|
| Audit de mediu cu dovezi | ✅ | `docs/ENVIRONMENT_AUDIT.md` |
| Arhitectură + diagrame Mermaid | ✅ | `docs/ARCHITECTURE.md` |
| Tech stack, versiuni, licențe, alternative | ✅ | `docs/TECH_STACK.md` |
| Inventar dependențe și licențe | ✅ | `docs/DEPENDENCIES.md` |
| Model de date, entități, retenție, migrații | ✅ | `docs/DATA_MODEL.md` |
| Contract API v1 preliminar | ✅ | `docs/API_CONTRACT.md` |
| Design AI local (ASR/LLM/TTS/VAD/RAG) | ✅ | `docs/AI_DESIGN.md` |
| Design de securitate și threat model | ✅ | `docs/SECURITY_DESIGN.md` |
| Plan faze 1–8 + criterii de acceptare | ✅ | `docs/IMPLEMENTATION_PLAN.md` |
| Registru de riscuri | ✅ | `docs/RISK_REGISTER.md` |
| ADR-uri pentru decizii majore | ✅ (13) | `docs/adr/` |
| Raport de fază | ✅ | `reports/PHASE_00_REPORT.md` |
| Tracker actualizat | ✅ | `PHASE_TRACKER.md` |
| Handoff pentru faza următoare | ✅ | `reports/PHASE_00_HANDOFF.md` |
| Index documentație în README | ✅ | `README.md` |

### 2.1 ADR-uri create

- `ADR-0001` — layout monorepo
- `ADR-0002` — Android: Kotlin/Compose, minSdk 34
- `ADR-0003` — Windows: .NET 10 LTS + WinUI 3
- `ADR-0004` — Server: ASP.NET Core 10 + PostgreSQL + blob volume
- `ADR-0005` — Sync offline-first, revizii, copii de conflict
- `ADR-0006` — Captură AAC ADTS segmentată + remux lossless M4A
- `ADR-0007` — Engine AI separat
- `ADR-0008` — Contracte OpenAPI 3.1 + JSON Schema
- `ADR-0009` — QuestPDF Community
- `ADR-0010` — Pairing, token, TLS/pinning, fără E2EE v1
- `ADR-0011` — SQLite/Room/EF Core + FTS5
- `ADR-0012` — RAG local FTS5 + embeddings
- `ADR-0013` — Testare pe straturi + hardware real

## 3. Comenzi executate și rezultate reale

### 3.1 Inspecția mediului

| Comandă | Rezultat real |
|---|---|
| `Get-CimInstance Win32_OperatingSystem` | Windows 11 Home `10.0.26300`, RAM totală ~15,4 GiB |
| `nvidia-smi` | RTX 2060, 6144 MiB VRAM, driver 621.24, CUDA UMD 13.5 |
| `java -version` / `javac -version` | Temurin 17.0.20.1 |
| `dotnet --list-sdks` | **gol — niciun SDK .NET** |
| `dotnet --list-runtimes` | 8.0.30, 9.0.12, 10.0.10 |
| `git --version` | 2.56.0.windows.4 |
| `git status` | `fatal: not a git repository` |
| `Get-ChildItem Android\Sdk\platforms` | android-34, 35, 36, 37.0 |
| `Get-ChildItem Android\Sdk\build-tools` | 36.0.0 |
| `emulator -list-avds` | `Medium_Phone_API_37.0` |
| `emulator -accel-check` | WHPX instalat și utilizabil |
| `adb devices` | niciun dispozitiv |
| `Get-Command docker` | **lipsă** |
| `wsl --status` | **WSL neinstalat** |
| `py -m pip list` | pytest 9.2.0, fastapi, onnxruntime 1.32.0 etc. |
| `Test-NetConnection api.nuget.org:443` | `True` |
| `Test-NetConnection services.gradle.org:443` | `True` |
| `Test-NetConnection dl.google.com:443` | `True` |
| `Invoke-WebRequest gradle-9.6.0-bin.zip` | HTTP 200 |
| `Get-PSDrive C` | ~290 GiB liberi |

### 3.2 Verificări de versiuni publicate

| Sursă | Rezultat |
|---|---|
| Google Maven `com.android.tools.build:gradle` | ultima stabilă `9.5.2` |
| Maven Central `kotlin-gradle-plugin` | ultima stabilă `2.4.21` |
| Google Maven `compose-bom` | `2026.11.01` |
| Google Maven `room-runtime` | `2.8.5` |
| Google Maven `work-runtime-ktx` | `2.12.0` |
| NuGet `Microsoft.WindowsAppSDK` | `2.7.0` |
| NuGet `Microsoft.EntityFrameworkCore` | `10.0.15` (linia 10) |
| NuGet `Npgsql.EntityFrameworkCore.PostgreSQL` | `10.0.4` |
| NuGet `QuestPDF` | `2026.9.2` |
| GitHub license API | WinAppSDK MIT, EF Core MIT, LLamaSharp MIT, Whisper.net MIT, whisper.cpp MIT, llama.cpp MIT, Piper MIT, Silero VAD MIT, bge-m3 MIT |
| Piper voices API | `ro_RO/mihai/medium` există; model card: date CC0, Piper 1.5+ |

**Nu s-a descărcat** nicio distribuție Gradle, pachet NuGet, imagine Docker sau model AI.

### 3.3 Build și teste

| Comandă | Rezultat |
|---|---|
| Build Android | **neexecutat** — Faza 0 nu conține cod |
| Build Windows | **neexecutat** — nu există .NET SDK |
| Build server | **neexecutat** — nu există .NET SDK |
| `docker compose config` | **neexecutat** — Docker lipsește |
| Teste automate | **neexecutate** — nu există cod de test |

Această fază este documentară; absența build-urilor este așteptată, nu un eșec ascuns.

## 4. Teste

- **Teste trecute:** niciun test de cod (nu există cod).
- **Teste eșuate:** niciunul.
- **Teste neexecutate și motiv:** toate build-urile și testele de produs — Faza 1+; mediul nu are încă .NET SDK/Docker/telefon.

### 4.1 Verificări documentare executate

| Verificare | Rezultat |
|---|---|
| Fișiere Markdown scanate | 28 |
| Linkuri locale verificate | 29 |
| Linkuri lipsă | **0** |
| Blocuri de cod neînchise | **0** |
| Blocuri Mermaid | 16 |
| ADR-uri găsite | 13 |
| Placeholder-uri rămase | **0** |

Diagramele Mermaid nu au fost randate într-un renderer în această fază; validarea vizuală se face în Faza 1/CI.

## 5. Verificări manuale necesare

1. **Revizuire arhitectură:** citește `docs/ARCHITECTURE.md`, `docs/DATA_MODEL.md`, `docs/API_CONTRACT.md` și confirmă că fluxurile corespund așteptărilor.
2. **Aprobare ADR-uri:** marchează deciziile acceptate sau cere modificări.
3. **Instalare .NET SDK 10 (G1):** `winget install Microsoft.DotNet.SDK.10`; apoi `dotnet --list-sdks` trebuie să afișeze 10.0.x.
4. **Docker (G2), opțional dar necesar pentru validare locală:** Docker Desktop + WSL2 sau acces la Docker pe ZimaOS.
5. **Telefon (G3):** activează USB debugging, conectează Xiaomi 14, verifică `adb devices`.
6. **TLS (G4):** decide între Caddy CA internă și certificat local; pinning-ul cere re-asociere la rotație.
7. **QuestPDF (G6):** confirmă acceptarea licenței Community sau alegerea PDFsharp.
8. **Modele AI (G5):** confirmă politica de descărcare la cerere; nu se descarcă nimic acum.
9. **Git:** confirmă inițializarea repo-ului și primul commit la începutul Fazei 1.

## 6. Confidențialitate și offline

| Aspect | Rezultat |
|---|---|
| Date trimise în afara dispozitivului | **Niciuna** (nu există aplicație) |
| Servicii externe contactate | Doar metadata publică pentru versiuni/licențe: Google Maven, Maven Central, NuGet, GitHub API, Hugging Face API |
| Modele/fișiere descărcate | **Niciunul** |
| Telemetrie/analytics | **Niciuna** adăugată |
| Secrete în repository | **Niciunul** |
| Loguri cu conținut de curs | **Niciunul** |

## 7. Limitări și riscuri rămase

1. **Fără .NET SDK:** build-ul Windows/server nu poate fi dovedit; rămâne blocat de mediu până la G1.
2. **Fără Docker/WSL:** `docker compose config` și integrarea PostgreSQL nu pot fi rulate local.
3. **Fără telefon:** înregistrarea reală, HyperOS, ecranul blocat și apelurile nu pot fi validate.
4. **Fără build:** versiunile candidate (AGP 9.5.2/Kotlin 2.4.21/KSP 2.3.14, WinAppSDK 2.7/.NET 10) sunt publicate, dar compatibilitatea lor nu este dovedită.
5. **Fără benchmark AI:** toate cifrele de memorie/timp sunt estimări; nu se promite performanță.
6. **Diagrame Mermaid:** sintaxa este scrisă, dar nu a fost randată într-un renderer în această fază.
7. **Fără E2EE:** serverul este trusted; riscul este documentat și acceptat explicit pentru v1.
8. **Licență QuestPDF:** necesită acordul utilizatorului.
9. **Git:** repository-ul nu este inițializat; nu există commit de referință.

## 8. Actualizări de documentație și PHASE_TRACKER

| Fișier | Acțiune |
|---|---|
| `docs/ENVIRONMENT_AUDIT.md` | creat |
| `docs/ARCHITECTURE.md` | creat |
| `docs/TECH_STACK.md` | creat |
| `docs/DEPENDENCIES.md` | creat |
| `docs/DATA_MODEL.md` | creat |
| `docs/API_CONTRACT.md` | creat |
| `docs/AI_DESIGN.md` | creat |
| `docs/SECURITY_DESIGN.md` | creat |
| `docs/IMPLEMENTATION_PLAN.md` | creat |
| `docs/RISK_REGISTER.md` | creat |
| `docs/adr/README.md` + 13 ADR-uri | create |
| `reports/PHASE_00_REPORT.md` | creat |
| `reports/PHASE_00_HANDOFF.md` | creat |
| `PHASE_TRACKER.md` | actualizat: Faza 0 finalizată tehnic, neacceptată |
| `README.md` | adăugat index de documentație și stare |

## 9. Stare de ieșire

- [x] Criteriile fazei au fost îndeplinite (documentar).
- [x] Nu au fost începute faze ulterioare.
- [x] Repository-ul este într-o stare coerentă (fără cod, fără build).
- [x] Utilizatorul poate revizui livrabilele.
- [ ] Faza este acceptată de utilizator.
- [ ] Precondițiile G1/G2/G3 sunt îndeplinite.

**Următoarea acțiune solicitată utilizatorului:** revizuire și aprobare a arhitecturii și ADR-urilor; apoi instalarea .NET SDK 10 și, opțional, Docker, înainte de a trimite promptul pentru Faza 1.

## 10. Decizii care necesită aprobare explicită

> **Actualizat:** versiunile Android din lista de mai jos (AGP 9.5.2, Gradle 9.6.0) au fost **corectate** în runda de revizuire la **AGP 9.3.1 + Gradle 9.5.0 + built-in Kotlin 2.4.21 + KSP 2.3.12**. Lista curentă de aprobat este în [`PHASE_00_REVIEW.md`](PHASE_00_REVIEW.md), secțiunea 14. Cifrele din secțiunile 3–4 (13 ADR-uri, 16 diagrame, 29 linkuri) descriu starea raportului inițial.

1. **.NET 10 LTS + WinUI 3 / Windows App SDK 2.7** (ADR-0003).
2. **Android:** Kotlin 2.4.21, AGP 9.5.2, Gradle 9.6.0, compileSdk 37, targetSdk 36, minSdk 34 (ADR-0002).
3. **Captură audio:** AAC ADTS segmentat + remux lossless M4A (ADR-0006).
4. **Server:** ASP.NET Core 10 + PostgreSQL 18 + blob volume (ADR-0004).
5. **Sync:** UUIDv7, `rev`/`base_rev`, copii de conflict, tombstone (ADR-0005).
6. **Securitate:** pairing cu aprobare, token opac, TLS + pinning, **fără E2EE v1** (ADR-0010).
7. **PDF:** QuestPDF Community (ADR-0009) — necesită acord de licență.
8. **AI:** engine separat, Whisper.net/LLamaSharp/Piper/Silero, profile Eficient/Echilibrat/Calitate (ADR-0007, AI_DESIGN).
9. **Contracte:** OpenAPI 3.1 + JSON Schema (ADR-0008).
10. **Monorepo** cu build-uri separate (ADR-0001).

## 11. Confirmare

**Nu s-a început Faza 1.** Nu s-au creat aplicații, scheme, endpoint-uri, migrări sau modele. Activitatea s-a oprit după documentație și raport, conform instrucțiunii.
