# AS-03 — Contracte v2, JSON Schema și compatibilitate

## Prompt pentru agent

Implementează fundația de date pentru suportul de curs v2. Înainte de cod, verifică raportul AS-01 și schema inclusă. Nu schimba generatorul sau PDF-ul în această fază, cu excepția adaptărilor minime necesare pentru compilare.

## 1. Contractul wire

Sursa de adevăr pentru răspunsul LLM este:

`schemas/AI_STUDIO_STUDY_GUIDE_V2.schema.json`

Copiază schema în repository într-o locație stabilă, recomandat `shared/schemas/` sau `windows/src/LectureCompanion.Core/Schemas/`, conform convenției deja existente. Nu menține două copii divergente.

Schema este Draft 2020-12. Păstrează:

- `additionalProperties: false` pentru obiectele strict structurate;
- limite `maxLength` și `maxItems`;
- enum-uri pentru tipuri de blocuri, proveniență și tipuri de diagramă;
- aliasuri de sursă temporare `S1..`, `P1..`, `N1..`;
- grafuri structurale (noduri/muchii), nu SVG sau HTML;
- nicio cale locală, URL arbitrar, source ID real, page number inventat sau timestamp inventat în output-ul modelului.

## 2. Separă trei niveluri

1. **Wire DTO:** exact forma permisă de schema v2; folosește aliasuri temporare.
2. **Domain document:** modelul canonic tipizat al aplicației, cu surse rezolvate la ID-uri reale și metadata autoritară.
3. **Persistence DTO:** forma versionată salvată în `ai_lesson_generations` sau într-o extensie aditivă a aceleiași baze.

Nu deserializa răspunsul LLM direct în entități EF. Ordinea este:

`JSON parse → JSON Schema validate → Wire DTO → normalize → resolve aliases → domain validation → persist`.

## 3. Model canonic

Propune tipuri tipizate pentru:

- `StudyGuideDocumentV2` (schema version, prompt version, title, language, snapshot hash, summary, objectives, chapters, references, uncertain);
- blocuri: `paragraph`, `heading`, `bulletList`, `numberedList`, `formula`, `tableRef`, `diagramRef`, `callout`;
- `StudyGuideTable` (id, title, columns, rows, origin, source refs);
- `StudyGuideDiagram` (id, title, kind, alt text, nodes, edges, origin, source refs);
- `StudyGuideSourceReference` (ID stabil, source type, display name, hash, page sau timestamp, navigable URI/locator intern);
- `StudyGuideExample` și `StudyGuideFormula` cu proveniență.

Prefer records/classes tipizate și serializare controlată. Nu folosi `Dictionary<string, object>` sau JSON arbitrar drept model canonic al UI/PDF.

## 4. Proveniență

Valori permise:

- `course` — element susținut de una sau mai multe surse;
- `ai` — explicație pedagogică/analogie/exemplu creat de model;
- `verify` — element care nu poate fi susținut și trebuie verificat de student.

Invariante:

- orice element `course` factual are cel puțin o referință validă;
- elementul `ai` este marcat vizibil ca generat de AI;
- `verify` nu este afișat ca informație sigură;
- sursele și timestamp-urile sunt atașate de backend, nu acceptate de la model ca valori autoritare.

## 5. Validarea JSON Schema

- Refolosește validatorul existent dacă este compatibil cu Draft 2020-12.
- Dacă adaugi `JsonSchema.Net` sau alt pachet, pin-uiește versiunea și justifică licența/compatibilitatea .NET 10.
- `JsonGrammar` generic rămâne doar constrângere sintactică; nu înlocuiește JSON Schema.
- Include schema ca embedded resource sau asset intern controlat, nu citi o cale relativă instabilă la runtime.
- Permite maximum o rundă de repair a JSON-ului; validează din nou. Dacă e invalid, eșuează etapa și nu persista document parțial ca rezultat complet.

## 6. Versionare și compatibilitate

- `AiLessonDocument` v1 deja salvat trebuie să poată fi citit și exportat.
- Nu rescrie documentele v1 în v2 în fundal.
- Introdu explicit `schemaVersion=2` și `promptVersion=study-guide-v2`.
- Migrațiile bazei sunt aditive. Înainte de migrare, păstrează backup/restore testat conform politicilor proiectului.
- Dacă este nevoie de tabel nou, justifică de ce nu poate fi stocat ca versiune nouă în structura curentă.
- Fără schimbări breaking în `/v1/jobs/lesson`. Dacă extensia nu e compatibilă, creează endpoint v2 separat și menține v1 funcțional.

## 7. Teste

- schema v2 acceptă fixture valid;
- respinge câmp necunoscut, enum invalid, tip greșit, listă prea lungă și diagramă peste limite;
- respinge referințe alias inexistente la normalizare;
- `course` fără sursă nu ajunge în documentul final ca fapt;
- v1 se încarcă și se exportă identic ca înainte;
- round-trip serialize/deserialize pentru v2 păstrează ordinea blocurilor și source refs.

## 8. Livrabil

Creează `reports/ai-studio/AS-03_CONTRACTS.md`, actualizează diagramele/contractele în documentația API și livrează testele. Nu începe AS-04 dacă contractul v2 nu este stabil.
