using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class Phase6StudyTests : IDisposable
{
    private readonly List<string> _tempRoots = [];

    [Fact]
    public async Task Study_import_review_and_progress_work_on_the_library_database()
    {
        var (dbPath, factory) = await SeedLectureAsync();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var service = new StudyService(factory, () => now);

        await service.CreatePendingStudyGenerationAsync(
            "lecture-1", "lesson-1", "job-cards", AiStudyKinds.Flashcards,
            "qwen2.5-3b", "all", "mixed", 2);
        await service.ImportStudyResultAsync("lecture-1", "job-cards", new AiStudyResult(
            "qwen2.5-3b", AiStudyKinds.Flashcards, "study-v1", "CPU", 1, 2, 2, 10, 5, 1, null,
            [
                new AiStudyFlashcard("Ce este un arbore binar?", "O structură cu cel mult doi copii pe nod.",
                    "definition", 2, ["seg-1"], AiStudyOrigins.Course),
                new AiStudyFlashcard("Ce face parcurgerea în ordine?", "Vizitează stânga, rădăcina, dreapta.",
                    "concept", 3, ["seg-2"], AiStudyOrigins.Course),
            ],
            [],
            []));

        var materials = await service.GetMaterialsAsync("lecture-1");
        Assert.Equal(2, materials.Flashcards.Count);
        Assert.All(materials.Flashcards, card => Assert.True(card.HasSource));
        Assert.Equal(2, materials.Flashcards.Select(c => c.Card.Id).Distinct().Count());
        Assert.Equal(2, materials.Progress.FlashcardTotal);
        Assert.Equal(2, materials.Progress.NewCount);

        var first = materials.Flashcards.Single(c => c.Card.Question.StartsWith("Ce este"));
        await service.SetFlashcardDifficultAsync(first.Card.Id, true);
        await service.UpdateFlashcardAsync(
            first.Card.Id,
            "Ce este un arbore binar?",
            "Un arbore cu cel mult doi copii pe nod.",
            "definition",
            1,
            ["seg-1"]);
        var edited = await service.GetFlashcardAsync(first.Card.Id);
        Assert.True(edited!.Card.IsDifficult);
        Assert.Equal(1, edited.Card.Difficulty);
        Assert.Equal("Un arbore cu cel mult doi copii pe nod.", edited.Card.Answer);

        var again = await service.ReviewFlashcardAsync(first.Card.Id, "again");
        Assert.Equal(1, again.Card.ReviewCount);
        Assert.Equal(0, again.Card.CorrectCount);
        Assert.Equal(1, again.Card.LapseCount);
        Assert.True(again.Card.DueAt > now);
        Assert.True(again.Card.DueAt <= now + 11 * 60 * 1000);

        var good = await service.ReviewFlashcardAsync(first.Card.Id, "good");
        Assert.Equal(2, good.Card.ReviewCount);
        Assert.Equal(1, good.Card.CorrectCount);
        Assert.True(good.Card.DueAt > again.Card.DueAt);

        var progress = await service.GetProgressAsync("lecture-1");
        Assert.Equal(2, progress.ReviewCount);
        Assert.Equal(1, progress.CorrectReviewCount);
        Assert.Equal(50, progress.FlashcardAccuracyPercent);

        await service.ImportStudyResultAsync("lecture-1", "job-cards", new AiStudyResult(
            "qwen2.5-3b", AiStudyKinds.Flashcards, "study-v1", "CPU", 1, 2, 2, 10, 5, 1, null,
            [
                new AiStudyFlashcard("Ce este un arbore binar?", "O structură cu cel mult doi copii pe nod.",
                    "definition", 2, ["seg-1"], AiStudyOrigins.Course),
                new AiStudyFlashcard("Ce face parcurgerea în ordine?", "Vizitează stânga, rădăcina, dreapta.",
                    "concept", 3, ["seg-2"], AiStudyOrigins.Course),
            ],
            [],
            []));
        Assert.Equal(2, (await service.GetMaterialsAsync("lecture-1")).Flashcards.Count);

        await service.DeleteFlashcardAsync(first.Card.Id);
        Assert.Single(await service.GetFlashcardsAsync("lecture-1"));
    }

    [Fact]
    public async Task Quiz_scores_mcq_true_false_and_semantic_free_text_with_history()
    {
        var (_, factory) = await SeedLectureAsync();
        var service = new StudyService(factory);

        await service.CreatePendingStudyGenerationAsync(
            "lecture-1", "lesson-1", "job-quiz", AiStudyKinds.Quiz,
            "qwen2.5-3b", "all", "mixed", 3);
        await service.ImportStudyResultAsync("lecture-1", "job-quiz", new AiStudyResult(
            "qwen2.5-3b", AiStudyKinds.Quiz, "study-v1", "CPU", 1, 2, 2, 10, 5, 1, null,
            [],
            [
                new AiStudyQuizQuestion(
                    "multiple_choice",
                    "Care este definiția arborelui binar?",
                    ["O structură cu cel mult doi copii pe nod.", "O listă simplu înlănțuită.", "Un graf complet."],
                    "O structură cu cel mult doi copii pe nod.",
                    [],
                    "Definiția este preluată din curs.",
                    ["seg-1"], 2, AiStudyOrigins.Course),
                new AiStudyQuizQuestion(
                    "true_false",
                    "Parcurgerea în ordine vizitează rădăcina prima.",
                    ["Adevărat", "Fals"],
                    "Fals",
                    [],
                    "Parcurgerea în ordine vizitează stânga, rădăcina, apoi dreapta.",
                    ["seg-2"], 2, AiStudyOrigins.Course),
                new AiStudyQuizQuestion(
                    "free_text",
                    "În ce ordine se vizitează nodurile la parcurgerea în ordine?",
                    [],
                    "Parcurgerea în ordine vizitează stânga, rădăcina, apoi dreapta.",
                    ["Mai întâi stânga, apoi rădăcina, la final dreapta."],
                    "Ordinea este stânga, rădăcina, dreapta.",
                    ["seg-2"], 2, AiStudyOrigins.Course),
            ],
            []));

        var quiz = Assert.Single(await service.GetQuizzesAsync("lecture-1"));
        Assert.Equal(3, quiz.Questions.Count);
        Assert.All(quiz.Questions, q => Assert.True(q.HasSource));

        var attempt = await service.StartAttemptAsync(quiz.Quiz.Id);
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [quiz.Questions[0].Question.Id] = "O structură cu cel mult doi copii pe nod.",
            [quiz.Questions[1].Question.Id] = "Adevărat",
            [quiz.Questions[2].Question.Id] = "Mai întâi stânga, apoi rădăcina, la final dreapta.",
        };
        var submitted = await service.SubmitAttemptAsync(attempt.Attempt.Id, answers);
        Assert.Equal(2, submitted.Attempt.CorrectCount);
        Assert.Equal(2, submitted.Attempt.Score);
        Assert.Equal(3, submitted.Attempt.MaxScore);
        Assert.Equal(3, submitted.Answers.Count);

        var history = await service.GetAttemptsAsync(quiz.Quiz.Id);
        Assert.Single(history);
        Assert.NotNull(history[0].Attempt.CompletedAt);
        Assert.Contains(history[0].Answers, a => a.IsCorrect && a.QuestionId == quiz.Questions[2].Question.Id);

        var progress = await service.GetProgressAsync("lecture-1");
        Assert.Equal(1, progress.AttemptCount);
        Assert.Equal(66.7, progress.AverageScorePercent);

        await service.DeleteQuizAsync(quiz.Quiz.Id);
        Assert.Empty(await service.GetQuizzesAsync("lecture-1"));
    }

    [Fact]
    public void Free_text_matcher_accepts_key_term_paraphrases_and_rejects_unrelated_answers()
    {
        var paraphrase = AnswerMatcher.Match(
            "Stânga, rădăcina, dreapta",
            "Parcurgerea în ordine vizitează stânga, rădăcina, apoi dreapta.",
            []);
        Assert.True(paraphrase.IsCorrect);

        var different = AnswerMatcher.Match(
            "Mai întâi subarborele stâng, apoi rădăcina și la final dreapta.",
            "Parcurgerea în ordine vizitează stânga, rădăcina, apoi dreapta.",
            ["Mai întâi stânga, apoi rădăcina, la final dreapta."]);
        Assert.True(different.IsCorrect);

        var wrong = AnswerMatcher.Match(
            "Un graf complet cu muchii între toate nodurile.",
            "Parcurgerea în ordine vizitează stânga, rădăcina, apoi dreapta.",
            []);
        Assert.False(wrong.IsCorrect);
        Assert.False(wrong.IsPartial);
    }

    private async Task<(string Path, TestDbContextFactory Factory)> SeedLectureAsync()
    {
        var root = NewTempRoot();
        var dbPath = Path.Combine(root, "library.db");
        await using (var db = LectureCompanionDbContext.Create(dbPath))
        {
            await DatabaseInitializer.InitializeAsync(db);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            db.Lectures.Add(new LectureEntity
            {
                Id = "lecture-1",
                Title = "Arbori binari",
                RecordedAt = now,
                DurationMs = 60_000,
                State = LectureState.Ready,
                CreatedAt = now,
                UpdatedAt = now,
            });
            db.AiTranscripts.Add(new AiTranscriptEntity
            {
                Id = "transcript-1",
                LectureId = "lecture-1",
                JobId = "job-t",
                ModelId = "whisper-small",
                Language = "ro",
                LanguageMode = "manual",
                Status = AiTranscriptEntity.StateCompleted,
                SegmentCount = 2,
                CreatedAt = now,
                UpdatedAt = now,
            });
            db.AiTranscriptSegments.AddRange(
                new AiTranscriptSegmentEntity
                {
                    Id = "seg-1",
                    TranscriptId = "transcript-1",
                    SegmentIndex = 0,
                    StartMs = 0,
                    EndMs = 20_000,
                    TextRaw = "Un arbore binar are cel mult doi copii.",
                    CreatedAt = now,
                    UpdatedAt = now,
                },
                new AiTranscriptSegmentEntity
                {
                    Id = "seg-2",
                    TranscriptId = "transcript-1",
                    SegmentIndex = 1,
                    StartMs = 20_000,
                    EndMs = 40_000,
                    TextRaw = "Parcurgerea în ordine vizitează stânga, rădăcina, apoi dreapta.",
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            db.AiLessonGenerations.Add(new AiLessonGenerationEntity
            {
                Id = "lesson-1",
                LectureId = "lecture-1",
                TranscriptId = "transcript-1",
                JobId = "job-l",
                ModelId = "qwen2.5-3b",
                Level = "balanced",
                Style = "study_guide",
                PromptVersion = "lesson-v1",
                Status = AiLessonGenerationEntity.StateCompleted,
                DocumentJson = "{}",
                CreatedAt = now,
                UpdatedAt = now,
            });
            await db.SaveChangesAsync();
        }

        return (dbPath, TestDbContextFactory.For(dbPath));
    }

    private string NewTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "lc-phase6-study-" + Guid.NewGuid().ToString("N"));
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
