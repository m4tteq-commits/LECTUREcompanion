# UI-WIN-01-V — Verificare interactivă și acceptare vizuală

**Verdict · BLOCKED pentru acceptarea completă.** Shell-ul, temele și corecția de maximizare au dovezi interactive pe build-ul QA. Matricea cerută de rezoluții și scalări a rămas parțial executată. UI-WIN-02 rămâne în așteptare.

## Identitate și izolare

Sursa QA provine din worktree-ul `codex/ai-studio-recovery`, cu modificările locale deja existente și corecția de dashboard de mai jos. Copiile de sursă, outputul și profilul se află într-un director QA separat. Identitatea manifestului și numele assembly/executabilului au fost schimbate exclusiv în copia QA, la fel ca titlul ferestrei. `LC_WINDOWS_PROFILE` indică profilul separat, setat offline, iar `LC_ENABLE_AI_HOST_WORKER=0`. Instalarea Windows 0.8.1 are același SHA-256 constatat înaintea acestei probe.

| Identitate verificată după restartul final | Valoare |
|---|---|
| Proces | PID 16636 la momentul verificării; PID 15412 înainte de restart |
| Titlu | Lecture Companion · UI-WIN-01 QA |
| Executabil | `C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/qa/windows/src/LectureCompanion.App/bin/Debug/net10.0-windows10.0.26100.0/win-x64/LectureCompanion.UiWin01Qa.exe` |
| SHA-256 EXE | `2B76BE8EB717D2ED0FC9803735F9B48282DCA73A07EE6249447CA2600E2BB09D` |
| SHA-256 DLL aplicație | `37E2C251259CB6200B2162BC8B6FF518EF58C570E62AA8FC6F75E9D66A0807BB` |
| SHA-256 XBF Panou | `4259D619FCB0A30C298B7B6BA7C9ADB7108F590BE112129B0D6065D38961DD6E` |
| Profil QA | `C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/profile` |

EXE-ul apphost are același hash în prima probă și în cea corectată. DLL-ul, PRI-ul și XBF-ul permit verificarea artefactelor care conțin efectiv modificarea; lansatorul le verifică împreună cu executabilul. Computer Use a returnat procesul QA prin calea executabilului și handle-ul observat; instalarea veche nu a fost capturată. [Identitate proces](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/qa-process.json) · [Manifest UI](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/qa-ui.json)

## Probe interactive

| Verificare | Rezultat |
|---|---|
| Navigare | PASS în prima copie QA. Panou, Bibliotecă, Materii, Studiu, Sincronizare, Asistent, AI Studio, AI local și Setări au fost deschise și titlul contextual s-a actualizat. |
| Sidebar | PASS. Extinderea și colapsarea au fost observate, inclusiv în copia corectată la fereastră maximizată. |
| Dark/Light | PASS pe Panou și AI Studio, inclusiv schimbarea suprafețelor, textelor și controalelor native ale formularului. Panoul corectat a fost verificat în ambele teme. |
| Restart | PASS. După închiderea sesiunii Light, același profil QA a revenit la Dark. Tema este proiectată să se aplice pe sesiune. |
| Tastatură și dialog | PASS pentru Ctrl+F cu focus în câmpul Bibliotecii. Importă audio a deschis dialogul nativ și Escape l-a anulat. Nu a fost selectat un fișier. Operatorul de testare nu a salvat imaginea dialogului care arăta directoarele personale. |
| Fereastră normală, maximizare și scroll | Prima probă maximizată a eșuat, cu tăierea părții drepte a panoului. După restrângerea lățimii conținutului la spațiul disponibil, proba PASS la maximizare și restaurare. Scroll-ul a ajuns la Sincronizare și AI local. Dimensiunea liberă suplimentară și ordinea completă Tab rămân deschise. |
| 1920 × 1080 la 125% | PASS pentru Panoul maximizat Dark și Light. Mod hardware citit din Win32_VideoController, 120 DPI din WindowMetrics. Captura prezintă zona efectivă a ferestrei, 1536 × 816 unități logice raportate de Computer Use. |
| Restul matricei | 1366 × 768 la toate cele patru scalări și 1920 × 1080 la 100%, 150% și 200% rămân neexecutate. Nu s-au schimbat rezoluția sau scalarea utilizatorului. High Contrast și Reduce Motion nu au fost reprobare interactiv. |

**Corecție aplicată.** Dashboardul își măsoară lățimea din zona disponibilă, lasă loc scrollbarului și aplică layout-ul Wide/Narrow la acea lățime. Captura inițială dovedește decuparea, iar retestarea corectată arată complet cele cinci metrici și ambele panouri. [Înainte](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/capturi/dashboard-maximized-settled.jpg) · [După, Dark](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/capturi/retest-1920x1080-dpi125-dark-max.jpg) · [După, Light](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/capturi/retest-1920x1080-dpi125-light-max.jpg) · [AI Studio Light](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/capturi/ai-studio-light.jpg) · [AI Studio Dark](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/capturi/ai-studio-dark.jpg) · [După restart](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/capturi/retest-restart-dark.jpg)

Fișiere sursă modificate în această etapă. [DashboardPage.xaml](../../windows/src/LectureCompanion.App/Pages/DashboardPage.xaml) · [DashboardPage.xaml.cs](../../windows/src/LectureCompanion.App/Pages/DashboardPage.xaml.cs)

## Analiza avertismentelor

Comanda comparabilă a fost `dotnet build <copie>/windows/src/LectureCompanion.App/LectureCompanion.App.csproj -c Debug --nologo`. Baseline-ul păstrează celelalte modificări locale și folosește din HEAD cele cinci fișiere UI de dinaintea redesignului. Copia inițială a omis `windows/Directory.Build.props`; build-urile folosite pentru comparație includ fișierul. Build-ul baseline, build-ul QA și retestarea au raportat fiecare **203 avertismente și 0 erori**. Compararea diagnosticelor unice, cu calea copiei normalizată, a rezultat **201 preexistente, 0 adăugate, 0 eliminate**. Logul original incremental cu 199 avea 197 diagnostice unice. Diferența de patru apare în build-ul complet în LocalAI și este prezentă și în baseline.

| Cod | Diagnostice unice în build-ul complet | Evaluare |
|---|---:|---|
| MVVMTK0045 | 195 | Compatibilitate WinRT/AOT pentru proprietăți MVVM generate. Nu este dovadă de regresie accesibilitate la runtime-ul testat. |
| CA1416 | 3 | Apeluri registry în detecția hardware LocalAI. Avertisment de portabilitate, prezent în baseline. |
| CS9124 | 2 | Parametru capturat și stocat în AssistantViewModel. Preexistent. |
| CS9113 | 1 | Parametru logger necitit în ChatGenerator. Preexistent. |

[Build baseline](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/baseline-build-final.log) · [Build final QA](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/qa-build-final.log) · [Lista integrală a diagnosticelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/diagnostics-qa.txt) · [Diferențe](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/diagnostics-diff.txt)

## Probe manuale rămase

[Scriptul de lansare verificat](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/retest/Lanseaza-QA.ps1) · [Ghidul manual și lista capturilor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/UI-WIN-01-V-20261219135615/GHID_MANUAL.md). Probele manuale rămase închid matricea de rezoluții/scalări, inclusiv redimensionarea liberă, High Contrast, Reduce Motion și navigarea completă la tastatură.
