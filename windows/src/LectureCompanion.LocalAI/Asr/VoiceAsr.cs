using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Models;

namespace LectureCompanion.LocalAI.Asr;

/// <summary>
/// Short push-to-talk recognition. It reuses the existing WhisperTranscriber and
/// model allowlist; the temporary clip is deleted after use.
/// </summary>
public sealed class VoiceAsr(
    WhisperTranscriber transcriber,
    ModelManager models,
    ModelScheduler scheduler,
    ILogger<VoiceAsr> logger)
{
    public async Task<AiVoiceTranscribeResult> RunAsync(
        AiVoiceTranscribeRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.AudioPath) || !File.Exists(request.AudioPath))
        {
            throw new InvalidOperationException("Fișierul audio nu există.");
        }

        var model = models.Find(request.ModelId);
        if (model is null || model.Role != AiModelRoles.Asr)
        {
            throw new InvalidOperationException("Modelul ASR nu este valid.");
        }

        if (!models.IsInstalled(model.Id))
        {
            throw new InvalidOperationException("Modelul ASR nu este instalat.");
        }

        var manual = !string.IsNullOrWhiteSpace(request.Language) && request.Language is not "auto";
        using var lease = await scheduler.AcquireAsync(ct);
        try
        {
            var result = await transcriber.RunAsync(
                new AiTranscribeRequest(
                    request.AudioPath,
                    null,
                    0,
                    request.ModelId,
                    manual ? "manual" : "auto",
                    manual ? request.Language : null,
                    "voice",
                    "Voice assistant",
                    request.Execution),
                null,
                (_, _) => Task.CompletedTask,
                (_, _, _) => Task.CompletedTask,
                ct);
            var text = string.Join(
                ' ',
                result.Segments
                    .Select(s => s.Text.Trim())
                    .Where(s => s.Length > 0));
            var confidences = result.Segments
                .Where(s => s.Confidence is not null)
                .Select(s => s.Confidence!.Value)
                .ToList();
            var confidence = confidences.Count == 0 ? (float?)null : confidences.Average();
            var uncertain = result.Segments.Any(s => s.Uncertain) ||
                            (confidence is { } value && value < 0.55f);
            logger.LogInformation(
                "Voice ASR completed: chars={Chars} language={Language} uncertain={Uncertain}",
                text.Length,
                result.Language,
                uncertain);
            return new AiVoiceTranscribeResult(
                text,
                result.Language,
                request.ModelId,
                confidence,
                uncertain,
                result.ProcessingMs,
                result.RealTimeFactor,
                result.Runtime,
                result.PeakRamBytes,
                result.PeakVramBytes,
                result.Note);
        }
        finally
        {
            if (request.DeleteAfter)
            {
                try
                {
                    File.Delete(request.AudioPath);
                }
                catch (IOException)
                {
                    // Best effort cleanup.
                }
                catch (UnauthorizedAccessException)
                {
                    // Best effort cleanup.
                }
            }
        }
    }
}
