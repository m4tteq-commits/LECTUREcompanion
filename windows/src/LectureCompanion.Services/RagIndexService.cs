using System.Data.Common;
using System.Text;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public sealed record RagQuery(
    string Text,
    string? LectureId = null,
    string? CourseId = null,
    IReadOnlyList<string>? SourceTypes = null,
    int Limit = 8,
    double MinScore = 0.0,
    bool RequireSemantic = false);

public sealed record RagHit(
    string ChunkId,
    string DocumentId,
    string SourceType,
    string SourceId,
    string? LectureId,
    string? CourseId,
    string Title,
    string? Section,
    long? StartMs,
    long? EndMs,
    int? Page,
    string Text,
    string Origin,
    double Score,
    double VectorScore,
    bool FtsMatch,
    IReadOnlyList<string> SourceSegmentIds);

public sealed record RagIndexStats(
    int Documents,
    int Chunks,
    long IndexBytes,
    long? LastIndexedAt);

public sealed record RagRebuildResult(
    int Documents,
    int Chunks,
    long ElapsedMs,
    IReadOnlyList<string> Warnings);

public interface IRagService
{
    Task<RagRebuildResult> RebuildAsync(CancellationToken ct = default);
    Task<int> IndexAllAsync(CancellationToken ct = default);
    Task<int> IndexLectureAsync(string lectureId, CancellationToken ct = default);
    Task<int> IndexNoteAsync(string noteId, CancellationToken ct = default);
    Task<int> IndexAttachmentAsync(string attachmentId, CancellationToken ct = default);
    Task<IReadOnlyList<RagHit>> SearchAsync(RagQuery query, CancellationToken ct = default);
    Task<RagIndexStats> GetStatsAsync(CancellationToken ct = default);
    Task DeleteSourceAsync(string sourceType, string sourceId, CancellationToken ct = default);
}

/// <summary>
/// Local hybrid index. Documents and chunks live in the same SQLite file as the
/// library; FTS5 is fused with a locally computed vector (Reciprocal Rank Fusion).
/// Every source is addressed by a deterministic id, so re-indexing is idempotent
/// and editing a lesson updates instead of duplicating its fragments.
/// </summary>
public sealed class RagIndexService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    DocumentTextExtractor extractor,
    Func<long>? clock = null,
    ILocalModelClient? localModels = null,
    ISettingsService? settings = null) : IRagService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HashedTextEmbedder _embedder = new();
    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    private readonly SemaphoreSlim _semanticGate = new(1, 1);

    public async Task<int> IndexSemanticAsync(CancellationToken ct = default)
    {
        var modelId = settings is null ? null : (await settings.LoadAsync(ct)).EmbeddingModelId;
        if (localModels is null || string.IsNullOrWhiteSpace(modelId))
        {
            throw new InvalidOperationException("Alege și salvează întâi un model de embeddings.");
        }

        await _semanticGate.WaitAsync(ct);
        try
        {
            await IndexAllAsync(ct);
            await using var db = await factory.CreateDbContextAsync(ct);
            var written = 0;
            while (true)
            {
                var batch = await db.RagChunks
                    .Where(c => c.SemanticModelId != modelId || c.SemanticEmbedding == null)
                    .OrderBy(c => c.Id)
                    .Take(16)
                    .ToListAsync(ct);
                if (batch.Count == 0)
                {
                    return written;
                }

                var vectors = (await localModels.EmbedAsync(new AiEmbeddingRequest(modelId,
                    batch.Select(c => LimitEmbeddingText(c.Text)).ToArray()), ct)).Vectors;
                if (vectors.Count != batch.Count || vectors.Any(vector => vector.Length != vectors[0].Length))
                {
                    throw new InvalidOperationException("Modelul a returnat un lot incomplet sau vectori incompatibili.");
                }

                for (var i = 0; i < batch.Count; i++)
                {
                    batch[i].SemanticEmbedding = HashedTextEmbedder.Serialize(vectors[i]);
                    batch[i].SemanticModelId = modelId;
                }
                await db.SaveChangesAsync(ct);
                written += batch.Count;
                db.ChangeTracker.Clear();
            }
        }
        finally
        {
            _semanticGate.Release();
        }
    }

    private static string LimitEmbeddingText(string text) => text.Length <= 6000 ? text : text[..6000];

    public async Task<RagRebuildResult> RebuildAsync(CancellationToken ct = default)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.RagChunks.ExecuteDeleteAsync(ct);
        await db.RagDocuments.ExecuteDeleteAsync(ct);
        var warnings = new List<string>();
        var chunks = await IndexAllCoreAsync(db, warnings, ct);
        started.Stop();
        var documents = await db.RagDocuments.CountAsync(ct);
        return new RagRebuildResult(documents, chunks, started.ElapsedMilliseconds, warnings);
    }

    public async Task<int> IndexAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await IndexAllCoreAsync(db, new List<string>(), ct);
    }

    private async Task<int> IndexAllCoreAsync(
        LectureCompanionDbContext db,
        List<string> warnings,
        CancellationToken ct)
    {
        var written = 0;
        var lectureIds = await db.Lectures.AsNoTracking()
            .Where(l => l.DeletedAt == null)
            .Select(l => l.Id)
            .ToListAsync(ct);
        foreach (var lectureId in lectureIds)
        {
            try
            {
                written += await IndexLectureCoreAsync(db, lectureId, warnings, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add($"Lecția {lectureId} nu a putut fi indexată: {ex.GetBaseException().Message}");
            }
        }

        // Notes and attachments are already covered by IndexLecture for their
        // lecture, but index any orphan rows too.
        var noteIds = await db.Notes.AsNoTracking()
            .Where(n => n.DeletedAt == null)
            .Select(n => n.Id)
            .ToListAsync(ct);
        foreach (var noteId in noteIds)
        {
            var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == noteId, ct);
            if (note is null)
            {
                continue;
            }

            var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(l => l.Id == note.LectureId, ct);
            written += await IndexNoteCoreAsync(db, note, lecture, ct);
        }

        var attachmentIds = await db.Attachments.AsNoTracking().Select(a => a.Id).ToListAsync(ct);
        foreach (var attachmentId in attachmentIds)
        {
            var attachment = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == attachmentId, ct);
            if (attachment is null)
            {
                continue;
            }

            var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(l => l.Id == attachment.LectureId, ct);
            written += await IndexAttachmentCoreAsync(db, attachment, lecture, ct);
        }

        return written;
    }

    public async Task<int> IndexLectureAsync(string lectureId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await IndexLectureCoreAsync(db, lectureId, new List<string>(), ct);
    }

    private async Task<int> IndexLectureCoreAsync(
        LectureCompanionDbContext db,
        string lectureId,
        List<string> warnings,
        CancellationToken ct)
    {
        var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lectureId, ct);
        if (lecture is null || lecture.DeletedAt is not null)
        {
            return 0;
        }

        var course = lecture.CourseId is null
            ? null
            : await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == lecture.CourseId, ct);
        var written = 0;

        var transcript = await db.AiTranscripts.AsNoTracking()
            .Where(t => t.LectureId == lectureId && t.Status == AiTranscriptEntity.StateCompleted)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (transcript is not null)
        {
            var segments = await db.AiTranscriptSegments.AsNoTracking()
                .Where(s => s.TranscriptId == transcript.Id)
                .OrderBy(s => s.SegmentIndex)
                .ToListAsync(ct);
            var drafts = BuildTranscriptChunks(segments);
            written += await UpsertAsync(
                db,
                new RagDocumentEntity
                {
                    Id = DocId(RagSourceTypes.Transcript, transcript.Id),
                    SourceType = RagSourceTypes.Transcript,
                    SourceId = transcript.Id,
                    LectureId = lecture.Id,
                    CourseId = lecture.CourseId,
                    Title = lecture.Title,
                    MetadataJson = JsonSerializer.Serialize(new { language = transcript.Language, model = transcript.ModelId }, JsonOptions),
                    CreatedAt = transcript.CreatedAt,
                    UpdatedAt = transcript.UpdatedAt,
                },
                drafts,
                ct);
        }

        var lesson = await db.AiLessonGenerations.AsNoTracking()
            .Where(g => g.LectureId == lectureId && g.Status == AiLessonGenerationEntity.StateCompleted)
            .OrderByDescending(g => g.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (lesson?.DocumentJson is { Length: > 0 } documentJson)
        {
            AiLessonDocument? document = null;
            try
            {
                document = JsonSerializer.Deserialize<AiLessonDocument>(documentJson, AiTranscriptJson.Options);
            }
            catch (JsonException ex)
            {
                warnings.Add($"Lecția {lectureId} are un document AI invalid: {ex.Message}");
            }

            if (document is not null)
            {
                written += await UpsertAsync(
                    db,
                    new RagDocumentEntity
                    {
                        Id = DocId(RagSourceTypes.Lesson, lesson.Id),
                        SourceType = RagSourceTypes.Lesson,
                        SourceId = lesson.Id,
                        LectureId = lecture.Id,
                        CourseId = lecture.CourseId,
                        Title = lecture.Title,
                        MetadataJson = JsonSerializer.Serialize(new { style = lesson.Style, level = lesson.Level }, JsonOptions),
                        CreatedAt = lesson.CreatedAt,
                        UpdatedAt = lesson.UpdatedAt,
                    },
                    BuildLessonChunks(document),
                    ct);
            }
        }

        var notes = await db.Notes.AsNoTracking()
            .Where(n => n.LectureId == lectureId && n.DeletedAt == null)
            .ToListAsync(ct);
        foreach (var note in notes)
        {
            written += await IndexNoteCoreAsync(db, note, lecture, ct);
        }

        var attachments = await db.Attachments.AsNoTracking()
            .Where(a => a.LectureId == lectureId)
            .ToListAsync(ct);
        foreach (var attachment in attachments)
        {
            written += await IndexAttachmentCoreAsync(db, attachment, lecture, ct);
        }

        written += await IndexStudyCoreAsync(db, lecture, ct);
        return written;
    }

    public async Task<int> IndexNoteAsync(string noteId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == noteId, ct);
        if (note is null || note.DeletedAt is not null)
        {
            return 0;
        }

        var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(l => l.Id == note.LectureId, ct);
        return await IndexNoteCoreAsync(db, note, lecture, ct);
    }

    private async Task<int> IndexNoteCoreAsync(
        LectureCompanionDbContext db,
        NoteEntity note,
        LectureEntity? lecture,
        CancellationToken ct)
    {
        if (note.DeletedAt is not null)
        {
            await DeleteSourceCoreAsync(db, RagSourceTypes.Note, note.Id, ct);
            return 0;
        }

        var drafts = new List<ChunkDraft>
        {
            new(
                note.Body,
                "Notiță",
                note.TimestampMs,
                note.TimestampMs,
                null,
                AiChatOrigins.Course,
                null),
        };
        return await UpsertAsync(
            db,
            new RagDocumentEntity
            {
                Id = DocId(RagSourceTypes.Note, note.Id),
                SourceType = RagSourceTypes.Note,
                SourceId = note.Id,
                LectureId = note.LectureId,
                CourseId = lecture?.CourseId,
                Title = lecture is null ? "Notiță" : $"Notiță · {lecture.Title}",
                MetadataJson = JsonSerializer.Serialize(new { kind = note.Kind }, JsonOptions),
                CreatedAt = note.CreatedAt,
                UpdatedAt = note.UpdatedAt,
            },
            drafts,
            ct);
    }

    public async Task<int> IndexAttachmentAsync(string attachmentId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var attachment = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == attachmentId, ct);
        if (attachment is null)
        {
            return 0;
        }

        var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(l => l.Id == attachment.LectureId, ct);
        return await IndexAttachmentCoreAsync(db, attachment, lecture, ct);
    }

    private async Task<int> IndexAttachmentCoreAsync(
        LectureCompanionDbContext db,
        AttachmentEntity attachment,
        LectureEntity? lecture,
        CancellationToken ct)
    {
        var sections = await extractor.ExtractAsync(attachment, ct);
        if (sections.Count == 0)
        {
            return 0;
        }

        var drafts = new List<ChunkDraft>();
        foreach (var section in sections)
        {
            foreach (var chunk in RagText.Chunk(section.Text))
            {
                drafts.Add(new ChunkDraft(
                    chunk,
                    section.Section,
                    null,
                    null,
                    section.Page,
                    AiChatOrigins.Course,
                    null));
            }
        }

        return await UpsertAsync(
            db,
            new RagDocumentEntity
            {
                Id = DocId(RagSourceTypes.Attachment, attachment.Id),
                SourceType = RagSourceTypes.Attachment,
                SourceId = attachment.Id,
                LectureId = attachment.LectureId,
                CourseId = lecture?.CourseId,
                Title = attachment.OriginalFilename,
                MetadataJson = JsonSerializer.Serialize(
                    new { mime = attachment.MimeType, size = attachment.SizeBytes, sha256 = attachment.Sha256 },
                    JsonOptions),
                CreatedAt = attachment.CreatedAt,
                UpdatedAt = attachment.UpdatedAt,
            },
            drafts,
            ct);
    }

    private async Task<int> IndexStudyCoreAsync(
        LectureCompanionDbContext db,
        LectureEntity lecture,
        CancellationToken ct)
    {
        var cards = await db.StudyFlashcards.AsNoTracking()
            .Where(c => c.LectureId == lecture.Id && !c.IsArchived)
            .ToListAsync(ct);
        var quizzes = await db.StudyQuizzes.AsNoTracking()
            .Where(q => q.LectureId == lecture.Id)
            .ToListAsync(ct);
        if (cards.Count == 0 && quizzes.Count == 0)
        {
            return 0;
        }

        var drafts = new List<ChunkDraft>();
        foreach (var card in cards)
        {
            drafts.Add(new ChunkDraft(
                $"Întrebare: {card.Question}\nRăspuns: {card.Answer}",
                "Flashcard",
                null,
                null,
                null,
                OriginOrDefault(card.Origin),
                DeserializeList(card.SourceSegmentIdsJson)));
        }

        foreach (var quiz in quizzes)
        {
            var questions = await db.StudyQuizQuestions.AsNoTracking()
                .Where(q => q.QuizId == quiz.Id)
                .OrderBy(q => q.SortOrder)
                .ToListAsync(ct);
            foreach (var question in questions)
            {
                var explanation = string.IsNullOrWhiteSpace(question.Explanation)
                    ? string.Empty
                    : $"\nExplicație: {question.Explanation}";
                drafts.Add(new ChunkDraft(
                    $"Întrebare: {question.Prompt}\nRăspuns: {question.CorrectAnswer}{explanation}",
                    quiz.Title,
                    null,
                    null,
                    null,
                    OriginOrDefault(question.Origin),
                    DeserializeList(question.SourceSegmentIdsJson)));
            }
        }

        return await UpsertAsync(
            db,
            new RagDocumentEntity
            {
                Id = DocId(RagSourceTypes.Study, lecture.Id),
                SourceType = RagSourceTypes.Study,
                SourceId = lecture.Id,
                LectureId = lecture.Id,
                CourseId = lecture.CourseId,
                Title = $"Materiale de studiu · {lecture.Title}",
                CreatedAt = lecture.CreatedAt,
                UpdatedAt = lecture.UpdatedAt,
            },
            drafts,
            ct);
    }

    private static string OriginOrDefault(string? origin) =>
        string.IsNullOrWhiteSpace(origin) ? AiChatOrigins.Course : origin;

    private static List<ChunkDraft> BuildTranscriptChunks(IReadOnlyList<AiTranscriptSegmentEntity> segments)
    {
        var drafts = new List<ChunkDraft>();
        var text = new StringBuilder();
        var ids = new List<string>();
        long? start = null;
        long? end = null;
        foreach (var segment in segments)
        {
            var value = string.IsNullOrWhiteSpace(segment.TextEdited) ? segment.TextRaw : segment.TextEdited!;
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (text.Length > 0 && text.Length + value.Length + 1 > 900)
            {
                drafts.Add(new ChunkDraft(
                    text.ToString().Trim(),
                    "Transcriere",
                    start,
                    end,
                    null,
                    AiChatOrigins.Course,
                    ids.ToList()));
                text.Clear();
                ids.Clear();
                start = null;
            }

            start ??= segment.StartMs;
            end = segment.EndMs;
            text.Append(value).Append(' ');
            ids.Add(segment.Id);
        }

        if (text.ToString().Trim() is { Length: > 0 } tail)
        {
            drafts.Add(new ChunkDraft(
                tail,
                "Transcriere",
                start,
                end,
                null,
                AiChatOrigins.Course,
                ids.ToList()));
        }

        return drafts;
    }

    private static List<ChunkDraft> BuildLessonChunks(AiLessonDocument document)
    {
        var drafts = new List<ChunkDraft>();
        void Add(string? text, string section, long? start, long? end, string? origin, IReadOnlyList<string>? refs)
        {
            var safeOrigin = OriginOrDefault(origin);
            foreach (var chunk in RagText.Chunk(text))
            {
                drafts.Add(new ChunkDraft(chunk, section, start, end, null, safeOrigin, refs));
            }
        }

        Add(string.Join("\n", document.ExecutiveSummary), "Rezumat", null, null, AiChatOrigins.Ai, null);
        Add(string.Join("\n", document.LearningObjectives), "Obiective de învățare", null, null, AiChatOrigins.Ai, null);
        foreach (var chapter in document.Chapters)
        {
            Add(chapter.ContentMd, chapter.Title, chapter.StartMs, chapter.EndMs, AiChatOrigins.Course, chapter.SourceSegmentIds);
        }

        foreach (var point in document.KeyPoints)
        {
            Add(point.Text, "Idei-cheie", null, null, point.Origin, point.SourceSegmentIds);
        }

        foreach (var definition in document.Definitions)
        {
            Add($"{definition.Term}: {definition.Definition}", "Definiții", null, null, AiChatOrigins.Course, definition.SourceSegmentIds);
        }

        foreach (var formula in document.Formulas)
        {
            var variables = formula.Variables.Count == 0 ? string.Empty : $" (variabile: {string.Join(", ", formula.Variables)})";
            Add($"{formula.Expression}{variables}", "Formule", null, null, AiChatOrigins.Course, formula.SourceSegmentIds);
        }

        foreach (var example in document.Examples)
        {
            Add(example.Text, "Exemple din curs", null, null, example.Origin, example.SourceSegmentIds);
        }

        foreach (var example in document.AiExamples)
        {
            Add(example.Text, "Explicație AI", null, null, AiChatOrigins.Ai, example.SourceSegmentIds);
        }

        Add(string.Join("\n", document.OpenQuestions), "Întrebări deschise", null, null, AiChatOrigins.Ai, null);
        Add(string.Join("\n", document.Conclusions), "Concluzii", null, null, AiChatOrigins.Ai, null);
        Add(string.Join("\n", document.ExamNotes), "Note de examen", null, null, AiChatOrigins.Ai, null);
        foreach (var entry in document.Glossary)
        {
            Add($"{entry.Term}: {entry.Definition}", "Glosar", null, null, AiChatOrigins.Course, null);
        }

        foreach (var uncertain in document.Uncertain)
        {
            Add($"{uncertain.Text} ({uncertain.Reason})", "De verificat", null, null, AiChatOrigins.Verify, null);
        }

        return drafts;
    }

    private async Task<int> UpsertAsync(
        LectureCompanionDbContext db,
        RagDocumentEntity document,
        IReadOnlyList<ChunkDraft> drafts,
        CancellationToken ct)
    {
        var unique = new List<ChunkDraft>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var draft in drafts)
        {
            var text = draft.Text.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            var key = RagText.Normalize(text);
            if (seen.Add(key))
            {
                unique.Add(draft with { Text = text });
            }
        }

        if (unique.Count == 0)
        {
            return 0;
        }

        var hash = RagText.StableHash(string.Join(
            "\u001f",
            unique.Select(d =>
                $"{RagText.Normalize(d.Text)}|{d.Section}|{d.StartMs}|{d.EndMs}|{d.Page}|{d.Origin}")));
        var existing = await db.RagDocuments.FirstOrDefaultAsync(d => d.Id == document.Id, ct);
        if (existing is not null &&
            string.Equals(existing.ContentHash, hash, StringComparison.Ordinal) &&
            await db.RagChunks.AnyAsync(c => c.DocumentId == document.Id, ct))
        {
            return 0;
        }

        var now = _clock();
        if (existing is null)
        {
            document.ContentHash = hash;
            document.CreatedAt = document.CreatedAt == 0 ? now : document.CreatedAt;
            document.UpdatedAt = now;
            db.RagDocuments.Add(document);
        }
        else
        {
            existing.SourceType = document.SourceType;
            existing.SourceId = document.SourceId;
            existing.LectureId = document.LectureId;
            existing.CourseId = document.CourseId;
            existing.Title = document.Title;
            existing.ContentHash = hash;
            existing.MetadataJson = document.MetadataJson;
            existing.UpdatedAt = now;
            await db.RagChunks.Where(c => c.DocumentId == document.Id).ExecuteDeleteAsync(ct);
        }

        var index = 0;
        foreach (var draft in unique)
        {
            var embedding = _embedder.Embed(draft.Text);
            db.RagChunks.Add(new RagChunkEntity
            {
                Id = UuidV7.NewId(now),
                DocumentId = document.Id,
                ChunkIndex = index++,
                Section = draft.Section,
                StartMs = draft.StartMs,
                EndMs = draft.EndMs,
                Page = draft.Page,
                Text = draft.Text,
                Origin = OriginOrDefault(draft.Origin),
                SourceSegmentIdsJson = draft.SourceSegmentIds is { Count: > 0 }
                    ? JsonSerializer.Serialize(draft.SourceSegmentIds, JsonOptions)
                    : null,
                Embedding = HashedTextEmbedder.Serialize(embedding),
                EmbeddingDim = embedding.Length,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync(ct);
        return unique.Count;
    }

    public Task<IReadOnlyList<RagHit>> SearchAsync(RagQuery query, CancellationToken ct = default) =>
        SearchCoreAsync(query, null, null, ct);

    internal Task<IReadOnlyList<RagHit>> SearchSelectedAsync(
        RagQuery query, IReadOnlyList<string> documentIds, Func<RagHit, bool> matchesSnapshot, CancellationToken ct) =>
        documentIds.Count == 0 ? Task.FromResult<IReadOnlyList<RagHit>>([]) :
            SearchCoreAsync(query, documentIds, matchesSnapshot, ct);

    internal static string StudyGuideDocumentId(string sourceType, string sourceId) => DocId(sourceType, sourceId);

    private async Task<IReadOnlyList<RagHit>> SearchCoreAsync(
        RagQuery query, IReadOnlyList<string>? documentIds, Func<RagHit, bool>? matchesSnapshot, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query.Text))
        {
            return [];
        }

        var limit = Math.Clamp(query.Limit, 1, 40);
        await using var db = await factory.CreateDbContextAsync(ct);
        var candidates = await LoadCandidatesAsync(db, query, documentIds, ct);
        string[]? eligibleChunks = null;
        if (matchesSnapshot is not null)
        {
            candidates = candidates.Where(candidate => matchesSnapshot(ToHit(candidate))).ToList();
            eligibleChunks = candidates.Select(candidate => candidate.ChunkId).ToArray();
        }
        if (candidates.Count == 0)
        {
            return [];
        }

        var ftsRanks = await QueryFtsRanksAsync(db, query, eligibleChunks, ct);
        var queryVector = _embedder.Embed(query.Text);
        var modelId = settings is null ? null : (await settings.LoadAsync(ct)).EmbeddingModelId;
        float[]? semanticQuery = null;
        if (localModels is not null && !string.IsNullOrWhiteSpace(modelId) &&
            candidates.Any(c => c.SemanticModelId == modelId && c.SemanticEmbedding is { Length: > 0 }))
        {
            try
            {
                var result = await localModels.EmbedAsync(new AiEmbeddingRequest(modelId, [LimitEmbeddingText(query.Text)]), ct);
                semanticQuery = result.Vectors.Single();
            }
            catch (Exception ex) when (!query.RequireSemantic && ex is not OperationCanceledException)
            {
                // The keyword index and the deterministic vectors still work offline.
            }
        }

        if (query.RequireSemantic && semanticQuery is null)
        {
            throw new InvalidOperationException("Indexează materialele cu modelul de embeddings selectat.");
        }

        double Similarity(Candidate candidate) =>
            semanticQuery is not null && candidate.SemanticModelId == modelId
                ? HashedTextEmbedder.Cosine(semanticQuery, HashedTextEmbedder.Deserialize(candidate.SemanticEmbedding))
                : query.RequireSemantic ? 0 : HashedTextEmbedder.Cosine(queryVector, candidate.Vector());

        var vectorScores = candidates
            .Select(c => (Candidate: c, Score: Similarity(c)))
            .Where(item => item.Score >= 0.10)
            .OrderByDescending(item => item.Score)
            .Take(200)
            .Select((item, index) => (item.Candidate.ChunkId, Rank: index + 1, item.Score))
            .ToDictionary(item => item.ChunkId, item => (item.Rank, item.Score), StringComparer.Ordinal);
        var ftsRankMap = ftsRanks
            .Select((id, index) => (id, Rank: index + 1))
            .ToDictionary(item => item.id, item => item.Rank, StringComparer.Ordinal);

        var normalizedQuery = RagText.Normalize(query.Text);
        var scored = new List<(Candidate Candidate, double Score)>();
        foreach (var candidate in candidates)
        {
            var score = 0.0;
            if (ftsRankMap.TryGetValue(candidate.ChunkId, out var ftsRank))
            {
                score += 1.0 / (60 + ftsRank);
            }

            if (vectorScores.TryGetValue(candidate.ChunkId, out var vector))
            {
                score += 1.0 / (60 + vector.Rank);
                // Keep the cosine as a tie-breaker so a single relevant chunk
                // outranks an equally ranked but weaker neighbour.
                score += vector.Score * 0.0001;
            }

            if (normalizedQuery.Length > 0 &&
                RagText.Normalize(candidate.Text).Contains(normalizedQuery, StringComparison.Ordinal))
            {
                score += 0.02;
            }

            if (score > 0)
            {
                scored.Add((candidate, score));
            }
        }

        return scored
            .Where(item => item.Score >= query.MinScore)
            .OrderByDescending(item => item.Score)
            .Take(limit)
            .Select(item => ToHit(item.Candidate, Math.Round(item.Score, 6),
                Math.Round(vectorScores.TryGetValue(item.Candidate.ChunkId, out var vector) ? vector.Score : 0, 6),
                ftsRankMap.ContainsKey(item.Candidate.ChunkId)))
            .ToList();
    }

    private static RagHit ToHit(Candidate candidate, double score = 0, double vectorScore = 0, bool ftsMatch = false) =>
        new(candidate.ChunkId, candidate.DocumentId, candidate.SourceType, candidate.SourceId,
            candidate.LectureId, candidate.CourseId, candidate.Title, candidate.Section, candidate.StartMs,
            candidate.EndMs, candidate.Page, candidate.Text, candidate.Origin, score, vectorScore, ftsMatch,
            DeserializeList(candidate.SourceSegmentIdsJson));

    private static async Task<List<Candidate>> LoadCandidatesAsync(
        LectureCompanionDbContext db,
        RagQuery query,
        IReadOnlyList<string>? documentIds,
        CancellationToken ct)
    {
        var chunks = db.RagChunks.AsNoTracking();
        var documents = db.RagDocuments.AsNoTracking();
        var joined = from chunk in chunks
                     join document in documents on chunk.DocumentId equals document.Id
                     select new { chunk, document };
        if (!string.IsNullOrWhiteSpace(query.LectureId))
        {
            joined = joined.Where(item => item.document.LectureId == query.LectureId);
        }

        if (!string.IsNullOrWhiteSpace(query.CourseId))
        {
            joined = joined.Where(item => item.document.CourseId == query.CourseId);
        }

        if (query.SourceTypes is { Count: > 0 })
        {
            joined = joined.Where(item => query.SourceTypes.Contains(item.document.SourceType));
        }

        if (documentIds is not null)
        {
            joined = joined.Where(item => documentIds.Contains(item.document.Id))
                .OrderBy(item => item.chunk.Id);
        }

        return await joined
            .Take(20000)
            .Select(item => new Candidate(
                item.chunk.Id,
                item.chunk.DocumentId,
                item.document.SourceType,
                item.document.SourceId,
                item.document.LectureId,
                item.document.CourseId,
                item.document.Title,
                item.chunk.Section,
                item.chunk.StartMs,
                item.chunk.EndMs,
                item.chunk.Page,
                item.chunk.Text,
                item.chunk.Origin,
                item.chunk.SourceSegmentIdsJson,
                item.chunk.Embedding,
                item.chunk.SemanticEmbedding,
                item.chunk.SemanticModelId))
            .ToListAsync(ct);
    }

    private static async Task<List<string>> QueryFtsRanksAsync(
        LectureCompanionDbContext db,
        RagQuery query,
        IReadOnlyList<string>? eligibleChunks,
        CancellationToken ct)
    {
        var fts = SearchText.BuildFtsQuery(query.Text);
        if (fts is null)
        {
            return [];
        }

        var sql = new StringBuilder(
            "SELECT f.chunk_id FROM rag_chunks_fts f " +
            "JOIN rag_chunks c ON c.id = f.chunk_id " +
            "JOIN rag_documents d ON d.id = c.document_id " +
            "WHERE rag_chunks_fts MATCH $q ");
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql.ToString();
        AddParameter(command, "$q", fts);
        if (!string.IsNullOrWhiteSpace(query.LectureId))
        {
            command.CommandText += "AND d.lecture_id = $lecture ";
            AddParameter(command, "$lecture", query.LectureId);
        }

        if (!string.IsNullOrWhiteSpace(query.CourseId))
        {
            command.CommandText += "AND d.course_id = $course ";
            AddParameter(command, "$course", query.CourseId);
        }

        if (query.SourceTypes is { Count: > 0 })
        {
            var placeholders = new List<string>();
            for (var i = 0; i < query.SourceTypes.Count; i++)
            {
                placeholders.Add($"$t{i}");
                AddParameter(command, $"$t{i}", query.SourceTypes[i]);
            }

            command.CommandText += $"AND d.source_type IN ({string.Join(", ", placeholders)}) ";
        }

        if (eligibleChunks is not null)
        {
            command.CommandText += "AND c.id IN (SELECT value FROM json_each($eligibleChunks)) ";
            AddParameter(command, "$eligibleChunks", JsonSerializer.Serialize(eligibleChunks));
        }

        command.CommandText += eligibleChunks is null
            ? "ORDER BY bm25(rag_chunks_fts) LIMIT 200"
            : "ORDER BY bm25(rag_chunks_fts), c.id LIMIT 200";
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var result = new List<string>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                result.Add(reader.GetString(0));
            }

            return result;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    public async Task<RagIndexStats> GetStatsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var documents = await db.RagDocuments.CountAsync(ct);
        var chunks = await db.RagChunks.CountAsync(ct);
        var last = await db.RagDocuments.MaxAsync(d => (long?)d.UpdatedAt, ct);
        long bytes = 0;
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText =
            "SELECT COALESCE(SUM(LENGTH(embedding) + COALESCE(LENGTH(semantic_embedding), 0) + LENGTH(text)), 0) FROM rag_chunks";
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var value = await command.ExecuteScalarAsync(ct);
            bytes = value is null or DBNull ? 0 : Convert.ToInt64(value);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        return new RagIndexStats(documents, chunks, bytes, last);
    }

    public async Task DeleteSourceAsync(string sourceType, string sourceId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await DeleteSourceCoreAsync(db, sourceType, sourceId, ct);
    }

    private static async Task DeleteSourceCoreAsync(
        LectureCompanionDbContext db,
        string sourceType,
        string sourceId,
        CancellationToken ct)
    {
        var id = DocId(sourceType, sourceId);
        await db.RagChunks.Where(c => c.DocumentId == id).ExecuteDeleteAsync(ct);
        await db.RagDocuments.Where(d => d.Id == id).ExecuteDeleteAsync(ct);
    }

    private static string DocId(string sourceType, string sourceId) => $"{sourceType}:{sourceId}";

    private static void AddParameter(DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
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

    private sealed record ChunkDraft(
        string Text,
        string? Section,
        long? StartMs,
        long? EndMs,
        int? Page,
        string Origin,
        IReadOnlyList<string>? SourceSegmentIds);

    private sealed record Candidate(
        string ChunkId,
        string DocumentId,
        string SourceType,
        string SourceId,
        string? LectureId,
        string? CourseId,
        string Title,
        string? Section,
        long? StartMs,
        long? EndMs,
        int? Page,
        string Text,
        string Origin,
        string? SourceSegmentIdsJson,
        byte[]? EmbeddingBytes,
        byte[]? SemanticEmbedding,
        string? SemanticModelId)
    {
        public float[] Vector() => HashedTextEmbedder.Deserialize(EmbeddingBytes);
    }
}
