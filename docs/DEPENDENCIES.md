# Inventar de dependențe și licențe (propus)

> **Statut:** Faza 0 — inventar al dependențelor propuse. **Nicio dependență nu este încă instalată** (nu există cod).
> **Regulă:** fiecare dependență adăugată în cod trebuie trecută aici cu versiunea exactă și licența verificată la instalare.

## 1. Android

| Dependență | Versiune candidată | Licență | Utilizare |
|---|---|---|---|
| Kotlin | 2.4.21 | Apache-2.0 | limbaj |
| Built-in Kotlin (AGP) | AGP 9.3.1 | Apache-2.0 | integrare Kotlin fără `kotlin-android` |
| Android Gradle Plugin | 9.3.1 | Apache-2.0 | build |
| Gradle | 9.5.0 | Apache-2.0 | build |
| Jetpack Compose BOM | 2026.11.01 | Apache-2.0 | UI |
| AndroidX core-ktx | 1.19.1 | Apache-2.0 | utilitare |
| AndroidX Lifecycle | 2.11.1 | Apache-2.0 | ViewModel/lifecycle |
| AndroidX Navigation Compose | 2.10.2 | Apache-2.0 | navigare |
| AndroidX Room | 2.8.5 | Apache-2.0 | persistență |
| AndroidX WorkManager | 2.12.0 | Apache-2.0 | sync în fundal |
| AndroidX DataStore | 1.3.0 | Apache-2.0 | preferințe |
| AndroidX Media3 | 1.11.1 | Apache-2.0 | redare audio |
| KSP | 2.3.12 | Apache-2.0 | procesare Room |
| kotlinx-coroutines | 1.11.0 | Apache-2.0 | asincron |
| kotlinx-serialization-json | 1.13.0 | Apache-2.0 | JSON |
| JUnit | 4.13.x | EPL-1.0 | teste unitare |
| Robolectric | 4.18.1 | Apache-2.0 | teste JVM |
| AndroidX Test / Espresso | 1.3.0 / 3.7.0 | Apache-2.0 | teste UI |

**Notă:** JUnit 4 este EPL-1.0, permisă pentru teste; nu este distribuită în APK-ul de producție.

## 2. Windows

| Dependență | Versiune candidată | Licență | Utilizare |
|---|---|---|---|
| .NET | 10.0 LTS | MIT | runtime |
| Microsoft.WindowsAppSDK | 2.7.0 | MIT | WinUI 3 |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | MVVM |
| Microsoft.Extensions.Hosting | 10.0.x | MIT | DI/host |
| Microsoft.EntityFrameworkCore | 10.0.15 | MIT | ORM |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.15 | MIT | SQLite |
| Microsoft.Data.Sqlite | 10.0.15 | MIT | driver |
| Serilog.AspNetCore | 11.0.0 | Apache-2.0 | logging |
| QuestPDF | 2025.7.0 | **Community License 3.0 (non-OSI)** | PDF |
| PdfPig | 0.1.11 (servicii) / 0.1.13 (teste) | Apache-2.0 | verificare text/pagini PDF |
| PDFtoImage | 5.2.0 | MIT | randare pagini PDF în teste |
| Noto Sans (Regular/Bold/Italic/BoldItalic) | static, încorporat | SIL OFL 1.1 | fonturi PDF cu diacritice românești |
| xUnit | 2.9.3 | Apache-2.0 | teste |

**Excepție:** QuestPDF necesită acordul explicit al utilizatorului. Alternativa MIT este PDFsharp 6.5.0.

## 3. Server

| Dependență | Versiune candidată | Licență | Utilizare |
|---|---|---|---|
| ASP.NET Core | 10.0 LTS | MIT | API |
| EF Core | 10.0.15 | MIT | ORM |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | PostgreSQL License | driver |
| PostgreSQL | 18 | PostgreSQL License | DB |
| Caddy | 2.x | Apache-2.0 | TLS opțional |
| Docker Compose | v2 | Apache-2.0 | orchestrare |
| restic | 0.20.0 | BSD-2-Clause | backup criptat |
| age | 1.3+ (opțional) | BSD-3-Clause | export manual criptat |

## 4. AI local

| Dependență | Versiune | Licență | Utilizare |
|---|---|---|---|
| LLamaSharp | 0.30.0 | MIT | LLM |
| `LLamaSharp.Backend.Cpu` | 0.30.0 | MIT | backend LLM folosit efectiv |
| `LLamaSharp.Backend.Cuda12.Windows` | 0.30.0 | MIT | backend LLM inclus; neactivat la măsurare |
| llama.cpp | — | MIT | runtime LLM |
| Whisper.net | 1.9.1 | MIT | ASR |
| `Whisper.net.Runtime` | 1.9.1 | MIT | runtime ASR CPU |
| `Whisper.net.Runtime.Cuda.Windows` | 1.9.1 | MIT | runtime ASR CUDA inclus |
| whisper.cpp | — | MIT | runtime ASR |
| NAudio | 2.2.1 | MIT | captură microfon push-to-talk, redare TTS, decodare audio |
| Microsoft.Data.Sqlite | 10.0.15 | MIT | coada persistentă a joburilor |
| Microsoft.ML.OnnxRuntime | 1.32.0 | MIT | VAD/embeddings (Faza 7, nefolosit) |
| Silero VAD | v5+ | MIT | VAD (Faza 7, nefolosit) |
| Piper | 1.5+ | MIT | TTS (Faza 7, nefolosit) |
| Voce Piper `ro_RO/mihai/medium` | — | date CC0 | TTS română (Faza 7, nefolosit) |
| Whisper small / large-v3 / turbo | — | MIT | modele ASR instalate în Faza 5 |
| Qwen2.5 3B/7B/14B Instruct | — | Apache-2.0 | modele LLM instalate în Faza 5 |
| bge-m3 / multilingual-e5 | — | MIT | embeddings (Faza 7, nefolosit) |

Modelele ASR/LLM se descarcă numai prin managerul de modele, cu confirmare explicită, verificare SHA-256 și licență afișată; ele nu sunt incluse în repository și nu se descarcă fără consimțământ.

## 5. Standarde și formate

| Element | Licență / statut |
|---|---|
| OpenAPI 3.1 | Apache-2.0 (specificație) |
| JSON Schema 2020-12 | CC BY 4.0 / specificație publică |
| RFC 9457 Problem Details | IETF |
| UUIDv7 (RFC 9562) | IETF |
| SHA-256 | standard public |

## 6. Reguli de verificare

1. La fiecare instalare, se confirmă licența din pagina oficială a pachetului/modelului.
2. Se rulează audit de dependențe: `dotnet list package --vulnerable`, `./gradlew dependencyInsight`, `npm audit` doar dacă apare Node.
3. Nu se acceptă licențe GPL/AGPL în procesele aplicației.
4. LGPL doar pentru binare separate, cu notice.
5. Orice excepție se documentează aici și în ADR.
6. Licențele modelelor se afișează în UI la instalare.

## 7. Stare

| Categorie | Verificat | Instalat |
|---|---|---|
| Versiuni publicate | ✅ (metadata Maven/NuGet) | ✅ pachete Windows restaurate din NuGet |
| Licențe | ✅ parțial (GitHub API + documentație) | ✅ afișate în catalogul de modele |
| Audit vulnerabilități | ❌ (nu există proiect) | ❌ |
| Modele descărcate | ✅ (6 modele aprobate, SHA-256 verificat) | ✅ 24 nov. 2026, ~17,6 GB (16,4 GiB), în afara repository-ului |
