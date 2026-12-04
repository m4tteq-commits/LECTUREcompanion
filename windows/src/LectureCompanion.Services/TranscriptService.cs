using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public sealed record TranscriptInfo(
    AiTranscriptEntity Transcript,
    IReadOnlyList<AiTranscriptSegmentEntity> Segments);

public sealed record LessonInfo(
    AiLessonGenerationEntity Generation,
    AiLessonDocument? Document);

public interface ITranscriptService
{
    Task<TranscriptInfo?> GetLatestTranscriptAsync(string lectureId, CancellationToken ct = default);
    Task<TranscriptInfo?> GetTranscriptAsync(string transcriptId, CancellationToken ct = default);
    Task<string> CreatePendingTranscriptAsync(
        string lectureId,
        string jobId,
        string modelId,
        string language,
        string languageMode,
        string? audioSha256,
        string? audioPath,
        CancellationToken ct = default);
    Task<AiTranscriptEntity?> ImportTranscriptionAsync(
        string lectureId,
        string jobId,
        AiTranscriptionResult result,
        CancellationToken ct = default);
    Task MarkTranscriptionFailedAsync(string jobId, string error, CancellationToken ct = default);
    Task UpdateSegmentTextAsync(string segmentId, string text, CancellationToken ct = default);
    Task<LessonInfo?> GetLatestLessonAsync(string lectureId, CancellationToken ct = default);
    Task<LessonInfo?> GetLessonAsync(string generationId, CancellationToken ct = default);
    Task<string> CreatePendingLessonAsync(
        string lectureId,
        string transcriptId,
        string jobId,
        string modelId,
        string level,
        string style,
        CancellationToken ct = default);
    Task<AiLessonGenerationEntity?> ImportLessonAsync(
        string lectureId,
        string jobId,
        AiLessonResult result,
        CancellationToken ct = default);
    Task MarkLessonFailedAsync(string jobId, string error, CancellationToken ct = default);
    Task ApplySectionAsync(string generationId, string sectionKey, string sectionJson, CancellationToken ct = default);
}

public sealed class TranscriptService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    Func<long>? clock = null) : ITranscriptService
{
    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public async Task<TranscriptInfo?> GetLatestTranscriptAsync(string lectureId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var transcript = await db.AiTranscripts.AsNoTracking()
            .Where(t => t.LectureId == lectureId)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync(ct);
        return transcript is null ? null : await LoadTranscriptAsync(db, transcript, ct);
    }

    public async Task<TranscriptInfo?> GetTranscriptAsync(string transcriptId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var transcript = await db.AiTranscripts.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == transcriptId, ct);
        return transcript is null ? null : await LoadTranscriptAsync(db, transcript, ct);
    }

    public async Task<string> CreatePendingTranscriptAsync(
        string lectureId,
        string jobId,
        string modelId,
        string language,
        string languageMode,
        string? audioSha256,
        string? audioPath,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var existing = await db.AiTranscripts.FirstOrDefaultAsync(t => t.JobId == jobId, ct);
        if (existing is not null)
        {
            return existing.Id;
        }

        var now = _clock();
        var entity = new AiTranscriptEntity
        {
            Id = UuidV7.NewId(),
            LectureId = lectureId,
            JobId = jobId,
            ModelId = modelId,
            Language = language,
            LanguageMode = languageMode,
            AudioSha256 = audioSha256,
            AudioPath = audioPath,
            Status = AiTranscriptEntity.StateProcessing,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.AiTranscripts.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<AiTranscriptEntity?> ImportTranscriptionAsync(
        string lectureId,
        string jobId,
        AiTranscriptionResult result,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = _clock();
        var transcript = await db.AiTranscripts.FirstOrDefaultAsync(t => t.JobId == jobId, ct);
        if (transcript is null)
        {
            transcript = new AiTranscriptEntity
            {
                Id = UuidV7.NewId(),
                LectureId = lectureId,
                JobId = jobId,
                ModelId = result.ModelId,
                Language = result.Language,
                LanguageMode = result.LanguageMode,
                AudioSha256 = result.AudioSha256,
                Status = AiTranscriptEntity.StateProcessing,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.AiTranscripts.Add(transcript);
        }

        if (transcript.Status == AiTranscriptEntity.StateCompleted)
        {
            await transaction.CommitAsync(ct);
            return transcript;
        }

        var oldSegments = await db.AiTranscriptSegments
            .Where(s => s.TranscriptId == transcript.Id)
            .ToListAsync(ct);
        if (oldSegments.Count > 0)
        {
            db.AiTranscriptSegments.RemoveRange(oldSegments);
        }

        var index = 0;
        foreach (var segment in result.Segments.OrderBy(s => s.StartMs))
        {
            db.AiTranscriptSegments.Add(new AiTranscriptSegmentEntity
            {
                Id = string.IsNullOrWhiteSpace(segment.Id) ? UuidV7.NewId() : segment.Id,
                TranscriptId = transcript.Id,
                SegmentIndex = index++,
                StartMs = segment.StartMs,
                EndMs = segment.EndMs,
                TextRaw = segment.Text,
                Confidence = segment.Confidence,
                Uncertain = segment.Uncertain,
                Language = segment.Language,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        transcript.Status = AiTranscriptEntity.StateCompleted;
        transcript.Language = result.Language;
        transcript.LanguageMode = result.LanguageMode;
        transcript.Runtime = result.Runtime;
        transcript.ProcessingMs = result.ProcessingMs;
        transcript.RealTimeFactor = result.RealTimeFactor;
        transcript.SegmentCount = result.Segments.Count;
        transcript.Error = result.Note;
        transcript.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return transcript;
    }

    public async Task MarkTranscriptionFailedAsync(string jobId, string error, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var transcript = await db.AiTranscripts.FirstOrDefaultAsync(t => t.JobId == jobId, ct);
        if (transcript is null || transcript.Status == AiTranscriptEntity.StateCompleted)
        {
            return;
        }

        transcript.Status = AiTranscriptEntity.StateFailed;
        transcript.Error = error;
        transcript.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateSegmentTextAsync(string segmentId, string text, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var segment = await db.AiTranscriptSegments.FirstOrDefaultAsync(s => s.Id == segmentId, ct)
                      ?? throw new InvalidOperationException("Segmentul nu există.");
        segment.TextEdited = string.IsNullOrWhiteSpace(text) || text == segment.TextRaw ? null : text.Trim();
        segment.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task<LessonInfo?> GetLatestLessonAsync(string lectureId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var generation = await db.AiLessonGenerations.AsNoTracking()
            .Where(g => g.LectureId == lectureId)
            .OrderByDescending(g => g.CreatedAt)
            .FirstOrDefaultAsync(ct);
        return generation is null ? null : ToLessonInfo(generation);
    }

    public async Task<LessonInfo?> GetLessonAsync(string generationId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var generation = await db.AiLessonGenerations.AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == generationId, ct);
        return generation is null ? null : ToLessonInfo(generation);
    }

    public async Task<string> CreatePendingLessonAsync(
        string lectureId,
        string transcriptId,
        string jobId,
        string modelId,
        string level,
        string style,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var existing = await db.AiLessonGenerations.FirstOrDefaultAsync(g => g.JobId == jobId, ct);
        if (existing is not null)
        {
            return existing.Id;
        }

        var now = _clock();
        var entity = new AiLessonGenerationEntity
        {
            Id = UuidV7.NewId(),
            LectureId = lectureId,
            TranscriptId = transcriptId,
            JobId = jobId,
            ModelId = modelId,
            Level = level,
            Style = style,
            PromptVersion = "pending",
            Status = AiLessonGenerationEntity.StateProcessing,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.AiLessonGenerations.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<AiLessonGenerationEntity?> ImportLessonAsync(
        string lectureId,
        string jobId,
        AiLessonResult result,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = _clock();
        var generation = await db.AiLessonGenerations.FirstOrDefaultAsync(g => g.JobId == jobId, ct);
        if (generation is null)
        {
            var transcript = await db.AiTranscripts.AsNoTracking()
                .Where(t => t.LectureId == lectureId)
                .OrderByDescending(t => t.CreatedAt)
                .FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Nu există transcriere pentru lecție.");
            generation = new AiLessonGenerationEntity
            {
                Id = UuidV7.NewId(),
                LectureId = lectureId,
                TranscriptId = transcript.Id,
                JobId = jobId,
                ModelId = result.ModelId,
                Level = result.Level,
                Style = result.Style,
                PromptVersion = result.PromptVersion,
                Status = AiLessonGenerationEntity.StateProcessing,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.AiLessonGenerations.Add(generation);
        }

        generation.Status = AiLessonGenerationEntity.StateCompleted;
        generation.ModelId = result.ModelId;
        generation.Level = result.Level;
        generation.Style = result.Style;
        generation.PromptVersion = result.PromptVersion;
        generation.DocumentJson = JsonSerializer.Serialize(result.Document, AiTranscriptJson.Options);
        generation.Error = result.Warnings.Count > 0 ? string.Join(" · ", result.Warnings.Take(5)) : null;
        generation.LoadMs = result.LoadMs;
        generation.ProcessingMs = result.ProcessingMs;
        generation.FirstTokenMs = result.FirstTokenMs;
        generation.TokensPerSecond = result.TokensPerSecond;
        generation.Passes = result.Passes;
        generation.InvalidSourceRefsRemoved = result.InvalidSourceRefsRemoved;
        generation.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return generation;
    }

    public async Task MarkLessonFailedAsync(string jobId, string error, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var generation = await db.AiLessonGenerations.FirstOrDefaultAsync(g => g.JobId == jobId, ct);
        if (generation is null || generation.Status == AiLessonGenerationEntity.StateCompleted)
        {
            return;
        }

        generation.Status = AiLessonGenerationEntity.StateFailed;
        generation.Error = error;
        generation.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task ApplySectionAsync(
        string generationId,
        string sectionKey,
        string sectionJson,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var generation = await db.AiLessonGenerations.FirstOrDefaultAsync(g => g.Id == generationId, ct)
                         ?? throw new InvalidOperationException("Generarea nu există.");
        if (string.IsNullOrWhiteSpace(generation.DocumentJson))
        {
            throw new InvalidOperationException("Generarea nu are încă un document.");
        }

        var root = JsonNode.Parse(generation.DocumentJson) as JsonObject
                   ?? throw new InvalidOperationException("Documentul generat nu este valid.");
        var content = JsonNode.Parse(sectionJson)
                      ?? throw new InvalidOperationException("Secțiunea regenerată nu este validă.");
        EnsureSourceArrays(content);
        if (sectionKey.StartsWith("chapter:", StringComparison.Ordinal) &&
            int.TryParse(sectionKey["chapter:".Length..], out var chapterIndex))
        {
            if (root["chapters"] is not JsonArray chapters ||
                chapterIndex < 0 ||
                chapterIndex >= chapters.Count)
            {
                throw new InvalidOperationException("Indexul capitolului nu există.");
            }

            chapters[chapterIndex] = content;
        }
        else if (root.ContainsKey(sectionKey))
        {
            root[sectionKey] = content;
        }
        else
        {
            throw new InvalidOperationException($"Secțiunea '{sectionKey}' nu există în document.");
        }

        var now = _clock();
        db.AiLessonSectionVersions.Add(new AiLessonSectionVersionEntity
        {
            Id = UuidV7.NewId(),
            GenerationId = generation.Id,
            SectionKey = sectionKey,
            ContentJson = sectionJson,
            CreatedAt = now,
        });
        generation.DocumentJson = root.ToJsonString(AiTranscriptJson.Options);
        generation.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// A regenerated section can omit source arrays when the model finds no
    /// supporting segment. Persist an explicit empty list so readers never see
    /// a null collection; the UI renders such entries as "de verificat".
    /// </summary>
    private static void EnsureSourceArrays(JsonNode? content)
    {
        if (content is JsonArray array)
        {
            foreach (var item in array)
            {
                EnsureSourceArray(item);
            }

            return;
        }

        EnsureSourceArray(content);
    }

    private static void EnsureSourceArray(JsonNode? node)
    {
        if (node is not JsonObject obj)
        {
            return;
        }

        if (obj["sourceSegmentIds"] is not JsonArray)
        {
            obj["sourceSegmentIds"] = new JsonArray();
        }
    }

    private static async Task<TranscriptInfo> LoadTranscriptAsync(
        LectureCompanionDbContext db,
        AiTranscriptEntity transcript,
        CancellationToken ct)
    {
        var segments = await db.AiTranscriptSegments.AsNoTracking()
            .Where(s => s.TranscriptId == transcript.Id)
            .OrderBy(s => s.SegmentIndex)
            .ToListAsync(ct);
        return new TranscriptInfo(transcript, segments);
    }

    private static LessonInfo ToLessonInfo(AiLessonGenerationEntity generation)
    {
        AiLessonDocument? document = null;
        if (!string.IsNullOrWhiteSpace(generation.DocumentJson))
        {
            try
            {
                document = JsonSerializer.Deserialize<AiLessonDocument>(generation.DocumentJson, AiTranscriptJson.Options);
            }
            catch (JsonException)
            {
                document = null;
            }
        }

        return new LessonInfo(generation, document);
    }
}
