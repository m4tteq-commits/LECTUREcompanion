using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;
using Xunit.Abstractions;

namespace LectureCompanion.Tests;

/// <summary>
/// Opt-in test against the real ZimaOS server. It only runs when
/// <c>LC_PAIRING_CODE</c> (and the expected Android lecture values) are set.
/// The pairing is approved externally through the admin API; this test never
/// approves itself and never has the admin token.
/// </summary>
public sealed class SyncApiIntegrationTests(ITestOutputHelper output)
{
    private const string DefaultPin =
        "9880673346530c3a3fd44e88ef62af48ce0e9a2d1a867986512ff75d44e12c82";

    [Fact]
    public async Task Real_zimaos_pull_imports_android_audio_and_notes()
    {
        var server = Environment.GetEnvironmentVariable("LC_SERVER");
        var code = Environment.GetEnvironmentVariable("LC_PAIRING_CODE");
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(code))
        {
            output.WriteLine(
                "Opt-in test skipped. Set LC_SERVER, LC_PAIRING_CODE, LC_EXPECT_* (and optionally LC_USE_APP_PROFILE=1).");
            return;
        }

        var portText = Environment.GetEnvironmentVariable("LC_PORT") ?? "18443";
        var pin = Environment.GetEnvironmentVariable("LC_PIN") ?? DefaultPin;
        var expectedLecture = Environment.GetEnvironmentVariable("LC_EXPECT_LECTURE");
        var expectedTitle = Environment.GetEnvironmentVariable("LC_EXPECT_TITLE") ?? "Conflict local";
        var expectedSha = Environment.GetEnvironmentVariable("LC_EXPECT_SHA");
        var useAppProfile = Environment.GetEnvironmentVariable("LC_USE_APP_PROFILE") == "1";
        var keepPaired = Environment.GetEnvironmentVariable("LC_KEEP_PAIRED") == "1";
        var verifyRoundTrip = Environment.GetEnvironmentVariable("LC_VERIFY_WINDOWS_ROUNDTRIP") == "1";
        var verifyStudy = Environment.GetEnvironmentVariable("LC_VERIFY_STUDY_MATERIALS") == "1";
        var migratedProfile = Environment.GetEnvironmentVariable("LC_TEST_MIGRATED_PROFILE");

        var serverAddress = ServerAddressParser.Parse(server);
        Assert.IsType<ServerAddressResult.Valid>(serverAddress);
        var baseUrl = ServerAddressParser.WithPort(
            ((ServerAddressResult.Valid)serverAddress).BaseUrl,
            int.Parse(portText));

        IAppPaths paths = !string.IsNullOrWhiteSpace(migratedProfile) ? new WindowsAppPaths(migratedProfile)
            : useAppProfile ? new WindowsAppPaths() : new TestPaths();
        paths.EnsureDirectories();
        var factory = TestDbContextFactory.For(paths.DatabasePath);
        await using (var db = await factory.CreateDbContextAsync())
        {
            await DatabaseInitializer.InitializeAsync(db);
        }

        ISecretStore secrets = useAppProfile ? new DpapiSecretStore(paths) : new MemorySecretStore();
        ISettingsService settings = useAppProfile
            ? new JsonSettingsService(paths)
            : new MemorySettingsService();
        var current = await settings.LoadAsync();
        await settings.SaveAsync(current with
        {
            ServerUrl = ((ServerAddressResult.Valid)serverAddress).BaseUrl,
            ServerPort = int.Parse(portText),
            TlsCaPin = pin,
            OfflineOnly = false,
            AutomaticSync = true,
            SyncOnWifiOnly = false,
        });

        var media = new MediaLibrary(paths, settings);
        var library = new LibraryService(factory, media);
        using var api = new HttpSyncApi();
        using var sync = new SyncService(
            factory,
            media,
            settings,
            secrets,
            api,
            new NoopNetworkStatus());

        var overview = await sync.GetOverviewAsync();
        if (!overview.Paired)
        {
            var pairing = await sync.PairAsync(baseUrl, pin, code);
            if (pairing is PairingReport.Pending pending)
            {
                var pairingFile = Path.Combine(Path.GetTempPath(), "lc-pairing-id.txt");
                await File.WriteAllTextAsync(pairingFile, pending.PairingId);
                output.WriteLine($"Pairing pending. Approve {pending.PairingId} externally.");

                var deadline = DateTimeOffset.UtcNow.AddMinutes(3);
                while (DateTimeOffset.UtcNow < deadline)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2));
                    pairing = await sync.CheckPairingAsync();
                    if (pairing is not PairingReport.Pending)
                    {
                        break;
                    }
                }
            }

            Assert.IsType<PairingReport.Paired>(pairing);
        }

        overview = await sync.GetOverviewAsync();
        Assert.True(overview.Paired, overview.LastError ?? overview.LastStatus);

        var report = await sync.SyncNowAsync(manual: true);
        output.WriteLine(
            $"Sync: status={report.Status} pulled={report.Pulled} pushed={report.Pushed} " +
            $"uploaded={report.Uploaded} downloaded={report.Downloaded} message={report.Message}");
        Assert.True(report.Ok, report.Message ?? report.Status);
        if (migratedProfile is not null)
        {
            await using var migratedDb = await factory.CreateDbContextAsync();
            var oldNote = await migratedDb.Notes.SingleAsync(x => x.Id == "upgrade-note");
            Assert.Equal(750L, oldNote.TimestampMs);
            Assert.NotNull(oldNote.SyncedRev);
            output.WriteLine("WINDOWS_MIGRATED_NOTE_SYNCED_TO_ZIMAOS");
        }

        var lectures = await library.GetLecturesAsync(new LectureQuery(IncludeArchived: true));
        var target = string.IsNullOrWhiteSpace(expectedLecture)
            ? lectures.FirstOrDefault(l => l.Title == expectedTitle)
            : lectures.FirstOrDefault(l => l.Id == expectedLecture);
        Assert.True(
            target is not null,
            $"Expected lecture not found. Local titles: {string.Join(" | ", lectures.Select(l => $"{l.Id}:{l.Title}"))}");

        var detail = await library.GetLectureDetailAsync(target!.Id);
        Assert.NotNull(detail);
        Assert.Equal(expectedTitle, detail!.Lecture.Title);
        Assert.True(detail.Lecture.HasLocalAudio, "Audio was not downloaded.");
        Assert.False(detail.Lecture.PendingAudioDownload);
        Assert.True(detail.Notes.Count >= 2, $"Expected at least 2 notes, got {detail.Notes.Count}.");
        Assert.Contains(detail.Notes, note => note.TimestampMs is not null);

        Assert.NotNull(detail.AudioPath);
        Assert.True(File.Exists(detail.AudioPath), detail.AudioPath);
        var (sha, size) = await MediaLibrary.ComputeSha256Async(detail.AudioPath!);
        if (!string.IsNullOrWhiteSpace(expectedSha))
        {
            Assert.Equal(expectedSha, sha);
        }

        if (long.TryParse(
                Environment.GetEnvironmentVariable("LC_EXPECT_SIZE"),
                out var expectedSize))
        {
            Assert.Equal(expectedSize, size);
        }

        output.WriteLine(
            $"Lecture '{detail.Lecture.Title}' audio={detail.AudioPath} sha={sha} size={size} " +
            $"notes={detail.Notes.Count} bookmarks={detail.Bookmarks.Count}");

        var label = "Verificat pe Windows 11 " + DateTimeOffset.Now.ToString("HH:mm:ss");
        if (verifyRoundTrip)
        {
            Assert.Contains(detail.Bookmarks, item => item.Label == "LC080 Android bookmark" && item.TimestampMs == 750);
            await library.CreateNoteAsync(target.Id, "LC080 Windows note", 1250, "quick");
        }
        if (verifyStudy) await SeedStudyMaterialsAsync(factory, paths, target.Id);
        var bookmarkId = await library.CreateBookmarkAsync(target.Id, label, 1500, "important");
        var windowsPush = await sync.SyncNowAsync(manual: true);
        Assert.True(windowsPush.Ok, windowsPush.Message);
        if (verifyStudy)
        {
            await using var studyDb = await factory.CreateDbContextAsync();
            var materials = await studyDb.StudyMaterialSync.Where(x => x.LectureId == target.Id).ToListAsync();
            Assert.Equal(6, materials.Count);
            Assert.All(materials, material => Assert.NotNull(material.SyncedRev));
            foreach (var material in materials.OrderBy(x => x.Kind))
            {
                output.WriteLine($"WINDOWS_STUDY {material.Kind} {material.Sha256} {material.SizeBytes}");
            }
            var repeat = await sync.SyncNowAsync(manual: true);
            Assert.True(repeat.Ok, repeat.Message);
            Assert.Equal(0, repeat.Pushed);
            Assert.Equal(0, repeat.Uploaded);
            var segment = await studyDb.AiTranscriptSegments.SingleAsync(x => x.TranscriptId == target.Id);
            segment.TextEdited = "Transcriere revizuită offline";
            segment.UpdatedAt++;
            await studyDb.SaveChangesAsync();
            var incremental = await sync.SyncNowAsync(manual: true);
            Assert.True(incremental.Ok, incremental.Message);
            Assert.Equal(1, incremental.Pushed);
            Assert.Equal(1, incremental.Uploaded);
            var revised = await studyDb.StudyMaterialSync.AsNoTracking().SingleAsync(x => x.LectureId == target.Id && x.Kind == "transcript");
            output.WriteLine($"WINDOWS_STUDY {revised.Kind} {revised.Sha256} {revised.SizeBytes}");
            output.WriteLine("WINDOWS_STUDY_INCREMENTAL_ONE_BLOB");
        }

        detail = await library.GetLectureDetailAsync(target.Id);
        var bookmark = detail!.Bookmarks.Single(b => b.Id == bookmarkId);
        Assert.False(bookmark.Pending, "The bookmark was not acknowledged by the server.");
        using (var db = await factory.CreateDbContextAsync())
        {
            var row = await db.Bookmarks.AsNoTracking().SingleAsync(b => b.Id == bookmarkId);
            Assert.NotNull(row.SyncedRev);
            Assert.True(row.SyncedRev > 0);
        }

        output.WriteLine($"Bookmark '{label}' pushed and acknowledged.");

        if (!keepPaired)
        {
            Assert.True(await sync.UnpairAsync());
        }

        if (!useAppProfile)
        {
            if (paths is TestPaths temporaryPaths) temporaryPaths.Dispose();
        }
    }

    private static async Task SeedStudyMaterialsAsync(IDbContextFactory<LectureCompanionDbContext> factory, IAppPaths paths, string id)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var pdf = Path.Combine(paths.RootDirectory, "acceptance-study.pdf");
        QuestPDF.Settings.License = LicenseType.Community;
        Document.Create(document => document.Page(page => page.Content().Text("Probă PDF de studiu"))).GeneratePdf(pdf);
        var (sha, bytes) = await MediaLibrary.ComputeSha256Async(pdf);
        await using var db = await factory.CreateDbContextAsync();
        db.AiTranscripts.Add(new AiTranscriptEntity
        {
            Id = id, LectureId = id, JobId = id, ModelId = "fixture-whisper", Language = "ro",
            Status = AiTranscriptEntity.StateCompleted, CreatedAt = now, UpdatedAt = now,
        });
        db.AiTranscriptSegments.Add(new AiTranscriptSegmentEntity
        {
            Id = id, TranscriptId = id, StartMs = 1250, EndMs = 2000, TextRaw = "Transcriere de probă",
            CreatedAt = now, UpdatedAt = now,
        });
        var refs = System.Text.Json.JsonSerializer.Serialize(new[] { id });
        db.AiLessonGenerations.Add(new AiLessonGenerationEntity
        {
            Id = id, LectureId = id, TranscriptId = id, JobId = id, ModelId = "fixture-qwen",
            Level = "standard", Style = "standard", PromptVersion = "fixture",
            Status = AiLessonGenerationEntity.StateCompleted, CreatedAt = now, UpdatedAt = now,
            DocumentJson = $$"""{"title":"Lecție de probă","keyPoints":[{"text":"O idee din curs","origin":"course","sourceSegmentIds":{{refs}}}]}""",
        });
        db.StudyFlashcards.Add(new StudyFlashcardEntity
        {
            Id = id, LectureId = id, Category = "acceptance", Question = "Ce am verificat?", Answer = "Proveniența",
            CreatedAt = now, UpdatedAt = now, SourceSegmentIdsJson = refs,
        });
        db.StudyQuizzes.Add(new StudyQuizEntity
        {
            Id = id, LectureId = id, Title = "Quiz de probă", Category = "acceptance", QuestionCount = 1,
            CreatedAt = now, UpdatedAt = now,
        });
        db.StudyQuizQuestions.Add(new StudyQuizQuestionEntity
        {
            Id = id, QuizId = id, Kind = "free_text", Prompt = "Unde rulează AI?", CorrectAnswer = "Windows", SourceSegmentIdsJson = refs,
        });
        db.StudyQuizAttempts.Add(new StudyQuizAttemptEntity
        {
            Id = id, QuizId = id, LectureId = id, StartedAt = now, CompletedAt = now,
            Score = 1, MaxScore = 1, CorrectCount = 1, QuestionCount = 1, CreatedAt = now,
        });
        db.StudyQuizAnswers.Add(new StudyQuizAnswerEntity
        {
            Id = id, AttemptId = id, QuestionId = id, AnswerText = "Windows", IsCorrect = true, AwardedPoints = 1, CreatedAt = now,
        });
        db.PdfExports.Add(new PdfExportEntity
        {
            Id = id, LectureId = id, LessonGenerationId = id, Template = "fixture", FileName = "acceptance-study.pdf",
            FilePath = pdf, Sha256 = sha, SizeBytes = bytes, PageCount = 1, CreatedAt = now,
        });
        await db.SaveChangesAsync();
    }
}
