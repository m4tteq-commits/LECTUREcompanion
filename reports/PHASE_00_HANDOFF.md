# Predare de context — după Faza 0 revizuită

- **Faza încheiată:** 0 — Audit, arhitectură, plan, revizuire
- **Commit Git / versiune:** baseline `e7c425faa8104ed57fb9668505ca130f392b0d75` pe `main` (`docs: baseline phase 0 architecture and review`); conține doar documentație
- **Structura adăugată:** `docs/` (arhitectură, tech stack, date, API, AI, securitate, plan, riscuri, ZimaOS, Android recording, ADR-uri), `reports/`
- **Decizii propuse:** vezi `docs/adr/README.md` (15 ADR-uri, toate „Propus”)
- **Contracte/scheme:** contract preliminar în `docs/API_CONTRACT.md`; OpenAPI/JSON Schema se creează în Faza 1
- **Comenzi verificate:** interogări de mediu, metadata de versiuni, compatibilitate oficială Android, licență QuestPDF, probe ZimaOS read-only (vezi `reports/PHASE_00_REVIEW.md`); **niciun build**
- **Probleme nerezolvate:** .NET SDK lipsă, Docker/WSL lipsă, ZimaOS în altă subrețea, telefon neconectat, Android combo nebuild-uit
- **Pași manuali efectuați:** niciunul pe hardware real
- **Următoarea fază autorizată:** Faza 1, **numai după aprobarea utilizatorului**
- **Fișiere de citit de următorul agent:**
  1. `EXECUTION_RULES.md`
  2. `MASTER_SPEC.md`
  3. `docs/ARCHITECTURE.md`
  4. `docs/TECH_STACK.md`
  5. `docs/DATA_MODEL.md`
  6. `docs/API_CONTRACT.md`
  7. `docs/AI_DESIGN.md`
  8. `docs/SECURITY_DESIGN.md`
  9. `docs/ANDROID_RECORDING.md`
  10. `docs/ZIMAOS_DEPLOYMENT.md`
  11. `docs/IMPLEMENTATION_PLAN.md`
  12. `docs/ENVIRONMENT_AUDIT.md`
  13. `docs/adr/` (toate)
  14. `prompts/PHASE_01_FOUNDATION.md`
  15. `PHASE_TRACKER.md`
  16. `reports/PHASE_00_REVIEW.md`

## Note pentru Faza 1

- Verifică `dotnet --list-sdks`; dacă lipsește, build-ul Windows/server este blocat, nu „trecut”.
- Verifică `docker --version`; dacă lipsește, validarea Compose se face pe ZimaOS, nu local.
- Android: AGP **9.3.1**, Gradle **9.5.0**, built-in Kotlin **2.4.21** (fără `kotlin-android`), KSP **2.3.12**, Compose BOM **2026.11.01**, JDK 17, compileSdk 37, targetSdk 36, minSdk 34.
- Nu adăuga cod de capture, sync complet sau AI în Faza 1.
- Nu hardcoda IP-uri, porturi, căi sau credențiale.
- Creează `.gitignore` complet înainte de primul build.
- Nu modifica serviciile existente de pe ZimaOS.
