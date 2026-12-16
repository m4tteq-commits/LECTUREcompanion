using System.Collections.Concurrent;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Asr;
using LectureCompanion.LocalAI.Llm;
using LectureCompanion.LocalAI.Models;

namespace LectureCompanion.LocalAI.Jobs;

/// <summary>Single-worker queue. Jobs are serialized so only one heavy model is in memory.</summary>
public sealed class AiJobWorker(
    AiJobStore store,
    ModelManager models,
    WhisperTranscriber transcriber,
    LessonGenerator lessons,
    StudyGenerator study,
    ModelScheduler scheduler,
    ILogger<AiJobWorker> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _signal = new(0);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new();
    private readonly CancellationTokenSource _stop = new();
    private volatile bool _stopping;

    public bool Wake()
    {
        try
        {
            _signal.Release();
            return true;
        }
        catch (SemaphoreFullException)
        {
            return false;
        }
    }

    public bool CancelRunning(string jobId)
    {
        if (_running.TryGetValue(jobId, out var cts))
        {
            try
            {
                cts.Cancel();
                return true;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        return false;
    }

    public void SignalShutdown()
    {
        _stopping = true;
        try
        {
            _stop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already shut down.
        }

        foreach (var cts in _running.Values)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Job finished concurrently.
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        store.RequeueInterrupted();
        while (!stoppingToken.IsCancellationRequested)
        {
            JobRecord? job;
            try
            {
                job = store.ClaimNext();
            }
            catch (Exception ex)
            {
                logger.LogError("Queue claim failed: {Type}: {Message}", ex.GetType().Name, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                continue;
            }

            if (job is null)
            {
                try
                {
                    await _signal.WaitAsync(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                continue;
            }

            await RunJobAsync(job, stoppingToken);
        }
    }

    private async Task RunJobAsync(JobRecord job, CancellationToken stoppingToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, _stop.Token);
        using var watchStop = new CancellationTokenSource();
        var remote = AiJobStore.IsRemoteStudyGuide(job);
        var watch = remote ? WatchPermitAsync() : Task.CompletedTask;
        _running[job.Id] = linked;
        logger.LogInformation("Job started: {Id} {Kind}", job.Id, job.Kind);
        try
        {
            using var lease = await scheduler.AcquireAsync(linked.Token);
            switch (job.Kind)
            {
                case AiJobKinds.ModelInstall:
                    await RunModelInstallAsync(job, linked.Token);
                    break;
                case AiJobKinds.Transcribe:
                    await RunTranscribeAsync(job, linked.Token);
                    break;
                case AiJobKinds.Lesson:
                    await RunLessonAsync(job, linked.Token);
                    break;
                case AiJobKinds.StudyGuide:
                    await StudyGuideJobs.RunAsync(job, store, lessons, linked.Token);
                    break;
                case AiJobKinds.Study:
                    await RunStudyAsync(job, linked.Token);
                    break;
                default:
                    throw new InvalidOperationException($"Tip de job necunoscut: {job.Kind}");
            }
        }
        catch (OperationCanceledException)
        {
            var current = store.Get(job.Id);
            if (current?.CancelRequested == true)
            {
                store.MarkCancelled(job.Id);
                logger.LogInformation("Job cancelled: {Id}", job.Id);
            }
            else if (current?.PauseRequested == true)
            {
                store.MarkPaused(job.Id);
                logger.LogInformation("Job paused: {Id}", job.Id);
            }
            else if (_stopping || stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation("Job interrupted by shutdown and will resume: {Id}", job.Id);
            }
            else if (remote)
            {
                store.HoldRemote(job.Id);
            }
            else
            {
                store.Fail(job.Id, "Jobul a fost anulat fără o cerere explicită.");
            }
        }
        catch (Exception ex) when (job.Kind == AiJobKinds.StudyGuide)
        {
            if (remote && !store.HasRemotePermit(job.Id))
            {
                store.HoldRemote(job.Id);
                return;
            }
            var message = ex is InvalidDataException ? ex.Message : "Generarea v2 a eșuat. Consultă starea unităților și reîncearcă.";
            store.Fail(job.Id, message);
            logger.LogWarning("Study guide job failed: {Id} {Type}", job.Id, ex.GetType().Name);
        }
        catch (Exception ex)
        {
            var message = Explain(ex);
            store.Fail(job.Id, message);
            logger.LogWarning("Job failed: {Id} {Type}: {Message}", job.Id, ex.GetType().Name, ex.Message);
        }
        finally
        {
            await watchStop.CancelAsync();
            await watch;
            _running.TryRemove(job.Id, out _);
        }

        async Task WatchPermitAsync()
        {
            try
            {
                while (store.HasRemotePermit(job.Id))
                    await Task.Delay(TimeSpan.FromSeconds(1), watchStop.Token);
                await linked.CancelAsync();
            }
            catch (OperationCanceledException) when (watchStop.IsCancellationRequested)
            {
            }
        }
    }

    private async Task RunModelInstallAsync(JobRecord job, CancellationToken ct)
    {
        var request = JsonSerializer.Deserialize<AiModelInstallRequest>(job.InputJson, JsonOptions)
                      ?? throw new InvalidOperationException("Cererea de instalare este invalidă.");
        await models.InstallAsync(
            request.ModelId,
            (progress, token) =>
            {
                var fraction = progress.TotalBytes <= 0 ? 0 : progress.DownloadedBytes / (double)progress.TotalBytes;
                store.Progress(
                    job.Id,
                    Math.Clamp(fraction, 0, 0.99),
                    $"download_file_{progress.FileIndex + 1}_of_{progress.FileCount}");
                return Task.CompletedTask;
            },
            ct);
        store.Progress(job.Id, 0.99, "verifying_model");
        store.Complete(job.Id, request.ModelId, JsonSerializer.Serialize(new { modelId = request.ModelId }, JsonOptions));
    }

    private async Task RunTranscribeAsync(JobRecord job, CancellationToken ct)
    {
        var request = JsonSerializer.Deserialize<AiTranscribeRequest>(job.InputJson, JsonOptions)
                      ?? throw new InvalidOperationException("Cererea de transcriere este invalidă.");
        var checkpoint = Deserialize<AsrCheckpoint>(job.CheckpointJson);
        var result = await transcriber.RunAsync(
            request,
            checkpoint,
            async (state, token) =>
            {
                store.SetCheckpoint(job.Id, JsonSerializer.Serialize(state, JsonOptions));
                await Task.CompletedTask;
            },
            (progress, stage, token) =>
            {
                store.Progress(job.Id, progress, stage);
                return Task.CompletedTask;
            },
            ct);
        store.SetCheckpoint(job.Id, null);
        store.Complete(
            job.Id,
            $"transcript:{job.Id}",
            JsonSerializer.Serialize(result, JsonOptions));
    }

    private async Task RunLessonAsync(JobRecord job, CancellationToken ct)
    {
        var request = JsonSerializer.Deserialize<AiLessonRequest>(job.InputJson, JsonOptions)
                      ?? throw new InvalidOperationException("Cererea de generare este invalidă.");
        var checkpoint = Deserialize<LessonCheckpoint>(job.CheckpointJson);
        var result = await lessons.RunAsync(
            request,
            checkpoint,
            async (state, token) =>
            {
                store.SetCheckpoint(job.Id, JsonSerializer.Serialize(state, JsonOptions));
                await Task.CompletedTask;
            },
            (progress, stage, token) =>
            {
                store.Progress(job.Id, progress, stage);
                return Task.CompletedTask;
            },
            ct);
        store.SetCheckpoint(job.Id, null);
        store.Complete(
            job.Id,
            $"lesson:{job.Id}",
            JsonSerializer.Serialize(result, JsonOptions));
    }

    private async Task RunStudyAsync(JobRecord job, CancellationToken ct)
    {
        var request = JsonSerializer.Deserialize<AiStudyRequest>(job.InputJson, JsonOptions)
                      ?? throw new InvalidOperationException("Cererea de materiale de studiu este invalidă.");
        var result = await study.RunAsync(
            request,
            (progress, stage, token) =>
            {
                store.Progress(job.Id, progress, stage);
                return Task.CompletedTask;
            },
            ct);
        store.Complete(
            job.Id,
            $"study:{job.Id}",
            JsonSerializer.Serialize(result, JsonOptions));
    }

    private static T? Deserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Explain(Exception ex)
    {
        if (ex is OutOfMemoryException ||
            ex.Message.Contains("out of memory", StringComparison.OrdinalIgnoreCase) ||
            ex.Message.Contains("failed to allocate", StringComparison.OrdinalIgnoreCase) ||
            ex.Message.Contains("CUDA", StringComparison.OrdinalIgnoreCase))
        {
            return "Memorie insuficientă sau backend GPU indisponibil. " +
                   "Încearcă profilul Eficient, mai puține GPU layers sau reluarea pe CPU. " +
                   $"Detaliu tehnic: {ex.Message}";
        }

        return ex.Message;
    }
}

public static class JobMapper
{
    public static AiJobInfo ToInfo(JobRecord job) => new(
        job.Id,
        job.Kind,
        job.State,
        Math.Clamp(job.Progress, 0, 1),
        ActiveStage(job),
        job.ModelId,
        job.LectureId,
        job.OutputRef,
        job.Attempts,
        job.Error,
        job.CreatedAt,
        job.UpdatedAt,
        job.StartedAt,
        job.FinishedAt,
        CanPause: job.State == AiJobStates.Running &&
            (job.Kind != AiJobKinds.StudyGuide || (!job.CancelRequested && !job.PauseRequested)),
        CanResume: job.State == AiJobStates.Paused,
        CanCancel: job.State is AiJobStates.Running or AiJobStates.Queued or AiJobStates.Paused,
        CanRetry: job.State == AiJobStates.Failed ||
            (job.Kind == AiJobKinds.StudyGuide && job.State == AiJobStates.Cancelled));
    private static string ActiveStage(JobRecord job)
    {
        if (job.Kind == AiJobKinds.StudyGuide && job.State == AiJobStates.Running)
        {
            if (job.CancelRequested)
                return "cancel_requested";
            if (job.PauseRequested)
                return "pause_requested";
        }
        return job.Stage;
    }

}
