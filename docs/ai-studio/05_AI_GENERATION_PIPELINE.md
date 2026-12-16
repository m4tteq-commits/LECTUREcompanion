# AS-05 — Pipeline AI pentru suportul de curs complet

## Prompt pentru agent

Extinde generatorul local existent pentru profilul `study_guide_v2`. Nu crea al doilea `LessonGenerator` sau a doua coadă de joburi. Refolosește componentele confirmate în AS-01/AS-02 și respectă contractul AS-03 și contextul AS-04.

## 1. Principiul de generare

Modelul nu scrie întregul document într-o singură completare și nu generează direct PDF. El produce unități structurate, validate și legate la dovezi. Backend-ul .NET compune documentul canonic.

## 2. Etapele jobului

Păstrează joburile și checkpoint-urile existente. Raportează progres etapizat:

1. `validating_sources` — surse, model, opțiuni și permisiuni;
2. `building_evidence` — aliasuri, context, snapshot;
3. `planning_outline` — structură de capitole derivată din surse;
4. `extracting_evidence` — map pe ferestre: idei, definiții, formule, exemple și surse;
5. `generating_chapters` — redactare capitol cu dovezi relevante;
6. `generating_examples` — exemple practice distincte, cu ipoteze declarate;
7. `generating_tables` — tabele sintetice numai cu coloane/valori susținute;
8. `generating_diagrams` — grafuri structurale;
9. `validating_document` — schema, domeniu, citări, consistență;
10. `saving_document` — persistă JSON canonic, opțiuni, versiune și metrici;
11. `ready_for_preview` — documentul este disponibil pentru editare/export.

Dacă unele opțiuni sunt false, etapa aferentă este sărită clar, nu simulată.

## 3. Planificare și Map-Reduce

- Determină token budget din contextul modelului real și rezervă spațiu de output.
- Folosește ferestre de segmente/chunk-uri cu overlap controlat.
- Salvează checkpoint după fiecare fereastră și capitol finalizat.
- La resume, nu dubla capitolele și nu reseta sursele/aliasurile.
- Creează outline pe baza subiectelor existente în dovezi; fără capitole artificiale pentru a obține un anumit număr de pagini.
- Generează capitolele separat, apoi face o trecere de coerență pentru repetiții și tranziții, fără a elimina surse.
- Regenerarea unui capitol nu suprascrie editările altor capitole.

## 4. Reguli de prompt

Promptul `study-guide-v2` trebuie să ceară:

- română corectă, diacritice și stil academic clar;
- explicații progresive, de la definiție la mecanism și exemplu;
- fidelitate față de materialele sursă;
- fără fapte, cifre, formule, unități sau atribuiri inventate;
- `origin=course` cu aliasuri existente;
- `origin=ai` pentru explicații suplimentare, analogii și exemple didactice;
- orice valoare presupusă într-un exemplu numeric este etichetată „valoare ipotetică pentru exemplificare”;
- informația insuficient susținută intră în `uncertain`;
- nu genera exerciții, quiz-uri, flashcards sau teme în acest profil;
- răspuns strict conform JSON Schema v2, fără Markdown exterior.

## 5. Exemple practice

`includePracticalExamples=true`.

- Păstrează exemplele găsite în surse ca `course` și citează-le.
- Creează exemple AI numai pentru a ilustra concepte care există în material.
- Nu inventa date experimentale sau rezultate prezentate ca reale.
- Pentru exemplu numeric, arată formula, substituția, unitățile, pașii și rezultatul; marchează ipotezele.
- Dacă nu există date suficiente pentru un exemplu sigur, explică limitarea și nu forța un rezultat.

## 6. Diagrame și tabele

`includeDiagrams=true`, `includeTables=true`.

Diagrame acceptate: `flowchart`, `process`, `cycle`, `concept_map`, `sequence`, `energy_flow`, `block_diagram`.

- max 20 noduri și 30 muchii per diagramă;
- ID-uri unice și toate muchiile trebuie să indice noduri existente;
- titlu, `altText`, legendă, proveniență și surse;
- modelul trimite graful, nu SVG/HTML/cod.

Tabele:
- fiecare rând are același număr de celule ca antetul;
- valorile factuale au surse;
- coloanele unităților și parametrilor sunt explicite;
- nu estima date lipsă fără etichetă.

## 7. Validare și auto-repair

- GBNF impune JSON sintactic valid, JSON Schema impune forma, validatorul de domeniu verifică regulile produsului.
- Cel mult o rundă de repair cu feedback de validare scurt și fără date sensibile în loguri.
- Repair-ul nu poate inventa aliasuri. Revalidează schema și proveniența după repair.
- Documentul nu poate ajunge `ready_for_preview` cu erori blocante.
- Warnings neblocante (ex. o diagramă omisă) sunt afișate utilizatorului.

## 8. Calitate

Măsoară cel puțin:

- schema pass rate;
- citation precision și coverage;
- numărul elementelor `course` fără sursă (țintă: 0);
- duplicate chapter/block rate;
- diagram validity;
- formula preservation;
- timpul total, tokens/sec, RAM/VRAM;
- numărul de warnings și capitole omise.

Nu folosi LLM-ul însuși drept singur arbitru al corectitudinii.

## 9. Persistență

- Salvează snapshot hash, schema version, prompt version, model ID/quantization și opțiunile.
- Păstrează istoric de generări și revizii de capitole.
- Păstrează versiunea v1 intactă.
- Salvează rezultatul doar după validarea completă; checkpoint-urile intermediare sunt separate de documentul publicat.

## 10. Criterii de acceptanță

- transcript scurt și transcript lung funcționează;
- Map-Reduce, pause/resume/cancel/retry nu dublează conținut;
- documentul este v2 valid și fidel surselor;
- exemplele practice sunt prezente când sursele permit;
- diagramele sunt grafe valide;
- exercițiile, quiz-ul și flashcards sunt absente;
- fără date externe sau trafic cloud;
- UI primește o stare job corectă și un document canonic.

## 11. Livrabil

Creează `reports/ai-studio/AS-05_GENERATION_PIPELINE.md`, include prompt versions, metrici, exemple de JSON și rezultatele testelor. Nu trece la PDF până când forma persistentă a documentului este stabilă.
