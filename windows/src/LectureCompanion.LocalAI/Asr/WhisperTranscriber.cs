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

        var chunks = AudioSegmenter.Plan(decoded.Samples, TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(20));
        var state = checkpoint ?? new AsrCheckpoint(
            string.IsNullOrWhiteSpace(request.Language) ? "auto" : request.Language!,
            request.LanguageMode,
            0,
            chunks.Count,
            Array.Empty<AsrSegmentState>(),
            chunks.Select(c => new AsrChunkState(c.Index, c.StartMs, c.EndMs, "queued", 0, null)).ToList(),
            chunks.Count);

        var segments = state.Segments.ToList();
        var chunkStates = state.Chunks.ToList();
        var monitor = new ResourceMonitor();
        monitor.Start();
        var loadWatch = Stopwatch.StartNew();
        var disableGpu = !string.Equals(
            Environment.GetEnvironmentVariable("LC_AI_ENABLE_WHISPER_GPU"),
            "1",
            StringComparison.Ordinal) || string.Equals(
            Environment.GetEnvironmentVariable("LC_AI_DISABLE_GPU"),
            "1",
            StringComparison.Ordinal);
        if (disableGpu)
        {
            RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
        }

        using var factory = CreateFactory(modelPath, disableGpu, logger);
        var runtime = SafeRuntimeInfo();
        loadWatch.Stop();

        await using var processor = factory.CreateBuilder()
            .WithThreads(HardwareDetector.RecommendedCpuThreads())
            .WithProbabilities()
            .Build();

        var totalWatch = Stopwatch.StartNew();
        var language = state.Language;
        var manualLanguage = string.Equals(request.LanguageMode, "manual", StringComparison.OrdinalIgnoreCase)
                             && !string.IsNullOrWhiteSpace(request.Language);
        if (manualLanguage)
        {
            processor.ChangeLanguage(language);
        }

        if (!manualLanguage && (state.CompletedChunks == 0 || language is "auto" or ""))
        {
            var probe = decoded.Samples.AsSpan(0, Math.Min(decoded.Samples.Length, AudioSegmenter.SampleRate * 30));
            var (detected, probability) = processor.DetectLanguageWithProbability(probe);
            if (!string.IsNullOrWhiteSpace(detected))
            {
                language = detected!;
                processor.ChangeLanguage(language);
                logger.LogInformation("ASR language detected: {Language} ({Probability:F2})", language, probability);
            }
            else
            {
                language = "auto";
            }
        }
        else if (!manualLanguage && language is not ("auto" or ""))
        {
            processor.ChangeLanguage(language);
        }

        for (var i = 0; i < chunks.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (string.Equals(chunkStates[i].State, "completed", StringComparison.Ordinal))
            {
                continue;
            }

            var chunk = chunks[i];
            var chunkWatch = Stopwatch.StartNew();
            try
            {
                var completedBefore = chunkStates.Count(c => c.State == "completed");
                await progress(
                    Math.Clamp((completedBefore + 0.05) / chunks.Count, 0, 0.99),
                    $"asr_segment_{completedBefore + 1}_of_{chunks.Count}",
                    ct);
                var buffer = new float[chunk.Length];
                Array.Copy(decoded.Samples, chunk.StartSample, buffer, 0, chunk.Length);
                var chunkSegments = new List<AiTranscriptSegment>();
                await foreach (var segment in processor.ProcessAsync(buffer, ct))
                {
                    var text = Clean(segment.Text);
                    if (text.Length == 0)
                    {
                        continue;
                    }

                    var start = chunk.StartMs + (long)Math.Max(0, segment.Start.TotalMilliseconds);
                    var end = chunk.StartMs + (long)Math.Max(segment.Start.TotalMilliseconds, segment.End.TotalMilliseconds);
                    end = Math.Min(end, chunk.EndMs);
                    start = Math.Max(chunk.StartMs, Math.Min(start, end));
                    var confidence = segment.Probability > 0 ? (float?)Math.Clamp(segment.Probability, 0f, 1f) : null;
                    var uncertain = confidence is { } c && c < 0.55f;
                    chunkSegments.Add(new AiTranscriptSegment(
                        UuidV7.NewId(),
                        0,
                        start,
                        end,
                        text,
                        confidence,
                        uncertain,
                        segment.Language ?? language));
                }

                chunkWatch.Stop();
                foreach (var segment in chunkSegments)
                {
                    segments.Add(new AsrSegmentState(
                        segment.Id,
                        segments.Count,
                        segment.StartMs,
                        segment.EndMs,
                        segment.Text,
                        segment.Confidence,
                        segment.Uncertain,
                        segment.Language));
                }

                chunkStates[chunk.Index] = new AsrChunkState(
                    chunk.Index,
                    chunk.StartMs,
                    chunk.EndMs,
                    "completed",
                    chunkWatch.ElapsedMilliseconds,
                    null);
                var completedNow = chunkStates.Count(c => c.State == "completed");
                state = new AsrCheckpoint(
                    language,
                    request.LanguageMode,
                    completedNow,
                    segments.Count,
                    segments.ToList(),
                    chunkStates.ToList(),
                    state.ProcessingMs + chunkWatch.ElapsedMilliseconds);
                await saveCheckpoint(state, ct);
                await progress(
                    Math.Clamp(completedNow / (double)chunks.Count, 0, 0.99),
                    $"asr_segment_{completedNow}_of_{chunks.Count}",
                    ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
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
                state = new AsrCheckpoint(
                    language,
                    request.LanguageMode,
                    state.CompletedChunks,
                    segments.Count,
                    segments.ToList(),
                    chunkStates.ToList(),
                    state.ProcessingMs + chunkWatch.ElapsedMilliseconds);
                await saveCheckpoint(state, ct);
            }
        }

        totalWatch.Stop();
        var usage = monitor.Stop();
        var failed = chunkStates.Count(c => c.State == "failed");
        var resultSegments = segments.Select(s => new AiTranscriptSegment(
            s.Id,
            s.Index,
            s.StartMs,
            s.EndMs,
            s.Text,
            s.Confidence,
            s.Uncertain,
            s.Language)).ToList();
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
            failed > 0
                ? $"{failed} din {chunks.Count} segmente au eșuat. Reia jobul pentru a încerca doar segmentele rămase."
                : null);
    }

    private static WhisperFactory CreateFactory(string modelPath, bool disableGpu, ILogger logger)
    {
        try
        {
            return WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = !disableGpu });
        }
        catch (Exception ex)
        {
            logger.LogWarning("Whisper GPU runtime unavailable, falling back to CPU: {Type}: {Message}", ex.GetType().Name, ex.Message);
            RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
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
        text.Trim().Replace("  ", " ", StringComparison.Ordinal);
}
