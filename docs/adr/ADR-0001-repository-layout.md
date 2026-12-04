# ADR-0001 — Layout monorepo și granițe de module

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Proiectul are două aplicații native, un server self-hosted, un engine AI și contracte partajate. Trebuie evitată duplicarea și trebuie păstrat un singur repository, conform cerinței.

## Decizie

Un singur repository cu următoarele granițe:

```text
android/    aplicația Android + module core/feature
windows/    soluția .NET: App, Core, Data, Services, LocalAI, tests
server/     API ASP.NET Core + teste + Docker Compose
shared/     contracte OpenAPI/JSON Schema + exemple
docs/       arhitectură, decizii, setup, securitate
scripts/    validare, build, backup, utilitare
samples/    fixture-uri mici, fără date personale
reports/    rapoarte de fază
```

Reguli:

- Android și Windows nu partajează cod UI.
- `shared/` conține doar contracte și exemple, nu logică de business.
- `docs/` este sursa de adevăr pentru decizii.
- Fiecare platformă are build independent; nu există un build unic care să compileze tot.
- Contractele sunt validate independent de limbaj.

## Consecințe

- Un singur loc pentru versionare și revizie.
- Build-urile rămân separate, deci un eșec Android nu blochează Windows.
- Necesită disciplină ca `shared/` să nu devină un „common utils” necontrolat.
- Se pot adăuga module fără a rescrie structura.

## Alternative

1. **Repo-uri separate per platformă** — respins: sincronizarea contractelor și a deciziilor devine costisitoare.
2. **Monorepo cu build unificat (Gradle + MSBuild orchestrat)** — respins: fragil și greu de întreținut pe Windows.
3. **Doar un folder `src/` plat** — respins: granițe neclare între produse.

## Verificare

- Faza 1 creează structura și dovedește build-uri independente.
- Niciun fișier din `shared/` nu importă cod din `android/` sau `windows/`.
