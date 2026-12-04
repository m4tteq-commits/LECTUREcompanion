using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public sealed record StudyFlashcardInfo(
    StudyFlashcardEntity Card,
    IReadOnlyList<string> SourceSegmentIds,
    IReadOnlyList<long> SourceTimestamps)
{
    public bool HasSource => SourceTimestamps.Count > 0;
    public bool IsNew => Card.ReviewCount == 0;
}

public sealed record StudyQuizQuestionInfo(
    StudyQuizQuestionEntity Question,
    IReadOnlyList<string> Options,
    IReadOnlyList<string> AcceptedAnswers,
    IReadOnlyList<string> SourceSegmentIds,
    IReadOnlyList<long> SourceTimestamps)
{
    public bool HasSource => SourceTimestamps.Count > 0;
}

public sealed record StudyQuizInfo(
    StudyQuizEntity Quiz,
    IReadOnlyList<StudyQuizQuestionInfo> Questions,
    StudyQuizAttemptEntity? LastAttempt);

public sealed record StudyQuizAttemptInfo(
    StudyQuizAttemptEntity Attempt,
    IReadOnlyList<StudyQuizAnswerEntity> Answers);

public sealed record StudyProgressInfo(
    int FlashcardTotal,
    int DueCount,
    int NewCount,
    int DifficultCount,
    int MasteredCount,
    int ReviewCount,
    int CorrectReviewCount,
    int QuizCount,
    int AttemptCount,
    double AverageScorePercent,
    double FlashcardAccuracyPercent);

public sealed record StudyMaterialsInfo(
    string LectureId,
    IReadOnlyList<StudyFlashcardInfo> Flashcards,
    IReadOnlyList<StudyQuizInfo> Quizzes,
    StudyProgressInfo Progress,
    AiStudyGenerationEntity? LatestFlashcardGeneration,
    AiStudyGenerationEntity? LatestQuizGeneration);

public sealed record StudyImportResult(
    string GenerationId,
    string? QuizId,
    int ItemCount);

public interface IStudyService
{
    Task<StudyMaterialsInfo> GetMaterialsAsync(string lectureId, CancellationToken ct = default);
    Task<IReadOnlyList<StudyFlashcardInfo>> GetFlashcardsAsync(
        string lectureId,
        bool includeArchived = false,
        CancellationToken ct = default);
    Task<StudyFlashcardInfo?> GetFlashcardAsync(string id, CancellationToken ct = default);
    Task<string> CreateFlashcardAsync(
        string lectureId,
        string? lessonGenerationId,
        string question,
        string answer,
        string category,
        int difficulty,
        IReadOnlyList<string> sourceSegmentIds,
        string origin = AiStudyOrigins.Course,
        CancellationToken ct = default);
    Task UpdateFlashcardAsync(
        string id,
        string question,
        string answer,
        string category,
        int difficulty,
        IReadOnlyList<string> sourceSegmentIds,
        CancellationToken ct = default);
    Task DeleteFlashcardAsync(string id, CancellationToken ct = default);
    Task SetFlashcardDifficultAsync(string id, bool difficult, CancellationToken ct = default);
    Task<StudyFlashcardInfo> ReviewFlashcardAsync(string id, string rating, CancellationToken ct = default);
    Task<IReadOnlyList<StudyFlashcardInfo>> GetDueFlashcardsAsync(
        string lectureId,
        int limit = 50,
        CancellationToken ct = default);

    Task<string> CreatePendingStudyGenerationAsync(
        string lectureId,
        string lessonGenerationId,
        string jobId,
        string kind,
        string modelId,
        string? focus,
        string? difficulty,
        int count,
        CancellationToken ct = default);
    Task<AiStudyGenerationEntity?> GetStudyGenerationAsync(string jobId, CancellationToken ct = default);
    Task<AiStudyGenerationEntity?> GetLatestStudyGenerationAsync(
        string lectureId,
        string kind,
        CancellationToken ct = default);
    Task<StudyImportResult> ImportStudyResultAsync(
        string lectureId,
        string jobId,
        AiStudyResult result,
        CancellationToken ct = default);
    Task MarkStudyFailedAsync(string jobId, string error, CancellationToken ct = default);

    Task<IReadOnlyList<StudyQuizInfo>> GetQuizzesAsync(string lectureId, CancellationToken ct = default);
    Task<StudyQuizInfo?> GetQuizAsync(string quizId, CancellationToken ct = default);
    Task DeleteQuizAsync(string quizId, CancellationToken ct = default);
    Task<StudyQuizAttemptInfo> StartAttemptAsync(string quizId, CancellationToken ct = default);
    Task<StudyQuizAttemptInfo> SubmitAttemptAsync(
        string attemptId,
        IReadOnlyDictionary<string, string> answers,
        CancellationToken ct = default);
    Task<IReadOnlyList<StudyQuizAttemptInfo>> GetAttemptsAsync(
        string quizId,
        CancellationToken ct = default);
    Task<StudyProgressInfo> GetProgressAsync(
        string? lectureId = null,
        string? courseId = null,
        CancellationToken ct = default);
}

/// <summary>
/// Study materials live in the same SQLite database as the library. Nothing is
/// duplicated from the lesson: cards/questions store their source segment ids
/// and are joined to the current transcript for timestamps. Quiz grading is
/// local and deterministic; no answer leaves the device.
/// </summary>
public sealed class StudyService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    Func<long>? clock = null) : IStudyService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public async Task<StudyMaterialsInfo> GetMaterialsAsync(string lectureId, CancellationToken ct = default)
    {
        var flashcards = await GetFlashcardsAsync(lectureId, includeArchived: false, ct);
        var quizzes = await GetQuizzesAsync(lectureId, ct);
        var progress = await GetProgressAsync(lectureId, null, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        var flashGeneration = await LatestGenerationAsync(db, lectureId, AiStudyKinds.Flashcards, ct);
        var quizGeneration = await LatestGenerationAsync(db, lectureId, AiStudyKinds.Quiz, ct);
        return new StudyMaterialsInfo(lectureId, flashcards, quizzes, progress, flashGeneration, quizGeneration);
    }

    public async Task<IReadOnlyList<StudyFlashcardInfo>> GetFlashcardsAsync(
        string lectureId,
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var cards = await db.StudyFlashcards.AsNoTracking()
            .Where(c => c.LectureId == lectureId && (includeArchived || !c.IsArchived))
            .OrderByDescending(c => c.IsDifficult)
            .ThenBy(c => c.DueAt)
            .ThenBy(c => c.CreatedAt)
            .ToListAsync(ct);
        var timestamps = await LoadTimestampMapAsync(db, lectureId, ct);
        return cards.Select(c => ToFlashcardInfo(c, timestamps)).ToArray();
    }

    public async Task<StudyFlashcardInfo?> GetFlashcardAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var card = await db.StudyFlashcards.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (card is null)
        {
            return null;
        }

        var timestamps = await LoadTimestampMapAsync(db, card.LectureId, ct);
        return ToFlashcardInfo(card, timestamps);
    }

    public async Task<string> CreateFlashcardAsync(
        string lectureId,
        string? lessonGenerationId,
        string question,
        string answer,
        string category,
        int difficulty,
        IReadOnlyList<string> sourceSegmentIds,
        string origin = AiStudyOrigins.Course,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await RequireLectureAsync(db, lectureId, ct);
        var now = _clock();
        var card = new StudyFlashcardEntity
        {
            Id = UuidV7.NewId(now),
            LectureId = lectureId,
            LessonGenerationId = lessonGenerationId,
            Question = RequireText(question, "Întrebarea"),
            Answer = RequireText(answer, "Răspunsul"),
            Category = NormalizeCategory(category),
            Difficulty = Math.Clamp(difficulty, 1, 5),
            SourceSegmentIdsJson = JsonSerializer.Serialize(sourceSegmentIds ?? [], JsonOptions),
            Origin = sourceSegmentIds is { Count: > 0 } ? origin : AiStudyOrigins.Verify,
            DueAt = now,
            EaseFactor = 2.5,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.StudyFlashcards.Add(card);
        await db.SaveChangesAsync(ct);
        return card.Id;
    }

    public async Task UpdateFlashcardAsync(
        string id,
        string question,
        string answer,
        string category,
        int difficulty,
        IReadOnlyList<string> sourceSegmentIds,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var card = await db.StudyFlashcards.FirstOrDefaultAsync(c => c.Id == id, ct)
                   ?? throw new InvalidOperationException("Cardul nu există.");
        card.Question = RequireText(question, "Întrebarea");
        card.Answer = RequireText(answer, "Răspunsul");
        card.Category = NormalizeCategory(category);
        card.Difficulty = Math.Clamp(difficulty, 1, 5);
        card.SourceSegmentIdsJson = JsonSerializer.Serialize(sourceSegmentIds ?? [], JsonOptions);
        if (sourceSegmentIds is not { Count: > 0 } && card.Origin == AiStudyOrigins.Course)
        {
            card.Origin = AiStudyOrigins.Verify;
        }

        card.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteFlashcardAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var card = await db.StudyFlashcards.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (card is not null)
        {
            db.StudyFlashcards.Remove(card);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task SetFlashcardDifficultAsync(string id, bool difficult, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var card = await db.StudyFlashcards.FirstOrDefaultAsync(c => c.Id == id, ct)
                   ?? throw new InvalidOperationException("Cardul nu există.");
        card.IsDifficult = difficult;
        card.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task<StudyFlashcardInfo> ReviewFlashcardAsync(
        string id,
        string rating,
        CancellationToken ct = default)
    {
        var normalized = NormalizeRating(rating);
        await using var db = await factory.CreateDbContextAsync(ct);
        var card = await db.StudyFlashcards.FirstOrDefaultAsync(c => c.Id == id, ct)
                   ?? throw new InvalidOperationException("Cardul nu există.");
        var now = _clock();
        var previousInterval = card.IntervalDays;
        var ease = card.EaseFactor <= 0 ? 2.5 : card.EaseFactor;
        double interval;
        var correct = normalized != "again";

        switch (normalized)
        {
            case "again":
                interval = 10.0 / (24 * 60);
                ease = Math.Max(1.3, ease - 0.2);
                card.RepetitionCount = 0;
                card.LapseCount++;
                break;
            case "hard":
                interval = Math.Max(1, previousInterval * 1.2);
                ease = Math.Max(1.3, ease - 0.15);
                card.RepetitionCount++;
                break;
            case "easy":
                interval = card.RepetitionCount switch
                {
                    0 => 2,
                    1 => 5,
                    _ => Math.Max(2, previousInterval * ease * 1.3),
                };
                ease = Math.Min(3.0, ease + 0.15);
                card.RepetitionCount++;
                break;
            default:
                interval = card.RepetitionCount switch
                {
                    0 => 1,
                    1 => 3,
                    _ => Math.Max(1, previousInterval * ease),
                };
                card.RepetitionCount++;
                break;
        }

        interval = Math.Clamp(interval, 10.0 / (24 * 60), 365);
        card.IntervalDays = Math.Round(interval, 4);
        card.EaseFactor = Math.Round(ease, 2);
        card.DueAt = now + (long)(interval * 24 * 60 * 60 * 1000);
        card.LastReviewedAt = now;
        card.ReviewCount++;
        if (correct)
        {
            card.CorrectCount++;
        }

        card.UpdatedAt = now;
        db.StudyFlashcardReviews.Add(new StudyFlashcardReviewEntity
        {
            Id = UuidV7.NewId(now),
            FlashcardId = card.Id,
            Rating = normalized,
            WasCorrect = correct,
            ReviewedAt = now,
            PreviousIntervalDays = previousInterval,
            NewIntervalDays = card.IntervalDays,
            EaseFactor = card.EaseFactor,
            DueAt = card.DueAt,
        });
        await db.SaveChangesAsync(ct);

        var timestamps = await LoadTimestampMapAsync(db, card.LectureId, ct);
        return ToFlashcardInfo(card, timestamps);
    }

    public async Task<IReadOnlyList<StudyFlashcardInfo>> GetDueFlashcardsAsync(
        string lectureId,
        int limit = 50,
        CancellationToken ct = default)
    {
        var now = _clock();
        await using var db = await factory.CreateDbContextAsync(ct);
        var cards = await db.StudyFlashcards.AsNoTracking()
            .Where(c => c.LectureId == lectureId && !c.IsArchived && (c.ReviewCount == 0 || c.DueAt <= now))
            .OrderByDescending(c => c.IsDifficult)
            .ThenBy(c => c.DueAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);
        var timestamps = await LoadTimestampMapAsync(db, lectureId, ct);
        return cards.Select(c => ToFlashcardInfo(c, timestamps)).ToArray();
    }

    public async Task<string> CreatePendingStudyGenerationAsync(
        string lectureId,
        string lessonGenerationId,
        string jobId,
        string kind,
        string modelId,
        string? focus,
        string? difficulty,
        int count,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var existing = await db.AiStudyGenerations.FirstOrDefaultAsync(g => g.JobId == jobId, ct);
        if (existing is not null)
        {
            return existing.Id;
        }

        var now = _clock();
        var generation = new AiStudyGenerationEntity
        {
            Id = UuidV7.NewId(now),
            LectureId = lectureId,
            LessonGenerationId = lessonGenerationId,
            JobId = jobId,
            Kind = kind,
            ModelId = modelId,
            Status = AiStudyGenerationEntity.StateProcessing,
            Focus = focus,
            Difficulty = difficulty,
            RequestedCount = count,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.AiStudyGenerations.Add(generation);
        await db.SaveChangesAsync(ct);
        return generation.Id;
    }

    public async Task<AiStudyGenerationEntity?> GetStudyGenerationAsync(
        string jobId,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.AiStudyGenerations.AsNoTracking().FirstOrDefaultAsync(g => g.JobId == jobId, ct);
    }

    public async Task<AiStudyGenerationEntity?> GetLatestStudyGenerationAsync(
        string lectureId,
        string kind,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await LatestGenerationAsync(db, lectureId, kind, ct);
    }

    public async Task<StudyImportResult> ImportStudyResultAsync(
        string lectureId,
        string jobId,
        AiStudyResult result,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = _clock();
        var generation = await db.AiStudyGenerations.FirstOrDefaultAsync(g => g.JobId == jobId, ct);
        if (generation is null)
        {
            var lesson = await db.AiLessonGenerations.AsNoTracking()
                .Where(g => g.LectureId == lectureId && g.Status == AiLessonGenerationEntity.StateCompleted)
                .OrderByDescending(g => g.CreatedAt)
                .FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Nu există o lecție AI finalizată pentru această transcriere.");
            generation = new AiStudyGenerationEntity
            {
                Id = UuidV7.NewId(now),
                LectureId = lectureId,
                LessonGenerationId = lesson.Id,
                JobId = jobId,
                Kind = result.Kind,
                ModelId = result.ModelId,
                Status = AiStudyGenerationEntity.StateProcessing,
                RequestedCount = 0,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.AiStudyGenerations.Add(generation);
        }

        if (generation.Status == AiStudyGenerationEntity.StateCompleted)
        {
            await transaction.CommitAsync(ct);
            var quizId = await db.StudyQuizzes.AsNoTracking()
                .Where(q => q.StudyGenerationId == generation.Id)
                .Select(q => q.Id)
                .FirstOrDefaultAsync(ct);
            return new StudyImportResult(generation.Id, quizId, generation.ProducedCount);
        }

        // Idempotent retry: remove only the material produced by this job.
        var oldCards = await db.StudyFlashcards.Where(c => c.StudyGenerationId == generation.Id).ToListAsync(ct);
        if (oldCards.Count > 0)
        {
            db.StudyFlashcards.RemoveRange(oldCards);
        }

        var oldQuizzes = await db.StudyQuizzes.Where(q => q.StudyGenerationId == generation.Id).ToListAsync(ct);
        if (oldQuizzes.Count > 0)
        {
            db.StudyQuizzes.RemoveRange(oldQuizzes);
        }

        string? createdQuizId = null;
        if (result.Kind == AiStudyKinds.Flashcards)
        {
            foreach (var card in result.Flashcards)
            {
                db.StudyFlashcards.Add(new StudyFlashcardEntity
                {
                    Id = UuidV7.NewId(now),
                    LectureId = lectureId,
                    LessonGenerationId = generation.LessonGenerationId,
                    StudyGenerationId = generation.Id,
                    Question = card.Question,
                    Answer = card.Answer,
                    Category = NormalizeCategory(card.Category),
                    Difficulty = Math.Clamp(card.Difficulty, 1, 5),
                    SourceSegmentIdsJson = JsonSerializer.Serialize(card.SourceSegmentIds ?? [], JsonOptions),
                    Origin = card.Origin,
                    DueAt = now,
                    EaseFactor = 2.5,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }

            generation.ProducedCount = result.Flashcards.Count;
        }
        else
        {
            var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lectureId, ct);
            var quiz = new StudyQuizEntity
            {
                Id = UuidV7.NewId(now),
                LectureId = lectureId,
                LessonGenerationId = generation.LessonGenerationId,
                StudyGenerationId = generation.Id,
                Title = $"Quiz · {lecture?.Title ?? "Lecție"}",
                Category = string.IsNullOrWhiteSpace(generation.Focus) ? "general" : generation.Focus!,
                Source = "ai",
                QuestionCount = result.Questions.Count,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.StudyQuizzes.Add(quiz);
            var order = 0;
            foreach (var question in result.Questions)
            {
                db.StudyQuizQuestions.Add(new StudyQuizQuestionEntity
                {
                    Id = UuidV7.NewId(now),
                    QuizId = quiz.Id,
                    SortOrder = order++,
                    Kind = question.Kind,
                    Prompt = question.Prompt,
                    OptionsJson = question.Options.Count == 0 ? null : JsonSerializer.Serialize(question.Options, JsonOptions),
                    CorrectAnswer = question.CorrectAnswer,
                    AcceptedAnswersJson = question.AcceptedAnswers.Count == 0
                        ? null
                        : JsonSerializer.Serialize(question.AcceptedAnswers, JsonOptions),
                    Explanation = question.Explanation,
                    SourceSegmentIdsJson = JsonSerializer.Serialize(question.SourceSegmentIds ?? [], JsonOptions),
                    Difficulty = Math.Clamp(question.Difficulty, 1, 5),
                    Points = 1,
                    Origin = question.Origin,
                });
            }

            createdQuizId = quiz.Id;
            generation.ProducedCount = result.Questions.Count;
        }

        generation.Status = AiStudyGenerationEntity.StateCompleted;
        generation.Error = result.Warnings.Count > 0 ? string.Join(" · ", result.Warnings.Take(5)) : null;
        generation.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new StudyImportResult(generation.Id, createdQuizId, generation.ProducedCount);
    }

    public async Task MarkStudyFailedAsync(string jobId, string error, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var generation = await db.AiStudyGenerations.FirstOrDefaultAsync(g => g.JobId == jobId, ct);
        if (generation is null || generation.Status == AiStudyGenerationEntity.StateCompleted)
        {
            return;
        }

        generation.Status = AiStudyGenerationEntity.StateFailed;
        generation.Error = error;
        generation.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<StudyQuizInfo>> GetQuizzesAsync(
        string lectureId,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var quizzes = await db.StudyQuizzes.AsNoTracking()
            .Where(q => q.LectureId == lectureId)
            .OrderByDescending(q => q.CreatedAt)
            .ToListAsync(ct);
        var timestamps = await LoadTimestampMapAsync(db, lectureId, ct);
        var result = new List<StudyQuizInfo>();
        foreach (var quiz in quizzes)
        {
            result.Add(await BuildQuizInfoAsync(db, quiz, timestamps, ct));
        }

        return result;
    }

    public async Task<StudyQuizInfo?> GetQuizAsync(string quizId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var quiz = await db.StudyQuizzes.AsNoTracking().FirstOrDefaultAsync(q => q.Id == quizId, ct);
        if (quiz is null)
        {
            return null;
        }

        var timestamps = await LoadTimestampMapAsync(db, quiz.LectureId, ct);
        return await BuildQuizInfoAsync(db, quiz, timestamps, ct);
    }

    public async Task DeleteQuizAsync(string quizId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var quiz = await db.StudyQuizzes.FirstOrDefaultAsync(q => q.Id == quizId, ct);
        if (quiz is not null)
        {
            db.StudyQuizzes.Remove(quiz);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<StudyQuizAttemptInfo> StartAttemptAsync(string quizId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var quiz = await db.StudyQuizzes.AsNoTracking().FirstOrDefaultAsync(q => q.Id == quizId, ct)
                   ?? throw new InvalidOperationException("Quizul nu există.");
        var questions = await db.StudyQuizQuestions.AsNoTracking()
            .Where(q => q.QuizId == quizId)
            .ToListAsync(ct);
        if (questions.Count == 0)
        {
            throw new InvalidOperationException("Quizul nu are întrebări.");
        }

        var now = _clock();
        var attempt = new StudyQuizAttemptEntity
        {
            Id = UuidV7.NewId(now),
            QuizId = quizId,
            LectureId = quiz.LectureId,
            StartedAt = now,
            MaxScore = questions.Sum(q => q.Points),
            QuestionCount = questions.Count,
            CreatedAt = now,
        };
        db.StudyQuizAttempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        return new StudyQuizAttemptInfo(attempt, []);
    }

    public async Task<StudyQuizAttemptInfo> SubmitAttemptAsync(
        string attemptId,
        IReadOnlyDictionary<string, string> answers,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var attempt = await db.StudyQuizAttempts.FirstOrDefaultAsync(a => a.Id == attemptId, ct)
                      ?? throw new InvalidOperationException("Încercarea nu există.");
        if (attempt.CompletedAt is not null)
        {
            var existing = await db.StudyQuizAnswers.AsNoTracking()
                .Where(a => a.AttemptId == attemptId)
                .ToListAsync(ct);
            return new StudyQuizAttemptInfo(attempt, existing);
        }

        var questions = await db.StudyQuizQuestions.AsNoTracking()
            .Where(q => q.QuizId == attempt.QuizId)
            .OrderBy(q => q.SortOrder)
            .ToListAsync(ct);
        var now = _clock();
        var correct = 0;
        var score = 0.0;
        foreach (var question in questions)
        {
            answers.TryGetValue(question.Id, out var answerText);
            answerText ??= string.Empty;
            var accepted = DeserializeList(question.AcceptedAnswersJson);
            var result = question.Kind switch
            {
                "multiple_choice" => MatchExact(answerText, question.CorrectAnswer),
                "true_false" => MatchExact(answerText, question.CorrectAnswer),
                _ => AnswerMatcher.Match(answerText, question.CorrectAnswer, accepted),
            };
            var awarded = result.IsCorrect
                ? question.Points
                : result.IsPartial
                    ? Math.Round(question.Points * 0.5, 2)
                    : 0;
            if (result.IsCorrect)
            {
                correct++;
            }

            score += awarded;
            db.StudyQuizAnswers.Add(new StudyQuizAnswerEntity
            {
                Id = UuidV7.NewId(now),
                AttemptId = attemptId,
                QuestionId = question.Id,
                AnswerText = answerText.Trim(),
                IsCorrect = result.IsCorrect,
                AwardedPoints = awarded,
                Feedback = result.Feedback,
                CreatedAt = now,
            });
        }

        attempt.CompletedAt = now;
        attempt.Score = Math.Round(score, 2);
        attempt.MaxScore = questions.Sum(q => q.Points);
        attempt.CorrectCount = correct;
        attempt.QuestionCount = questions.Count;
        await db.SaveChangesAsync(ct);
        var saved = await db.StudyQuizAnswers.AsNoTracking()
            .Where(a => a.AttemptId == attemptId)
            .ToListAsync(ct);
        return new StudyQuizAttemptInfo(attempt, saved);
    }

    public async Task<IReadOnlyList<StudyQuizAttemptInfo>> GetAttemptsAsync(
        string quizId,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var attempts = await db.StudyQuizAttempts.AsNoTracking()
            .Where(a => a.QuizId == quizId)
            .OrderByDescending(a => a.StartedAt)
            .Take(50)
            .ToListAsync(ct);
        var result = new List<StudyQuizAttemptInfo>();
        foreach (var attempt in attempts)
        {
            var answers = await db.StudyQuizAnswers.AsNoTracking()
                .Where(a => a.AttemptId == attempt.Id)
                .ToListAsync(ct);
            result.Add(new StudyQuizAttemptInfo(attempt, answers));
        }

        return result;
    }

    public async Task<StudyProgressInfo> GetProgressAsync(
        string? lectureId = null,
        string? courseId = null,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lectureIds = await ResolveLectureIdsAsync(db, lectureId, courseId, ct);
        if (lectureIds.Count == 0)
        {
            return new StudyProgressInfo(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        }

        var now = _clock();
        var cards = await db.StudyFlashcards.AsNoTracking()
            .Where(c => lectureIds.Contains(c.LectureId) && !c.IsArchived)
            .ToListAsync(ct);
        var reviews = await db.StudyFlashcardReviews.AsNoTracking()
            .Where(r => cards.Select(c => c.Id).Contains(r.FlashcardId))
            .ToListAsync(ct);
        var quizIds = await db.StudyQuizzes.AsNoTracking()
            .Where(q => lectureIds.Contains(q.LectureId))
            .Select(q => q.Id)
            .ToListAsync(ct);
        var attempts = await db.StudyQuizAttempts.AsNoTracking()
            .Where(a => quizIds.Contains(a.QuizId))
            .ToListAsync(ct);

        var due = cards.Count(c => c.ReviewCount == 0 || c.DueAt <= now);
        var newCount = cards.Count(c => c.ReviewCount == 0);
        var difficult = cards.Count(c => c.IsDifficult);
        var mastered = cards.Count(c => c.IntervalDays >= 21 && c.RepetitionCount >= 3);
        var reviewCount = reviews.Count;
        var correctReviews = reviews.Count(r => r.WasCorrect);
        var average = attempts.Count == 0
            ? 0
            : Math.Round(attempts.Average(a => a.MaxScore <= 0 ? 0 : a.Score / a.MaxScore * 100), 1);
        var accuracy = reviewCount == 0 ? 0 : Math.Round(correctReviews * 100.0 / reviewCount, 1);

        return new StudyProgressInfo(
            cards.Count,
            due,
            newCount,
            difficult,
            mastered,
            reviewCount,
            correctReviews,
            quizIds.Count,
            attempts.Count,
            average,
            accuracy);
    }

    private static async Task<StudyQuizInfo> BuildQuizInfoAsync(
        LectureCompanionDbContext db,
        StudyQuizEntity quiz,
        IReadOnlyDictionary<string, long> timestamps,
        CancellationToken ct)
    {
        var questions = await db.StudyQuizQuestions.AsNoTracking()
            .Where(q => q.QuizId == quiz.Id)
            .OrderBy(q => q.SortOrder)
            .ToListAsync(ct);
        var lastAttempt = await db.StudyQuizAttempts.AsNoTracking()
            .Where(a => a.QuizId == quiz.Id)
            .OrderByDescending(a => a.StartedAt)
            .FirstOrDefaultAsync(ct);
        var infos = questions.Select(q =>
        {
            var ids = DeserializeList(q.SourceSegmentIdsJson);
            return new StudyQuizQuestionInfo(
                q,
                DeserializeList(q.OptionsJson),
                DeserializeList(q.AcceptedAnswersJson),
                ids,
                ids.Where(timestamps.ContainsKey).Select(id => timestamps[id]).ToArray());
        }).ToArray();
        return new StudyQuizInfo(quiz, infos, lastAttempt);
    }

    private static StudyFlashcardInfo ToFlashcardInfo(
        StudyFlashcardEntity card,
        IReadOnlyDictionary<string, long> timestamps)
    {
        var ids = DeserializeList(card.SourceSegmentIdsJson);
        return new StudyFlashcardInfo(
            card,
            ids,
            ids.Where(timestamps.ContainsKey).Select(id => timestamps[id]).ToArray());
    }

    private static async Task<Dictionary<string, long>> LoadTimestampMapAsync(
        LectureCompanionDbContext db,
        string lectureId,
        CancellationToken ct)
    {
        var transcriptId = await db.AiTranscripts.AsNoTracking()
            .Where(t => t.LectureId == lectureId)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => t.Id)
            .FirstOrDefaultAsync(ct);
        if (transcriptId is null)
        {
            return [];
        }

        return await db.AiTranscriptSegments.AsNoTracking()
            .Where(s => s.TranscriptId == transcriptId)
            .ToDictionaryAsync(s => s.Id, s => s.StartMs, ct);
    }

    private static async Task<List<string>> ResolveLectureIdsAsync(
        LectureCompanionDbContext db,
        string? lectureId,
        string? courseId,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(lectureId))
        {
            return [lectureId!];
        }

        var query = db.Lectures.AsNoTracking().Where(l => l.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(courseId))
        {
            query = query.Where(l => l.CourseId == courseId);
        }

        return await query.Select(l => l.Id).ToListAsync(ct);
    }

    private static async Task<AiStudyGenerationEntity?> LatestGenerationAsync(
        LectureCompanionDbContext db,
        string lectureId,
        string kind,
        CancellationToken ct) =>
        await db.AiStudyGenerations.AsNoTracking()
            .Where(g => g.LectureId == lectureId && g.Kind == kind)
            .OrderByDescending(g => g.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private static async Task RequireLectureAsync(
        LectureCompanionDbContext db,
        string lectureId,
        CancellationToken ct)
    {
        if (!await db.Lectures.AnyAsync(l => l.Id == lectureId && l.DeletedAt == null, ct))
        {
            throw new InvalidOperationException("Lecția nu există.");
        }
    }

    private static AnswerMatcher.MatchResult MatchExact(string? answer, string? correct)
    {
        var normalizedAnswer = AnswerMatcher.Normalize(answer);
        var normalizedCorrect = AnswerMatcher.Normalize(correct);
        return normalizedAnswer.Length > 0 && normalizedAnswer == normalizedCorrect
            ? new AnswerMatcher.MatchResult(true, false, 1, "Răspuns corect.")
            : new AnswerMatcher.MatchResult(false, false, 0, "Răspuns greșit.");
    }

    private static List<string> DeserializeList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string NormalizeRating(string rating) => rating.Trim().ToLowerInvariant() switch
    {
        "again" or "nu_stiu" or "nu știu" => "again",
        "hard" or "greu" => "hard",
        "easy" or "ușor" or "usor" => "easy",
        _ => "good",
    };

    private static string NormalizeCategory(string? category)
    {
        var value = (category ?? string.Empty).Trim().ToLowerInvariant();
        return value switch
        {
            "definition" or "definiție" or "definitie" => "definition",
            "concept" or "concepte" => "concept",
            "formula" or "formulă" => "formula",
            "example" or "exemplu" => "example",
            "application" or "aplicație" or "aplicatie" => "application",
            _ => "other",
        };
    }

    private static string RequireText(string? value, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new ArgumentException($"{field} nu poate fi gol.");
        }

        return trimmed;
    }
}
