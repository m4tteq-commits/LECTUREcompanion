using System.Data;
using System.Text;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.Data.Sync;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public interface ILibraryService
{
    Task<IReadOnlyList<SemesterInfo>> GetSemestersAsync(bool includeArchived = false, CancellationToken ct = default);
    Task<string> CreateSemesterAsync(string name, long? startsOn, long? endsOn, CancellationToken ct = default);
    Task UpdateSemesterAsync(string id, string name, long? startsOn, long? endsOn, CancellationToken ct = default);
    Task SetSemesterArchivedAsync(string id, bool archived, CancellationToken ct = default);
    Task DeleteSemesterAsync(string id, CancellationToken ct = default);

    Task<IReadOnlyList<CourseInfo>> GetCoursesAsync(bool includeArchived = false, CancellationToken ct = default);
    Task<string> CreateCourseAsync(
        string title,
        string? code,
        string? professor,
        string? semester,
        string? tags,
        long? colorArgb,
        CancellationToken ct = default);
    Task UpdateCourseAsync(
        string id,
        string title,
        string? code,
        string? professor,
        string? semester,
        string? tags,
        long? colorArgb,
        CancellationToken ct = default);
    Task SetCourseArchivedAsync(string id, bool archived, CancellationToken ct = default);
    Task DeleteCourseAsync(string id, CancellationToken ct = default);

    Task<IReadOnlyList<LectureListItem>> GetLecturesAsync(LectureQuery query, CancellationToken ct = default);
    Task<LectureDetailInfo?> GetLectureDetailAsync(string id, CancellationToken ct = default);
    Task<string> CreateLectureAsync(
        string? courseId,
        string title,
        long recordedAt,
        string? tags,
        CancellationToken ct = default);
    Task UpdateLectureAsync(
        string id,
        string? courseId,
        string title,
        long recordedAt,
        string? tags,
        CancellationToken ct = default);
    Task SetLectureArchivedAsync(string id, bool archived, CancellationToken ct = default);
    Task DeleteLectureAsync(string id, CancellationToken ct = default);
    Task RestoreLectureAsync(string id, CancellationToken ct = default);

    Task<string> CreateNoteAsync(
        string lectureId,
        string body,
        long? timestampMs,
        string kind,
        CancellationToken ct = default);
    Task UpdateNoteAsync(string id, string body, long? timestampMs, string kind, CancellationToken ct = default);
    Task DeleteNoteAsync(string id, CancellationToken ct = default);

    Task<string> CreateBookmarkAsync(
        string lectureId,
        string label,
        long timestampMs,
        string type,
        CancellationToken ct = default);
    Task UpdateBookmarkAsync(string id, string label, long timestampMs, string type, CancellationToken ct = default);
    Task DeleteBookmarkAsync(string id, CancellationToken ct = default);

    Task DeleteAttachmentAsync(string id, CancellationToken ct = default);
    Task RecordSyncEventAsync(
        string entityType,
        string entityId,
        string status,
        long rev,
        string? detail,
        CancellationToken ct = default);
    Task<IReadOnlyList<SearchHit>> SearchAsync(
        string query,
        bool includeArchived = false,
        CancellationToken ct = default);
    Task<DashboardInfo> GetDashboardAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DuplicateGroup>> GetDuplicateGroupsAsync(CancellationToken ct = default);
    Task AttachDownloadedAudioAsync(
        string lectureId,
        string playbackPath,
        string sha256,
        long sizeBytes,
        CancellationToken ct = default);
}

public sealed class LibraryService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    IMediaLibrary media,
    Func<long>? clock = null,
    IRagService? rag = null) : ILibraryService
{
    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public async Task<IReadOnlyList<SemesterInfo>> GetSemestersAsync(
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var semesters = await db.Semesters.AsNoTracking()
            .Where(s => includeArchived || s.ArchivedAt == null)
            .OrderBy(s => s.Name)
            .ToListAsync(ct);
        var courseSemesters = await db.Courses.AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .Select(c => c.Semester)
            .ToListAsync(ct);
        var counts = courseSemesters
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .GroupBy(s => s!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        return semesters.Select(s => new SemesterInfo(
            s.Id,
            s.Name,
            s.StartsOn,
            s.EndsOn,
            s.ArchivedAt is not null,
            counts.GetValueOrDefault(s.Name.Trim()))).ToArray();
    }

    public async Task<string> CreateSemesterAsync(
        string name,
        long? startsOn,
        long? endsOn,
        CancellationToken ct = default)
    {
        var trimmed = RequireText(name, "Numele semestrului");
        var now = _clock();
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = new SemesterEntity
        {
            Id = UuidV7.NewId(now),
            Name = trimmed,
            StartsOn = startsOn,
            EndsOn = endsOn,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Semesters.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task UpdateSemesterAsync(
        string id,
        string name,
        long? startsOn,
        long? endsOn,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Semesters.FirstOrDefaultAsync(s => s.Id == id, ct)
                     ?? throw new InvalidOperationException("Semestrul nu există.");
        var oldName = entity.Name;
        entity.Name = RequireText(name, "Numele semestrului");
        entity.StartsOn = startsOn;
        entity.EndsOn = endsOn;
        entity.UpdatedAt = _clock();

        if (!string.Equals(oldName, entity.Name, StringComparison.OrdinalIgnoreCase))
        {
            var courses = await db.Courses.Where(c => c.Semester == oldName).ToListAsync(ct);
            foreach (var course in courses)
            {
                course.Semester = entity.Name;
                Touch(course);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task SetSemesterArchivedAsync(
        string id,
        bool archived,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Semesters.FirstOrDefaultAsync(s => s.Id == id, ct)
                     ?? throw new InvalidOperationException("Semestrul nu există.");
        entity.ArchivedAt = archived ? _clock() : null;
        entity.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteSemesterAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Semesters.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entity is null)
        {
            return;
        }

        db.Semesters.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<CourseInfo>> GetCoursesAsync(
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var courses = await db.Courses.AsNoTracking()
            .Where(c => c.DeletedAt == null && (includeArchived || c.ArchivedAt == null))
            .OrderBy(c => c.Title)
            .ToListAsync(ct);
        var lectures = await db.Lectures.AsNoTracking()
            .Where(l => l.DeletedAt == null)
            .Select(l => new { l.Id, l.CourseId })
            .ToListAsync(ct);
        var notes = await db.Notes.AsNoTracking()
            .Where(n => n.DeletedAt == null)
            .Select(n => new { n.LectureId })
            .ToListAsync(ct);

        var lecturesByCourse = lectures
            .Where(l => l.CourseId is not null)
            .GroupBy(l => l.CourseId!)
            .ToDictionary(g => g.Key, g => g.Count());
        var lectureCourse = lectures.ToDictionary(l => l.Id, l => l.CourseId);
        var notesByCourse = notes
            .Where(n => lectureCourse.GetValueOrDefault(n.LectureId) is { } courseId && courseId is not null)
            .GroupBy(n => lectureCourse[n.LectureId]!)
            .ToDictionary(g => g.Key, g => g.Count());

        return courses.Select(c => new CourseInfo(
            c.Id,
            c.Title,
            c.Code,
            c.Professor,
            c.Semester,
            c.Tags ?? string.Empty,
            c.ColorArgb,
            c.ArchivedAt is not null,
            lecturesByCourse.GetValueOrDefault(c.Id),
            notesByCourse.GetValueOrDefault(c.Id))).ToArray();
    }

    public async Task<string> CreateCourseAsync(
        string title,
        string? code,
        string? professor,
        string? semester,
        string? tags,
        long? colorArgb,
        CancellationToken ct = default)
    {
        var now = _clock();
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = new CourseEntity
        {
            Id = UuidV7.NewId(now),
            Title = RequireText(title, "Titlul materiei"),
            Code = NullIfBlank(code),
            Professor = NullIfBlank(professor),
            Semester = NullIfBlank(semester),
            Tags = SearchText.NormalizeTags(tags),
            ColorArgb = colorArgb,
            CreatedAt = now,
            UpdatedAt = now,
            Rev = 0,
        };
        db.Courses.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task UpdateCourseAsync(
        string id,
        string title,
        string? code,
        string? professor,
        string? semester,
        string? tags,
        long? colorArgb,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw new InvalidOperationException("Materia nu există.");
        entity.Title = RequireText(title, "Titlul materiei");
        entity.Code = NullIfBlank(code);
        entity.Professor = NullIfBlank(professor);
        entity.Semester = NullIfBlank(semester);
        entity.Tags = SearchText.NormalizeTags(tags);
        entity.ColorArgb = colorArgb;
        Touch(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetCourseArchivedAsync(string id, bool archived, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw new InvalidOperationException("Materia nu există.");
        entity.ArchivedAt = archived ? _clock() : null;
        Touch(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteCourseAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null)
        {
            return;
        }

        var lectures = await db.Lectures.Where(l => l.CourseId == id).ToListAsync(ct);
        foreach (var lecture in lectures)
        {
            lecture.CourseId = null;
            Touch(lecture);
        }

        if (entity.SyncedRev is null)
        {
            db.Courses.Remove(entity);
        }
        else
        {
            entity.DeletedAt = _clock();
            Touch(entity);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<LectureListItem>> GetLecturesAsync(
        LectureQuery query,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lecturesQuery = db.Lectures.AsNoTracking().Where(l => l.DeletedAt == null);
        if (!query.IncludeArchived)
        {
            lecturesQuery = lecturesQuery.Where(l => l.ArchivedAt == null);
        }

        if (!string.IsNullOrWhiteSpace(query.CourseId))
        {
            lecturesQuery = lecturesQuery.Where(l => l.CourseId == query.CourseId);
        }

        if (query.OnlyWithAudio)
        {
            lecturesQuery = lecturesQuery.Where(l => l.PlaybackPath != null);
        }

        if (query.OnlyPendingAudio)
        {
            lecturesQuery = lecturesQuery.Where(l =>
                l.AudioSha256 != null && l.PlaybackPath == null);
        }

        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            lecturesQuery = lecturesQuery.Where(l => l.Title.Contains(search));
        }

        lecturesQuery = query.Sort switch
        {
            "oldest" => lecturesQuery.OrderBy(l => l.RecordedAt),
            "title" => lecturesQuery.OrderBy(l => l.Title),
            "duration" => lecturesQuery.OrderByDescending(l => l.DurationMs),
            _ => lecturesQuery.OrderByDescending(l => l.RecordedAt),
        };

        var lectures = await lecturesQuery.ToListAsync(ct);
        var courses = await db.Courses.AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .ToDictionaryAsync(c => c.Id, c => c.Title, ct);
        var noteCounts = await db.Notes.AsNoTracking()
            .Where(n => n.DeletedAt == null)
            .GroupBy(n => n.LectureId)
            .Select(g => new { LectureId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LectureId, x => x.Count, ct);
        var bookmarkCounts = await db.Bookmarks.AsNoTracking()
            .Where(b => b.DeletedAt == null)
            .GroupBy(b => b.LectureId)
            .Select(g => new { LectureId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LectureId, x => x.Count, ct);
        var duplicateIds = await DuplicateIdsAsync(db, ct);

        return lectures.Select(l => ToItem(
            l,
            l.CourseId is not null ? courses.GetValueOrDefault(l.CourseId) : null,
            noteCounts.GetValueOrDefault(l.Id),
            bookmarkCounts.GetValueOrDefault(l.Id),
            duplicateIds.Contains(l.Id))).ToArray();
    }

    public async Task<LectureDetailInfo?> GetLectureDetailAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lecture = await db.Lectures.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id && l.DeletedAt == null, ct);
        if (lecture is null)
        {
            return null;
        }

        var course = lecture.CourseId is null
            ? null
            : await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == lecture.CourseId, ct);
        var notes = await db.Notes.AsNoTracking()
            .Where(n => n.LectureId == id && n.DeletedAt == null)
            .OrderBy(n => n.TimestampMs ?? long.MaxValue)
            .ThenBy(n => n.CreatedAt)
            .ToListAsync(ct);
        var bookmarks = await db.Bookmarks.AsNoTracking()
            .Where(b => b.LectureId == id && b.DeletedAt == null)
            .OrderBy(b => b.TimestampMs)
            .ToListAsync(ct);
        var attachments = await db.Attachments.AsNoTracking()
            .Where(a => a.LectureId == id)
            .OrderBy(a => a.OriginalFilename)
            .ToListAsync(ct);
        var events = await db.SyncEvents.AsNoTracking()
            .Where(e => e.EntityType == SyncEntityTypes.Lecture && e.EntityId == id)
            .OrderByDescending(e => e.OccurredAt)
            .Take(50)
            .ToListAsync(ct);
        var duplicateIds = await DuplicateIdsAsync(db, ct);
        var noteCount = notes.Count;
        var bookmarkCount = bookmarks.Count;

        return new LectureDetailInfo(
            ToItem(lecture, course?.Title, noteCount, bookmarkCount, duplicateIds.Contains(id)),
            course is null
                ? null
                : new CourseInfo(
                    course.Id,
                    course.Title,
                    course.Code,
                    course.Professor,
                    course.Semester,
                    course.Tags ?? string.Empty,
                    course.ColorArgb,
                    course.ArchivedAt is not null,
                    0,
                    0),
            lecture.PlaybackPath,
            notes.Select(n => new NoteInfo(
                n.Id,
                n.LectureId,
                n.Body,
                n.TimestampMs,
                n.Kind,
                n.CreatedAt,
                n.UpdatedAt,
                n.SyncedRev is null || n.Rev > n.SyncedRev)).ToArray(),
            bookmarks.Select(b => new BookmarkInfo(
                b.Id,
                b.LectureId,
                b.Label,
                b.Type,
                b.TimestampMs,
                b.CreatedAt,
                b.SyncedRev is null || b.Rev > b.SyncedRev)).ToArray(),
            attachments.Select(a => new AttachmentInfo(
                a.Id,
                a.LectureId,
                a.Kind,
                a.OriginalFilename,
                a.StoredPath,
                a.MimeType,
                a.SizeBytes,
                a.Sha256,
                a.CreatedAt)).ToArray(),
            events.Select(e => new SyncEventInfo(
                e.Id,
                e.EntityType,
                e.EntityId,
                e.Status,
                e.Rev,
                e.Detail,
                e.OccurredAt)).ToArray());
    }

    public async Task<string> CreateLectureAsync(
        string? courseId,
        string title,
        long recordedAt,
        string? tags,
        CancellationToken ct = default)
    {
        var now = _clock();
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = new LectureEntity
        {
            Id = UuidV7.NewId(now),
            CourseId = NullIfBlank(courseId),
            Title = RequireText(title, "Titlul lecției"),
            RecordedAt = recordedAt,
            DurationMs = 0,
            State = LectureState.Draft,
            Tags = SearchText.NormalizeTags(tags),
            CreatedAt = now,
            UpdatedAt = now,
            Rev = 0,
        };
        db.Lectures.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task UpdateLectureAsync(
        string id,
        string? courseId,
        string title,
        long recordedAt,
        string? tags,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Lectures.FirstOrDefaultAsync(l => l.Id == id, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        entity.CourseId = NullIfBlank(courseId);
        entity.Title = RequireText(title, "Titlul lecției");
        entity.RecordedAt = recordedAt;
        entity.Tags = SearchText.NormalizeTags(tags);
        Touch(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetLectureArchivedAsync(string id, bool archived, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Lectures.FirstOrDefaultAsync(l => l.Id == id, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        entity.ArchivedAt = archived ? _clock() : null;
        Touch(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteLectureAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Lectures.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (entity is null)
        {
            return;
        }

        if (entity.SyncedRev is null)
        {
            db.Lectures.Remove(entity);
            await db.SaveChangesAsync(ct);
            await media.MoveLectureToTrashAsync(id, ct);
        }
        else
        {
            entity.DeletedAt = _clock();
            Touch(entity);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task RestoreLectureAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Lectures.FirstOrDefaultAsync(l => l.Id == id, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        entity.DeletedAt = null;
        entity.ArchivedAt = null;
        Touch(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<string> CreateNoteAsync(
        string lectureId,
        string body,
        long? timestampMs,
        string kind,
        CancellationToken ct = default)
    {
        var now = _clock();
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Lectures.AnyAsync(l => l.Id == lectureId, ct))
        {
            throw new InvalidOperationException("Lecția nu există.");
        }

        var entity = new NoteEntity
        {
            Id = UuidV7.NewId(now),
            LectureId = lectureId,
            Body = RequireText(body, "Textul notiței"),
            TimestampMs = timestampMs,
            Kind = SyncPayloadMapper.NormalizeKind(kind),
            CreatedAt = now,
            UpdatedAt = now,
            Rev = 0,
        };
        db.Notes.Add(entity);
        await db.SaveChangesAsync(ct);
        await IndexSafeAsync(() => rag?.IndexNoteAsync(entity.Id, ct) ?? Task.CompletedTask);
        return entity.Id;
    }

    public async Task UpdateNoteAsync(
        string id,
        string body,
        long? timestampMs,
        string kind,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Notes.FirstOrDefaultAsync(n => n.Id == id, ct)
                     ?? throw new InvalidOperationException("Notița nu există.");
        entity.Body = RequireText(body, "Textul notiței");
        entity.TimestampMs = timestampMs;
        entity.Kind = SyncPayloadMapper.NormalizeKind(kind);
        Touch(entity);
        await db.SaveChangesAsync(ct);
        await IndexSafeAsync(() => rag?.IndexNoteAsync(id, ct) ?? Task.CompletedTask);
    }

    public async Task DeleteNoteAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Notes.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (entity is null)
        {
            return;
        }

        if (entity.SyncedRev is null)
        {
            db.Notes.Remove(entity);
        }
        else
        {
            entity.DeletedAt = _clock();
            Touch(entity);
        }

        await db.SaveChangesAsync(ct);
        await IndexSafeAsync(() => rag?.DeleteSourceAsync(RagSourceTypes.Note, id, ct) ?? Task.CompletedTask);
    }

    public async Task<string> CreateBookmarkAsync(
        string lectureId,
        string label,
        long timestampMs,
        string type,
        CancellationToken ct = default)
    {
        var now = _clock();
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Lectures.AnyAsync(l => l.Id == lectureId, ct))
        {
            throw new InvalidOperationException("Lecția nu există.");
        }

        var entity = new BookmarkEntity
        {
            Id = UuidV7.NewId(now),
            LectureId = lectureId,
            Label = RequireText(label, "Eticheta marcajului"),
            Type = SyncPayloadMapper.NormalizeKind(type),
            TimestampMs = Math.Max(0, timestampMs),
            CreatedAt = now,
            UpdatedAt = now,
            Rev = 0,
        };
        db.Bookmarks.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task UpdateBookmarkAsync(
        string id,
        string label,
        long timestampMs,
        string type,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Bookmarks.FirstOrDefaultAsync(b => b.Id == id, ct)
                     ?? throw new InvalidOperationException("Marcajul nu există.");
        entity.Label = RequireText(label, "Eticheta marcajului");
        entity.TimestampMs = Math.Max(0, timestampMs);
        entity.Type = SyncPayloadMapper.NormalizeKind(type);
        Touch(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteBookmarkAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Bookmarks.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (entity is null)
        {
            return;
        }

        if (entity.SyncedRev is null)
        {
            db.Bookmarks.Remove(entity);
        }
        else
        {
            entity.DeletedAt = _clock();
            Touch(entity);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAttachmentAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entity = await db.Attachments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null)
        {
            return;
        }

        db.Attachments.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task RecordSyncEventAsync(
        string entityType,
        string entityId,
        string status,
        long rev,
        string? detail,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.SyncEvents.Add(new SyncEventEntity
        {
            Id = UuidV7.NewId(_clock()),
            EntityType = entityType,
            EntityId = entityId,
            Status = status,
            Rev = rev,
            Detail = detail,
            OccurredAt = _clock(),
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(
        string query,
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        var fts = SearchText.BuildFtsQuery(query);
        if (fts is null)
        {
            return Array.Empty<SearchHit>();
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Database.OpenConnectionAsync(ct);
        var rows = new List<(string Type, string Id, string Snippet)>();
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            command.CommandText =
                "SELECT entity_type, entity_id, snippet(search_fts, -1, '', '', '…', 14) " +
                "FROM search_fts WHERE search_fts MATCH $q ORDER BY rank LIMIT 60";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "$q";
            parameter.Value = fts;
            command.Parameters.Add(parameter);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                rows.Add((reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? string.Empty : reader.GetString(2)));
            }
        }

        var hits = new List<SearchHit>();
        foreach (var row in rows)
        {
            switch (row.Type)
            {
                case "course":
                {
                    var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(
                        c => c.Id == row.Id && c.DeletedAt == null &&
                             (includeArchived || c.ArchivedAt == null), ct);
                    if (course is not null)
                    {
                        hits.Add(new SearchHit(
                            "Materie",
                            course.Id,
                            course.Title,
                            course.Professor ?? course.Code ?? "Materie",
                            row.Snippet,
                            null));
                    }

                    break;
                }
                case "lecture":
                {
                    var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(
                        l => l.Id == row.Id && l.DeletedAt == null &&
                             (includeArchived || l.ArchivedAt == null), ct);
                    if (lecture is not null)
                    {
                        var courseTitle = lecture.CourseId is null
                            ? null
                            : await db.Courses.AsNoTracking()
                                .Where(c => c.Id == lecture.CourseId)
                                .Select(c => c.Title)
                                .FirstOrDefaultAsync(ct);
                        hits.Add(new SearchHit(
                            "Lecție",
                            lecture.Id,
                            lecture.Title,
                            courseTitle ?? "Fără materie",
                            row.Snippet,
                            lecture.Id));
                    }

                    break;
                }
                case "note":
                {
                    var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(
                        n => n.Id == row.Id && n.DeletedAt == null, ct);
                    if (note is null)
                    {
                        break;
                    }

                    var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(
                        l => l.Id == note.LectureId && l.DeletedAt == null &&
                             (includeArchived || l.ArchivedAt == null), ct);
                    if (lecture is not null)
                    {
                        hits.Add(new SearchHit(
                            "Notiță",
                            note.Id,
                            Truncate(note.Body),
                            lecture.Title,
                            row.Snippet,
                            lecture.Id));
                    }

                    break;
                }
                case "attachment":
                {
                    var attachment = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(
                        a => a.Id == row.Id, ct);
                    if (attachment is null)
                    {
                        break;
                    }

                    var lecture = await db.Lectures.AsNoTracking().FirstOrDefaultAsync(
                        l => l.Id == attachment.LectureId && l.DeletedAt == null &&
                             (includeArchived || l.ArchivedAt == null), ct);
                    if (lecture is not null)
                    {
                        hits.Add(new SearchHit(
                            "Atașament",
                            attachment.Id,
                            attachment.OriginalFilename,
                            lecture.Title,
                            row.Snippet,
                            lecture.Id));
                    }

                    break;
                }
            }
        }

        return hits;
    }

    public async Task<DashboardInfo> GetDashboardAsync(CancellationToken ct = default)
    {
        var lectures = await GetLecturesAsync(new LectureQuery(), ct);
        var courses = await GetCoursesAsync(includeArchived: false, ct);
        var storage = await GetStorageAsync(ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        var archivedLectures = await db.Lectures.AsNoTracking()
            .CountAsync(l => l.DeletedAt == null && l.ArchivedAt != null, ct);
        var notes = await db.Notes.AsNoTracking().CountAsync(n => n.DeletedAt == null, ct);
        var pendingUploads = await db.BlobUploads.AsNoTracking()
            .CountAsync(b => b.State == BlobUploadEntity.StatePending ||
                             b.State == BlobUploadEntity.StateUploading, ct);
        var pendingDownloads = await db.Lectures.AsNoTracking()
            .CountAsync(l => l.DeletedAt == null && l.AudioSha256 != null && l.PlaybackPath == null, ct);
        var conflicts = await db.SyncConflicts.AsNoTracking().CountAsync(ct);
        var lastStatus = await db.SyncMeta.AsNoTracking()
            .Where(m => m.Key == "last_status")
            .Select(m => m.Value)
            .FirstOrDefaultAsync(ct);
        var lastSyncText = await db.SyncMeta.AsNoTracking()
            .Where(m => m.Key == "last_sync_at")
            .Select(m => m.Value)
            .FirstOrDefaultAsync(ct);
        _ = long.TryParse(lastSyncText, out var lastSyncAt);
        var duplicateGroups = await GetDuplicateGroupsAsync(ct);
        var weekAgo = _clock() - 7L * 24 * 60 * 60 * 1000;
        var newRecordings = lectures.Count(l => l.RecordedAt >= weekAgo);

        return new DashboardInfo(
            courses.Count,
            lectures.Count,
            archivedLectures,
            notes,
            pendingUploads,
            pendingDownloads,
            conflicts,
            newRecordings,
            duplicateGroups.Count,
            lastStatus,
            lastSyncText is null ? null : lastSyncAt,
            lectures.Take(8).ToArray(),
            courses,
            storage);
    }

    public async Task<IReadOnlyList<DuplicateGroup>> GetDuplicateGroupsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lectures = await db.Lectures.AsNoTracking()
            .Where(l => l.DeletedAt == null)
            .ToListAsync(ct);
        if (lectures.Count == 0)
        {
            return Array.Empty<DuplicateGroup>();
        }

        var courses = await db.Courses.AsNoTracking()
            .ToDictionaryAsync(c => c.Id, c => c.Title, ct);
        var duplicateIds = DuplicateIds(lectures);
        var groups = lectures
            .Where(l => duplicateIds.Contains(l.Id))
            .GroupBy(l => DuplicateKey(l))
            .Where(g => g.Count() > 1)
            .Select(g => new DuplicateGroup(
                g.Key,
                g.Select(l => ToItem(
                    l,
                    l.CourseId is null ? null : courses.GetValueOrDefault(l.CourseId),
                    0,
                    0,
                    true)).ToArray()))
            .ToArray();
        return groups;
    }

    public async Task AttachDownloadedAudioAsync(
        string lectureId,
        string playbackPath,
        string sha256,
        long sizeBytes,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var lecture = await db.Lectures.FirstOrDefaultAsync(l => l.Id == lectureId, ct)
                      ?? throw new InvalidOperationException("Lecția nu există.");
        lecture.PlaybackPath = playbackPath;
        lecture.AudioSha256 = sha256;
        lecture.AudioSizeBytes = sizeBytes;
        lecture.UpdatedAt = _clock();
        // Local attachment of a verified download is not a metadata change:
        // the payload already carries audio_sha256 from the server.
        await db.SaveChangesAsync(ct);
    }

    private async Task<StorageInfo> GetStorageAsync(CancellationToken ct)
    {
        var free = await media.FreeBytesAsync(ct);
        var used = await media.UsedBytesAsync(ct);
        var root = await media.ResolveRootAsync(ct);
        return new StorageInfo(free, used, root);
    }

    private static async Task<HashSet<string>> DuplicateIdsAsync(
        LectureCompanionDbContext db,
        CancellationToken ct)
    {
        var rows = await db.Lectures.AsNoTracking()
            .Where(l => l.DeletedAt == null)
            .Select(l => new { l.Id, l.CourseId, l.Title, l.RecordedAt })
            .ToListAsync(ct);
        return rows
            .GroupBy(r => $"{r.CourseId}|{r.Title.Trim().ToLowerInvariant()}|{r.RecordedAt / 60000}")
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(x => x.Id))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> DuplicateIds(IReadOnlyList<LectureEntity> lectures) =>
        lectures
            .GroupBy(DuplicateKey)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(x => x.Id))
            .ToHashSet(StringComparer.Ordinal);

    private static string DuplicateKey(LectureEntity lecture) =>
        $"{lecture.CourseId}|{lecture.Title.Trim().ToLowerInvariant()}|{lecture.RecordedAt / 60000}";

    private static LectureListItem ToItem(
        LectureEntity lecture,
        string? courseName,
        int noteCount,
        int bookmarkCount,
        bool duplicate)
    {
        var (label, detail) = SyncLabel(lecture);
        return new LectureListItem(
            lecture.Id,
            lecture.Title,
            lecture.CourseId,
            courseName,
            lecture.RecordedAt,
            lecture.DurationMs,
            lecture.State.ToString(),
            lecture.Tags ?? string.Empty,
            lecture.ArchivedAt is not null,
            lecture.PlaybackPath is not null && File.Exists(lecture.PlaybackPath),
            lecture.AudioSha256 is not null && lecture.PlaybackPath is null,
            duplicate,
            noteCount,
            bookmarkCount,
            label,
            detail,
            lecture.Rev,
            lecture.SyncedRev);
    }

    private static (string Label, string Detail) SyncLabel(LectureEntity lecture)
    {
        if (lecture.SyncedRev is null)
        {
            return ("Local", "Nu a fost încă trimis la server");
        }

        if (lecture.Rev > lecture.SyncedRev)
        {
            return ("Modificat local", $"rev {lecture.Rev} / server {lecture.SyncedRev}");
        }

        if (lecture.AudioSha256 is not null && lecture.PlaybackPath is null)
        {
            return ("Audio în așteptare", "Se descarcă la următoarea sincronizare");
        }

        return ("Sincronizat", $"rev {lecture.SyncedRev}");
    }

    private void Touch(CourseEntity entity)
    {
        entity.UpdatedAt = _clock();
        if (entity.SyncedRev is not null)
        {
            entity.Rev += 1;
        }
    }

    private void Touch(LectureEntity entity)
    {
        entity.UpdatedAt = _clock();
        if (entity.SyncedRev is not null)
        {
            entity.Rev += 1;
        }
    }

    private void Touch(NoteEntity entity)
    {
        entity.UpdatedAt = _clock();
        if (entity.SyncedRev is not null)
        {
            entity.Rev += 1;
        }
    }

    /// <summary>
    /// RAG maintenance must never make a note save fail. The index is rebuilt on
    /// demand as well, so a missed incremental update is recoverable.
    /// </summary>
    private static async Task IndexSafeAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception)
        {
            // The local index is a derived cache; original data is untouched.
        }
    }

    private void Touch(BookmarkEntity entity)
    {
        entity.UpdatedAt = _clock();
        if (entity.SyncedRev is not null)
        {
            entity.Rev += 1;
        }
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

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Truncate(string text) =>
        text.Length <= 80 ? text : text[..77] + "…";
}
