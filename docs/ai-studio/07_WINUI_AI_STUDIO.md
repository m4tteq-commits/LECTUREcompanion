# AS-07 — UI WinUI 3: AI Studio, preview și editare

## Prompt pentru agent

Integrează AI Studio în aplicația Windows existentă. Respectă arhitectura MVVM, serviciile, navigarea și sistemul de joburi. Nu construi o aplicație paralelă și nu face Android generatorul AI în acest scope.

## 1. Locul funcției

Integrează AI Studio în detaliul unei lecții sau în zona AI deja existentă — decizia trebuie luată după AS-01. Utilizatorul trebuie să poată ajunge la modul din lecția selectată, fără să copieze manual transcriptul.

## 2. Ecranul de configurare

Afișează:

- lecția și materia;
- transcrierea folosită (Raw/Editată) și data ultimei modificări;
- lista de atașamente și notițe selectabile;
- un toggle opțional pentru materiale de la aceeași materie;
- nivel de detaliu: echilibrat/aprofundat (default aprofundat);
- exemple practice — ON;
- diagrame — ON;
- tabele — ON;
- referințe la surse — ON;
- exerciții — OFF și dezactivate pentru profilul `study_guide_v2`;
- transcriere completă în PDF — OFF;
- modelul local disponibil, rol, cuantizare și stare instalare.

Afișează explicit „Datele rămân pe dispozitiv. Generarea se face local.”

## 3. Job progress

Folosește `LocalAiClient` și `LocalAiWorkflow` existente. Afișează etapele reale și progresul raportat de worker:

- validarea surselor;
- pregătirea dovezilor;
- planificarea capitolelor;
- extragerea informațiilor;
- generarea capitolelor;
- exemple;
- tabele/diagrame;
- validare și salvare.

Acțiunile Pause/Resume/Cancel trebuie să invoce endpoint-urile existente și să reflecte starea serverului, nu să simuleze progres. Dacă job-ul așteaptă scheduler-ul, arată „În așteptarea modelului local”.

## 4. Preview și editor

După succes, deschide editorul cu:

- navigare pe cuprins/capitole;
- editare titlu și text;
- editare tabele în grid controlat;
- afișare formule și diagrame ca preview;
- badge textual `Din curs`, `Explicație AI`, `De verificat`;
- surse clicabile care navighează la timestamp/pagină, dacă aplicația suportă;
- warnings și surse lipsă ușor de identificat.

Editările utilizatorului trebuie salvate ca versiune/document editat. Regenerarea unui singur capitol nu trebuie să suprascrie editările altor capitole. Nu trata preview-ul ca pe un PDF temporar care pierde editările.

## 5. Export PDF

- Buton „Previzualizează PDF” și „Exportă PDF”.
- Exportul folosește versiunea salvată și editată a documentului.
- Păstrează `FileSavePicker`, propunerea de nume și istoricul exporturilor existente.
- Dacă sursele s-au schimbat după generare, afișează warning și oferă posibilitatea de a regenera înainte de export; nu bloca exportul fără explicație.
- Nu include automat transcriere integrală, quiz, flashcards sau exerciții.

## 6. UX și accesibilitate

- Nu aglomera ecranul; folosește secțiuni expandabile pentru opțiuni avansate.
- Stările de loading, waiting, paused, cancelled, failed și completed trebuie să fie clare.
- Erorile trebuie să explice ce poate face utilizatorul (ex. selectează o transcriere sau instalează un LLM).
- Comenzile trebuie să fie accesibile tastaturii și să aibă AutomationProperties.
- Nu folosi doar culoarea pentru diferențierea provenienței.

## 7. Teste UI și ViewModel

- setările implicite sunt corecte;
- `includeExercises=false` rămâne false la serializare;
- selectarea și deselectarea surselor produce request corect;
- job state se actualizează corect la poll/restart;
- cancel/resume nu dublează apelurile;
- editarea și salvarea păstrează documentul;
- regenerarea capitolului păstrează celelalte modificări;
- exportul folosește ultima versiune editată;
- warnings de snapshot stale sunt vizibile.

## 8. Livrabil

Creează `reports/ai-studio/AS-07_WINUI_AI_STUDIO.md` cu ecranele implementate, capturi, flow-ul testat și orice limitare. Nu raporta fluxul end-to-end ca trecut fără a rula pe aplicația Windows pornită.
