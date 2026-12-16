# AS-00 — Contextul produsului și regulile agentului

## Prompt pentru agentul de coding

Citește integral acest document și `README_START_HERE.md` înainte să inspectezi sau să modifici codul. Confirmă în raport că ai înțeles produsul, separarea componentelor și regulile de siguranță a datelor. Nu implementa încă funcționalități în această fază.

## 1. Ce este Lecture Companion

Lecture Companion este o aplicație personală de productivitate academică, construită pentru fluxul complet al unui student:

1. participă la curs și înregistrează audio de pe Android;
2. păstrează înregistrarea, marcajele și notițele local și le sincronizează prin serverul propriu;
3. pe Windows, gestionează facultatea/materiile/lecțiile și materialele;
4. transcrie audio cu Whisper local;
5. folosește LLM local pentru organizarea lecțiilor și materiale de studiu;
6. permite căutare RAG, chat cu surse și funcții de studiu;
7. exportă documente PDF offline;
8. sincronizează materialele eligibile între Windows, Android și serverul propriu.

Nu este un simplu generator de PDF, un chatbot cloud sau o aplicație generică de notițe.

## 2. Componentele existente

- **Android:** aplicația companion de captură; Kotlin/Jetpack Compose, Room, înregistrare audio segmentată, bookmarks, coadă offline și sincronizare.
- **Windows:** aplicația principală WinUI 3 / .NET 10; bibliotecă, materii, lecții, player, transcrieri, AI, căutare, studiu și PDF.
- **LocalAI:** proces ASP.NET Core separat, pornit local, disponibil exclusiv pe `127.0.0.1:8765`; autentificare cu `X-Engine-Key`, secret DPAPI și middleware loopback-only.
- **Server personal:** ASP.NET Core + PostgreSQL/blob storage, instalat pe ZimaOS; oferă sync, pairing și transportul fișierelor. Serverul nu trebuie transformat în motor de inferență pentru această funcționalitate.

## 3. Ce construim acum

Un modul **AI Studio** în aplicația Windows, în contextul unei lecții. Utilizatorul selectează sursele, configurează rezultatul și obține un suport de curs complet, pe care îl poate verifica și edita înainte de export.

Profilul implicit:

```json
{
  "profile": "study_guide_v2",
  "language": "ro-RO",
  "detailLevel": "deep",
  "includePracticalExamples": true,
  "includeDiagrams": true,
  "includeTables": true,
  "includeSourceReferences": true,
  "includeExercises": false,
  "includeQuiz": false,
  "includeFlashcards": false,
  "includeFullTranscript": false,
  "sourceScope": "selected_lecture_sources"
}
```

Documentul poate conține: copertă, cuprins, rezumat, obiective, capitole dezvoltate, concepte, definiții, formule, exemple practice, tabele, scheme/diagrame, concluzii, glosar și „De verificat”.

**Nu genera exerciții, teme, probleme de examen, quiz-uri sau flashcards în profilul `study_guide_v2`.** Funcțiile Quiz și Flashcards deja existente în altă zonă a aplicației rămân intacte.

## 4. Limitele funcționale

- Implementarea inițială este Windows-first. Android poate consuma ulterior materiale sincronizate, dar nu trebuie să primească un al doilea generator AI.
- Fără internet pentru retrieval și fără servicii externe de inferență.
- Nu se trimite audio către generatorul suportului; se folosesc transcrieri și documente deja extrase.
- Documentul este legat de o lecție și de un snapshot concret al surselor.
- Utilizatorul trebuie să poată vedea originea conținutului.

## 5. Reguli obligatorii pentru agent

1. **Inspectează înainte să modifici.** Repository-ul poate să fi evoluat după commit-ul de referință.
2. Nu recrea `LessonGenerator`, `AiJobWorker`, `ModelScheduler`, RAG, serviciul PDF sau model manager dacă există deja componente echivalente.
3. Nu schimba API-uri existente fără motiv demonstrat; preferă extindere compatibilă și contracte explicite.
4. Migrațiile bazei de date trebuie să fie aditive și reversibile în sens operațional (backup înainte; fără ștergere de date).
5. Păstrează suportul pentru documente AI v1 deja salvate.
6. Nu introduce dependențe NuGet doar pentru comoditate; verifică versiunea, compatibilitatea .NET 10, licența, vulnerabilitățile și motivul tehnic.
7. Nu descărca modele AI automat și nu modifica catalogul de modele fără verificarea licenței, sursei, hash-urilor și compatibilității.
8. Nu scrie în loguri audio, transcrieri, prompturi, conținut generat, chei, tokenuri sau căi private.
9. Nu transforma output-ul modelului în HTML/SVG arbitrar executabil. Graficele trebuie validate și randate local dintr-o structură limitată.
10. Nu marca un test drept trecut dacă nu a fost rulat. Include comanda și rezultatul real.
11. Nu elimina sau reseta modificări locale necomise ale utilizatorului.
12. La fiecare fază, livrează lista fișierelor modificate, deciziile, testele, riscurile și commit-ul (dacă ai creat unul).

## 6. Criteriul de produs

Succesul nu înseamnă doar „PDF-ul se generează”. Un student trebuie să poată învăța din document fără să fie nevoit să reconstruiască singur explicațiile: structură clară, corectitudine, exemple, grafice, surse verificabile, paginare bună și distincție vizibilă între conținutul cursului și completările AI.
