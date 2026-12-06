using System.Diagnostics;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.LocalAI;
using LectureCompanion.LocalAI.Llm;
using LectureCompanion.LocalAI.Models;
using LectureCompanion.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

var root = Path.Combine(Path.GetTempPath(), "lc-phase7-bench-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var databasePath = Path.Combine(root, "bench.db");
var factory = new BenchFactory(LectureCompanionDbContext.Options(databasePath));
try
{
    await using (var db = factory.CreateDbContext())
    {
        await DatabaseInitializer.InitializeAsync(db);
    }

    const int lectureCount = 150;
    const int segmentsPerLecture = 10;
    var started = Stopwatch.StartNew();
    await using (var db = factory.CreateDbContext())
    {
        db.Courses.Add(new CourseEntity
        {
            Id = "course-bench",
            Title = "Structuri de date",
            CreatedAt = 1,
            UpdatedAt = 1,
            Rev = 1,
        });
        var words = new[]
        {
            "arbore binar nod copil rădăcină frunză traversare preordine postordine",
            "listă înlănțuită stivă coadă operație inserare ștergere complexitate",
            "graf muchie vârf drum ciclu algoritm Dijkstra Bellman distanță",
            "sortare rapidă pivot partiție recursivitate merge heap complexitate",
            "tabel hash funcție coliziune înlănțuire factor încărcare cheie",
            "căutare binară interval mijloc ordonare comparație invariantă",
            "arbore echilibrat AVL rotație factor echilibru înălțime",
            "programare dinamică subproblemă recurență memoizare optim",
        };
        for (var i = 0; i < lectureCount; i++)
        {
            var lectureId = $"lecture-{i:D4}";
            db.Lectures.Add(new LectureEntity
            {
                Id = lectureId,
                CourseId = "course-bench",
                Title = $"Curs {i:D4}",
                RecordedAt = 1000 + i,
                DurationMs = 3_600_000,
                State = LectureState.Ready,
                CreatedAt = 1,
                UpdatedAt = 1,
                Rev = 1,
            });
            var transcriptId = "transcript-" + lectureId;
            db.AiTranscripts.Add(new AiTranscriptEntity
            {
                Id = transcriptId,
                LectureId = lectureId,
                JobId = "job-" + lectureId,
                Language = "ro",
                LanguageMode = "manual",
                ModelId = "whisper-small-q5_1",
                Status = AiTranscriptEntity.StateCompleted,
                SegmentCount = segmentsPerLecture,
                CreatedAt = 1,
                UpdatedAt = 1,
            });
            for (var s = 0; s < segmentsPerLecture; s++)
            {
                var text = $"În acest curs despre {words[(i + s) % words.Length]}, " +
                           $"explicăm pas cu pas conceptul {s + 1} și dăm un exemplu practic. " +
                           "Profesorul insistă pe definiție, demonstrație și aplicații.";
                db.AiTranscriptSegments.Add(new AiTranscriptSegmentEntity
                {
                    Id = $"seg-{lectureId}-{s}",
                    TranscriptId = transcriptId,
                    SegmentIndex = s,
                    StartMs = s * 30_000L,
                    EndMs = (s + 1) * 30_000L,
                    TextRaw = text,
                    Confidence = 0.92,
                    CreatedAt = 1,
                    UpdatedAt = 1,
                });
            }
        }

        await db.SaveChangesAsync();
    }

    Console.WriteLine($"Seed: {started.ElapsedMilliseconds} ms pentru {lectureCount} lecții / {lectureCount * segmentsPerLecture} segmente");
    var rag = new RagIndexService(factory, new DocumentTextExtractor());
    var rebuild = Stopwatch.StartNew();
    var rebuildResult = await rag.RebuildAsync();
    rebuild.Stop();
    var stats = await rag.GetStatsAsync();
    Console.WriteLine($"Rebuild: {rebuild.ElapsedMilliseconds} ms, documente={rebuildResult.Documents}, fragmente={rebuildResult.Chunks}, index={stats.IndexBytes / 1024.0:F1} KiB");

    var queries = new[]
    {
        "arbore binar copii",
        "căutare binară invariantă",
        "sortare rapidă pivot",
        "graf Dijkstra distanță",
        "tabel hash coliziune",
        "listă înlănțuită stivă",
        "arbore AVL rotație",
        "programare dinamică memoizare",
        "complexitate algoritm",
        "definiție demonstrație aplicații",
    };
    var times = new List<double>();
    foreach (var query in queries)
    {
        // Warm the local FTS and connection before timing the realistic path.
        await rag.SearchAsync(new RagQuery(query, Limit: 8));
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 5; i++)
        {
            await rag.SearchAsync(new RagQuery(query, Limit: 8));
        }

        sw.Stop();
        var average = sw.Elapsed.TotalMilliseconds / 5;
        times.Add(average);
        Console.WriteLine($"Search „{query}”: {average:F2} ms");
    }

    times.Sort();
    Console.WriteLine($"Search: avg={times.Average():F2} ms, median={times[times.Count / 2]:F2} ms, max={times[^1]:F2} ms");
    Console.WriteLine($"Index size: {stats.IndexBytes / 1024.0:F1} KiB pentru {stats.Chunks} fragmente");
}
finally
{
    try
    {
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // Best effort cleanup.
    }
}

if (args.Contains("--chat"))
{
    if (args.Contains("--native-diagnostics"))
    {
        LLama.Native.NativeLibraryConfig.All.WithLogCallback((level, message) =>
            Console.Error.Write($"[llama {level}] {message}"));
        Console.WriteLine($"CUDA runtime detected: {LectureCompanion.LocalAI.Hardware.HardwareDetector.CudaRuntimePresent()}");
    }
    await RunChatBenchAsync();
}

static async Task RunChatBenchAsync()
{
    const string modelId = "qwen2.5-3b-instruct-q4_k_m";
    var paths = new AiPaths();
    var models = new ModelManager(paths, NullLogger<ModelManager>.Instance);
    if (!models.IsInstalled(modelId))
    {
        Console.WriteLine($"Chat bench: modelul {modelId} nu este instalat.");
        return;
    }

    var runner = new LlamaRunner(NullLogger<LlamaRunner>.Instance);
    var generator = new ChatGenerator(
        models,
        runner,
        new ModelScheduler(),
        NullLogger<ChatGenerator>.Instance);
    var context = new[]
    {
        new AiChatContextChunk(
            "chunk-1",
            RagSourceTypes.Transcript,
            "transcript-1",
            "lecture-a",
            "course-a",
            "Arbori binari",
            "Transcriere",
            90_000,
            94_000,
            null,
            "Un arbore binar are cel mult doi copii pe nod. Fiecare nod are o rădăcină și poate avea frunze.",
            AiChatOrigins.Course,
            0.9),
    };
    var request = new AiChatRequest(
        modelId,
        "Câți copii are un nod într-un arbore binar?",
        "ro",
        AiChatModes.Lecture,
        context,
        []);
    var watch = Stopwatch.StartNew();
    var result = await generator.RunAsync(request, CancellationToken.None);
    watch.Stop();
    Console.WriteLine(
        $"Chat: total={watch.ElapsedMilliseconds} ms, load={result.LoadMs} ms, generare={result.GenerationMs} ms, " +
        $"tokeni≈{result.OutputTokensApprox}, viteză={result.TokensPerSecond:F2} tok/s, RAM vârf={result.PeakRamBytes / 1024.0 / 1024.0:F0} MiB, runtime={result.Runtime}");
    Console.WriteLine($"Răspuns: {result.AnswerText}");
    Console.WriteLine($"Segmente: {result.Segments.Count}, citări: {result.CitationIds.Count}, insuficient={result.InsufficientEvidence}");
    runner.Dispose();
}

internal sealed class BenchFactory(DbContextOptions<LectureCompanionDbContext> options)
    : IDbContextFactory<LectureCompanionDbContext>
{
    public LectureCompanionDbContext CreateDbContext() => new(options);

    public Task<LectureCompanionDbContext> CreateDbContextAsync(CancellationToken ct = default) =>
        Task.FromResult(CreateDbContext());
}
