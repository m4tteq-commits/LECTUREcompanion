using System.Text.Json;
using System.Text.RegularExpressions;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.LocalAI;
using LectureCompanion.LocalAI.Asr;
using LectureCompanion.LocalAI.Jobs;
using LectureCompanion.LocalAI.Llm;
using LectureCompanion.LocalAI.Models;
using LectureCompanion.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class Phase5LocalAiTests : IDisposable
{
    private readonly List<string> _tempRoots = [];

    private string NewTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "lc-phase5-" + Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsLinux())
            Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        else
            Directory.CreateDirectory(root);
        _tempRoots.Add(root);
        return root;
    }

    [Fact]
    public void Segmenter_short_audio_is_one_chunk()
    {
        var samples = new float[AudioSegmenter.SampleRate * 30];

        var chunks = AudioSegmenter.Plan(samples);

        var chunk = Assert.Single(chunks);
        Assert.Equal(0, chunk.StartSample);
        Assert.Equal(samples.Length, chunk.EndSample);
    }

    [Fact]
    public void Room_filter_attenuates_a_late_tail_without_shifting_the_signal()
    {
        var rate = AudioSegmenter.SampleRate;
        var samples = new float[rate];
        for (var i = 0; i < samples.Length; i++)
        {
            var time = i / (double)rate;
            var envelope = time < 0.18 ? 0.4 : 0.16 * Math.Exp(-(time - 0.18) * 9);
            samples[i] = (float)(envelope * Math.Sin(time * 2 * Math.PI * 750));
        }

        var filtered = samples.ToArray();
        RoomAudioEnhancer.ReduceLateReverb(filtered);

        Assert.Equal(samples.Length, filtered.Length);
        Assert.All(filtered, value => Assert.True(float.IsFinite(value)));
        Assert.True(Energy(filtered, 0, rate / 25) > 0.85 * Energy(samples, 0, rate / 25));
        Assert.True(Energy(filtered, rate / 4, rate / 4) < 0.6 * Energy(samples, rate / 4, rate / 4));
    }

    private static double Energy(float[] data, int start, int count) =>
        data.Skip(start).Take(count).Sum(value => (double)value * value);

    [Fact]
    public void Audible_range_skips_silence_without_moving_the_original_timeline()
    {
        var rate = AudioSegmenter.SampleRate;
        var samples = new float[rate * 40];
        Assert.Null(AudioSegmenter.FindAudibleRange(samples));

        Array.Fill(samples, 0.001f, rate * 35, rate);
        var range = AudioSegmenter.FindAudibleRange(samples);

        Assert.NotNull(range);
        var (offset, length) = range.Value.GetOffsetAndLength(samples.Length);
        Assert.Equal(rate * 35 - rate / 5, offset);
        Assert.Equal(rate + 2 * rate / 5, length);
    }

    [Fact]
    public void Segmenter_picks_the_target_when_several_pauses_have_the_same_energy()
    {
        var samples = new float[AudioSegmenter.SampleRate * 95];
        var chunks = AudioSegmenter.Plan(samples);
        Assert.Equal(45_000, chunks[0].EndMs);
    }

    [Fact]
    public void Segmenter_long_audio_is_contiguous_and_within_limits()
    {
        var samples = new float[AudioSegmenter.SampleRate * 130];
        var minSamples = AudioSegmenter.SampleRate * 20;
        var maxSamples = AudioSegmenter.SampleRate * 60;

        var chunks = AudioSegmenter.Plan(samples);

        Assert.True(chunks.Count >= 2);
        Assert.Equal(0, chunks[0].StartSample);
        Assert.Equal(samples.Length, chunks[^1].EndSample);
        for (var i = 0; i < chunks.Count; i++)
        {
            Assert.True(chunks[i].EndSample > chunks[i].StartSample);
            Assert.True(chunks[i].Length <= maxSamples);
            if (i < chunks.Count - 1)
            {
                Assert.True(chunks[i].Length >= minSamples);
                Assert.Equal(chunks[i].EndSample, chunks[i + 1].StartSample);
                Assert.Equal(i, chunks[i].Index);
            }
        }
    }

    [Fact]
    public void Catalog_is_allowlisted_and_integrity_metadata_is_well_formed()
    {
        Assert.Equal(ModelCatalog.All.Count, ModelCatalog.All.Select(m => m.Id).Distinct(StringComparer.Ordinal).Count());

        foreach (var model in ModelCatalog.All)
        {
            Assert.True(model.Role is AiModelRoles.Asr or AiModelRoles.Llm or AiModelRoles.Embedding);
            Assert.Contains(model.Profile, new[] { "efficient", "balanced", "quality", "search" });
            Assert.False(string.IsNullOrWhiteSpace(model.License));
            Assert.False(string.IsNullOrWhiteSpace(model.LicenseUrl));
            Assert.False(string.IsNullOrWhiteSpace(model.Repository));
            Assert.True(model.MinRamMb > 0);
            Assert.NotEmpty(model.Files);
            Assert.Contains(model.Files, f => f.Name == model.PrimaryFile);

            foreach (var file in model.Files)
            {
                Assert.True(file.SizeBytes > 0);
                Assert.Matches(new Regex("^[0-9a-f]{64}$"), file.Sha256);
                Assert.False(file.Name.Contains("..", StringComparison.Ordinal));
            }
        }

        Assert.Equal(3, ModelCatalog.All.Count(m => m.Role == AiModelRoles.Asr));
        Assert.Equal(3, ModelCatalog.All.Count(m => m.Role == AiModelRoles.Llm));
        Assert.Single(ModelCatalog.All, m => m.Role == AiModelRoles.Embedding);
    }

    [Fact]
    public async Task Split_local_gguf_is_imported_with_the_first_shard_as_primary()
    {
        using var root = new TempAiRoot(this);
        var source = NewTempRoot();
        var first = Path.Combine(source, "custom-00001-of-00002.gguf");
        var second = Path.Combine(source, "custom-00002-of-00002.gguf");
        var fixture = "GGUF0123456789ab"u8.ToArray();
        await File.WriteAllBytesAsync(first, fixture);
        await File.WriteAllBytesAsync(second, fixture);
        var manager = new ModelManager(root.Paths, NullLogger<ModelManager>.Instance);

        var id = await manager.ImportAsync(new AiModelImportRequest(second, AiModelRoles.Embedding), default);

        var reloaded = new ModelManager(root.Paths, NullLogger<ModelManager>.Instance);
        Assert.True(reloaded.IsInstalled(id));
        Assert.Equal(AiModelRoles.Embedding, reloaded.Find(id)?.Role);
        Assert.Equal(Path.GetFileName(first), Path.GetFileName(reloaded.ResolvePrimaryPath(id)));
        Assert.Equal(fixture, await File.ReadAllBytesAsync(second));
        Assert.Null(ModelCatalog.Find(id));
    }

    [Fact]
    public async Task Piper_import_requires_and_preserves_its_voice_configuration()
    {
        using var root = new TempAiRoot(this);
        var source = Path.Combine(NewTempRoot(), "voice.onnx");
        await File.WriteAllBytesAsync(source, new byte[32]);
        var manager = new ModelManager(root.Paths, NullLogger<ModelManager>.Instance);
        var request = new AiModelImportRequest(source, AiModelRoles.Tts);
        await Assert.ThrowsAsync<ArgumentException>(() => manager.ImportAsync(request, default));
        const string config = """{"audio":{"sample_rate":22050},"phoneme_id_map":{"a":[1]}}""";
        await File.WriteAllTextAsync(source + ".json", config);

        var id = await manager.ImportAsync(request, default);
        var model = manager.Find(id);
        Assert.Equal(AiModelRoles.Tts, model?.Role);
        Assert.Equal(2, model?.Files.Count);
        Assert.Equal(config, await File.ReadAllTextAsync(manager.ResolvePrimaryPath(id) + ".json"));
    }

    [Fact]
    public async Task Invalid_model_header_leaves_no_installed_model()
    {
        using var root = new TempAiRoot(this);
        var source = Path.Combine(NewTempRoot(), "invalid.bin");
        await File.WriteAllTextAsync(source, "This is not a Whisper model.");
        var manager = new ModelManager(root.Paths, NullLogger<ModelManager>.Instance);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            manager.ImportAsync(new AiModelImportRequest(source, AiModelRoles.Asr), default));

        Assert.Empty(Directory.EnumerateDirectories(root.Paths.ModelsDirectory));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void Job_store_pause_resume_keeps_checkpoint_and_is_persistent()
    {
        using var root = new TempAiRoot(this);
        var store = new AiJobStore(root.Paths);
        var id = store.Enqueue(AiJobKinds.Transcribe, "whisper-small-q5_1", "lecture-1", new { audioPath = "x.wav" });

        var claimed = store.ClaimNext();
        Assert.NotNull(claimed);
        Assert.Equal(id, claimed!.Id);
        Assert.Equal(AiJobStates.Running, claimed.State);

        store.Progress(id, 0.52, "asr_segment_1_of_2");
        store.SetCheckpoint(id, "{\"completedChunks\":1}");
        store.RequestPause(id);
        store.MarkPaused(id);

        var paused = new AiJobStore(root.Paths).Get(id);
        Assert.NotNull(paused);
        Assert.Equal(AiJobStates.Paused, paused!.State);
        Assert.Equal("{\"completedChunks\":1}", paused.CheckpointJson);
        Assert.False(paused.PauseRequested);

        Assert.True(store.Resume(id));
        var resumed = store.ClaimNext();
        Assert.NotNull(resumed);
        Assert.Equal(id, resumed!.Id);
        Assert.Equal(AiJobStates.Running, resumed.State);
        Assert.Equal("{\"completedChunks\":1}", resumed.CheckpointJson);

        store.SetCheckpoint(id, null);
        store.Complete(id, $"transcript:{id}", "{}");
        var done = store.Get(id);
        Assert.Equal(AiJobStates.Completed, done!.State);
        Assert.Null(done.CheckpointJson);
    }

    [Fact]
    public void Job_store_retry_requeues_a_failed_job()
    {
        using var root = new TempAiRoot(this);
        var store = new AiJobStore(root.Paths);
        var id = store.Enqueue(AiJobKinds.Lesson, "qwen2.5-3b-instruct-q4_k_m", "lecture-1", new { level = "short" });
        Assert.NotNull(store.ClaimNext());

        store.Fail(id, "eroare de test");
        var failed = store.Get(id)!;
        Assert.Equal(AiJobStates.Failed, failed.State);
        Assert.True(failed.Attempts >= 1);

        Assert.True(store.Retry(id));
        var retried = store.Get(id)!;
        Assert.Equal(AiJobStates.Queued, retried.State);
        Assert.Null(retried.Error);

        Assert.NotNull(store.ClaimNext());
        Assert.Equal(AiJobStates.Running, store.Get(id)!.State);
    }

    [Fact]
    public async Task Transcript_import_is_idempotent_and_edits_preserve_raw_text()
    {
        var dbPath = Path.Combine(NewTempRoot(), "library.db");
        await using (var db = LectureCompanionDbContext.Create(dbPath))
        {
            await DatabaseInitializer.InitializeAsync(db);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            db.Lectures.Add(new LectureEntity
            {
                Id = "lecture-1",
                Title = "Curs test",
                RecordedAt = now,
                State = LectureState.Draft,
                CreatedAt = now,
                UpdatedAt = now,
            });
            await db.SaveChangesAsync();
        }

        var service = new TranscriptService(TestDbContextFactory.For(dbPath));
        await service.CreatePendingTranscriptAsync(
            "lecture-1", "job-1", "whisper-small-q5_1", "ro", "manual", "sha", "audio.wav");

        var result = new AiTranscriptionResult(
            "ro", "manual", "whisper-small-q5_1", "sha", 30_000,
            [
                new AiTranscriptSegment("s1", 0, 0, 10_000, "primul segment", 0.9f, false, "ro"),
                new AiTranscriptSegment("s2", 1, 10_000, 20_000, "al doilea segment", 0.4f, true, "ro"),
            ],
            [new AiTranscriptChunk(0, 0, 30_000, "completed", 100, null)],
            10, 500, 60, "CPU", 100, null, null);

        var imported = await service.ImportTranscriptionAsync("lecture-1", "job-1", result);
        Assert.NotNull(imported);

        var secondImport = await service.ImportTranscriptionAsync("lecture-1", "job-1", result with
        {
            Segments = [new AiTranscriptSegment("s9", 0, 0, 5000, "duplicat", null, false, "ro")],
        });
        Assert.Equal(imported!.Id, secondImport!.Id);

        var stored = await service.GetLatestTranscriptAsync("lecture-1");
        Assert.NotNull(stored);
        Assert.Equal(2, stored!.Segments.Count);
        Assert.Contains(stored.Segments, s => s.Id == "s1" && s.TextRaw == "primul segment");
        Assert.DoesNotContain(stored.Segments, s => s.Id == "s9");

        await service.UpdateSegmentTextAsync("s1", "text corectat");
        var edited = await service.GetLatestTranscriptAsync("lecture-1");
        var editedSegment = edited!.Segments.Single(s => s.Id == "s1");
        Assert.Equal("primul segment", editedSegment.TextRaw);
        Assert.Equal("text corectat", editedSegment.TextEdited);

        await service.UpdateSegmentTextAsync("s1", "");
        var reverted = await service.GetLatestTranscriptAsync("lecture-1");
        var revertedSegment = reverted!.Segments.Single(s => s.Id == "s1");
        Assert.Equal("primul segment", revertedSegment.TextRaw);
        Assert.Null(revertedSegment.TextEdited);
    }

    [Fact]
    public async Task Lesson_section_regeneration_updates_only_that_section_and_keeps_history()
    {
        var dbPath = Path.Combine(NewTempRoot(), "library.db");
        await using (var db = LectureCompanionDbContext.Create(dbPath))
        {
            await DatabaseInitializer.InitializeAsync(db);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            db.Lectures.Add(new LectureEntity
            {
                Id = "lecture-2",
                Title = "Curs test 2",
                RecordedAt = now,
                State = LectureState.Draft,
                CreatedAt = now,
                UpdatedAt = now,
            });
            await db.SaveChangesAsync();
        }

        var service = new TranscriptService(TestDbContextFactory.For(dbPath));
        await service.CreatePendingTranscriptAsync(
            "lecture-2", "job-2", "whisper-small-q5_1", "ro", "manual", null, null);
        var transcript = await service.ImportTranscriptionAsync("lecture-2", "job-2", new AiTranscriptionResult(
            "ro", "manual", "whisper-small-q5_1", "", 10_000,
            [new AiTranscriptSegment("seg-1", 0, 0, 10_000, "conținut", 0.9f, false, "ro")],
            [new AiTranscriptChunk(0, 0, 10_000, "completed", 10, null)],
            1, 10, 100, "CPU", 10, null, null));

        var generationId = await service.CreatePendingLessonAsync(
            "lecture-2", transcript!.Id, "job-3", "qwen2.5-3b-instruct-q4_k_m", "short", "lecture_notes");
        var document = AiLessonDocument.Empty("Titlu original") with
        {
            ExecutiveSummary = ["rezumat"],
            LearningObjectives = ["obiectiv vechi"],
            Chapters =
            [
                new AiLessonChapter("Capitol", 0, 10_000, "conținut", ["seg-1"]),
            ],
        };
        await service.ImportLessonAsync("lecture-2", "job-3", new AiLessonResult(
            "qwen2.5-3b-instruct-q4_k_m", LessonPrompt.Version, "short", "lecture_notes", "CPU",
            1, 10, 10, 1, 10, 1.0, 10, null, 1, 0, document, []));

        await service.ApplySectionAsync(generationId, "learningObjectives", "[\"obiectiv nou\"]");

        var lesson = await service.GetLessonAsync(generationId);
        Assert.NotNull(lesson);
        Assert.Equal(["obiectiv nou"], lesson!.Document!.LearningObjectives);
        Assert.Equal(["rezumat"], lesson.Document.ExecutiveSummary);
        Assert.Equal("Titlu original", lesson.Document.Title);
        Assert.Equal("Capitol", lesson.Document.Chapters[0].Title);

        await using var check = LectureCompanionDbContext.Create(dbPath);
        Assert.Equal(1, await check.AiLessonSectionVersions.CountAsync(v => v.GenerationId == generationId));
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

    private sealed class TempAiRoot(Phase5LocalAiTests owner) : IDisposable
    {
        public AiPaths Paths { get; } = Create(owner);

        private static AiPaths Create(Phase5LocalAiTests owner)
        {
            var paths = new AiPaths(owner.NewTempRoot());
            paths.EnsureDirectories();
            return paths;
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
        }
    }
}
