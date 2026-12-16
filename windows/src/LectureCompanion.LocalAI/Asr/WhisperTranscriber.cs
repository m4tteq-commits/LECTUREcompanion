using System.Diagnostics;
using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Hardware;
using LectureCompanion.LocalAI.Models;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace LectureCompanion.LocalAI.Asr;

public sealed record AsrSegmentState(
    string Id,
    int Index,
    long StartMs,
    long EndMs,
    string Text,
    float? Confidence,
    bool Uncertain,
    string? Language);

public sealed record AsrChunkState(
    int Index,
    long StartMs,
    long EndMs,
    string State,
    long ProcessingMs,
    string? Note);

public sealed record AsrCheckpoint(
    string Language,
    string LanguageMode,
    int CompletedChunks,
    int NextSegmentIndex,
    IReadOnlyList<AsrSegmentState> Segments,
    IReadOnlyList<AsrChunkState> Chunks,
    long ProcessingMs);

/// <summary>
/// Runs whisper.cpp through Whisper.net. Long files are split at low-energy
/// boundaries; each chunk is committed to the checkpoint only after it finishes.
/// </summary>
public sealed class WhisperTranscriber(ModelManager models, ILogger<WhisperTranscriber> logger)
{
    public async Task<AiTranscriptionResult> RunAsync(
        AiTranscribeRequest request,
        AsrCheckpoint? checkpoint,
        Func<AsrCheckpoint, CancellationToken, Task> saveCheckpoint,
        Func<double, string, CancellationToken, Task> progress,
        CancellationToken ct)
    {
        var modelPath = models.ResolvePrimaryPath(request.ModelId);
        var decoded = await new AudioDecoder().DecodeAsync(request.AudioPath, ct);
        if (decoded.Samples.Length == 0)
        {
            throw new InvalidOperationException("Fișierul audio nu conține eșantioane decodabile.");
        }

        var savedPlan = RestorePlan(checkpoint, decoded);
        var chunks = savedPlan ?? AudioSegmenter.Plan(decoded.Samples);
        if (savedPlan is null)
        {
            checkpoint = null;
        }

        var state = checkpoint ?? new AsrCheckpoint(
            string.IsNullOrWhiteSpace(request.Language) ? "auto" : request.Language!,
            request.LanguageMode,
            0,
            0,
            Array.Empty<AsrSegmentState>(),
            chunks.Select(c => new AsrChunkState(c.Index, c.StartMs, c.EndMs, "queued", 0, null)).ToList(),
            0);

        var segments = state.Segments.ToList();
        var chunkStates = state.Chunks.ToList();
        using var monitor = new ResourceMonitor();
        monitor.Start();
        var loadWatch = Stopwatch.StartNew();
        var mode = request.Execution?.Mode ?? AiComputeMode.Automatic;
        var automaticGpu = string.Equals(
            Environment.GetEnvironmentVariable("LC_AI_ENABLE_WHISPER_GPU"),
            "1",
            StringComparison.Ordinal) && !string.Equals(
            Environment.GetEnvironmentVariable("LC_AI_DISABLE_GPU"),
            "1",
            StringComparison.Ordinal);
        var useGpu = mode is AiComputeMode.Gpu or AiComputeMode.Hybrid ||
            (mode == AiComputeMode.Automatic && automaticGpu);

        using var factory = CreateFactory(modelPath, useGpu, mode == AiComputeMode.Automatic, logger);
        var runtime = useGpu ? SafeRuntimeInfo() : "CPU";
        if (mode is AiComputeMode.Gpu or AiComputeMode.Hybrid &&
            RuntimeOptions.LoadedLibrary is null or RuntimeLibrary.Cpu or RuntimeLibrary.CpuNoAvx)
        {
            throw new InvalidOperationException("Whisper nu a putut încărca un backend GPU compatibil.");
        }
        loadWatch.Stop();

        var builder = factory.CreateBuilder()
            .WithThreads(HardwareDetector.RecommendedCpuThreads())
            .WithProbabilities();
        if (request.HighAccuracy)
        {
            builder.WithBeamSearchSamplingStrategy(beam => beam.WithBeamSize(3));
        }
        if (!string.IsNullOrWhiteSpace(request.Vocabulary))
        {
            var terms = request.Vocabulary.Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase);
            var prompt = string.Join(", ", terms);
            if (prompt.Length > 0)
            {
                builder.WithPrompt(prompt).WithCarryInitialPrompt(true);
            }
        }
        await using var processor = builder.Build();

        var manualLanguage = string.Equals(request.LanguageMode, "manual", StringComparison.OrdinalIgnoreCase)
                             && !string.IsNullOrWhiteSpace(request.Language);
        var language = manualLanguage ? request.Language! : state.Language;
        if (!manualLanguage && (state.CompletedChunks == 0 || language is "auto" or "") &&
            AudioSegmenter.FindAudibleRange(decoded.Samples) is { } audible)
        {
            var (offset, length) = audible.GetOffsetAndLength(decoded.Samples.Length);
            var probe = decoded.Samples.AsSpan(offset, Math.Min(length, AudioSegmenter.SampleRate * 20)).ToArray();
            if (request.ReduceRoomReverb)
            {
                RoomAudioEnhancer.ReduceLateReverb(probe, ct);
            }
            var (detected, probability) = processor.DetectLanguageWithProbability(probe);
            if (!string.IsNullOrWhiteSpace(detected) && probability >= 0.5f)
            {
                language = detected!;
                logger.LogInformation("ASR language detected: {Language} ({Probability:F2})", language, probability);
            }
            else
            {
                language = "auto";
            }
        }
        if (string.IsNullOrWhiteSpace(language))
        {
            language = "auto";
        }
        processor.ChangeLanguage(language);

        for (var i = 0; i < chunks.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (string.Equals(chunkStates[i].State, "completed", StringComparison.Ordinal))
            {
                continue;
            }

            var chunk = chunks[i];
            var chunkWatch = Stopwatch.StartNew();
            var completedBefore = chunkStates.Count(c => c.State == "completed");
            await progress(
                Math.Clamp((completedBefore + 0.05) / chunks.Count, 0, 0.99),
                $"asr_segment_{completedBefore + 1}_of_{chunks.Count}",
                ct);
            var chunkSegments = new List<AsrSegmentState>();
            string? chunkNote = null;
            try
            {
                var audibleRange = AudioSegmenter.FindAudibleRange(decoded.Samples.AsSpan(chunk.StartSample, chunk.Length));
                if (audibleRange is null)
                {
                    chunkNote = "Interval fără semnal audio detectabil.";
                }
                else
                {
                    var (offset, length) = audibleRange.Value.GetOffsetAndLength(chunk.Length);
                    var startSample = chunk.StartSample + offset;
                    var startMs = startSample * 1000L / AudioSegmenter.SampleRate;
                    var endMs = (startSample + length) * 1000L / AudioSegmenter.SampleRate;
                    var buffer = decoded.Samples.AsSpan(startSample, length).ToArray();
                    if (request.ReduceRoomReverb)
                    {
                        RoomAudioEnhancer.ReduceLateReverb(buffer, ct);
                    }
                    await foreach (var segment in processor.ProcessAsync(buffer, ct))
                    {
                        var text = Clean(segment.Text);
                        var start = Math.Clamp(startMs + (long)segment.Start.TotalMilliseconds, startMs, endMs);
                        var end = Math.Clamp(startMs + (long)segment.End.TotalMilliseconds, start, endMs);
                        if (text.Length == 0 || end <= start)
                        {
                            continue;
                        }

                        var confidence = segment.Probability > 0 ? (float?)Math.Clamp(segment.Probability, 0f, 1f) : null;
                        chunkSegments.Add(new AsrSegmentState(
                            UuidV7.NewId(), segments.Count + chunkSegments.Count, start, end, text,
                            confidence, confidence is < 0.55f, segment.Language ?? language));
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                chunkWatch.Stop();
                logger.LogWarning("ASR chunk {Index} failed: {Type}: {Message}", chunk.Index, ex.GetType().Name, ex.Message);
                chunkStates[chunk.Index] = new AsrChunkState(
                    chunk.Index,
                    chunk.StartMs,
                    chunk.EndMs,
                    "failed",
                    chunkWatch.ElapsedMilliseconds,
                    ex.Message);
                await saveCheckpoint(state with
                {
                    Language = language,
                    Chunks = chunkStates.ToList(),
                    ProcessingMs = state.ProcessingMs + chunkWatch.ElapsedMilliseconds,
                }, ct);
                throw new InvalidOperationException(
                    $"Transcrierea s-a oprit la segmentul {chunk.Index + 1} din {chunks.Count}. Poți reîncerca de la acest segment. {ex.Message}", ex);
            }

            chunkWatch.Stop();
            segments.AddRange(chunkSegments);
            chunkStates[chunk.Index] = new AsrChunkState(chunk.Index, chunk.StartMs, chunk.EndMs,
                "completed", chunkWatch.ElapsedMilliseconds, chunkNote);
            var completedNow = completedBefore + 1;
            state = new AsrCheckpoint(language, request.LanguageMode, completedNow, segments.Count,
                segments.ToList(), chunkStates.ToList(), state.ProcessingMs + chunkWatch.ElapsedMilliseconds);
            await saveCheckpoint(state, ct);
            await progress(Math.Clamp(completedNow / (double)chunks.Count, 0, 0.99),
                $"asr_segment_{completedNow}_of_{chunks.Count}", ct);
        }

        var usage = monitor.Stop();
        var resultSegments = segments.OrderBy(s => s.StartMs).ThenBy(s => s.EndMs).Select((s, index) => new AiTranscriptSegment(
            s.Id,
            index,
            s.StartMs,
            s.EndMs,
            s.Text,
            s.Confidence,
            s.Uncertain,
            s.Language)).ToList();
        if (language == "auto")
        {
            language = resultSegments.Where(s => !string.IsNullOrWhiteSpace(s.Language) && s.Language != "auto")
                .GroupBy(s => s.Language).MaxBy(group => group.Sum(s => s.EndMs - s.StartMs))?.Key ?? language;
        }
        var durationMs = decoded.DurationMs > 0 ? decoded.DurationMs : request.AudioDurationMs;
        var processingMs = Math.Max(1, state.ProcessingMs);
        var rtf = durationMs / (double)processingMs;
        return new AiTranscriptionResult(
            language,
            request.LanguageMode,
            request.ModelId,
            request.AudioSha256 ?? string.Empty,
            durationMs,
            resultSegments,
            chunkStates.Select(c => new AiTranscriptChunk(
                c.Index,
                c.StartMs,
                c.EndMs,
                c.State,
                c.ProcessingMs,
                c.Note)).ToList(),
            loadWatch.ElapsedMilliseconds,
            processingMs,
            Math.Round(rtf, 3),
            runtime,
            usage.PeakRamBytes,
            usage.PeakVramBytes,
            resultSegments.Count == 0 ? "Nu am detectat vorbire în această înregistrare." : null);
    }

    private static IReadOnlyList<AudioChunk>? RestorePlan(AsrCheckpoint? checkpoint, DecodedAudio audio)
    {
        if (checkpoint?.Chunks is not { Count: > 0 } saved || saved[^1].EndMs != audio.DurationMs)
        {
            return null;
        }

        var chunks = new List<AudioChunk>(saved.Count);
        var startSample = 0;
        long startMs = 0;
        for (var i = 0; i < saved.Count; i++)
        {
            var chunk = saved[i];
            if (chunk.Index != i || chunk.StartMs != startMs || chunk.EndMs <= startMs || chunk.EndMs > audio.DurationMs)
            {
                return null;
            }

            var endSample = i == saved.Count - 1
                ? audio.Samples.Length : (int)(chunk.EndMs * AudioSegmenter.SampleRate / 1000);
            chunks.Add(new AudioChunk(i, startSample, endSample));
            startSample = endSample;
            startMs = chunk.EndMs;
        }
        return chunks;
    }

    private static WhisperFactory CreateFactory(string modelPath, bool useGpu, bool allowFallback, ILogger logger)
    {
        try
        {
            return WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = useGpu });
        }
        catch (Exception ex) when (useGpu && allowFallback && ex is not OperationCanceledException)
        {
            logger.LogWarning("Whisper GPU runtime unavailable, falling back to CPU: {Type}: {Message}", ex.GetType().Name, ex.Message);
            return WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = false });
        }
    }

    private static string SafeRuntimeInfo()
    {
        try
        {
            var info = WhisperFactory.GetRuntimeInfo();
            return string.IsNullOrWhiteSpace(info) ? "whisper.cpp" : info.Trim();
        }
        catch (Exception)
        {
            return RuntimeOptions.LoadedLibrary?.ToString() ?? "whisper.cpp";
        }
    }

    private static string Clean(string text) =>
        text.Replace("[BLANK_AUDIO]", "", StringComparison.OrdinalIgnoreCase)
            .Trim().Replace("  ", " ", StringComparison.Ordinal);
}
