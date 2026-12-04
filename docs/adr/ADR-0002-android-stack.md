# ADR-0002 — Android: Kotlin, Compose și combinația AGP/Gradle/KGP

- **Status:** Propus — revizuit în runda PHASE_00_REVIEW
- **Data:** 2026-11-24
- **Înlocuiește parțial:** versiunea inițială a acestui ADR (AGP 9.5.2 + Gradle 9.6.0 + Kotlin 2.4.21)

## Context

Aplicația Android trebuie construită cu Kotlin și Jetpack Compose, pe un mediu care are JDK 17, Android SDK 37 și Android Studio 2026.2. Versiunile inițiale propuse erau:

- AGP **9.5.2**
- Gradle **9.6.0**
- Kotlin **2.4.21**
- KSP **2.3.14**

Runda de revizuire a verificat matricea oficială de compatibilitate și a constatat o problemă: **Kotlin Gradle Plugin 2.4.21 declară suport complet pentru AGP 8.5.2–9.3.1**, nu pentru AGP 9.5.2. De asemenea, AGP 9.5.2 cere Gradle 9.6.0, iar AGP 9 are **Kotlin integrat** și nu mai folosește pluginul separat `org.jetbrains.kotlin.android` în mod normal.

### Surse oficiale consultate

- Android Gradle Plugin 9.3 — compatibility: <https://developer.android.com/build/releases/past-releases/agp-9-3-0-release-notes>
- Android Gradle Plugin 9.5 — compatibility: <https://developer.android.com/build/releases/gradle-plugin>
- Kotlin Gradle plugin compatibility table (KGP 2.4.20–2.4.21: Gradle 7.6.3–9.7.0, AGP 8.5.2–9.3.1): <https://kotlinlang.org/docs/gradle-configure-project.html>
- Android built-in Kotlin și migrarea: <https://developer.android.com/build/migrate-to-built-in-kotlin>
- AGP 9.0 runtime dependency on KGP 2.2.10: <https://developer.android.com/build/releases/past-releases/agp-9-0-0-release-notes>
- KSP releases (2.3.12; AGP minim 8.12; fix built-in Kotlin): <https://github.com/google/ksp/releases>
- KSP quickstart (exemplu Kotlin 2.4.21 + KSP 2.3.12): <https://kotlinlang.org/docs/ksp-quickstart.html>
- Compose compiler / AGP 9 + compileSdk 37: <https://developer.android.com/develop/ui/compose/compiler>

## Decizie

Folosim **Kotlin integrat în AGP (built-in Kotlin)**, cu următoarea combinație completă:

| Element | Versiune | Motiv |
|---|---|---|
| AGP | **9.3.1** | ultima versiune din intervalul oficial suportat de KGP 2.4.21; suportă API 37 |
| Gradle | **9.5.0** | minimul și defaultul AGP 9.3.1; deja în cache; în intervalul KGP 2.4.21 |
| KGP | **2.4.21** | limbaj și compilator țintă; se declară explicit prin `buildscript` |
| Integrare Kotlin | **built-in Kotlin** | AGP 9 compilează Kotlin fără pluginul `org.jetbrains.kotlin.android` |
| Compose compiler | **2.4.21** | versiunea pluginului `org.jetbrains.kotlin.plugin.compose` trebuie să corespundă KGP |
| KSP | **2.3.12** | exemplu oficial JetBrains pentru Kotlin 2.4.21; suportă built-in Kotlin |
| Compose BOM | **2026.11.01** | Compose 1.12+ cere compileSdk 37 și AGP 9 |
| JDK | **17** | cerință AGP 9.3.1 |
| Build Tools | **36.0.0** | cerință AGP 9.3.1 |
| compileSdk | **37** | instalat; cerut de Compose 1.12+ |
| targetSdk | **36** | comportament Android 16 testat; 37 se adoptă după test HyperOS |
| minSdk | **34** | Xiaomi 14 / Android 14 |

### Reguli de configurare

1. **Nu se aplică** `org.jetbrains.kotlin.android` / `kotlin-android`. AGP 9 activează built-in Kotlin implicit.
2. **Nu se setează** `android.builtInKotlin=false` și **nu se setează** `android.newDsl=false`.
3. KGP 2.4.21 se declară în `buildscript { dependencies { classpath("org.jetbrains.kotlin:kotlin-gradle-plugin:2.4.21") } }`, pentru a înlocui dependența implicită KGP 2.2.10 a AGP 9.3.1. Acesta este mecanismul documentat de Android pentru upgrade KGP.
4. KSP 2.3.12 se declară în `plugins { id("com.google.devtools.ksp") version "2.3.12" }`; nu se folosește KAPT.
5. Pluginul Compose (`org.jetbrains.kotlin.plugin.compose`) are versiunea **2.4.21**, identică cu KGP.
6. `jvmTarget` este 17; `android.compileOptions.sourceCompatibility/targetCompatibility` este 17.
7. Versiunile se fixează în `gradle/libs.versions.toml`; nu se folosesc intervale flotante.
8. Dacă un pas de build eșuează, se documentează exact combinația și se ajustează **în jos**, nu se sare la AGP 9.5.2 cu KGP 2.4.21.

## Motive

- Este singura combinație verificată care respectă simultan cerințele oficiale AGP, Gradle și KGP.
- AGP 9.3.1 suportă API 37, deci Compose BOM 2026.11.01 și compileSdk 37 rămân valabile.
- Gradle 9.5.0 este deja în cache-ul local, reduce timpul primului build și este versiunea minimă cerută de AGP 9.3.1.
- Built-in Kotlin este direcția oficială AGP 9 și evită pluginul legacy, care va fi incompatibil cu AGP 10.
- KSP 2.3.12 este exemplul oficial JetBrains pentru Kotlin 2.4.21 și include fix-urile pentru built-in Kotlin.

## Consecințe

- Nu folosim ultima versiune AGP (9.5.2) în timp ce folosim Kotlin 2.4.21. Aceasta este o alegere deliberată de compatibilitate, nu o omisiune.
- Când JetBrains publică un KGP stabil care declară suport pentru AGP 9.5+, putem face upgrade într-un ADR nou, după build și teste.
- AGP 9.3.1 are dependența implicită KGP 2.2.10; upgrade-ul la 2.4.21 este explicit și trebuie verificat în Faza 1.
- Compose 1.12+ cere AGP 9 și compileSdk 37; dacă build-ul demonstrează o incompatibilitate, se fixează o versiune Compose anterioară și se documentează.
- Orice rebuild Android trebuie să folosească JDK 17, nu JBR 25, pentru reproductibilitate.

## Alternative respinse

| Alternativă | Motivul respingerii |
|---|---|
| AGP 9.5.2 + KGP 2.4.21 | KGP 2.4.21 nu declară suport decât până la AGP 9.3.1; combinație nevalidată oficial |
| AGP 9.5.2 + KGP implicit 2.2.10 | Funcționează probabil, dar pierdem Kotlin 2.4.21 și nu rezolvă cerința de compatibilitate verificată |
| AGP 8.13.2 + KGP 2.4.21 | Conservator, dar compileSdk 36 și Compose mai vechi; nu folosește API 37 și built-in Kotlin |
| `android.builtInKotlin=false` + `kotlin-android` | Cale legacy, eliminată în AGP 10; nu o adoptăm pentru un proiect nou |
| AGP 9.5.2 + KGP 2.5 RC | RC nu este versiune stabilă; nu se folosește în producție |

## Verificare obligatorie în Faza 1

```powershell
cd android
./gradlew --version
./gradlew :app:assembleDebug
./gradlew :app:dependencies --configuration debugCompileClasspath
```

Se verifică în output:

- Gradle rulează pe JDK 17.
- AGP este 9.3.1.
- `kotlin-gradle-plugin` este 2.4.21.
- KSP este 2.3.12.
- Nu apare pluginul `org.jetbrains.kotlin.android`.
- Build-ul Compose trece cu compileSdk 37.

Dacă verificarea eșuează, se aplică principiul „în jos”: se fixează o combinație anterioară cunoscută bună și se actualizează acest ADR, fără a declara build-ul trecut.
