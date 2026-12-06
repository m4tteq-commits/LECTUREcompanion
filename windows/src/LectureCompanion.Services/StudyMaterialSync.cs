using System.Security.Cryptography;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

internal static class StudyMaterialSync
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Kinds = ["transcript", "lesson", "flashcard", "quiz", "quiz_result", "pdf"];

    internal sealed record Manifest(string LectureId, string Kind, string Title, long CreatedAt, string Sha256, long SizeBytes)
    {
        public static Manifest Read(string json)
        {
            var manifest = JsonSerializer.Deserialize<Manifest>(json, Json);
            if (manifest is null || string.IsNullOrWhiteSpace(manifest.LectureId) ||
                manifest.LectureId.Length > 64 || !Kinds.Contains(manifest.Kind) ||
                string.IsNullOrWhiteSpace(manifest.Title) || manifest.Title.Length > 512 ||
                manifest.CreatedAt < 0 || !IsSha(manifest.Sha256) ||
                manifest.SizeBytes is <= 0 or > 2L * 1024 * 1024 * 1024)
            {
                throw new InvalidDataException("Manifestul materialului de studiu este invalid.");
            }
            return manifest;
        }

        public static string Write(StudyMaterialSyncEntity entity) => JsonSerializer.Serialize(
            new Manifest(entity.LectureId!, entity.Kind!, entity.Title!, entity.CreatedAt, entity.Sha256!, entity.SizeBytes), Json);
    }

    internal static string PathFor(string mediaRoot, string sha, string kind)
    {
        if (!IsSha(sha) || !Kinds.Contains(kind))
        {
            throw new InvalidDataException("Identificator de material invalid.");
        }
        return Path.Combine(mediaRoot, "study-sync", sha + (kind == "pdf" ? ".pdf" : ".json"));
    }

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    internal static async Task StageAsync(LectureCompanionDbContext db, string mediaRoot, long now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var known = await db.StudyMaterialSync.ToDictionaryAsync(x => x.Id, ct);
        var uploadHashes = (await db.BlobUploads.Select(x => x.Sha256).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var lectureIds = (await db.Lectures.Where(x => x.DeletedAt == null).Select(x => x.Id).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        async Task Stage(string sourceId, string lectureId, string kind, string title, long createdAt, Func<Task<object>> content)
        {
            if (!lectureIds.Contains(lectureId)) return;
            var id = $"{kind}:{sourceId}";
            var payload = JsonSerializer.SerializeToUtf8Bytes(await content(), Json);
            var sha = Convert.ToHexStringLower(SHA256.HashData(payload));
            var path = PathFor(mediaRoot, sha, kind);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!File.Exists(path))
            {
                var part = path + ".stage";
                await File.WriteAllBytesAsync(part, payload, ct);
                File.Move(part, path, overwrite: true);
            }
            Publish(id, lectureId, kind, title, createdAt, sha, payload.LongLength, path);
        }

        void Publish(string id, string lectureId, string kind, string title, long createdAt, string sha, long size, string path)
        {
            seen.Add(id);
            if (!known.TryGetValue(id, out var item))
            {
                item = new StudyMaterialSyncEntity { Id = id };
                db.StudyMaterialSync.Add(item);
            }
            if (item.LocalSourceSha256 == sha) return;

            item.LocalSourceSha256 = sha;
            if (item.Sha256 == sha && !item.Deleted) return;
            item.LectureId = lectureId;
            item.Kind = kind;
            item.Title = string.IsNullOrWhiteSpace(title) ? kind : title.Length > 512 ? title[..512] : title;
            item.CreatedAt = createdAt;
            item.Sha256 = sha;
            item.SizeBytes = size;
            item.Deleted = false;
            item.Rev++;

            if (!uploadHashes.Add(sha)) return;
            db.BlobUploads.Add(new BlobUploadEntity
            {
                Sha256 = sha, EntityType = SyncEntityTypes.StudyMaterial, EntityId = id,
                FilePath = path, FileName = Path.GetFileName(path),
                MimeType = kind == "pdf" ? "application/pdf" : "application/json", SizeBytes = size,
                State = BlobUploadEntity.StatePending, CreatedAt = now, UpdatedAt = now,
            });
        }

        foreach (var row in await db.AiTranscripts.AsNoTracking().Where(x => x.Status == AiTranscriptEntity.StateCompleted).ToListAsync(ct))
        {
            await Stage(row.Id, row.LectureId, "transcript", "Transcriere", row.CreatedAt, async () => new
            {
                row.Id, row.AudioSha256, row.Language, row.ModelId, row.CreatedAt, row.UpdatedAt,
                Segments = await db.AiTranscriptSegments.AsNoTracking().Where(x => x.TranscriptId == row.Id)
                    .OrderBy(x => x.SegmentIndex).ToListAsync(ct),
            });
        }
        foreach (var row in await db.AiLessonGenerations.AsNoTracking().Where(x =>
            x.Status == AiLessonGenerationEntity.StateCompleted && x.DocumentJson != null).ToListAsync(ct))
        {
            await Stage(row.Id, row.LectureId, "lesson", "Lecție AI", row.CreatedAt, async () => new
            {
                row.Id, row.TranscriptId, row.ModelId, row.PromptVersion, row.Level, row.Style, row.CreatedAt, row.UpdatedAt,
                Document = Parse(row.DocumentJson!),
                SectionVersions = await db.AiLessonSectionVersions.AsNoTracking().Where(x => x.GenerationId == row.Id)
                    .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct),
            });
        }
        foreach (var row in await db.StudyFlashcards.AsNoTracking().ToListAsync(ct))
        {
            await Stage(row.Id, row.LectureId, "flashcard", "Flashcard", row.CreatedAt, async () => new
            {
                Card = row,
                Reviews = await db.StudyFlashcardReviews.AsNoTracking().Where(x => x.FlashcardId == row.Id)
                    .OrderBy(x => x.ReviewedAt).ThenBy(x => x.Id).ToListAsync(ct),
            });
        }
        foreach (var row in await db.StudyQuizzes.AsNoTracking().ToListAsync(ct))
        {
            await Stage(row.Id, row.LectureId, "quiz", row.Title, row.CreatedAt, async () => new
            {
                Quiz = row,
                Questions = await db.StudyQuizQuestions.AsNoTracking().Where(x => x.QuizId == row.Id)
                    .OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync(ct),
            });
        }
        foreach (var row in await db.StudyQuizAttempts.AsNoTracking().Where(x => x.CompletedAt != null).ToListAsync(ct))
        {
            await Stage(row.Id, row.LectureId, "quiz_result", "Rezultat quiz", row.CreatedAt, async () => new
            {
                Attempt = row,
                Answers = await db.StudyQuizAnswers.AsNoTracking().Where(x => x.AttemptId == row.Id)
                    .OrderBy(x => x.QuestionId).ThenBy(x => x.Id).ToListAsync(ct),
            });
        }
        foreach (var row in await db.PdfExports.AsNoTracking().ToListAsync(ct))
        {
            if (!lectureIds.Contains(row.LectureId) || !IsSha(row.Sha256) || row.SizeBytes <= 0) continue;
            var id = $"pdf:{row.Id}";
            seen.Add(id);
            if (known.TryGetValue(id, out var previous) && previous.LocalSourceSha256 == row.Sha256) continue;
            var path = PathFor(mediaRoot, row.Sha256, "pdf");
            if (!File.Exists(path) && File.Exists(row.FilePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var part = path + ".stage";
                await using (var source = File.OpenRead(row.FilePath))
                await using (var output = File.Create(part))
                {
                    await source.CopyToAsync(output, ct);
                }
                var verified = await MediaLibrary.ComputeSha256Async(part, ct);
                if (verified == (row.Sha256, row.SizeBytes)) File.Move(part, path, overwrite: true);
                else File.Delete(part);
            }
            if (File.Exists(path)) Publish(id, row.LectureId, "pdf", row.FileName, row.CreatedAt, row.Sha256, row.SizeBytes, path);
        }

        foreach (var item in known.Values.Where(x => !x.Deleted && x.LocalSourceSha256 != null && !seen.Contains(x.Id)))
        {
            item.Deleted = true;
            item.LocalSourceSha256 = null;
            item.Rev++;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static JsonElement Parse(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        return parsed.RootElement.Clone();
    }
}
