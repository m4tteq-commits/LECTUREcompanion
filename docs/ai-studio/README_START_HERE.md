# Lecture Companion — AI Studio v2
## Pachet de implementare pentru agentul AI de coding

**Obiectiv:** implementarea modulului AI Studio care generează un „Suport de curs complet”, apoi permite verificarea/editarea și exportul într-un PDF A4 profesional.

**Stare de referință a repository-ului:** `m4tteq-commits/LECTUREcompanion`, ultimul commit observat la 9 decembrie 2026: `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959` („Include remaining accepted 0.8.0 project files”, 6 decembrie 2026). Release-ul 0.8.0 și fazele istorice 0–8 sunt marcate acceptate. Agentul trebuie să verifice HEAD-ul actual și să trateze acest pachet ca pe un nou flux de lucru, nu ca pe o redeschidere automată a fazelor 0–8.

## Ordinea recomandată

1. `00_PRODUCT_CONTEXT_AND_RULES.md` — citește înainte de orice modificare.
2. `01_BASELINE_AUDIT.md` — audit și baseline real; fără cod nou.
3. `02_MODEL_RUNTIME_COMPATIBILITY.md` — verifică runtime-ul/modelul fără a destabiliza ce funcționează.
4. `03_CONTRACTS_AND_VERSIONING.md` — contracte v2 și JSON Schema.
5. `04_SOURCE_CONTEXT_AND_PROVENANCE.md` — context selectat, RAG și proveniență.
6. `05_AI_GENERATION_PIPELINE.md` — planificare, Map-Reduce și generarea suportului.
7. `06_PDF_RENDERING_ENGINE.md` — blocuri tipizate, diagrame SVG, formule, citări.
8. `07_WINUI_AI_STUDIO.md` — interfață, preview, editare și export.
9. `08_TESTING_ACCEPTANCE_AND_RELEASE.md` — teste, evaluare și verificarea finală.
10. `09_FINAL_HANDOFF_TEMPLATE.md` — raportul complet și dovezile de predare.

Schema sursă este în `schemas/AI_STUDIO_STUDY_GUIDE_V2.schema.json`. Specificația tehnică mai amplă, care adună cerințele într-un singur loc, este `REFERENCE_MASTER_SPEC.md`.

## Prioritatea documentelor și conflicte

- Documentele `00`–`09` sunt instrucțiunile operative și au prioritate față de `REFERENCE_MASTER_SPEC.md` dacă există formulări diferite.
- Schema din `schemas/` este contractul wire atașat acestui pachet; modificările ulterioare trebuie versionate și testate, nu făcute ad-hoc.
- Numele Qwen3.5-4B din specificația extinsă este un candidat de evaluare, nu o cerință de adoptare. AS-02 decide pe baza runtime-ului și a testelor reale.
- Versiunile QuestPDF, JSON Schema validator și licențele se verifică în checkout-ul actual; nu se presupune că mențiunile din documentele istorice sunt sincronizate.

## Cum trebuie folosit pachetul

- Trimite agentului mai întâi acest README și documentul `00`.
- Dă-i apoi câte un document de fază, în ordine. Cere-i să nu înceapă faza următoare înainte de a livra raportul fazei curente.
- Dacă agentul are suficient context și dorești implementare continuă, îi poți transmite documentele rămase de la început, dar păstrează ordinea și checkpoint-urile.
- Nu îi cere doar „implementează AI Studio”. Cere respectarea tuturor criteriilor de acceptanță și raportarea testelor efectiv rulate.

## Denumire și numerotare

Prefixul `AS` înseamnă **AI Studio workstream**. `AS-01` etc. nu sunt fazele istorice 1–8 ale aplicației. Nu rescrie și nu marca din nou acceptarea vechilor faze. Adaugă un subcapitol separat „AI Studio v2” în tracker, dacă este nevoie.

## Definition of Done global

- Suportul complet se generează local, din sursele selectate pentru lecție.
- Exemplele practice, diagramele și referințele sunt activate implicit.
- Exercițiile sunt dezactivate și nu sunt generate în acest preset.
- Fiecare afirmație prezentată ca provenind din curs este legată de surse reale.
- Conținutul AI este etichetat separat și nu este atribuit profesorului.
- Documentele v1 rămân lizibile; datele existente nu sunt pierdute.
- PDF-ul este generat din documentul validat/salvat, nu direct din prompt.
- Build-ul și toate testele existente trec; orice eșec preexistent este identificat separat.
- Nu sunt trimise înregistrări, transcrieri, prompturi sau documente către cloud.
