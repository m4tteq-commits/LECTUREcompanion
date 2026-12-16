using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data.Entities;

namespace LectureCompanion.Services;

public sealed record AiStartedJob(string JobId, string EntityId);

public sealed record AiRefreshResult(
    string State,
    string? Error,
    TranscriptInfo? Transcript,
    LessonInfo? Lesson);

public sealed record AiStudyStartedJob(string JobId, string GenerationId);
public sealed record AiStudyRefreshResult(
    string State,
    string? Error,
    StudyMaterialsInfo? Materials,
    AiStudyGenerationEntity? Generation);

public interface ILocalAiWorkflow
{
    Task<AiStartedJob> StartTranscriptionAsync(
        string lectureId,
        string languageMode,
        string? language,
        string modelId,
        CancellationToken ct = default,
        string? vocabulary = null,
        bool highAccuracy = false,
        bool reduceRoomReverb = false);
    Task<AiRefreshResult> RefreshTranscriptionAsync(string transcriptId, CancellationToken ct = default);
    Task<AiStartedJob> StartLessonAsync(
        string lectureId,
        string transcriptId,
        string level,
        string style,
        string modelId,
        CancellationToken ct = default);
    Task<AiRefreshResult> RefreshLessonAsync(string generationId, CancellationToken ct = default);
    Task<AiStartedJob> RegenerateSectionAsync(
        string generationId,
        string lectureId,
        string transcriptId,
        string sectionKey,
        string level,
        string style,
        string modelId,
        CancellationToken ct = default);
    Task<AiRefreshResult> RefreshSectionAsync(
        string generationId,
        string jobId,
        CancellationToken ct = default);
    Task<AiStudyStartedJob> StartStudyAsync(
        string lectureId,
        string lessonGenerationId,
        string kind,
        string modelId,
        int count,
        string? focus,
        string? difficulty,
        CancellationToken ct = default);
    Task<AiStudyRefreshResult> RefreshStudyAsync(string jobId, CancellationToken ct = default);
}

/// <summary>
/// Coordinates the engine queue with the local database. Polling is explicit so
/// a closed window does not lose a job: the engine keeps it and the transcript
/// remains "processing" until the UI reconnects.
/// </summary>
public sealed class LocalAiWorkflow(
    ILocalAiClient client,
    ITranscriptService transcripts,
    ILibraryService library,
    IStudyService study,
    IRagService? rag = null) : ILocalAiWorkflow
{
    public async Task<AiStartedJob> StartTranscriptionAsync(
        string lectureId,
        string languageMode,
        string? language,
        string modelId,
        CancellationToken ct = default,
        string? vocabulary = null,
        bool highAccuracy = false,
        bool reduceRoomReverb = false)
    {
        var detail = await library.GetLectureDetailAsync(lectureId, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        if (string.IsNullOrWhiteSpace(detail.AudioPath) || !File.Exists(detail.AudioPath))
        {
            throw new InvalidOperationException("Lecția nu are un fișier audio local.");
        }

        var hash = await MediaLibrary.ComputeSha256Async(detail.AudioPath, ct);
        var request = new AiTranscribeRequest(
            detail.AudioPath,
            hash.Sha256,
            detail.Lecture.DurationMs,
            modelId,
            languageMode,
            languageMode == "manual" ? language : null,
            lectureId,
            detail.Lecture.Title,
            Vocabulary: vocabulary,
            HighAccuracy: highAccuracy,
            ReduceRoomReverb: reduceRoomReverb);
        var started = await client.StartTranscriptionAsync(request, ct);
        var transcriptId = await transcripts.CreatePendingTranscriptAsync(
            lectureId,
            started.JobId,
            modelId,
            languageMode == "manual" ? language ?? "auto" : "auto",
            languageMode,
            hash.Sha256,
            detail.AudioPath,
            ct);
        return new AiStartedJob(started.JobId, transcriptId);
    }

    public async Task<AiRefreshResult> RefreshTranscriptionAsync(
        string transcriptId,
        CancellationToken ct = default)
    {
        var info = await transcripts.GetTranscriptAsync(transcriptId, ct)
                   ?? throw new InvalidOperationException("Transcrierea nu există.");
        if (info.Transcript.Status == "completed")
        {
            return new AiRefreshResult("completed", info.Transcript.Error, info, null);
        }

        var job = await client.GetJobAsync(info.Transcript.JobId, ct);
        if (job is null)
        {
            var error = "Jobul nu mai există în engine. Pornește o transcriere nouă.";
            await transcripts.MarkTranscriptionFailedAsync(info.Transcript.JobId, error, ct);
            return new AiRefreshResult("failed", error, await transcripts.GetTranscriptAsync(transcriptId, ct), null);
        }

        switch (job.State)
        {
            case AiJobStates.Completed:
            {
                var json = await client.GetResultJsonAsync(job.Id, ct)
                           ?? throw new InvalidOperationException("Rezultatul transcrierii lipsește.");
                var result = JsonSerializer.Deserialize<AiTranscriptionResult>(json, AiTranscriptJson.Options)
                             ?? throw new InvalidOperationException("Rezultatul transcrierii este invalid.");
                await transcripts.ImportTranscriptionAsync(info.Transcript.LectureId, job.Id, result, ct);
                await IndexLectureSafeAsync(info.Transcript.LectureId, ct);
                var imported = await transcripts.GetTranscriptAsync(transcriptId, ct);
                return new AiRefreshResult("completed", imported?.Transcript.Error, imported, null);
            }
            case AiJobStates.Failed:
                if (info.Transcript.Status != "failed" || info.Transcript.Error != job.Error)
                {
                    await transcripts.MarkTranscriptionFailedAsync(job.Id, job.Error ?? "Transcrierea a eșuat.", ct);
                }
                return new AiRefreshResult("failed", job.Error, await transcripts.GetTranscriptAsync(transcriptId, ct), null);
            case AiJobStates.Cancelled:
                await transcripts.MarkTranscriptionFailedAsync(job.Id, "Transcrierea a fost anulată.", ct);
                return new AiRefreshResult("cancelled", "Transcrierea a fost anulată.", await transcripts.GetTranscriptAsync(transcriptId, ct), null);
            default:
                return new AiRefreshResult(job.State, job.Error, info, null);
        }
    }

    public async Task<AiStartedJob> StartLessonAsync(
        string lectureId,
        string transcriptId,
        string level,
        string style,
        string modelId,
        CancellationToken ct = default)
    {
        var transcript = await transcripts.GetTranscriptAsync(transcriptId, ct)
                         ?? throw new InvalidOperationException("Transcrierea nu există.");
        if (transcript.Segments.Count == 0)
        {
            throw new InvalidOperationException("Transcrierea nu are segmente.");
        }

        var detail = await library.GetLectureDetailAsync(lectureId, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        var request = BuildLessonRequest(detail, transcript, level, style, modelId, null);
        var started = await client.StartLessonAsync(request, ct);
        var generationId = await transcripts.CreatePendingLessonAsync(
            lectureId,
            transcriptId,
            started.JobId,
            modelId,
            level,
            style,
            ct);
        return new AiStartedJob(started.JobId, generationId);
    }

    public async Task<AiRefreshResult> RefreshLessonAsync(string generationId, CancellationToken ct = default)
    {
        var lesson = await transcripts.GetLessonAsync(generationId, ct)
                     ?? throw new InvalidOperationException("Generarea nu există.");
        if (lesson.Generation.Status == "completed")
        {
            return new AiRefreshResult("completed", lesson.Generation.Error, null, lesson);
        }

        if (lesson.Generation.Status == "failed")
        {
            return new AiRefreshResult("failed", lesson.Generation.Error, null, lesson);
        }

        var job = await client.GetJobAsync(lesson.Generation.JobId, ct);
        if (job is null)
        {
            var error = "Jobul nu mai există în engine. Regenerează lecția.";
            await transcripts.MarkLessonFailedAsync(lesson.Generation.JobId, error, ct);
            return new AiRefreshResult("failed", error, null, await transcripts.GetLessonAsync(generationId, ct));
        }

        switch (job.State)
        {
            case AiJobStates.Completed:
            {
                var json = await client.GetResultJsonAsync(job.Id, ct)
                           ?? throw new InvalidOperationException("Rezultatul generării lipsește.");
                var result = JsonSerializer.Deserialize<AiLessonResult>(json, AiTranscriptJson.Options)
                             ?? throw new InvalidOperationException("Rezultatul generării este invalid.");
                if (!string.IsNullOrWhiteSpace(result.SectionKey) && !string.IsNullOrWhiteSpace(result.SectionJson))
                {
                    await transcripts.ApplySectionAsync(generationId, result.SectionKey, result.SectionJson, ct);
                }
                else
                {
                    await transcripts.ImportLessonAsync(lesson.Generation.LectureId, job.Id, result, ct);
                }

                await IndexLectureSafeAsync(lesson.Generation.LectureId, ct);
                return new AiRefreshResult("completed", null, null, await transcripts.GetLessonAsync(generationId, ct));
            }
            case AiJobStates.Failed:
                await transcripts.MarkLessonFailedAsync(job.Id, job.Error ?? "Generarea a eșuat.", ct);
                return new AiRefreshResult("failed", job.Error, null, await transcripts.GetLessonAsync(generationId, ct));
            case AiJobStates.Cancelled:
                await transcripts.MarkLessonFailedAsync(job.Id, "Generarea a fost anulată.", ct);
                return new AiRefreshResult("cancelled", "Generarea a fost anulată.", null, await transcripts.GetLessonAsync(generationId, ct));
            default:
                return new AiRefreshResult(job.State, job.Error, null, lesson);
        }
    }

    public async Task<AiStartedJob> RegenerateSectionAsync(
        string generationId,
        string lectureId,
        string transcriptId,
        string sectionKey,
        string level,
        string style,
        string modelId,
        CancellationToken ct = default)
    {
        var transcript = await transcripts.GetTranscriptAsync(transcriptId, ct)
                         ?? throw new InvalidOperationException("Transcrierea nu există.");
        var detail = await library.GetLectureDetailAsync(lectureId, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        var request = BuildLessonRequest(detail, transcript, level, style, modelId, sectionKey);
        var started = await client.StartLessonAsync(request, ct);
        return new AiStartedJob(started.JobId, generationId);
    }

    public async Task<AiRefreshResult> RefreshSectionAsync(
        string generationId,
        string jobId,
        CancellationToken ct = default)
    {
        var job = await client.GetJobAsync(jobId, ct);
        if (job is null)
        {
            return new AiRefreshResult("failed", "Jobul de regenerare nu mai există.", null, null);
        }

        if (job.State == AiJobStates.Completed)
        {
            var json = await client.GetResultJsonAsync(job.Id, ct)
                       ?? throw new InvalidOperationException("Rezultatul regenerării lipsește.");
            var result = JsonSerializer.Deserialize<AiLessonResult>(json, AiTranscriptJson.Options)
                         ?? throw new InvalidOperationException("Rezultatul regenerării este invalid.");
            if (string.IsNullOrWhiteSpace(result.SectionKey) || string.IsNullOrWhiteSpace(result.SectionJson))
            {
                throw new InvalidOperationException("Engine-ul nu a returnat secțiunea regenerată.");
            }

            await transcripts.ApplySectionAsync(generationId, result.SectionKey, result.SectionJson, ct);
            var updated = await transcripts.GetLessonAsync(generationId, ct);
            if (updated is not null)
            {
                await IndexLectureSafeAsync(updated.Generation.LectureId, ct);
            }

            return new AiRefreshResult("completed", null, null, updated);
        }

        if (job.State is AiJobStates.Failed or AiJobStates.Cancelled)
        {
            return new AiRefreshResult(job.State, job.Error, null, null);
        }

        return new AiRefreshResult(job.State, job.Error, null, null);
    }

    public async Task<AiStudyStartedJob> StartStudyAsync(
        string lectureId,
        string lessonGenerationId,
        string kind,
        string modelId,
        int count,
        string? focus,
        string? difficulty,
        CancellationToken ct = default)
    {
        var lesson = await transcripts.GetLessonAsync(lessonGenerationId, ct)
                     ?? throw new InvalidOperationException("Lecția AI nu există.");
        if (lesson.Document is null)
        {
            throw new InvalidOperationException("Lecția AI nu are un document valid.");
        }

        var transcript = await transcripts.GetLatestTranscriptAsync(lectureId, ct)
                         ?? throw new InvalidOperationException("Nu există transcriere pentru lecție.");
        if (transcript.Segments.Count == 0)
        {
            throw new InvalidOperationException("Transcrierea nu are segmente.");
        }

        var detail = await library.GetLectureDetailAsync(lectureId, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        var request = new AiStudyRequest(
            modelId,
            lectureId,
            detail.Lecture.Title,
            detail.Course?.Title,
            transcript.Transcript.Language,
            kind,
            count,
            focus,
            difficulty,
            transcript.Segments.Select(s => new AiLessonTranscriptSegment(
                s.Id,
                s.StartMs,
                s.EndMs,
                string.IsNullOrWhiteSpace(s.TextEdited) ? s.TextRaw : s.TextEdited!,
                s.Confidence is { } c ? (float)c : null,
                s.Uncertain)).ToList(),
            lesson.Document);
        var started = await client.StartStudyAsync(request, ct);
        var generationId = await study.CreatePendingStudyGenerationAsync(
            lectureId,
            lessonGenerationId,
            started.JobId,
            kind,
            modelId,
            focus,
            difficulty,
            count,
            ct);
        return new AiStudyStartedJob(started.JobId, generationId);
    }

    public async Task<AiStudyRefreshResult> RefreshStudyAsync(
        string jobId,
        CancellationToken ct = default)
    {
        var generation = await study.GetStudyGenerationAsync(jobId, ct);
        if (generation is null)
        {
            return new AiStudyRefreshResult("failed", "Generarea materialelor nu mai există.", null, null);
        }

        if (generation.Status == AiStudyGenerationEntity.StateFailed)
        {
            return new AiStudyRefreshResult(
                "failed",
                generation.Error,
                await SafeMaterialsAsync(generation.LectureId, ct),
                generation);
        }

        var job = await client.GetJobAsync(jobId, ct);
        if (job is null)
        {
            await study.MarkStudyFailedAsync(jobId, "Jobul nu mai există în engine. Regenerează materialele.", ct);
            return new AiStudyRefreshResult(
                "failed",
                "Jobul nu mai există în engine.",
                await SafeMaterialsAsync(generation.LectureId, ct),
                await study.GetStudyGenerationAsync(jobId, ct));
        }

        switch (job.State)
        {
            case AiJobStates.Completed:
            {
                var json = await client.GetResultJsonAsync(jobId, ct)
                           ?? throw new InvalidOperationException("Rezultatul materialelor lipsește.");
                var result = JsonSerializer.Deserialize<AiStudyResult>(json, AiTranscriptJson.Options)
                             ?? throw new InvalidOperationException("Rezultatul materialelor este invalid.");
                await study.ImportStudyResultAsync(generation.LectureId, jobId, result, ct);
                await IndexLectureSafeAsync(generation.LectureId, ct);
                return new AiStudyRefreshResult(
                    "completed",
                    null,
                    await SafeMaterialsAsync(generation.LectureId, ct),
                    await study.GetStudyGenerationAsync(jobId, ct));
            }
            case AiJobStates.Failed:
                await study.MarkStudyFailedAsync(jobId, job.Error ?? "Generarea materialelor a eșuat.", ct);
                return new AiStudyRefreshResult(
                    "failed",
                    job.Error,
                    await SafeMaterialsAsync(generation.LectureId, ct),
                    await study.GetStudyGenerationAsync(jobId, ct));
            case AiJobStates.Cancelled:
                await study.MarkStudyFailedAsync(jobId, "Generarea materialelor a fost anulată.", ct);
                return new AiStudyRefreshResult(
                    "cancelled",
                    "Generarea materialelor a fost anulată.",
                    await SafeMaterialsAsync(generation.LectureId, ct),
                    await study.GetStudyGenerationAsync(jobId, ct));
            default:
                return new AiStudyRefreshResult(
                    job.State,
                    job.Error,
                    await SafeMaterialsAsync(generation.LectureId, ct),
                    generation);
        }
    }

    private async Task<StudyMaterialsInfo?> SafeMaterialsAsync(string lectureId, CancellationToken ct)
    {
        try
        {
            return await study.GetMaterialsAsync(lectureId, ct);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static AiLessonRequest BuildLessonRequest(
        LectureDetailInfo detail,
        TranscriptInfo transcript,
        string level,
        string style,
        string modelId,
        string? sectionKey)
    {
        var segments = transcript.Segments
            .Select(s => new AiLessonTranscriptSegment(
                s.Id,
                s.StartMs,
                s.EndMs,
                string.IsNullOrWhiteSpace(s.TextEdited) ? s.TextRaw : s.TextEdited!,
                s.Confidence is { } c ? (float)c : null,
                s.Uncertain))
            .ToList();
        return new AiLessonRequest(
            modelId,
            detail.Lecture.Id,
            detail.Lecture.Title,
            detail.Course?.Title,
            transcript.Transcript.Language,
            level,
            style,
            segments,
            sectionKey);
    }

    private async Task IndexLectureSafeAsync(string lectureId, CancellationToken ct)
    {
        if (rag is null)
        {
            return;
        }

        try
        {
            await rag.IndexLectureAsync(lectureId, ct);
        }
        catch (Exception)
        {
            // The index is a derived cache; a later rebuild repairs it.
        }
    }
}
