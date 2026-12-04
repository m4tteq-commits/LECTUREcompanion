using System.Security.Cryptography;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data.Sync;
using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class SyncEngineTests : IDisposable
{
    private readonly TestHarness _h = new();

    [Fact]
    public async Task Push_creates_server_entities_and_marks_local_rows_synced()
    {
        var courseId = await _h.Library.CreateCourseAsync("Materie", "C1", null, null, "tag", null);
        var lectureId = await _h.Library.CreateLectureAsync(courseId, "Lecție", 1000, null);
        var noteId = await _h.Library.CreateNoteAsync(lectureId, "Notă", 500, "quick");

        var report = await _h.Sync.SyncNowAsync(manual: true);

        Assert.True(report.Ok, report.Message);
        Assert.Equal(3, report.Pushed);
        Assert.Equal(1, _h.Api.Count("course"));
        Assert.Equal(1, _h.Api.Count("lecture"));
        Assert.Equal(1, _h.Api.Count("note"));
        using (var noteJson = System.Text.Json.JsonDocument.Parse(_h.Api.Payload("note", noteId)!))
        {
            Assert.Equal("Notă", noteJson.RootElement.GetProperty("body").GetString());
        }
        Assert.Equal((1L, false), _h.Api.Get("course", courseId));
        Assert.Equal((1L, false), _h.Api.Get("lecture", lectureId));
        Assert.Equal((1L, false), _h.Api.Get("note", noteId));

        var overview = await _h.Sync.GetOverviewAsync();
        Assert.Equal(0, overview.PendingOps);
        await using var db = _h.Factory.CreateDbContext();
        Assert.Equal(1, db.Courses.Single(c => c.Id == courseId).SyncedRev);
        Assert.Empty(db.SyncOutbox);
    }

    [Fact]
    public async Task Pull_imports_android_recording_notes_and_verified_audio()
    {
        var fixture = SeedAndroidLecture();
        _h.Api.AddBlob(fixture.AudioSha, fixture.AudioBytes);

        var report = await _h.Sync.SyncNowAsync(manual: true);

        Assert.True(report.Ok, report.Message);
        Assert.Equal(4, report.Pulled);
        Assert.Equal(1, report.Downloaded);

        var detail = await _h.Library.GetLectureDetailAsync(fixture.LectureId);
        Assert.NotNull(detail);
        Assert.Equal("Conflict local", detail!.Lecture.Title);
        Assert.Equal("Materie Android", detail.Course!.Title);
        Assert.Equal(2, detail.Notes.Count);
        Assert.True(detail.Lecture.HasLocalAudio);
        Assert.False(detail.Lecture.PendingAudioDownload);

        await using var db = _h.Factory.CreateDbContext();
        var lecture = db.Lectures.Single(l => l.Id == fixture.LectureId);
        Assert.NotNull(lecture.PlaybackPath);
        Assert.True(File.Exists(lecture.PlaybackPath));
        Assert.Equal(fixture.AudioSha, await ShaAsync(lecture.PlaybackPath!));
        Assert.Equal(fixture.AudioBytes.Length, new FileInfo(lecture.PlaybackPath!).Length);
        Assert.Equal(1, _h.Api.DownloadCalls);
    }

    [Fact]
    public async Task Download_resumes_from_the_part_file_and_keeps_the_same_hash()
    {
        var fixture = SeedAndroidLecture();
        _h.Api.AddBlob(fixture.AudioSha, fixture.AudioBytes);
        var paths = await _h.Media.DownloadPathsAsync(fixture.LectureId);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.PartFile)!);
        await File.WriteAllBytesAsync(paths.PartFile, fixture.AudioBytes.Take(100).ToArray());

        var report = await _h.Sync.SyncNowAsync(manual: true);

        Assert.True(report.Ok, report.Message);
        Assert.Equal(1, report.Downloaded);
        Assert.False(File.Exists(paths.PartFile));
        Assert.True(File.Exists(paths.TargetFile));
        Assert.Equal(fixture.AudioSha, await ShaAsync(paths.TargetFile));
        Assert.Equal(1, _h.Api.DownloadCalls);
    }

    [Fact]
    public async Task Checksum_mismatch_never_attaches_the_audio()
    {
        var fixture = SeedAndroidLecture();
        _h.Api.AddBlob(fixture.AudioSha, fixture.AudioBytes);
        _h.Api.WrongDownloadBytes = true;

        var report = await _h.Sync.SyncNowAsync(manual: true);

        Assert.True(report.Ok, report.Message);
        Assert.Equal(0, report.Downloaded);
        var detail = await _h.Library.GetLectureDetailAsync(fixture.LectureId);
        Assert.NotNull(detail);
        Assert.False(detail!.Lecture.HasLocalAudio);
        Assert.True(detail.Lecture.PendingAudioDownload);
        var paths = await _h.Media.DownloadPathsAsync(fixture.LectureId);
        Assert.False(File.Exists(paths.TargetFile));
        Assert.False(File.Exists(paths.PartFile));
    }

    [Fact]
    public async Task Conflict_is_visible_and_keep_local_requeues_without_data_loss()
    {
        var courseId = await _h.Library.CreateCourseAsync("Materie", null, null, null, null, null);
        await _h.Sync.SyncNowAsync(manual: true);

        await _h.Library.UpdateCourseAsync(courseId, "Titlu local", null, null, null, null, null);
        _h.Api.Seed(
            "course",
            courseId,
            SyncPayloadMapper.Course(new Data.Entities.CourseEntity
            {
                Id = courseId,
                Title = "Titlu server",
                CreatedAt = 1,
                UpdatedAt = 2,
                Rev = 5,
                SyncedRev = 5,
            }),
            rev: 5);

        var report = await _h.Sync.SyncNowAsync(manual: true);

        Assert.True(report.Ok, report.Message);
        var conflicts = await _h.Sync.GetConflictsAsync();
        var conflict = Assert.Single(conflicts);
        Assert.Equal("Titlu local", conflict.Title);
        Assert.Contains("Titlu server", conflict.ServerPayload);

        Assert.True(await _h.Sync.ResolveConflictAsync("course", courseId, keepLocal: true));
        Assert.Empty(await _h.Sync.GetConflictsAsync());

        var second = await _h.Sync.SyncNowAsync(manual: true);
        Assert.True(second.Ok, second.Message);
        Assert.Contains("Titlu local", _h.Api.Payload("course", courseId));
        await using var db = _h.Factory.CreateDbContext();
        Assert.Equal("Titlu local", db.Courses.Single(c => c.Id == courseId).Title);
        Assert.Empty(db.SyncConflicts);
    }

    [Fact]
    public async Task Offline_sync_keeps_local_data_and_pending_outbox()
    {
        var courseId = await _h.Library.CreateCourseAsync("Offline", null, null, null, null, null);
        _h.Api.Offline = true;

        var report = await _h.Sync.SyncNowAsync(manual: true);

        Assert.Equal(SyncStates.Offline, report.Status);
        Assert.NotNull(await _h.Library.GetCourseAsyncForTest(courseId));
        var overview = await _h.Sync.GetOverviewAsync();
        Assert.True(overview.PendingOps >= 1);
        Assert.Equal(SyncStates.Offline, overview.LastStatus);

        _h.Api.Offline = false;
        var recovered = await _h.Sync.SyncNowAsync(manual: true);
        Assert.True(recovered.Ok, recovered.Message);
        Assert.Equal(1, _h.Api.Count("course"));
    }

    [Fact]
    public async Task Pairing_check_and_unpair_update_the_secure_store()
    {
        await _h.Secrets.DeleteAsync("device-token");
        var pending = await _h.Sync.PairAsync("https://example.test", null, "123456");
        Assert.IsType<PairingReport.Pending>(pending);

        var paired = await _h.Sync.CheckPairingAsync();
        Assert.IsType<PairingReport.Paired>(paired);
        Assert.Equal("device-token", await _h.Secrets.LoadAsync("device-token"));
        var overview = await _h.Sync.GetOverviewAsync();
        Assert.True(overview.Paired);
        Assert.Equal("device-1", overview.DeviceId);

        await _h.Sync.UnpairAsync();
        Assert.Null(await _h.Secrets.LoadAsync("device-token"));
        Assert.False((await _h.Sync.GetOverviewAsync()).Paired);
    }

    [Fact]
    public async Task Pull_applies_two_revisions_of_the_same_lecture_in_one_batch()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var courseId = UuidV7.NewId(now);
        var lectureId = UuidV7.NewId(now + 1);
        _h.Api.Seed("course", courseId, Payload(now, courseId, "course", new JsonObject
        {
            ["title"] = "Materie revizuită",
        }));
        _h.Api.Seed("lecture", lectureId, Payload(now, lectureId, "lecture", new JsonObject
        {
            ["course_id"] = courseId,
            ["title"] = "Titlu inițial",
            ["recorded_at"] = SyncPayloadMapper.Iso(now),
            ["duration_ms"] = 1000,
            ["state"] = "recorded",
        }), rev: 1);
        _h.Api.Seed("lecture", lectureId, Payload(now, lectureId, "lecture", new JsonObject
        {
            ["course_id"] = courseId,
            ["title"] = "Titlu după conflict",
            ["recorded_at"] = SyncPayloadMapper.Iso(now),
            ["duration_ms"] = 1000,
            ["state"] = "recorded",
        }), rev: 2);

        var report = await _h.Sync.SyncNowAsync(manual: true);

        Assert.True(report.Ok, report.Message);
        var detail = await _h.Library.GetLectureDetailAsync(lectureId);
        Assert.NotNull(detail);
        Assert.Equal("Titlu după conflict", detail!.Lecture.Title);
        await using var db = _h.Factory.CreateDbContext();
        Assert.Equal(1, db.Lectures.Count(l => l.Id == lectureId));
    }

    private AndroidFixture SeedAndroidLecture()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var courseId = UuidV7.NewId(now);
        var lectureId = UuidV7.NewId(now + 1);
        var note1 = UuidV7.NewId(now + 2);
        var note2 = UuidV7.NewId(now + 3);
        var audio = new byte[4096];
        RandomNumberGenerator.Fill(audio);
        var sha = Convert.ToHexString(SHA256.HashData(audio)).ToLowerInvariant();

        _h.Api.Seed("course", courseId, Payload(now, courseId, "course", new JsonObject
        {
            ["title"] = "Materie Android",
            ["code"] = "AND-1",
            ["professor"] = "Prof. Android",
            ["semester"] = "Semestrul 1",
            ["color_argb"] = null,
        }));

        _h.Api.Seed("lecture", lectureId, Payload(now, lectureId, "lecture", new JsonObject
        {
            ["course_id"] = courseId,
            ["title"] = "Conflict local",
            ["recorded_at"] = SyncPayloadMapper.Iso(now),
            ["held_at"] = SyncPayloadMapper.Iso(now),
            ["duration_ms"] = 2000,
            ["state"] = "recorded",
            ["interrupted"] = false,
            ["audio_sha256"] = sha,
            ["audio_size_bytes"] = audio.Length,
            ["audio_mime_type"] = "audio/mp4",
            ["audio_filename"] = "lecture.m4a",
        }));

        _h.Api.Seed("note", note1, Payload(now + 4, note1, "note", new JsonObject
        {
            ["lecture_id"] = lectureId,
            ["body"] = "Notă sincronizată cu ZimaOS",
            ["text"] = "Notă sincronizată cu ZimaOS",
            ["timestamp_ms"] = 500,
            ["kind"] = "quick",
        }));

        _h.Api.Seed("note", note2, Payload(now + 5, note2, "note", new JsonObject
        {
            ["lecture_id"] = lectureId,
            ["body"] = "Notă creată offline",
            ["text"] = "Notă creată offline",
            ["timestamp_ms"] = 900,
            ["kind"] = "quick",
        }));

        return new AndroidFixture(courseId, lectureId, sha, audio);
    }

    private static string Payload(long now, string id, string type, JsonObject fields)
    {
        var common = new JsonObject
        {
            ["id"] = id,
            ["schema_version"] = 1,
            ["created_at"] = SyncPayloadMapper.Iso(now),
            ["updated_at"] = SyncPayloadMapper.Iso(now),
            ["deleted_at"] = null,
            ["rev"] = 1,
            ["origin"] = "user",
            ["tags"] = new JsonArray(),
            ["type"] = type,
        };
        foreach (var (key, value) in fields)
        {
            common[key] = value?.DeepClone();
        }

        return common.ToJsonString();
    }

    private static async Task<string> ShaAsync(string path)
    {
        var (sha, _) = await MediaLibrary.ComputeSha256Async(path);
        return sha;
    }

    private sealed record AndroidFixture(
        string CourseId,
        string LectureId,
        string AudioSha,
        byte[] AudioBytes);

    public void Dispose() => _h.Dispose();
}

internal static class LibraryServiceTestExtensions
{
    public static async Task<CourseInfo?> GetCourseAsyncForTest(
        this ILibraryService library,
        string id)
    {
        var courses = await library.GetCoursesAsync(includeArchived: true);
        return courses.FirstOrDefault(c => c.Id == id);
    }
}
