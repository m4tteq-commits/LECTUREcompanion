using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;
using Microsoft.Data.Sqlite;
using UglyToad.PdfPig;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class Phase6PdfTests : IDisposable
{
    private readonly List<string> _tempRoots = [];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pdf_export_contains_diacritics_toc_sources_and_optional_transcript(bool longLesson)
    {
        var root = NewTempRoot();
        using var paths = new TestPaths();
        paths.EnsureDirectories();
        var dbPath = Path.Combine(root, "library.db");
        await using (var db = LectureCompanionDbContext.Create(dbPath))
        {
            await DatabaseInitializer.InitializeAsync(db);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            db.Courses.Add(new CourseEntity
            {
                Id = "course-1",
                Title = "Structuri de date",
                Code = "SD",
                Professor = "Prof. Test",
                ColorArgb = unchecked((long)0xFF2F6F62),
                CreatedAt = now,
                UpdatedAt = now,
                Rev = 1,
            });
            db.Lectures.Add(new LectureEntity
            {
                Id = "lecture-1",
                CourseId = "course-1",
                Title = "Arbori binari și parcurgeri",
                RecordedAt = now,
                DurationMs = 3_725_000,
                State = LectureState.Ready,
                CreatedAt = now,
                UpdatedAt = now,
                Rev = 1,
            });
            await db.SaveChangesAsync();
        }

        var factory = TestDbContextFactory.For(dbPath);
        var transcripts = new TranscriptService(factory);
        await transcripts.CreatePendingTranscriptAsync(
            "lecture-1", "job-t", "whisper-small", "ro", "manual", "sha", null);
        await transcripts.ImportTranscriptionAsync("lecture-1", "job-t", new AiTranscriptionResult(
            "ro", "manual", "whisper-small", "sha", 3_725_000,
            [
                new AiTranscriptSegment("seg-1", 0, 0, 20_000, "Un arbore binar are cel mult doi copii: stâng și drept.", 0.95f, false, "ro"),
                new AiTranscriptSegment("seg-2", 1, 20_000, 45_000, "Parcurgerea în ordine vizitează subarborele stâng, apoi rădăcina, apoi dreapta.", 0.93f, false, "ro"),
                new AiTranscriptSegment("seg-3", 2, 45_000, 70_000, "Înălțimea este numărul de muchii de la rădăcină la cea mai adâncă frunză.", 0.9f, false, "ro"),
            ],
            [new AiTranscriptChunk(0, 0, 70_000, "completed", 100, null)],
            10, 500, 60, "CPU", 100, null, null));

        var lessonGenerationId = await transcripts.CreatePendingLessonAsync(
            "lecture-1", (await transcripts.GetLatestTranscriptAsync("lecture-1"))!.Transcript.Id,
            "job-l", "qwen2.5-3b", "balanced", "study_guide");
        var heightChapter = "Înălțimea se măsoară în muchii, de la rădăcină la cea mai adâncă frunză.";
        if (longLesson)
        {
            var paragraphs = Enumerable.Range(1, 200).Select(index => $"Exemplul {index}. {heightChapter}");
            heightChapter += "\n" + string.Join("\n", paragraphs) +
                "\n| Mărime | Unitate |\n| --- | --- |\n| Înălțime | muchii |\nUltimul exemplu verificat.";
        }
        var lesson = new AiLessonDocument(
            "Arbori binari și parcurgeri",
            ["Arborele binar este o structură ierarhică cu cel mult doi copii pe nod."],
            ["Să definești arborele binar.", "Să aplici parcurgerea în ordine."],
            [
                new AiLessonChapter(
                    "Definiție și parcurgeri",
                    0,
                    45_000,
                    "## Definiție\nUn arbore binar are cel mult doi copii: stâng și drept.\n\n## Parcurgerea în ordine\nSe vizitează stânga, rădăcina, dreapta.",
                    ["seg-1", "seg-2"]),
                new AiLessonChapter(
                    "Înălțimea arborelui",
                    45_000,
                    70_000,
                    heightChapter,
                    ["seg-3"]),
            ],
            [
                new AiSourcedText("Un arbore binar are cel mult doi copii.", ["seg-1"], "course"),
                new AiSourcedText("Parcurgerea în ordine vizitează stânga, rădăcina, dreapta.", ["seg-2"], "course"),
            ],
            [
                new AiDefinition("Arbore binar", "Structură ierarhică în care fiecare nod are cel mult doi copii.", ["seg-1"]),
            ],
            [
                new AiFormula("h = max(h_stâng, h_drept) + 1", ["h (muchii)", "h_stâng", "h_drept"], ["seg-3"]),
            ],
            [
                new AiSourcedText("Un nod cu doi copii are gradul 2.", ["seg-1"], "course"),
            ],
            [
                new AiSourcedText("Înălțimea poate fi calculată recursiv.", [], "ai"),
            ],
            ["Ce se întâmplă dacă un nod are un singur copil?"],
            ["Arborele binar limitează gradul fiecărui nod la doi."],
            ["Înălțimea se numără în muchii, nu în noduri."],
            [new AiGlossaryEntry("Frunză", "Nod fără copii.")],
            [new AiUncertainItem("A doua formulă se aude neclar.", "Ecou peste explicația profesorului.")]);
        await transcripts.ImportLessonAsync("lecture-1", "job-l", new AiLessonResult(
            "qwen2.5-3b", "lesson-v1", "balanced", "study_guide", "CPU",
            10, 1000, 1000, 100, 300, 8.5, 100, null, 1, 0, lesson, []));

        await transcripts.CreatePendingTranscriptAsync(
            "lecture-1", "job-t-new", "whisper-turbo", "ro", "manual", "new", null);
        await transcripts.ImportTranscriptionAsync("lecture-1", "job-t-new", new AiTranscriptionResult(
            "ro", "manual", "whisper-turbo", "new", 3_725_000,
            [new AiTranscriptSegment("new-segment", 0, 60_000, 75_000, "Pasajul din transcrierea ulterioară.", 0.9f, false, "ro")],
            [], 10, 500, 60, "CPU", 100, null, null));
        Assert.Equal("job-t-new", (await transcripts.GetLatestTranscriptAsync("lecture-1"))!.Transcript.JobId);

        var study = new StudyService(factory);
        await study.CreatePendingStudyGenerationAsync(
            "lecture-1", lessonGenerationId, "job-s", AiStudyKinds.Quiz, "qwen2.5-3b", "all", "mixed", 2);
        await study.ImportStudyResultAsync("lecture-1", "job-s", new AiStudyResult(
            "qwen2.5-3b", AiStudyKinds.Quiz, "study-v1", "CPU", 10, 100, 100, 100, 8, 100, null,
            [],
            [
                new AiStudyQuizQuestion(
                    "multiple_choice",
                    "Care este definiția arborelui binar?",
                    ["O structură cu cel mult doi copii pe nod.", "O listă simplu înlănțuită.", "Un graf complet."],
                    "O structură cu cel mult doi copii pe nod.",
                    [],
                    "Definiția este preluată din curs.",
                    ["seg-1"],
                    2,
                    AiStudyOrigins.Course),
                new AiStudyQuizQuestion(
                    "true_false",
                    "Parcurgerea în ordine vizitează rădăcina prima.",
                    ["Adevărat", "Fals"],
                    "Fals",
                    [],
                    "Parcurgerea în ordine vizitează stânga, rădăcina, apoi dreapta.",
                    ["seg-2"],
                    2,
                    AiStudyOrigins.Course),
            ],
            []));

        var media = new MediaLibrary(paths, new MemorySettingsService());
        var library = new LibraryService(factory, media);
        var pdf = new PdfExportService(factory, library, transcripts, study);
        var evidencePath = longLesson ? null : Environment.GetEnvironmentVariable("LC_PHASE6_OUT");
        var output = evidencePath ?? Path.Combine(root, "lectie.pdf");
        var options = new PdfExportOptions(
            Template: PdfTemplates.StudyGuide,
            IncludeTranscript: true,
            IncludeQuiz: true);
        var result = await pdf.ExportAsync("lecture-1", options, output);

        Assert.True(File.Exists(output));
        Assert.True(result.SizeBytes > 10_000);
        Assert.True(result.PageCount >= 5);
        Assert.True(result.Verified);
        Assert.Matches("^[0-9a-f]{64}$", result.Sha256);

        using var pdfDocument = PdfDocument.Open(output);
        var text = string.Concat(pdfDocument.GetPages().Select(p => p.Text));
        if (evidencePath is not null)
        {
            File.WriteAllText(evidencePath + ".txt", text);
        }
        Assert.Contains("Cuprins", text);
        Assert.Contains("Rezumat", text);
        Assert.Contains("Definiții", text);
        Assert.DoesNotContain("chapter-0", text);
        Assert.DoesNotContain("keyPoints", text);
        Assert.Contains("Arbori binari", text);
        Assert.Contains("ă", text);
        Assert.Contains("â", text);
        Assert.Contains("ș", text);
        Assert.Contains("ț", text);
        Assert.Contains("Definiție", text);
        Assert.Contains("Transcriere integrală", text);
        Assert.Contains("Parcurgerea în ordine", text);
        Assert.Contains("h = max", text);
        Assert.Contains("Quiz de verificare", text);
        Assert.Contains("Glosar", text);
        Assert.Contains("Frunză", text);
        Assert.Contains("Pasaje de verificat", text);
        Assert.Contains("Ecou peste explicația profesorului.", text);
        Assert.Contains("Vezi în transcriere", text);
        Assert.Contains("00:20", text);
        Assert.DoesNotContain("Pasajul din transcrierea ulterioară", text);
        Assert.DoesNotContain("\uFFFD", text);
        if (longLesson)
        {
            Assert.True(result.PageCount > 5);
            Assert.Contains("Exemplul 200.", text);
            Assert.Contains("Mărime", text);
            Assert.Contains("Ultimul exemplu verificat", text);
        }

        var history = await pdf.GetHistoryAsync("lecture-1");
        Assert.Single(history);
        Assert.Equal(result.Sha256, history[0].Sha256);
    }

    private string NewTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "lc-phase6-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _tempRoots.Add(root);
        return root;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var root in _tempRoots)
        {
            try
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
            catch (IOException)
            {
                // Best-effort cleanup.
            }
        }
    }
}
