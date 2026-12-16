# AS-01 — Audit baseline și arhitectură existentă

## Prompt pentru agent

Execută un audit read-only al repository-ului actual. Nu implementa funcționalități și nu modifica fișiere. Scopul este să aflăm exact ce există în checkout-ul curent și ce trebuie extins pentru AI Studio.

## 1. Verifică repository-ul

Înregistrează:

- repository, branch, `git rev-parse HEAD`, data commit-ului și `git status --short`;
- dacă există modificări locale, nu le atinge și nu le include accidental în commit;
- versiunea .NET SDK, Windows App SDK, LLamaSharp/llama.cpp, QuestPDF, PdfPig și alte pachete relevante;
- structura soluției Windows și proiectele care dețin contractele, inferența, RAG-ul, persistența și PDF-ul.

## 2. Fișiere și implementări de inspectat

Confirmă existența și rolul actual pentru:

- `windows/src/LectureCompanion.Core/Domain/AiContracts.cs`
- `windows/src/LectureCompanion.LocalAI/Program.cs`
- `windows/src/LectureCompanion.LocalAI/Jobs/AiJobWorker.cs`
- `windows/src/LectureCompanion.LocalAI/Jobs/AiJobStore.cs`
- `windows/src/LectureCompanion.LocalAI/ModelScheduler.cs` sau locația reală
- `windows/src/LectureCompanion.LocalAI/Llm/LessonGenerator.cs`
- `windows/src/LectureCompanion.LocalAI/Llm/LessonPrompt.cs`
- `windows/src/LectureCompanion.LocalAI/Llm/JsonGrammar.cs`
- `windows/src/LectureCompanion.LocalAI/Llm/LlamaRunner.cs`
- `windows/src/LectureCompanion.Services/LocalAiWorkflow.cs`
- `windows/src/LectureCompanion.Services/LocalAiClient.cs`
- `windows/src/LectureCompanion.Services/RagIndexService.cs` sau implementarea reală
- `windows/src/LectureCompanion.Services/PdfExportService.cs`
- `windows/src/LectureCompanion.Services/PdfExportModels.cs`
- `windows/src/LectureCompanion.Services/PdfMarkdown.cs`
- entitățile EF, configurațiile JSON și migrațiile asociate lecțiilor AI și exporturilor PDF.

Caută și confirmă dacă există deja: extragere PDF/DOCX/PPTX, referințe la pagini, referințe la timestamp, indexare incrementală, editor de lecție, previzualizare PDF și mecanism de regenerare de secțiune.

## 3. Baseline de build și teste

Rulează comenzile echivalente cu:

```powershell
dotnet --info
dotnet build windows/LectureCompanion.slnx --nologo
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo
```

Dacă soluția sau căile diferă, adaptează la repository și notează comenzile reale. Dacă build-ul eșuează, separă clar eșecuri preexistente de cele cauzate de modificări (în această fază nu ar trebui să existe modificări).

Inspectează și testele PDF/LocalAI/RAG, fără să rulezi teste hardware care pot solicita date personale sau resurse excesive fără necesitate.

## 4. Decizii care trebuie clarificate

Raportează, cu dovezi din cod:

1. Care este modelul LLM instalat implicit și ce arhitecturi acceptă runtime-ul existent?
2. Ce parametri de context, GPU layers, CPU fallback și scheduler sunt efectiv implementați?
3. Ce funcții de JSON constrained decoding sunt deja suportate?
4. Ce format persistă `ai_lesson_generations` și cum se citesc lecțiile vechi?
5. Ce surse ajung în RAG și ce metadata are fiecare chunk?
6. Ce tipuri de referințe pot fi deschise din UI (timestamp, pagină, notiță)?
7. Ce blocuri poate randa în prezent PDF-ul și ce limitări are Markdown parser-ul?
8. Care este versiunea reală QuestPDF și care este situația licenței în proiect? Verifică `Directory.Packages.props`, proiectele, notice-urile și ADR-ul. Nu presupune că documentația este perfect sincronizată.
9. Ce ecran Windows este punctul corect de integrare AI Studio?
10. Ce teste și rapoarte pot fi reutilizate?

## 5. Livrabile

Creează `reports/ai-studio/AS-01_BASELINE_AUDIT.md` care conține:

- inventarul componentelor (existent / parțial / nou);
- diagrama fluxului actual;
- tabel de dependențe și versiuni reale;
- rezultatul build/test baseline;
- riscuri și contradicții din documentație;
- lista exactă de fișiere care vor fi extinse;
- recomandare de ordine pentru fazele următoare.

## 6. Criterii de acceptanță

- Nicio modificare de cod sau bază de date.
- Baseline build/test executat și înregistrat.
- Orice afirmație despre funcționalitatea existentă este susținută de fișier/clasă/test.
- Orice abatere de la commit-ul de referință este documentată.
- Agentul nu începe AS-02 înainte să predea auditul.
