using System.Diagnostics;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

if (args.Length == 0 || args.Contains("--help"))
{
    Console.WriteLine("""
        Phase 7 acceptance harness.

          --rag-eval              Seed a disposable corpus and compare FTS, vector and hybrid retrieval.
          --vad <speech1.wav> [speech2.wav]
                                  Run Silero VAD on real Piper speech, silence, noise and a two-question clip.
          --app-rebuild [db]      Rebuild the application index and print warnings (default app database).
          --search <query>        Query the application index and print ranked hits.
          --mic-loopback <wav>    Play a WAV through the speakers and record it with the real mic.
        """);
    return;
}

if (args.Contains("--rag-eval"))
{
    await RagEvaluation.RunAsync();
}

if (args.Contains("--app-rebuild"))
{
    var index = Array.IndexOf(args, "--app-rebuild");
    var database = index + 1 < args.Length && !args[index + 1].StartsWith("--")
        ? args[index + 1]
        : new WindowsAppPaths().DatabasePath;
    await RebuildApplicationIndexAsync(database);
}

if (args.Contains("--mic-loopback"))
{
    var index = Array.IndexOf(args, "--mic-loopback");
    var wav = index + 1 < args.Length ? args[index + 1] : null;
    if (wav is null)
    {
        Console.Error.WriteLine("--mic-loopback needs a WAV path.");
        return;
    }

    MicLoopback.Run(wav);
}

if (args.Contains("--search"))
{
    var index = Array.IndexOf(args, "--search");
    var query = index + 1 < args.Length ? args[index + 1] : string.Empty;
    await SearchApplicationIndexAsync(new WindowsAppPaths().DatabasePath, query);
}

if (args.Contains("--vad"))
{
    var index = Array.IndexOf(args, "--vad");
    var speech1 = index + 1 < args.Length ? args[index + 1] : null;
    var speech2 = index + 2 < args.Length && !args[index + 2].StartsWith("--") ? args[index + 2] : null;
    if (speech1 is null)
    {
        Console.Error.WriteLine("--vad needs a speech WAV path.");
        return;
    }

    VadEvaluation.Run(speech1, speech2);
}

static async Task SearchApplicationIndexAsync(string database, string query)
{
    var factory = new AcceptanceFactory(LectureCompanionDbContext.Options(database));
    var rag = new RagIndexService(factory, new DocumentTextExtractor());
    var hits = await rag.SearchAsync(new RagQuery(query, Limit: 8));
    Console.WriteLine($"Query: {query}");
    foreach (var hit in hits)
    {
        var preview = hit.Text.ReplaceLineEndings(" ");
        if (preview.Length > 90)
        {
            preview = preview[..90];
        }

        Console.WriteLine(
            $"score={hit.Score:F4} fts={hit.FtsMatch} vec={hit.VectorScore:F3} " +
            $"supported={RagEvidence.IsSupported(query, hit)} " +
            $"[{hit.Section}] start={hit.StartMs} :: {preview}");
    }
}

static async Task RebuildApplicationIndexAsync(string database)
{
    var factory = new AcceptanceFactory(LectureCompanionDbContext.Options(database));
    var rag = new RagIndexService(factory, new DocumentTextExtractor());
    var watch = Stopwatch.StartNew();
    var result = await rag.RebuildAsync();
    watch.Stop();
    var stats = await rag.GetStatsAsync();
    Console.WriteLine($"Database: {database}");
    Console.WriteLine($"Rebuild: {watch.ElapsedMilliseconds} ms; documents={result.Documents}; chunks={result.Chunks}; index={stats.IndexBytes / 1024.0:F1} KiB");
    Console.WriteLine($"Warnings: {result.Warnings.Count}");
    foreach (var warning in result.Warnings)
    {
        Console.WriteLine("  - " + warning);
    }
}

internal sealed class AcceptanceFactory(DbContextOptions<LectureCompanionDbContext> options)
    : IDbContextFactory<LectureCompanionDbContext>
{
    public LectureCompanionDbContext CreateDbContext() => new(options);

    public Task<LectureCompanionDbContext> CreateDbContextAsync(CancellationToken ct = default) =>
        Task.FromResult(CreateDbContext());
}

internal static class RagEvaluation
{
    private sealed record Case(string Category, string Query, string? ExpectedLecture);

    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "lc-phase7-rag-eval-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var database = Path.Combine(root, "eval.db");
        var factory = new AcceptanceFactory(LectureCompanionDbContext.Options(database));
        try
        {
            await using (var db = factory.CreateDbContext())
            {
                await DatabaseInitializer.InitializeAsync(db);
                await SeedAsync(db);
            }

            var rag = new RagIndexService(factory, new DocumentTextExtractor());
            var watch = Stopwatch.StartNew();
            var rebuild = await rag.RebuildAsync();
            watch.Stop();
            Console.WriteLine($"RAG acceptance corpus: {rebuild.Documents} documents, {rebuild.Chunks} chunks, rebuild {watch.ElapsedMilliseconds} ms");
            Console.WriteLine("Embedding: HashedTextEmbedder 384d (lexical feature hashing, not a neural model)");
            Console.WriteLine();

            var chunks = await LoadChunksAsync(database);
            var chunkMap = chunks.ToDictionary(c => c.Id, StringComparer.Ordinal);
            var cases = new[]
            {
                new Case("same terms", "arbore binar de căutare", "lecture-arbori"),
                new Case("same terms", "complexitate logaritmică arbore echilibrat", "lecture-arbori"),
                new Case("diacritics", "cautare binara", "lecture-arbori"),
                new Case("synonym", "ierarhie cu două ramuri", "lecture-arbori"),
                new Case("synonym", "eliminare nod cu doi fii", "lecture-arbori"),
                new Case("paraphrase", "cum găsesc o valoare într-un arbore ordonat", "lecture-arbori"),
                new Case("paraphrase", "drumul cel mai scurt într-o rețea", "lecture-grafuri"),
                new Case("cross-subject", "izolare și atomicitate", "lecture-baze"),
                new Case("cross-subject", "control al congestionării", "lecture-retele"),
                new Case("no result", "rețeta de sarmale cu mămăligă", null),
                new Case("no result", "istoria Imperiului Roman", null),
            };

            Console.WriteLine("Query | Category | Expected | Hybrid | FTS | Vector | Evidence");
            Console.WriteLine("---|---|---|---|---|---|---");
            var categoryStats = new Dictionary<string, (int Total, int HybridTop1, int HybridAny, int FtsTop1, int VectorTop1)>(StringComparer.Ordinal);
            foreach (var item in cases)
            {
                var hybrid = await rag.SearchAsync(new RagQuery(item.Query, Limit: 5));
                var fts = QueryFts(database, item.Query);
                var vector = QueryVector(chunks, item.Query);
                var hybridRank = Rank(hybrid.Select(h => h.LectureId), item.ExpectedLecture);
                var ftsRank = Rank(fts.Select(id => chunkMap[id].LectureId), item.ExpectedLecture);
                var vectorRank = Rank(vector.Select(id => chunkMap[id].LectureId), item.ExpectedLecture);
                var evidence = hybrid.Any(h => RagEvidence.IsSupported(item.Query, h));
                var expectedLabel = item.ExpectedLecture ?? "(none)";
                var evidenceLabel = item.ExpectedLecture is null
                    ? (evidence ? "FAIL: evidence found" : "PASS: refused")
                    : (evidence ? "yes" : "FAIL: no evidence");
                Console.WriteLine(
                    $"{Escape(item.Query)} | {item.Category} | {expectedLabel} | " +
                    $"{RankLabel(hybridRank)} | {RankLabel(ftsRank)} | {RankLabel(vectorRank)} | {evidenceLabel}");

                var stat = categoryStats.GetValueOrDefault(item.Category);
                stat.Total++;
                if (item.ExpectedLecture is not null)
                {
                    if (hybridRank == 1) stat.HybridTop1++;
                    if (hybridRank > 0) stat.HybridAny++;
                    if (ftsRank == 1) stat.FtsTop1++;
                    if (vectorRank == 1) stat.VectorTop1++;
                }
                else if (!evidence)
                {
                    stat.HybridAny++;
                }

                categoryStats[item.Category] = stat;
            }

            Console.WriteLine();
            Console.WriteLine("Category | Cases | Hybrid top-1 | Hybrid any | FTS top-1 | Vector top-1");
            Console.WriteLine("---|---|---|---|---|---");
            foreach (var (category, stat) in categoryStats)
            {
                Console.WriteLine($"{category} | {stat.Total} | {stat.HybridTop1}/{stat.Total} | {stat.HybridAny}/{stat.Total} | {stat.FtsTop1}/{stat.Total} | {stat.VectorTop1}/{stat.Total}");
            }

            Console.WriteLine();
            Console.WriteLine("Interpretation: HashedTextEmbedder shares vocabulary and character trigrams;");
            Console.WriteLine("synonyms without shared roots are expected to miss, which is why the report");
            Console.WriteLine("does not claim neural semantic retrieval.");
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort.
            }
        }
    }

    private static string RankLabel(int rank) => rank switch
    {
        0 => "miss",
        1 => "1",
        _ => rank.ToString(),
    };

    private static int Rank(IEnumerable<string?> lectureIds, string? expected)
    {
        if (expected is null)
        {
            return 0;
        }

        var index = 0;
        foreach (var lectureId in lectureIds)
        {
            index++;
            if (string.Equals(lectureId, expected, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return 0;
    }

    private static List<string> QueryFts(string database, string query)
    {
        var fts = SearchText.BuildFtsQuery(query);
        if (fts is null)
        {
            return [];
        }

        using var connection = new SqliteConnection($"Data Source={database}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT chunk_id FROM rag_chunks_fts WHERE rag_chunks_fts MATCH $q ORDER BY rank LIMIT 5";
        command.Parameters.AddWithValue("$q", fts);
        using var reader = command.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read())
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    private static List<string> QueryVector(IReadOnlyList<ChunkRow> chunks, string query)
    {
        var embedder = new HashedTextEmbedder();
        var queryVector = embedder.Embed(query);
        return chunks
            .Select(c => (c.Id, Score: HashedTextEmbedder.Cosine(queryVector, c.Embedding)))
            .OrderByDescending(item => item.Score)
            .Take(5)
            .Select(item => item.Id)
            .ToList();
    }

    private sealed record ChunkRow(string Id, string LectureId, float[] Embedding);

    private static async Task<IReadOnlyList<ChunkRow>> LoadChunksAsync(string database)
    {
        await using var connection = new SqliteConnection($"Data Source={database}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT c.id, d.lecture_id, c.embedding
            FROM rag_chunks c JOIN rag_documents d ON d.id = c.document_id
            ORDER BY c.chunk_index
            """;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<ChunkRow>();
        while (await reader.ReadAsync())
        {
            if (reader.IsDBNull(1) || reader.IsDBNull(2))
            {
                continue;
            }

            rows.Add(new ChunkRow(
                reader.GetString(0),
                reader.GetString(1),
                HashedTextEmbedder.Deserialize((byte[])reader.GetValue(2))));
        }

        return rows;
    }

    private static string Escape(string value) => value.Replace("|", "\\|", StringComparison.Ordinal);

    private static async Task SeedAsync(LectureCompanionDbContext db)
    {
        db.Courses.AddRange(
            Course("course-ds", "Structuri de date", "SD"),
            Course("course-db", "Baze de date", "BD"),
            Course("course-net", "Rețele de calculatoare", "RC"));

        AddLecture(db, "lecture-arbori", "course-ds", "Arbori binari de căutare",
        [
            "Un arbore binar de căutare este o structură ierarhică în care fiecare nod are cel mult doi copii.",
            "Toate valorile din subarborele stâng sunt mai mici decât valoarea nodului, iar cele din subarborele drept sunt mai mari.",
            "Operația de căutare compară valoarea căutată cu rădăcina și coboară la stânga sau la dreapta.",
            "Dacă arborele este echilibrat, căutarea are complexitate logaritmică; dacă este degenerat, poate ajunge liniară.",
            "Ștergerea unui nod cu doi copii folosește succesorul în ordine, adică cel mai mic element din subarborele drept.",
            "Parcurgerea în ordine produce valorile sortate crescător.",
        ]);

        AddLecture(db, "lecture-grafuri", "course-ds", "Grafuri și drumuri minime",
        [
            "Un graf este format din vârfuri și muchii.",
            "Algoritmul lui Dijkstra calculează drumul minim de la o sursă folosind o coadă de priorități.",
            "Un ciclu este un drum care revine la vârful de start.",
            "Muchia are un cost, iar drumul minim minimizează suma costurilor.",
        ]);

        AddLecture(db, "lecture-baze", "course-db", "Indexare și tranzacții",
        [
            "Un index accelerează căutarea într-o tabelă, dar consumă spațiu suplimentar.",
            "Tranzacțiile respectă proprietățile ACID: atomicitate, consistență, izolare și durabilitate.",
            "Nivelul de izolare serializabil previne citirile murdare și pierderea actualizărilor.",
            "Cheia primară identifică unic fiecare rând din tabelă.",
        ]);

        AddLecture(db, "lecture-retele", "course-net", "TCP/IP",
        [
            "Protocolul TCP oferă livrare ordonată și control al congestionării.",
            "Adresa IP identifică interfața, iar portul identifică aplicația.",
            "UDP nu garantează livrarea și este folosit când latența contează mai mult.",
        ]);

        await db.SaveChangesAsync();
    }

    private static CourseEntity Course(string id, string title, string code) => new()
    {
        Id = id,
        Title = title,
        Code = code,
        CreatedAt = 1,
        UpdatedAt = 1,
        Rev = 1,
    };

    private static void AddLecture(
        LectureCompanionDbContext db,
        string lectureId,
        string courseId,
        string title,
        IReadOnlyList<string> segments)
    {
        db.Lectures.Add(new LectureEntity
        {
            Id = lectureId,
            CourseId = courseId,
            Title = title,
            RecordedAt = 1,
            DurationMs = segments.Count * 30_000L,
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
            SegmentCount = segments.Count,
            CreatedAt = 1,
            UpdatedAt = 1,
        });
        for (var i = 0; i < segments.Count; i++)
        {
            db.AiTranscriptSegments.Add(new AiTranscriptSegmentEntity
            {
                Id = $"seg-{lectureId}-{i}",
                TranscriptId = transcriptId,
                SegmentIndex = i,
                StartMs = i * 30_000L,
                EndMs = (i + 1) * 30_000L,
                TextRaw = segments[i],
                Confidence = 0.95,
                CreatedAt = 1,
                UpdatedAt = 1,
            });
        }
    }
}

internal static class VadEvaluation
{
    private const int SampleRate = SileroVadDetector.SampleRate;

    public static void Run(string speech1Path, string? speech2Path)
    {
        var modelPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LectureCompanion", "models", "silero-vad", "silero_vad.onnx");
        using var detector = SileroVadDetector.TryCreate(modelPath);
        if (detector is null)
        {
            Console.Error.WriteLine($"Silero VAD model not found or invalid: {modelPath}");
            return;
        }

        var speech1 = ReadWav(speech1Path);
        var speech2 = speech2Path is not null ? ReadWav(speech2Path) : null;
        var silence = new float[SampleRate * 3];
        var noise = MakeNoise(seconds: 3, amplitude: 0.05f, seed: 42);
        var combined = Combine(speech1, new float[SampleRate * 2], speech2 ?? speech1);
        var noisySpeech = AddNoise(speech1, amplitude: 0.02f, seed: 7);

        Console.WriteLine($"Silero VAD: {modelPath}");
        Console.WriteLine($"Speech clip: {speech1.Length / (double)SampleRate:F2} s; two-question clip: {combined.Length / (double)SampleRate:F2} s");
        Console.WriteLine();
        Console.WriteLine("Case | Duration | Mean prob | Max prob | Speech ratio | Segments | Result");
        Console.WriteLine("---|---|---|---|---|---|---");
        Evaluate("speech", speech1, detector, expectSpeech: true);
        Evaluate("silence", silence, detector, expectSilence: true);
        Evaluate("background noise", noise, detector, expectSilence: true);
        Evaluate("speech + noise", noisySpeech, detector, expectSpeech: true);
        Evaluate("two questions", combined, detector, expectTwoSegments: true);
        Console.WriteLine();
        Console.WriteLine("Segments are contiguous frames with p>=0.50, merging gaps shorter than 0.32 s.");
    }

    private static void Evaluate(
        string name,
        float[] samples,
        SileroVadDetector detector,
        bool expectSpeech = false,
        bool expectSilence = false,
        bool expectTwoSegments = false)
    {
        detector.Reset();
        var probabilities = new List<float>();
        for (var offset = 0; offset < samples.Length; offset += SileroVadDetector.FrameSize)
        {
            var frame = new float[SileroVadDetector.FrameSize];
            var count = Math.Min(SileroVadDetector.FrameSize, samples.Length - offset);
            Array.Copy(samples, offset, frame, 0, count);
            probabilities.Add(detector.Process(frame));
        }

        var speechFrames = probabilities.Count(p => p >= 0.5f);
        var ratio = probabilities.Count == 0 ? 0 : speechFrames / (double)probabilities.Count;
        var segments = BuildSegments(probabilities);
        var pass = expectSilence
            ? probabilities.Max() < 0.2f
            : expectTwoSegments
                ? segments.Count >= 2 && SegmentGap(segments) >= 1.0
                : ratio >= 0.35;
        Console.WriteLine(
            $"{name} | {samples.Length / (double)SampleRate:F2} s | {probabilities.Average():F3} | " +
            $"{probabilities.Max():F3} | {ratio:P1} | {string.Join(", ", segments.Select(s => $"{s.Start:F2}-{s.End:F2}s"))} | " +
            $"{(pass ? "PASS" : "FAIL")}");
    }

    private static List<(double Start, double End)> BuildSegments(IReadOnlyList<float> probabilities)
    {
        var segments = new List<(double Start, double End)>();
        double? start = null;
        var lastSpeech = 0;
        for (var i = 0; i < probabilities.Count; i++)
        {
            if (probabilities[i] >= 0.5f)
            {
                start ??= i * SileroVadDetector.FrameSize / (double)SampleRate;
                lastSpeech = i;
            }
            else if (start is not null && i - lastSpeech > 10)
            {
                segments.Add((start.Value, (lastSpeech + 1) * SileroVadDetector.FrameSize / (double)SampleRate));
                start = null;
            }
        }

        if (start is not null)
        {
            segments.Add((start.Value, (lastSpeech + 1) * SileroVadDetector.FrameSize / (double)SampleRate));
        }

        return segments;
    }

    private static double SegmentGap(IReadOnlyList<(double Start, double End)> segments) =>
        segments.Count < 2 ? 0 : segments[1].Start - segments[0].End;

    internal static float[] ReadWav(string path)
    {
        using var reader = new AudioFileReader(path);
        ISampleProvider provider = reader;
        if (reader.WaveFormat.Channels == 2)
        {
            provider = new StereoToMonoSampleProvider(provider) { LeftVolume = 0.5f, RightVolume = 0.5f };
        }

        if (provider.WaveFormat.SampleRate != SampleRate)
        {
            provider = new WdlResamplingSampleProvider(provider, SampleRate);
        }

        var samples = new List<float>();
        var buffer = new float[SampleRate];
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                samples.Add(buffer[i]);
            }
        }

        return samples.ToArray();
    }

    private static float[] Combine(params float[][] parts)
    {
        var result = new float[parts.Sum(part => part.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            Array.Copy(part, 0, result, offset, part.Length);
            offset += part.Length;
        }

        return result;
    }

    private static float[] MakeNoise(int seconds, float amplitude, int seed)
    {
        var random = new Random(seed);
        var result = new float[SampleRate * seconds];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = (float)((random.NextDouble() * 2 - 1) * amplitude);
        }

        return result;
    }

    private static float[] AddNoise(float[] speech, float amplitude, int seed)
    {
        var noise = MakeNoise(1, amplitude, seed);
        var result = new float[speech.Length];
        for (var i = 0; i < speech.Length; i++)
        {
            result[i] = Math.Clamp(speech[i] + noise[i % noise.Length], -1f, 1f);
        }

        return result;
    }
}

/// <summary>
/// Real acoustic loopback: plays a WAV through the default speakers and records
/// the default microphone with NAudio, so acceptance can prove the physical
/// device path instead of a fake input. Prints RMS/peak and whether Silero sees
/// speech in the recorded clip.
/// </summary>
internal static class MicLoopback
{
    public static void Run(string wavPath)
    {
        var recorded = Path.Combine(
            Path.GetTempPath(), "lc-mic-loopback-" + Guid.NewGuid().ToString("N") + ".wav");
        var format = new WaveFormat(16_000, 16, 1);
        var writer = new WaveFileWriter(recorded, format);
        var waveIn = new WaveInEvent
        {
            WaveFormat = format,
            BufferMilliseconds = 50,
            NumberOfBuffers = 3,
        };

        double sumSquares = 0;
        long sampleCount = 0;
        var peak = 0;
        waveIn.DataAvailable += (_, e) =>
        {
            lock (writer)
            {
                writer.Write(e.Buffer, 0, e.BytesRecorded);
                for (var i = 0; i + 1 < e.BytesRecorded; i += 2)
                {
                    var sample = (short)(e.Buffer[i] | (e.Buffer[i + 1] << 8));
                    sumSquares += (double)sample * sample;
                    sampleCount++;
                    peak = Math.Max(peak, Math.Abs((int)sample));
                }
            }
        };

        Console.WriteLine($"Playing {wavPath}");
        Console.WriteLine($"Recording from default microphone to {recorded}");
        waveIn.StartRecording();

        using var done = new ManualResetEventSlim();
        using (var reader = new AudioFileReader(wavPath))
        using (var output = new WaveOutEvent())
        {
            output.PlaybackStopped += (_, _) => done.Set();
            output.Init(reader);
            output.Play();
            if (!done.Wait(TimeSpan.FromSeconds(30)))
            {
                Console.Error.WriteLine("Playback did not finish within 30 s.");
            }
        }

        // Let the tail of the room sound reach the microphone.
        Thread.Sleep(1200);
        waveIn.StopRecording();
        waveIn.Dispose();
        lock (writer)
        {
            writer.Dispose();
        }

        var rms = sampleCount == 0 ? 0 : Math.Sqrt(sumSquares / sampleCount);
        Console.WriteLine($"Recorded: rms={rms:F1} peak={peak} samples={sampleCount}");

        var modelPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LectureCompanion", "models", "silero-vad", "silero_vad.onnx");
        using var detector = SileroVadDetector.TryCreate(modelPath);
        if (detector is null)
        {
            Console.WriteLine("Silero VAD model not found; skipping speech check.");
            return;
        }

        var samples = VadEvaluation.ReadWav(recorded);
        detector.Reset();
        var probabilities = new List<float>();
        for (var offset = 0; offset < samples.Length; offset += SileroVadDetector.FrameSize)
        {
            var frame = new float[SileroVadDetector.FrameSize];
            var count = Math.Min(SileroVadDetector.FrameSize, samples.Length - offset);
            Array.Copy(samples, offset, frame, 0, count);
            probabilities.Add(detector.Process(frame));
        }

        var speechFrames = probabilities.Count(p => p >= 0.5f);
        Console.WriteLine(
            $"Silero on recording: frames={probabilities.Count} max={probabilities.Max():F3} " +
            $"speech={speechFrames} ({(probabilities.Count == 0 ? 0 : speechFrames * 100.0 / probabilities.Count):F1}%)");
    }
}
