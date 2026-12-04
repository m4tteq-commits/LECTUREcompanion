# Studio de studiu — Faza 6

> **Stare:** implementat, construit și testat pe Windows 11 (29 noiembrie 2026).
> Materialele sunt generate local, din lecția AI și transcrierea salvate în Faza 5;
> nu se folosește cloud, telemetrie sau o bază de date paralelă.

## 1. Fluxul utilizatorului

1. **Studiu** (navigare stânga) → alege materia și lecția.
2. **Generează flashcards** sau **Generează quiz** → alege modelul LLM instalat,
   numărul de elemente, concentrarea (toată lecția, definiții, concepte, formule,
   exemple, aplicații) și dificultatea.
3. Generarea rulează în engine-ul local, cu progres în UI; rezultatul este
   importat automat în SQLite.
4. **Începe repetarea** parcurge cardurile scadente, afișează răspunsul și
   sursele, apoi cere o evaluare: *Nu știu*, *Greu*, *Bine*, *Ușor*.
5. **Quiz** → *Începe quiz* → răspunde la grilă, adevărat/fals și răspuns liber →
   *Trimite răspunsurile*. Rezultatul arată punctajul, răspunsul corect,
   explicația și timestamp-urile sursă.
6. **Progres** arată totalul, cardurile scadente, cele noi, cele stăpânite,
   acuratețea și media quiz-urilor.

Lecția are și taburi **Flashcards**, **Quiz** și **PDF**, cu scurtături către
studiul aceleiași lecții.

## 2. Proveniență și grounding

Fiecare card și fiecare întrebare păstrează:

| Câmp | Semnificație |
|---|---|
| `origin` | `course` (din curs), `ai` (explicație AI) sau `verify` (fără sursă) |
| `sourceSegmentIds` | ID-urile segmentelor de transcriere folosite |
| timestamp | afișat numai dacă segmentul sursă are timestamp |

Reguli aplicate de `StudyGenerator`:

- Promptul cere modelului să folosească **numai** lecția și fragmentele primite.
- Aliasurile `S1..Sn` sunt mapate la ID-uri reale; referințele invalide sunt
  eliminate și numărate.
- Cardurile fără sursă sunt marcate `De verificat`, nu prezentate ca fiind din curs.
- Dacă modelul produce prea puține elemente valide, generatorul adaugă elemente
  **deterministe** din definiții, formule, concepte-cheie și exemple care au deja
  sursă. Nu inventează conținut.
- Dacă lecția nu are suficiente elemente cu sursă, generarea eșuează explicit și
  sugerează regenerarea lecției sau adăugarea manuală.

Șabloanele PDF păstrează aceleași etichete; sinteza AI este marcată separat.

## 3. Generarea locală

| Element | Detaliu |
|---|---|
| Contract | `AiStudyRequest`, `AiStudyResult` în `LectureCompanion.Core` |
| Engine | `POST /v1/jobs/study`, job persistent în `jobs.db` |
| Model | orice LLM instalat din catalogul Fazei 5 (Qwen2.5 3B/7B/14B) |
| Prompt | `StudyPrompt`, versiune `study-v1`, JSON strict + GBNF |
| Validare | parser tolerant, o reparație JSON, verificare opțiuni și surse |
| Fallback | elemente deterministe din lecție, numai cu sursă |
| Persistență | `ai_study_generations` + `study_flashcards` / `study_quizzes` |

Rezultatul este idempotent: reimportul aceluiași job nu dublează materialele.
Un job nou creează materiale noi, fără a șterge materialele altor joburi.

## 4. Flashcards și repetare

Cardurile au întrebare, răspuns, categorie (`definition`, `concept`, `formula`,
`example`, `application`, `other`), dificultate 1–5, sursă, origine, stare
`dificil` și istoric de recapitulare.

Scheduling-ul este inspirat de SM-2, dar simplificat și documentat:

| Evaluare | Interval | Efect |
|---|---|---|
| `again` | 10 minute | repetări resetate, `lapse_count++`, ease −0.2 |
| `hard` | max(1, anterior × 1.2) zile | ease −0.15 |
| `good` | 1 zi → 3 zile → anterior × ease | ease neschimbat |
| `easy` | 2 zile → 5 zile → anterior × ease × 1.3 | ease +0.15 |

Limite: interval 10 minute–365 zile, ease 1.3–3.0. Un card este „stăpânit”
când intervalul este de cel puțin 21 de zile și are cel puțin 3 repetări.
Fiecare evaluare este salvată în `study_flashcard_reviews`.

Operații manuale: creare, editare întrebare/răspuns/categorie/dificultate,
marcare dificil, ștergere. Sursa originală este păstrată la editare.

## 5. Quiz-uri și notare

Tipuri acceptate:

- `multiple_choice` — 3–4 variante, o singură variantă corectă;
- `true_false` — `Adevărat` / `Fals`;
- `free_text` — răspuns liber, cu variante acceptate.

Notarea este locală și deterministă (`AnswerMatcher`):

- normalizare: litere mici, fără diacritice, fără punctuație, spații colapsate;
- eliminarea unor cuvinte de umplutură românești;
- stemming simplu pentru sufixe frecvente;
- potrivire exactă sau conținere pentru variantele acceptate;
- altfel, acoperirea cuvintelor-cheie din răspunsul corect;
- credit parțial 0,5 din punctaj când acoperirea este parțială.

Aceasta este o potrivire **lexicală**, nu semantică/embedding. Formulările sinonime
trebuie incluse în `acceptedAnswers` de către model; testele verifică o parafrază
românească acceptată. Răspunsurile complet greșite sau lipsă nu primesc puncte.

Fiecare încercare salvează răspunsul, punctajul, feedback-ul și corectitudinea.
Istoricul păstrează ultimele 50 de încercări per quiz.

## 6. Schema SQLite (aditivă)

| Tabel | Rol |
|---|---|
| `ai_study_generations` | job de generare, stare, model, număr cerut/produs, erori |
| `study_flashcards` | carduri, sursă, origine, scheduling |
| `study_flashcard_reviews` | istoric evaluări și intervale |
| `study_quizzes` | quiz-uri legate de lecție și generație |
| `study_quiz_questions` | întrebări, opțiuni, răspuns, explicație, sursă |
| `study_quiz_attempts` | încercări, scor, durată |
| `study_quiz_answers` | răspunsuri, feedback, punctaj |
| `pdf_exports` | istoric exporturi PDF |

Migrarea `20261128225444_Phase6StudyMaterialsAndPdf` este aditivă; nu modifică
tabelele Fazelor 3–5 și nu creează o bază separată.

## 7. Verificare

Teste automate (`Phase6StudyTests`):

- import idempotent și păstrarea timestamp-urilor;
- editare, ștergere, marcare dificil;
- programare `again/hard/good/easy` și progres;
- notare grilă, adevărat/fals, răspuns liber;
- acceptarea unei parafraze corecte;
- istoric și ștergere quiz.

Verificare reală pe UI (29 noiembrie 2026, model Qwen2.5 3B, CPU):

- lecția demo „Curs demo - arbori binari (TTS)” a produs 2 flashcards și un quiz
  cu 3 întrebări; lecția avea puține elemente cu sursă, deci generatorul a adăugat
  fallback determinist și a raportat avertismentul;
- repetarea completă a celor 2 carduri a actualizat progresul la 0 scadente;
- quiz-ul a afișat rezultatul, răspunsurile corecte, explicațiile și sursele;
- generarea a durat câteva minute pe CPU, fără GPU.

## 8. Limitări

- Fără editor complet de lecție (text, imagini, tabele) în această fază.
- Fără task-uri/teme și notificări locale.
- Fără sinteză vocală sau chat conversațional (Faza 7).
- Notarea liberă este lexicală; nu detectează sinonime neincluse în sursă.
- Modelele mici pot produce typo-uri sau formulări imperfecte; sursele și
  eticheta „De verificat” rămân vizibile.
- Materialele sunt local-only; nu se sincronizează cu serverul.
