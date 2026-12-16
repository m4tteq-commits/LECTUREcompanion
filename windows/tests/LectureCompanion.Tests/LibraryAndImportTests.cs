using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class LibraryServiceTests : IDisposable
{
    private readonly TestHarness _h = new(paired: false);

    [Fact]
    public async Task Crud_persists_across_restart_and_keeps_parent_order()
    {
        var semesterId = await _h.Library.CreateSemesterAsync("Semestrul 1 2026–2027", null, null);
        var courseId = await _h.Library.CreateCourseAsync(
            "Energetică",
            "EN-101",
            "Prof. Popescu",
            "Semestrul 1 2026–2027",
            "examen, laborator",
            0xFF3366);
        var lectureId = await _h.Library.CreateLectureAsync(
            courseId,
            "Arhitectura calculatoarelor",
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            "curs");
        await _h.Library.CreateNoteAsync(lectureId, "De verificat formula randamentului.", 500, "unclear");
        await _h.Library.CreateBookmarkAsync(lectureId, "Formula cheie", 900, "important");

        // "Restart": a new factory and service over the same files.
        var factory = TestDbContextFactory.For(_h.Paths.DatabasePath);
        var library = new LibraryService(factory, _h.Media);
        var detail = await library.GetLectureDetailAsync(lectureId);

        Assert.NotNull(detail);
        Assert.Equal("Arhitectura calculatoarelor", detail!.Lecture.Title);
        Assert.Equal("Energetică", detail.Course!.Title);
        Assert.Single(detail.Notes);
        Assert.Single(detail.Bookmarks);
        Assert.Equal(1, Assert.Single(await library.GetSemestersAsync()).CourseCount);
        Assert.Equal(1, Assert.Single(await library.GetCoursesAsync()).LectureCount);
    }

    [Fact]
    public async Task Editing_a_synced_row_increments_rev_but_local_rows_stay_at_zero()
    {
        var courseId = await _h.Library.CreateCourseAsync("Materie", null, null, null, null, null);
        await using (var db = _h.Factory.CreateDbContext())
        {
            var course = db.Courses.Single(c => c.Id == courseId);
            course.Rev = 3;
            course.SyncedRev = 3;
            await db.SaveChangesAsync();
        }

        await _h.Library.UpdateCourseAsync(courseId, "Materie editată", null, null, null, null, null);

        await using var read = _h.Factory.CreateDbContext();
        var updated = read.Courses.Single(c => c.Id == courseId);
        Assert.Equal(4, updated.Rev);
        Assert.Equal(3, updated.SyncedRev);

        var localId = await _h.Library.CreateCourseAsync("Local", null, null, null, null, null);
        await _h.Library.UpdateCourseAsync(localId, "Local editat", null, null, null, null, null);
        await using var read2 = _h.Factory.CreateDbContext();
        Assert.Equal(0, read2.Courses.Single(c => c.Id == localId).Rev);
    }

    [Fact]
    public async Task Archive_and_restore_filter_the_library()
    {
        var lectureId = await _h.Library.CreateLectureAsync(null, "Lecție", 1000, null);

        await _h.Library.SetLectureArchivedAsync(lectureId, true);
        Assert.Empty(await _h.Library.GetLecturesAsync(new LectureQuery()));
        Assert.Single(await _h.Library.GetLecturesAsync(new LectureQuery(IncludeArchived: true)));

        await _h.Library.SetLectureArchivedAsync(lectureId, false);
        var item = Assert.Single(await _h.Library.GetLecturesAsync(new LectureQuery()));
        Assert.False(item.Archived);
    }

    [Fact]
    public async Task Unsynced_delete_removes_the_row_and_moves_media_to_trash()
    {
        var lectureId = await _h.Library.CreateLectureAsync(null, "De șters", 1000, null);
        var dir = await _h.Media.LectureDirectoryAsync(lectureId);
        await File.WriteAllTextAsync(Path.Combine(dir, "audio.m4a"), "x");

        await _h.Library.DeleteLectureAsync(lectureId);

        Assert.Null(await _h.Library.GetLectureDetailAsync(lectureId));
        Assert.False(Directory.Exists(dir));
        Assert.True(Directory.Exists(Path.Combine(_h.Paths.DefaultMediaDirectory, ".trash")));
    }

    [Fact]
    public async Task Synced_delete_is_a_tombstone_and_restorable()
    {
        var lectureId = await _h.Library.CreateLectureAsync(null, "Sincronizată", 1000, null);
        await using (var db = _h.Factory.CreateDbContext())
        {
            var lecture = db.Lectures.Single(l => l.Id == lectureId);
            lecture.Rev = 1;
            lecture.SyncedRev = 1;
            await db.SaveChangesAsync();
        }

        await _h.Library.DeleteLectureAsync(lectureId);
        Assert.Null(await _h.Library.GetLectureDetailAsync(lectureId));

        await _h.Library.RestoreLectureAsync(lectureId);
        Assert.NotNull(await _h.Library.GetLectureDetailAsync(lectureId));
    }

    [Fact]
    public async Task Full_text_search_finds_courses_lectures_and_notes_without_diacritics()
    {
        var courseId = await _h.Library.CreateCourseAsync(
            "Energetică",
            null,
            "Prof. Ionescu",
            null,
            "examen",
            null);
        var lectureId = await _h.Library.CreateLectureAsync(
            courseId,
            "Arhitectura calculatoarelor",
            1000,
            "curs");
        await _h.Library.CreateNoteAsync(
            lectureId,
            "De verificat formula randamentului termic.",
            null,
            "quick");

        var courses = await _h.Library.SearchAsync("energetica");
        var lectures = await _h.Library.SearchAsync("arhitectura");
        var notes = await _h.Library.SearchAsync("randament");

        Assert.Contains(courses, h => h.EntityId == courseId);
        Assert.Contains(lectures, h => h.EntityId == lectureId);
        Assert.Contains(notes, h => h.LectureId == lectureId && h.EntityType == "Notiță");
        Assert.Empty(await _h.Library.SearchAsync("(no-match)"));
    }

    [Fact]
    public async Task Search_excludes_archived_rows_by_default()
    {
        var lectureId = await _h.Library.CreateLectureAsync(null, "Lecție arhivată", 1000, null);
        await _h.Library.SetLectureArchivedAsync(lectureId, true);

        Assert.Empty(await _h.Library.SearchAsync("arhivata"));
        Assert.Single(await _h.Library.SearchAsync("arhivata", includeArchived: true));
    }

    [Fact]
    public async Task Duplicate_lectures_are_flagged_without_deleting_data()
    {
        var courseId = await _h.Library.CreateCourseAsync("Materie", null, null, null, null, null);
        var first = await _h.Library.CreateLectureAsync(courseId, "Aceeași lecție", 1_000_000, null);
        var second = await _h.Library.CreateLectureAsync(courseId, "Aceeași lecție", 1_000_100, null);

        var items = await _h.Library.GetLecturesAsync(new LectureQuery());
        var groups = await _h.Library.GetDuplicateGroupsAsync();

        Assert.Equal(2, items.Count(i => i.IsDuplicate));
        Assert.Single(groups);
        Assert.Contains(groups[0].Lectures, l => l.Id == first);
        Assert.Contains(groups[0].Lectures, l => l.Id == second);
    }

    [Fact]
    public async Task Dashboard_reflects_real_local_state_and_marks_ai_unconfigured()
    {
        await _h.Library.CreateCourseAsync("Materie", null, null, null, null, null);
        var lectureId = await _h.Library.CreateLectureAsync(null, "Lecție", 1000, null);
        await _h.Library.CreateNoteAsync(lectureId, "notă", null, "quick");

        var dashboard = await _h.Library.GetDashboardAsync();

        Assert.Equal(1, dashboard.ActiveCourses);
        Assert.Equal(1, dashboard.Lectures);
        Assert.Equal(1, dashboard.Notes);
        Assert.False(dashboard.AiConfigured);
        Assert.True(dashboard.Storage.FreeBytes > 0);
        Assert.NotEmpty(dashboard.RecentLectures);
    }

    public void Dispose() => _h.Dispose();
}

public sealed class ImportServiceTests : IDisposable
{
    private readonly TestHarness _h = new(paired: false);

    [Fact]
    public async Task Audio_import_copies_and_hashes_without_touching_the_source()
    {
        var source = Fixtures.WriteWav(_h.Paths.RootDirectory, 1500);
        var originalBytes = await File.ReadAllBytesAsync(source);

        var result = await _h.Import.ImportAudioAsync(
            source,
            null,
            "Import local",
            "audio, test");

        Assert.True(result.Created);
        var detail = await _h.Library.GetLectureDetailAsync(result.LectureId);
        Assert.NotNull(detail);
        Assert.Equal("Import local", detail!.Lecture.Title);
        Assert.InRange(detail.Lecture.DurationMs, 1490, 1510);
        Assert.True(detail.Lecture.HasLocalAudio);
        Assert.Contains("audio", detail.Lecture.Tags);
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(source));

        await using var db = _h.Factory.CreateDbContext();
        var lecture = db.Lectures.Single(l => l.Id == result.LectureId);
        Assert.NotNull(lecture.PlaybackPath);
        Assert.False(string.Equals(source, lecture.PlaybackPath, StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(lecture.PlaybackPath));
        var (sha, size) = await MediaLibrary.ComputeSha256Async(lecture.PlaybackPath!);
        Assert.Equal(result.Sha256, sha);
        Assert.Equal(result.SizeBytes, size);
    }

    [Fact]
    public async Task Duplicate_audio_is_not_reimported_silently()
    {
        var source = Fixtures.WriteWav(_h.Paths.RootDirectory, 1000);
        var first = await _h.Import.ImportAudioAsync(source, null, "Prima", null);
        var second = await _h.Import.ImportAudioAsync(source, null, "A doua", null);
        var forced = await _h.Import.ImportAudioAsync(source, null, "A doua", null, allowDuplicate: true);

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.LectureId, second.DuplicateOfLectureId);
        Assert.True(forced.Created);
        Assert.NotEqual(first.LectureId, forced.LectureId);
    }

    [Fact]
    public async Task Wrong_kind_and_invalid_files_are_rejected()
    {
        var lectureId = await _h.Library.CreateLectureAsync(null, "Lecție", 1000, null);
        var wav = Fixtures.WriteWav(_h.Paths.RootDirectory, 1000);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _h.Import.ImportAttachmentAsync(wav, lectureId));

        var fakePdf = Path.Combine(_h.Paths.RootDirectory, "fake.pdf");
        await File.WriteAllTextAsync(fakePdf, "hello");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _h.Import.ImportAttachmentAsync(fakePdf, lectureId));
    }

    [Fact]
    public async Task Attachment_import_replaces_an_incomplete_copy_from_a_previous_attempt()
    {
        var lectureId = await _h.Library.CreateLectureAsync(null, "Lecție", 1000, null);
        var source = Path.Combine(_h.Paths.RootDirectory, "board.png");
        byte[] bytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        await File.WriteAllBytesAsync(source, bytes);
        var (sha, _) = await MediaLibrary.ComputeSha256Async(source);
        var target = await _h.Media.AttachmentFilePathAsync(lectureId, sha, ".png");
        await File.WriteAllBytesAsync(target, bytes[..8]);

        var result = await _h.Import.ImportAttachmentAsync(source, lectureId);

        Assert.True(result.Created);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(target));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(target)!, "*.part"));
    }

    [Fact]
    public async Task Attachment_import_preserves_the_original_file()
    {
        var lectureId = await _h.Library.CreateLectureAsync(null, "Lecție", 1000, null);
        var source = Path.Combine(_h.Paths.RootDirectory, "board.png");
        var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
        await File.WriteAllBytesAsync(source, bytes);

        var result = await _h.Import.ImportAttachmentAsync(source, lectureId);
        var detail = await _h.Library.GetLectureDetailAsync(lectureId);

        Assert.True(result.Created);
        Assert.Single(detail!.Attachments);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(source));
        Assert.Equal(result.Sha256, detail.Attachments[0].Sha256);
        Assert.True(File.Exists(detail.Attachments[0].StoredPath));
    }

    public void Dispose() => _h.Dispose();
}
