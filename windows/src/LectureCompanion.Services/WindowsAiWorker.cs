using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using Microsoft.Extensions.Logging;

namespace LectureCompanion.Services;

/// <summary>Opt-in runner in the signed-in Windows user's Lecture Companion process.</summary>
public sealed class WindowsAiWorker(
    IAppPaths paths, ISettingsService settings, ISecretStore secrets, ISyncService sync,
    LocalAiClient local, StudyGuideWorkflow workflow, StudyGuideContextBuilder contextBuilder,
    StudyGuideContextStore contexts, DocumentTextExtractor extractor, ILogger<WindowsAiWorker> logger,
    StudioDocumentSync? documentSync = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan BackendLease = TimeSpan.FromSeconds(90);

    public async Task RunAsync(CancellationToken stopping)
    {
        if (!OperatingSystem.IsWindows() || !secrets.IsAvailable)
            throw new InvalidOperationException("The AI worker requires the signed-in Windows user.");
        var root = Path.Combine(paths.RootDirectory, "remote-ai-worker");
        Directory.CreateDirectory(root);
        using var instance = new FileStream(Path.Combine(root, "worker.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                if (await PollAsync(root, stopping))
                    continue;
            }
            catch (Exception ex) when (IsOperational(ex) && !stopping.IsCancellationRequested)
            {
                logger.LogWarning("AI Host polling interrupted: {Type}", ex.GetType().Name);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                break;
            }
            await Task.Delay(PollInterval, stopping);
        }
    }

    private async Task<bool> PollAsync(string root, CancellationToken ct)
    {
        var current = await settings.LoadAsync(ct);
        if (current.OfflineOnly || !current.ServerReadableDisclosureAccepted ||
            ServerAddressParser.Parse(current.ServerUrl) is not ServerAddressResult.Valid { Secure: true } server)
            return false;
        var origin = new Uri(ServerAddressParser.WithPort(server.BaseUrl, current.ServerPort));
        var pairing = await sync.GetOverviewAsync(ct);
        if (!pairing.Paired || string.IsNullOrWhiteSpace(pairing.DeviceId))
            return false;
        var token = await secrets.LoadAsync("device-token", ct);
        if (string.IsNullOrWhiteSpace(token))
            return false;

        using var queue = new AiHostQueueClient(origin, token, current.TlsCaPin);
        if (!await queue.IsHostAsync(pairing.DeviceId, ct))
            return false;
        if (documentSync is not null)
        {
            try { await documentSync.FlushAsync(queue, origin.Authority, pairing.DeviceId, ct); }
            catch (Exception ex) when (IsOperational(ex) && !ct.IsCancellationRequested)
            {
                logger.LogWarning("AI Studio synchronization interrupted: {Type}", ex.GetType().Name);
            }
        }
        var claimedAt = TimeProvider.System.GetTimestamp();
        var lease = await queue.ClaimAsync(ct);
        if (lease is null)
            return false;
        if (lease.Job.JobId == Guid.Empty || lease.Generation == Guid.Empty || lease.Job.RequestId != lease.Request.RequestId)
            throw new InvalidDataException("Invalid AI Host lease.");
        logger.LogInformation("AI Host claimed {JobId} in {Milliseconds} ms.", lease.Job.JobId,
            TimeProvider.System.GetElapsedTime(claimedAt).TotalMilliseconds);
        await ExecuteAsync(queue, lease, origin, pairing.DeviceId, root, ct);
        return true;
    }

    private async Task ExecuteAsync(AiHostQueueClient queue, AiHostLease lease, Uri origin, string device, string root,
        CancellationToken stopping)
    {
        using var active = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var ct = active.Token;
        var jobId = lease.Job.JobId.ToString("D");
        var directory = Path.Combine(root, jobId);
        Directory.CreateDirectory(directory);
        var journalPath = Path.Combine(directory, "job.json");
        var reservationPath = Path.Combine(directory, $"lease-{lease.Generation:D}.json");
        var permitRequested = 0;
        var failureCode = "source_unavailable";
        var snapshotBinding = StudyGuideContextStore.Hash(new { origin = origin.Authority, device, lease.Request });
        await queue.HeartbeatAsync(lease, ct);
        var heartbeats = MaintainLeaseAsync();
        try
        {
            var manifest = await queue.SourcesAsync(lease, ct);
            AiHostSources.Verify(lease.Request, manifest);
            var manifestHash = StudyGuideContextStore.Hash(manifest.Select(entry => new { entry.Source, entry.PayloadSha256 }).ToArray());
            var prior = await ReadJournalAsync(journalPath, ct);
            if (prior is not null &&
                (prior.Binding != snapshotBinding || prior.ManifestSha256 != manifestHash || prior.JobId != lease.Job.JobId))
                throw new InvalidDataException("Remote job no longer matches the original source snapshot.");

            var journal = new Journal(lease.Job.JobId, lease.Generation, snapshotBinding, manifestHash,
                prior?.SnapshotSha256, prior?.ResultSha256, "capturing");
            await RecordAsync(journal, ct);
            var pinned = await contexts.TryReadAsync(jobId, ct);
            var snapshotHash = StudyGuideContextStore.Hash(new { snapshotBinding, manifestHash });
            if (pinned is null)
            {
                var captured = await new AiHostSources(extractor).CaptureAsync(lease.Request, manifest, directory,
                    queue.DownloadAsync, ct);
                pinned = await contextBuilder.PinRemoteAsync(jobId, snapshotHash, captured, ct);
            }
            if (pinned.RequestSha256 != snapshotHash ||
                prior?.SnapshotSha256 is { } savedSnapshot && savedSnapshot != pinned.Snapshot.Sha256)
                throw new InvalidDataException("Local snapshot belongs to a different remote request.");

            journal = journal with { SnapshotSha256 = pinned.Snapshot.Sha256, State = "running" };
            await RecordAsync(journal, ct);
            var progress = Math.Max(lease.Job.Progress, 5);
            await queue.ReportAsync(lease, "running", progress, ct);
            failureCode = "generation_failed";
            var stableResultPath = Path.Combine(directory, "result.json");
            var preview = File.Exists(stableResultPath)
                ? await ReadStoredResultAsync(stableResultPath, prior?.ResultSha256)
                : await GenerateAsync();
            if (preview is null || preview.Result.SnapshotJobId != jobId || preview.SourceContext?.Snapshot.Sha256 != pinned.Snapshot.Sha256)
                throw new InvalidDataException("Result cannot be verified against the original snapshot.");
            if (documentSync is not null)
                await documentSync.StageInitialAsync(lease, preview, origin.Authority, device, ct);
            // This is the existing queue result transport. Academic approval always stays an explicit human action.
            var result = JsonSerializer.SerializeToUtf8Bytes(new Draft("draft", false, preview.Result, preview.AcademicAssessment), Json);
            var sha = Convert.ToHexStringLower(SHA256.HashData(result));
            if (prior?.ResultSha256 is { } knownHash && knownHash != sha)
                throw new InvalidDataException("Revalidated result differs from the original.");
            if (!File.Exists(stableResultPath))
                await WriteAtomicAsync(stableResultPath, result, ct);
            journal = journal with { ResultSha256 = sha, State = "uploading" };
            await RecordAsync(journal, ct);
            failureCode = "upload_failed";
            await queue.ReportAsync(lease, "uploading", 99, ct);
            await queue.UploadAsync(sha, result, ct);
            await queue.CompleteAsync(lease, sha, result.Length, ct);
            await RecordAsync(journal with { State = "completed" }, stopping);
            logger.LogInformation("AI Host completed {JobId}.", lease.Job.JobId);

            async Task<StudyGuidePreview?> GenerateAsync()
            {
                var job = await local.GetJobAsync(jobId, ct);
                if (job is null)
                {
                    var options = lease.Request.Options;
                    await workflow.StartRemoteAsync(pinned, new(options.IncludePracticalExamples, options.IncludeDiagrams,
                        options.IncludeTables, options.FullDetail), local, ct);
                    job = await local.GetJobAsync(jobId, ct) ?? throw new InvalidDataException("Local AI job is absent.");
                }
                // Also checks that a pre-existing SQLite job belongs to the lease-controlled route.
                await local.SetRemoteStudyGuidePermitAsync(jobId, false, ct);
                if (job.State == AiJobStates.Failed)
                    throw new InvalidDataException("The existing AI Studio job failed.");
                if (job.State is AiJobStates.Cancelled or AiJobStates.Paused)
                    throw new InvalidDataException("The existing AI Studio job was stopped locally.");

                var grantSent = TimeProvider.System.GetTimestamp();
                await queue.HeartbeatAsync(lease, ct);
                if (TimeProvider.System.GetElapsedTime(grantSent) >= BackendLease - TimeSpan.FromSeconds(30))
                    throw new InvalidDataException("Lease acknowledgement is too old.");
                Interlocked.Exchange(ref permitRequested, 1);
                using (var initialPermit = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    initialPermit.CancelAfter(TimeSpan.FromSeconds(5));
                    await local.SetRemoteStudyGuidePermitAsync(jobId, true, initialPermit.Token);
                }
                while (job.State != AiJobStates.Completed)
                {
                    if (job.State is not (AiJobStates.Queued or AiJobStates.Running))
                        throw new InvalidDataException("AI Studio did not produce a complete result.");
                    var next = Math.Max(progress, Math.Clamp((int)(job.Progress * 88), 5, 93));
                    if (next != progress)
                    {
                        await queue.ReportAsync(lease, "running", next, ct);
                        progress = next;
                    }
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                    job = await local.GetJobAsync(jobId, ct) ?? throw new InvalidDataException("Local AI checkpoint is absent.");
                }

                return await workflow.ReadAsync(jobId, ct);
            }

            async Task<StudyGuidePreview> ReadStoredResultAsync(string path, string? expected)
            {
                var bytes = await File.ReadAllBytesAsync(path, ct);
                if (expected is not null && Convert.ToHexStringLower(SHA256.HashData(bytes)) != expected)
                    throw new InvalidDataException("Stored remote result hash does not match.");
                var saved = JsonSerializer.Deserialize<Draft>(bytes, Json);
                if (saved is not { State: "draft", AcademicApproval: false } || saved.StudyGuide.SnapshotJobId != jobId)
                    throw new InvalidDataException("Stored result belongs to a different job.");
                return await workflow.ValidateResultAsync(saved.StudyGuide, ct);
            }
        }

        catch (AiHostQueueException ex) when (ex.Status is HttpStatusCode.Conflict or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            logger.LogInformation("AI Host stopped {JobId} after lease or authorization rejection.", lease.Job.JobId);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            logger.LogInformation("AI Host interrupted {JobId}.", lease.Job.JobId);
        }
        catch (Exception ex) when (IsOperational(ex))
        {
            logger.LogWarning("AI Host {JobId}: {Code} ({Type}).", lease.Job.JobId, failureCode, ex.GetType().Name);
            if (!ct.IsCancellationRequested)
                await queue.FailAsync(lease, failureCode, Retryable(ex, failureCode), ct);
        }
        finally
        {
            await active.CancelAsync();
            await heartbeats;
            if (Volatile.Read(ref permitRequested) != 0)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                try
                {
                    await local.SetRemoteStudyGuidePermitAsync(jobId, false, cleanup.Token);
                }
                catch (Exception ex) when (IsOperational(ex))
                {
                    // The loopback permit is process-local and expires independently of cleanup.
                }
            }
        }

        async Task RecordAsync(Journal journal, CancellationToken token)
        {
            var data = JsonSerializer.SerializeToUtf8Bytes(journal, Json);
            await WriteAtomicAsync(reservationPath, data, token);
            await WriteAtomicAsync(journalPath, data, token);
        }

        async Task MaintainLeaseAsync()
        {
            try
            {
                using var timer = new PeriodicTimer(HeartbeatInterval);
                while (await timer.WaitForNextTickAsync(ct))
                {
                    var sent = TimeProvider.System.GetTimestamp();
                    await queue.HeartbeatAsync(lease, ct);
                    if (TimeProvider.System.GetElapsedTime(sent) >= BackendLease - TimeSpan.FromSeconds(30))
                        break;
                    if (Volatile.Read(ref permitRequested) != 0)
                    {
                        using var renew = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        renew.CancelAfter(TimeSpan.FromSeconds(5));
                        await local.SetRemoteStudyGuidePermitAsync(jobId, true, renew.Token);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
            }
            catch (Exception ex) when (IsOperational(ex))
            {
                // A failed heartbeat never extends local authority.
                logger.LogInformation("AI Host heartbeat ended for {JobId}: {Type}.", lease.Job.JobId, ex.GetType().Name);
            }
            finally
            {
                await active.CancelAsync();
            }
        }
    }

    private static bool Retryable(Exception ex, string phase) =>
        ex is HttpRequestException or NetworkException or OperationCanceledException or LocalAiException ||
        ex is AiHostQueueException { Status: >= HttpStatusCode.InternalServerError } ||
        ex is ApiException { Retryable: true } || phase == "upload_failed" && ex is OffsetMismatchException;

    private static bool IsOperational(Exception ex) =>
        ex is IOException or InvalidDataException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            CryptographicException or ArgumentException or FormatException or HttpRequestException or NetworkException or
            OperationCanceledException or AiHostQueueException or LocalAiException or ApiException or OffsetMismatchException;

    private static async Task<Journal?> ReadJournalAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
            return null;
        await using var file = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<Journal>(file, Json, ct)
            ?? throw new InvalidDataException("Remote job journal cannot be read.");
    }

    private static async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken ct)
    {
        var temporary = path + ".tmp";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await file.WriteAsync(bytes, ct);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private sealed record Journal(Guid JobId, Guid Generation, string Binding, string ManifestSha256,
        string? SnapshotSha256, string? ResultSha256, string State);
    private sealed record Draft(string State, bool AcademicApproval, StudyGuideJobResult StudyGuide,
        StudyGuideAcademicAssessment Assessment);
}
