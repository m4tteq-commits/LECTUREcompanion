# AS-08 — Testare, evaluare de calitate și acceptanță

## Prompt pentru agent

Execută verificarea completă a workstream-ului AI Studio. Repară defectele care țin de implementare; nu ascunde eșecuri prin skip sau prin relaxarea testelor. Nu declara release-ready numai pentru că build-ul reușește.

## 1. Teste automate obligatorii

### Contracte și proveniență

- schema v2 validă/invalidă;
- alias valid, necunoscut, duplicat și alias din alt job;
- `course` fără sursă respins sau mutat în `uncertain`;
- `ai` întotdeauna etichetat;
- source snapshot schimbat;
- document v1 deschis și exportat.

### Retrieval

- transcript-only;
- surse mixte transcript + PDF + note;
- source scope nu traversează accidental în alte lecții;
- BM25/RRF selectează dovezile potrivite într-un set fixture românesc;
- chunk-urile duplicate și goale sunt filtrate.

### Pipeline/jobs

- text scurt și lung;
- checkpoints la ferestre/capitole;
- pause/resume/cancel/retry/restart;
- eroare model GPU → fallback CPU;
- invalid JSON → max o reparație;
- lipsă surse → rezultat marcat clar, nu conținut inventat;
- includeExercises=false → zero exerciții/quiz/flashcards în documentul nou.

### PDF

- 1–2 capitole cu formula/tabel/diagramă/surse;
- suport lung 15+ pagini;
- diacritice complete;
- tabele și diagrame lizibile;
- paginare și cuprins corecte;
- citările din conținut există în lista surselor;
- verificare PdfPig, SHA-256 și istoric.

### UI

- configurare surse și opțiuni;
- progres real;
- reluare/anulare;
- editor și versiuni;
- export din versiunea editată;
- stare de surse modificate.

## 2. Set de evaluare românesc

Creează fixture-uri sintetice sau anonimizate, nu folosi transcrieri private în repository. Minim 10 exemple de evaluare cu etichete manuale:

- subiect și idei-cheie așteptate;
- definiții și formule;
- variabile/unități;
- exemple de curs și exemple AI care trebuie separate;
- pagini/timestamp-uri așteptate;
- situații fără suficiente dovezi;
- când este potrivită o diagramă sau un tabel.

Măsoară și raportează: JSON schema pass rate, citation precision, citation coverage, grounded claim ratio, diagram validity, duplicate rate, formula preservation, timpul total, tokens/sec, RAM/VRAM.

## 3. Teste negative și confidențialitate

- În lipsa dovezilor, modelul nu atribuie informații profesorului.
- Nu acceptă URL sau cale locală arbitrară în payload.
- Nu există trafic cloud în timpul inferenței/generării.
- Logurile Release nu conțin conținut de curs, prompturi sau răspunsuri.
- SVG-ul nu conține script sau resurse externe.
- Joburile nu pot citi atașamentele unei alte lecții fără permisiune explicită.

## 4. Build/test regression

Rulează build-ul și întregul suite Windows. Rulează testele server/Android doar dacă modificările ating acele proiecte sau contracte comune. În orice caz, demonstrează că nu s-au modificat accidental build-urile neatinse.

Nu fixa un număr anticipat de teste. Raportează exact numărul obținut și orice test skipped/opt-in cu motiv.

## 5. Verificare vizuală obligatorie

Deschide PDF-urile produse și verifică:

- coperta și cuprinsul;
- o pagină cu formulă;
- o pagină cu tabel;
- o pagină cu diagramă;
- o pagină cu citări/surse;
- prima și ultima pagină;
- un page break într-un capitol lung.

Capturile și PDF-urile fixture trebuie să conțină date sintetice. Pune dovezile în `reports/ai-studio/evidence/`.

## 6. Definition of Done global

- [ ] Configurația presetului corespunde exact cerințelor.
- [ ] Suportul poate fi generat end-to-end dintr-o lecție selectată.
- [ ] Exemple practice, diagrame, tabele și surse sunt incluse când există dovezi.
- [ ] Exercițiile/quiz/flashcards sunt absente din acest preset.
- [ ] Sursa fiecărui fapt `course` poate fi verificată.
- [ ] AI-origin este distinct vizual.
- [ ] Editorul păstrează editările și istoricul.
- [ ] PDF-ul respectă designul A4 și verificările de integritate.
- [ ] Documentele v1 rămân compatibile.
- [ ] Build/test regression trece.
- [ ] Confidențialitatea local-only este verificată.
- [ ] Raportul AS-08 conține comenzi reale, metrici și limitări.

## 7. Livrabil

Creează `reports/ai-studio/AS-08_ACCEPTANCE_REPORT.md`. Dacă există criterii netrecute, marchează release-ul drept candidat și listează blocajele; nu eticheta acceptat fără dovadă.
