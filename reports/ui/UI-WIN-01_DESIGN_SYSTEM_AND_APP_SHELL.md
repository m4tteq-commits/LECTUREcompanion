# UI-WIN-01 — Design System și App Shell

**Checkpoint pentru revizie vizuală.** Prima iterație acoperă shell-ul, dashboardul și resursele reutilizabile. Validarea vizuală pe matricea completă rămâne deschisă.

## Audit înainte de modificare

Worktree-ul oficial conținea modificări AS-10 la bootstrap și AI Studio. Verificarea agenților a arătat un singur agent activ, iar aceste fișiere au fost păstrate. Auditul a inventariat toate cele zece pagini WinUI, două controale reutilizabile, shell-ul și resursele Application. Stilurile comune existente pentru carduri, butoane și titluri rămân disponibile paginilor vechi.

| Zone | Observație |
|---|---|
| Panou, Materii, Bibliotecă | Panoul avea cinci carduri într-un rând fix. Materiile au zone de scroll separate. Biblioteca avea deja căutare proprie, reutilizată în shell. |
| Detalii lecție, Studiu, AI local | Zone dense cu grile, controale și scroll imbricat. Sunt candidați pentru reproiectare individuală. |
| Sincronizare, Setări, Asistent | Folosesc carduri și secțiuni cu densități diferite, fără stări adaptive declarate. |
| AI Studio | Capturile istorice arată navigarea cu etapele Creare, Generare, Editor și PDF, cu mult spațiu vertical între comenzile editorului și formular. Stilurile noi permit o viitoare structură cu suprafețe comune pentru surse, indicatori de progres real și citări. Editorul, configurarea, avertismentele, validarea și exportul păstrează implementarea existentă. |

Referințe vizuale **anterioare redesignului** folosite în audit. [AS-07 editor](../ai-studio/evidence/AS-07/03-editor.jpg) · [AS-08 la 150%](../ai-studio/evidence/AS-08/ui-editor-150.jpg) · [AS-08 maximizat](../ai-studio/evidence/AS-08/ui-maximizat.jpg)

## Implementare

- Dictionary de resurse cu teme Dark, Light și High Contrast. Fundal grafit-albastru, suprafețe cu trepte discrete, accent rece, perimetre și text secundar semantic. Dimensiunile, paddingul, raza, Segoe UI Variable, titlurile și stilurile reutilizabile pentru butoane, TextBox, ComboBox, ToggleSwitch și empty states sunt centralizate.
- Shell WinUI cu navigare adaptivă Auto, panou lateral colapsabil, antet contextual și acces la căutarea reală din Bibliotecă. Tema pornește Dark și se poate comuta în sesiune. Scurtăturile existente rămân conectate la ecranele lor. Tranzițiile de navigare respectă setarea Windows pentru animații.
- Dashboardul folosește aceleași comenzi și date din ViewModel. Include import audio, sincronizare, lecturi recente, materii, stocare, starea AI local și avertismente. Indicatorii provin din stările existente. Datele au trecut într-o singură suprafață de metrici. Layout-ul se schimbă la 860 DIP disponibili zonei de conținut. La lățime mică, activitatea și materiile se așază vertical.
- InfoBar, ProgressRing, dialogurile și template-urile controalelor native WinUI continuă să gestioneze stările. Suprafețele sunt opace în această etapă. Mica/Acrylic și persistența temei rămân în afara primei implementări.

### Fișiere

- [Workspace.xaml](../../windows/src/LectureCompanion.App/Styles/Workspace.xaml) și [App.xaml](../../windows/src/LectureCompanion.App/App.xaml)
- [MainWindow.xaml](../../windows/src/LectureCompanion.App/MainWindow.xaml) și [MainWindow.xaml.cs](../../windows/src/LectureCompanion.App/MainWindow.xaml.cs)
- [DashboardPage.xaml](../../windows/src/LectureCompanion.App/Pages/DashboardPage.xaml) și [DashboardPage.xaml.cs](../../windows/src/LectureCompanion.App/Pages/DashboardPage.xaml.cs)

## Verificare

- Build WinUI Debug fără restore. Comandă: `dotnet build windows/src/LectureCompanion.App/LectureCompanion.App.csproj --no-restore -c Debug --nologo`. Build-ul final a avut exit 0, cu 0 erori și 199 avertismente.
- `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-restore -c Debug --filter 'FullyQualifiedName~StudyGuideContractTests|FullyQualifiedName~LibraryServiceTests'` a trecut 42 de teste. Verificarea statică a DashboardPage a găsit exact aceleași nume de binding și aceiași handleri de click. `git diff --check` a trecut pentru fișierele urmărite ale UI.
- Build-ul real a creat o fereastră „Lecture Companion” pe un profil temporar și offline, cu workerul dezactivat. Computer Use a atribuit handle-ul build-ului din worktree instalării Windows vechi și a refuzat legarea ferestrei atât inițial, cât și după reselectare. Capturile noi și interacțiunile nu au putut fi verificate. Capturile istorice de mai sus sunt referințe de audit.
- 1366 × 768, 1920 × 1080 și redimensionarea liberă la 100%, 125%, 150% și 200% rămân de verificat vizual. Pragurile XAML sunt măsurate în DIP și inspectate din sursă. High Contrast, ordinea de focus, utilizarea exclusiv la tastatură, comutarea efectivă Dark/Light și comportamentul Reduce Motion necesită verificare interactivă.
