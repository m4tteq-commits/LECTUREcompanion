# ADR-0013 — Testare pe straturi și hardware real

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Mediul agentului nu are telefon real, .NET SDK sau Docker. Există riscul să se declare „funcțional” ceva ce doar compilează sau rulează pe emulator.

## Decizie

- Testare pe straturi: unitar, persistență, integrare, UI, contract, E2E.
- Testele care necesită hardware real sunt marcate explicit `manual` și nu se raportează ca trecute automat.
- Fiecare fază are criterii de acceptare și un raport cu rezultate exacte.
- Emulatorul Android este folosit pentru UI/DB, nu pentru fiabilitatea microfonului.
- Benchmark-urile AI se fac pe laptopul RTX 2060, cu cifre măsurate.
- Testele de sync folosesc server real (Docker/ZimaOS), nu mock-uri în fluxul de acceptare.
- Testele de backup/restore se fac pe o instalare curată.

## Motive

- Separă „compilează” de „funcționează”.
- Previne raportarea falsă a testelor fizice.
- Permite progres pe Android fără a bloca totul.
- Documentează clar ce rămâne de verificat de utilizator.

## Consecințe

- Unele faze se închid cu teste manuale în așteptare; tracker-ul reflectă asta.
- Necesită disciplină în rapoarte și dovezi (loguri, output, capturi).
- Testele E2E depind de toate componentele și pot fi amânate până la Faza 8.

## Alternative

1. **Doar teste unitare** — respins: nu prinde integrarea.
2. **Doar emulator** — respins: nu validează HyperOS/microfonul.
3. **Declarare pe bază de build** — respins: contrazice regulile de execuție.

## Verificare

- Fiecare raport de fază listează comenzile și rezultatele.
- `PHASE_TRACKER.md` are coloane separate pentru build și teste.
- Testele manuale au pași concreți și rezultat așteptat.
