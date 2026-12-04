using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public sealed record AudioImportResult(
    string LectureId,
    bool Created,
    string? DuplicateOfLectureId,
    string Sha256,
    long SizeBytes,
    long DurationMs);

public sealed record AttachmentImportResult(
    string AttachmentId,
    bool Created,
    string Sha256,
    long SizeBytes);

public interface IImportService
{
    Task<AudioImportResult> ImportAudioAsync(
        string sourcePath,
        string? courseId,
        string? title,
        string? tags,
        bool allowDuplicate = false,
        CancellationToken ct = default);

    Task<AttachmentImportResult> ImportAttachmentAsync(
        string sourcePath,
        string lectureId,
        CancellationToken ct = default);
}

/// <summary>
/// Validates and copies local files into the media library. The source file is
/// opened read-only and never modified or moved; the library copy is verified
/// against a freshly computed SHA-256.
/// </summary>
public sealed class ImportService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    IMediaLibrary media,
    Func<long>? clock = null) : IImportService
{
    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public async Task<AudioImportResult> ImportAudioAsync(
        string sourcePath,
        string? courseId,
        string? title,
        string? tags,
        bool allowDuplicate = false,
        CancellationToken ct = default)
    {
        var validation = ImportPolicy.Validate(sourcePath);
        if (!validation.IsValid || validation.Format is null)
        {
            throw new InvalidOperationException(validation.Reason ?? "Fișierul nu este valid.");
        }

        if (validation.Format.Kind != ImportKind.Audio)
        {
            throw new InvalidOperationException("Fișierul selectat nu este audio.");
        }

        var format = validation.Format;
        var (sha, size) = await MediaLibrary.ComputeSha256Async(sourcePath, ct);
        await using var db = await factory.CreateDbContextAsync(ct);

        if (!allowDuplicate)
        {
            var existing = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(
                l => l.DeletedAt == null && l.AudioSha256 == sha, ct);
            if (existing is not null)
            {
                return new AudioImportResult(existing.Id, false, existing.Id, sha, size, existing.DurationMs);
            }
        }

        var now = _clock();
        var lectureId = UuidV7.NewId(now);
        var target = await media.AudioFilePathAsync(lectureId, format.Extension, ct);
        var copied = await MediaLibrary.CopyWithHashAsync(sourcePath, target, ct);
        if (!copied.Sha256.Equals(sha, StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(target);
            throw new InvalidOperationException("Copia audio nu a trecut verificarea SHA-256.");
        }

        var probe = AudioMetadataReader.Read(target);
        var recordedAt = SafeFileTimestamp(sourcePath) ?? now;
        var entity = new LectureEntity
        {
            Id = lectureId,
            CourseId = string.IsNullOrWhiteSpace(courseId) ? null : courseId,
            Title = string.IsNullOrWhiteSpace(title)
                ? Path.GetFileNameWithoutExtension(sourcePath)
                : title.Trim(),
            RecordedAt = recordedAt,
            DurationMs = probe.DurationMs,
            State = LectureState.Recorded,
            Tags = SearchText.NormalizeTags(tags),
            AudioSha256 = copied.Sha256,
            AudioSizeBytes = copied.SizeBytes,
            AudioMimeType = format.MimeType,
            AudioFilename = Path.GetFileName(sourcePath),
            PlaybackPath = target,
            CreatedAt = now,
            UpdatedAt = now,
            Rev = 0,
        };

        try
        {
            db.Lectures.Add(entity);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            TryDelete(target);
            throw;
        }

        return new AudioImportResult(
            entity.Id,
            true,
            null,
            copied.Sha256,
            copied.SizeBytes,
            probe.DurationMs);
    }

    public async Task<AttachmentImportResult> ImportAttachmentAsync(
        string sourcePath,
        string lectureId,
        CancellationToken ct = default)
    {
        var validation = ImportPolicy.Validate(sourcePath);
        if (!validation.IsValid || validation.Format is null)
        {
            throw new InvalidOperationException(validation.Reason ?? "Fișierul nu este valid.");
        }

        if (validation.Format.Kind == ImportKind.Audio)
        {
            throw new InvalidOperationException(
                "Pentru audio folosește importul de înregistrare, nu atașamentele.");
        }

        var format = validation.Format;
        var (sha, size) = await MediaLibrary.ComputeSha256Async(sourcePath, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Lectures.AnyAsync(l => l.Id == lectureId, ct))
        {
            throw new InvalidOperationException("Lecția nu există.");
        }

        var existing = await db.Attachments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.LectureId == lectureId && a.Sha256 == sha, ct);
        if (existing is not null)
        {
            return new AttachmentImportResult(existing.Id, false, sha, size);
        }

        var now = _clock();
        var target = await media.AttachmentFilePathAsync(lectureId, sha, format.Extension, ct);
        if (!File.Exists(target))
        {
            var copied = await MediaLibrary.CopyWithHashAsync(sourcePath, target, ct);
            if (!copied.Sha256.Equals(sha, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(target);
                throw new InvalidOperationException("Copia atașamentului nu a trecut verificarea SHA-256.");
            }
        }

        var entity = new AttachmentEntity
        {
            Id = UuidV7.NewId(now),
            LectureId = lectureId,
            Kind = format.Kind.ToString().ToLowerInvariant(),
            OriginalFilename = Path.GetFileName(sourcePath),
            StoredPath = target,
            MimeType = format.MimeType,
            SizeBytes = size,
            Sha256 = sha,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Attachments.Add(entity);
        await db.SaveChangesAsync(ct);

        return new AttachmentImportResult(entity.Id, true, sha, size);
    }

    private static long? SafeFileTimestamp(string path)
    {
        try
        {
            var value = new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeMilliseconds();
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return value <= 0 || value > now + 5 * 60 * 1000 ? null : value;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // The copy is left in place only if the OS refuses deletion; the
            // operation already failed, so no database row points to it.
        }
    }
}
