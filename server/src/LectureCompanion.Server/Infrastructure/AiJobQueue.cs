using System.Security.Cryptography;
using System.Text.Json;
using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Infrastructure;

public sealed class AiJobQueue(ServerDbContext db, ServerOptions options, TimeProvider clock)
{
    private const string Queued = "queued";
    private const string Leased = "leased";
    private const string Running = "running";
    private const string Uploading = "uploading";
    private const string Completed = "completed";
    private const string Failed = "failed";
    private const string Cancelled = "cancelled";
    private const int MaxAttempts = 3;
    private const int LeaseMs = 90_000;
    private const int MaxPendingPerDevice = 32;
    private const int MaxDocumentBytes = 32 * 1024 * 1024;
    private static readonly string[] ActiveStates = [Leased, Running, Uploading];
    private static readonly string[] FailureCodes =
        ["host_unavailable", "generation_failed", "source_unavailable", "upload_failed"];

    private long Now => clock.GetUtcNow().ToUnixTimeMilliseconds();

    public async Task<IResult> SetGrant(HttpContext http, string course, string deviceId, bool grant, CancellationToken ct)
    {
        if (!IsId(course) || !IsId(deviceId))
            return ApiProblem.Validation(http, "Identificator invalid.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockDevice(deviceId, ct);
        if (!await IsPaired(deviceId, "android", ct) || grant &&
            !await db.SyncEntities.AnyAsync(row => row.EntityType == "course" && row.EntityId == course && row.DeletedAt == null, ct))
            return ApiProblem.NotFound(http);

        var existing = await db.AiCourseGrants.FindAsync([deviceId, course], ct);
        if (grant && existing is null)
            db.AiCourseGrants.Add(new AiCourseGrant { DeviceId = deviceId, CourseId = course });
        if (!grant && existing is not null)
            db.AiCourseGrants.Remove(existing);
        await Save(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    public async Task<IResult> Submit(HttpContext http, AiQueueSubmit request, CancellationToken ct)
    {
        if (!Valid(request))
            return ApiProblem.Validation(http, "Cererea trebuie să conțină un ID unic și surse cu revizii și hash-uri valide.");
        var requester = Device(http);
        var canonical = request with
        {
            Sources = [.. request.Sources.OrderBy(source => source.Type, StringComparer.Ordinal)
                .ThenBy(source => source.Id, StringComparer.Ordinal)],
        };
        var json = JsonSerializer.Serialize(canonical, ServerJson.Options);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockDevice(requester, ct);
        if (!await CanRequest(requester, request.CourseId, ct))
            return AccessDenied(http);
        var existing = await db.AiJobs.AsNoTracking().SingleOrDefaultAsync(row =>
            row.RequesterId == requester && row.RequestId == request.RequestId, ct);
        if (existing is not null)
            return string.Equals(existing.RequestJson, json, StringComparison.Ordinal)
                ? Results.Ok(View(existing))
                : ApiProblem.Conflict(http, "ai.idempotency_conflict", "ID-ul identifică o cerere diferită.");

        if (!await SourcesMatch(canonical, ct))
            return SourceConflict(http);
        var now = Now;
        var count = await db.AiJobs.CountAsync(row => row.RequesterId == requester &&
            (row.State == Queued || ActiveStates.Contains(row.State) && (row.LeaseUntil > now || row.Attempt < MaxAttempts)), ct);
        if (count >= MaxPendingPerDevice)
            return ApiProblem.RateLimited(http);

        var job = new AiJob
        {
            Id = Guid.CreateVersion7(),
            RequesterId = requester,
            RequestId = request.RequestId,
            CourseId = request.CourseId,
            LectureId = request.LectureId,
            RequestJson = json,
            CreatedAt = now,
            UpdatedAt = now,
            AvailableAt = now,
        };
        db.AiJobs.Add(job);
        await Save(ct);
        await tx.CommitAsync(ct);
        return Results.Accepted($"/api/v1/ai/jobs/{job.Id}", View(job));
    }

    public async Task<IResult> ReadOrCancel(HttpContext http, Guid id, bool cancel, CancellationToken ct)
    {
        var requester = Device(http);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var job = await LockJob(id, ct);
        if (job?.RequesterId != requester || !await CanRequest(requester, job.CourseId, ct))
            return ApiProblem.NotFound(http, "ai.job_not_found");
        Recover(job, Now);
        if (cancel && job.State != Cancelled)
        {
            if (job.State is Completed or Failed)
                return ApiProblem.Conflict(http, "ai.terminal_job", "Jobul are deja un rezultat terminal.");
            Release(job, Cancelled, Now);
        }
        await Save(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(View(job));
    }

    public async Task<IResult> Lease(HttpContext http, CancellationToken ct)
    {
        var host = Device(http);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockDevice(host, ct);
        if (!await IsHost(host, ct))
            return AccessDenied(http);

        var now = Now;
        if (await db.AiJobs.AnyAsync(row => row.HostId == host && row.LeaseUntil > now, ct))
            return Results.NoContent();

        var ids = await db.AiJobs.AsNoTracking().Where(row =>
                row.State == Queued && row.AvailableAt <= now || row.LeaseUntil <= now && ActiveStates.Contains(row.State))
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Select(row => row.Id).Take(32).ToListAsync(ct);
        foreach (var id in ids)
        {
            var job = await LockJob(id, ct);
            if (job is null)
                continue;
            Recover(job, Now);
            if (job.State != Queued || job.AvailableAt > Now)
                continue;
            await LockDevice(job.RequesterId, ct);
            var request = ReadRequest(job);
            if (!await CanRequest(job.RequesterId, job.CourseId, ct) || !await SourcesMatch(request, ct))
            {
                Release(job, Failed, Now, "source_or_access_changed");
                continue;
            }

            now = Now;
            job.State = Leased;
            job.HostId = host;
            job.Generation = Guid.NewGuid();
            job.LeaseUntil = now + LeaseMs;
            job.UpdatedAt = now;
            job.Attempt++;
            job.FailureCode = null;
            await Save(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new AiQueueLease(View(job), request, job.Generation.Value, job.LeaseUntil.Value));
        }
        await Save(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    public Task<IResult> Heartbeat(HttpContext http, Guid id, AiQueueHeartbeat request, CancellationToken ct) =>
        WithLease(http, id, request.Generation, (job, now) =>
        {
            job.LeaseUntil = now + LeaseMs;
            return Task.FromResult<IResult>(Results.Ok(new { lease_until_ms = job.LeaseUntil }));
        }, ct);

    public Task<IResult> Report(HttpContext http, Guid id, AiQueueProgress request, CancellationToken ct) =>
        WithLease(http, id, request.Generation, (job, _) =>
        {
            var allowed = request.State switch
            {
                Running => job.State is Leased or Running,
                Uploading => job.State is Running or Uploading,
                _ => false,
            };
            if (!allowed || request.Progress < job.Progress || request.Progress > 99)
                return Task.FromResult(ApiProblem.Conflict(http, "ai.invalid_transition", "Starea sau progresul nu pot fi aplicate."));
            job.State = request.State;
            job.Progress = request.Progress;
            return Task.FromResult<IResult>(Results.Ok(View(job)));
        }, ct);

    public Task<IResult> Fail(HttpContext http, Guid id, AiQueueFail request, CancellationToken ct) =>
        WithLease(http, id, request.Generation, (job, now) =>
        {
            if (!FailureCodes.Contains(request.FailureCode, StringComparer.Ordinal))
                return Task.FromResult(ApiProblem.Validation(http, "Codul de eșec nu este acceptat."));
            if (request.Retryable && job.Attempt < MaxAttempts)
            {
                Release(job, Queued, now, request.FailureCode);
                job.AvailableAt = now + 5_000 * (1 << (job.Attempt - 1));
            }
            else
                Release(job, Failed, now, request.FailureCode);
            return Task.FromResult<IResult>(Results.Ok(View(job)));
        }, ct);

    public Task<IResult> Complete(HttpContext http, Guid id, AiQueueComplete request, CancellationToken ct) =>
        WithLease(http, id, request.Generation, async (job, _) =>
        {
            if (job.State != Uploading)
                return ApiProblem.Conflict(http, "ai.invalid_transition", "Finalizarea cere starea uploading.");
            if (!IsSha(request.Sha256) || request.SizeBytes is < 1 or > MaxDocumentBytes)
                return ApiProblem.Validation(http, "Referință sau dimensiune invalidă pentru rezultat.");

            var blob = await db.Blobs.AsNoTracking().SingleOrDefaultAsync(row =>
                row.Sha256 == request.Sha256 && row.SizeBytes == request.SizeBytes, ct);
            if (blob is null || (blob.CreatedByDeviceId != job.HostId && !await db.BlobUploads.AnyAsync(row =>
                row.DeviceId == job.HostId && row.Sha256 == request.Sha256 &&
                row.SizeBytes == request.SizeBytes && row.Status == "completed", ct)) ||
                !await VerifyBlob(blob, ct))
                return ApiProblem.Unprocessable(http, "ai.unverified_result", "Rezultatul necesită un blob verificat și asociat AI Host-ului.");

            if (!await SourcesMatch(ReadRequest(job), ct))
                return SourceConflict(http);
            var now = Now;
            if (job.LeaseUntil <= now)
                return Expired(http);
            job.ResultSha256 = request.Sha256;
            job.ResultSizeBytes = request.SizeBytes;
            job.Progress = 100;
            Release(job, Completed, now);
            return Results.Ok(View(job));
        }, ct);

    private async Task<IResult> WithLease(HttpContext http, Guid id, Guid generation,
        Func<AiJob, long, Task<IResult>> apply, CancellationToken ct)
    {
        var host = Device(http);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockDevice(host, ct);
        if (!await IsHost(host, ct))
            return AccessDenied(http);

        var job = await LockJob(id, ct);
        if (job is null)
            return ApiProblem.NotFound(http, "ai.job_not_found");
        if (job.HostId != host || job.Generation != generation || generation == Guid.Empty || job.LeaseUntil <= Now)
            return Expired(http);
        // Keep requester revocation and grant changes ordered with the host transition.
        await LockDevice(job.RequesterId, ct);
        if (!await CanRequest(job.RequesterId, job.CourseId, ct) ||
            !await SourcesMatch(ReadRequest(job), ct))
            return SourceConflict(http);
        var now = Now;
        if (job.LeaseUntil <= now)
            return Expired(http);
        job.UpdatedAt = now;
        var result = await apply(job, now);
        if (result is IStatusCodeHttpResult { StatusCode: >= 400 })
            return result;
        await Save(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<IResult> Identity(HttpContext http, CancellationToken ct) =>
        await IsHost(Device(http), ct)
            ? Results.Ok(new { deviceId = Device(http), scopes = http.GetAuthenticatedDevice()!.Scopes })
            : AccessDenied(http);

    public Task<IResult> Sources(HttpContext http, Guid id, AiQueueHeartbeat request, CancellationToken ct) =>
        WithLease(http, id, request.Generation, async (job, _) =>
        {
            var manifest = await ReadSources(ReadRequest(job), ct, includePayload: true);
            return manifest is not null && job.LeaseUntil > Now ? Results.Ok(manifest) :
                manifest is null ? SourceConflict(http) : Expired(http);
        }, ct);

    private async Task<bool> SourcesMatch(AiQueueSubmit request, CancellationToken ct) =>
        await ReadSources(request, ct) is not null;

    private sealed record SourcePayload(AiQueueSource Source, string Payload, string PayloadSha256);

    private async Task<SourcePayload[]?> ReadSources(AiQueueSubmit request, CancellationToken ct, bool includePayload = false)
    {
        var ids = request.Sources.Select(source => source.Id).Append(request.LectureId).Append(request.CourseId).Distinct().ToArray();
        var rows = await db.SyncEntities.AsNoTracking().Where(row => ids.Contains(row.EntityId) && row.DeletedAt == null)
            .ToDictionaryAsync(row => (row.EntityType, row.EntityId), ct);

        if (!rows.ContainsKey(("course", request.CourseId)) ||
            !rows.TryGetValue(("lecture", request.LectureId), out var lecture) ||
            lecture.Rev != request.LectureRevision || Property(lecture.Payload, "course_id") != request.CourseId)
            return null;

        var hashes = request.Sources.Select(source => source.Sha256).OfType<string>().Distinct().ToArray();
        var availableBlobs = hashes.Length == 0 ? [] : await db.Blobs.AsNoTracking()
            .Where(blob => hashes.Contains(blob.Sha256)).Select(blob => blob.Sha256).ToListAsync(ct);
        var result = new List<SourcePayload>(request.Sources.Length);
        foreach (var source in request.Sources)
        {
            if (!rows.TryGetValue((source.Type, source.Id), out var row) || row.Rev != source.Revision)
                return null;

            if (source.Type == "lecture")
            {
                if (source.Id != request.LectureId || Property(row.Payload, "audio_sha256") != source.Sha256)
                    return null;
            }
            else if (source.Type == "study_material")
            {
                if (Property(row.Payload, "lectureId") != request.LectureId ||
                    Property(row.Payload, "kind") is not ("transcript" or "pdf") ||
                    Property(row.Payload, "sha256") != source.Sha256)
                    return null;
            }
            else if (Property(row.Payload, "lecture_id") != request.LectureId ||
                source.Type == "recording_segment" && Property(row.Payload, "sha256") != source.Sha256)
                return null;

            if (source.Sha256 is not null && !availableBlobs.Contains(source.Sha256, StringComparer.Ordinal))
                return null;
            if (includePayload)
                result.Add(new(source, row.Payload, Secrets.Sha256Hex(row.Payload)));
        }
        return result.ToArray();
    }

    private static async Task<bool> VerifyBlob(BlobEntity blob, CancellationToken ct)
    {
        try
        {
            await using var file = new FileStream(blob.StoragePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 64 * 1024, useAsync: true);
            return file.Length == blob.SizeBytes &&
                Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct)) == blob.Sha256;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private Task<bool> IsPaired(string id, string platform, CancellationToken ct) =>
        db.Devices.AnyAsync(row => row.Id == id && row.Platform == platform && row.PairedAt != null && row.RevokedAt == null, ct);

    private async Task<bool> CanRequest(string device, string course, CancellationToken ct) =>
        await IsPaired(device, "android", ct) &&
        await db.AiCourseGrants.AnyAsync(row => row.DeviceId == device && row.CourseId == course, ct);

    private Task<bool> IsHost(string device, CancellationToken ct) =>
        device == options.AiHostDeviceId ? IsPaired(device, "windows", ct) : Task.FromResult(false);

    private async Task LockDevice(string device, CancellationToken ct)
    {
        // Serialize submissions per requester and claims per registered host. SQLite's write
        // transaction serializes writes in the test provider.
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM devices WHERE id = {device} FOR UPDATE", ct);
    }

    private async Task<AiJob?> LockJob(Guid id, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM ai_jobs WHERE \"Id\" = {id} FOR UPDATE", ct);
        return await db.AiJobs.FindAsync([id], ct);
    }

    private Task<int> Save(CancellationToken ct) => db.SaveChangesAsync(ct);

    private static void Recover(AiJob job, long now)
    {
        if (job.LeaseUntil <= now && ActiveStates.Contains(job.State))
            Release(job, job.Attempt >= MaxAttempts ? Failed : Queued, now, "lease_expired");
    }

    private static void Release(AiJob job, string state, long now, string? failure = null)
    {
        job.State = state;
        job.UpdatedAt = now;
        job.HostId = null;
        job.Generation = null;
        job.LeaseUntil = null;
        job.FailureCode = failure;
        if (state == Queued)
        {
            job.AvailableAt = now;
            job.Progress = 0;
        }
    }

    private static bool Valid(AiQueueSubmit request) =>
        request.RequestId != Guid.Empty && IsId(request.CourseId) && IsId(request.LectureId) &&
        request.LectureRevision > 0 && request.Options is not null && request.Sources is { Length: > 0 and <= 64 } &&
        request.Sources.All(source => source is not null && IsId(source.Id) && source.Revision > 0 &&
            (source.Type switch
            {
                "lecture" or "recording_segment" or "study_material" => IsSha(source.Sha256),
                "note" or "bookmark" => source.Sha256 is null,
                _ => false,
            })) && request.Sources.DistinctBy(source => (source.Type, source.Id)).Count() == request.Sources.Length;

    private static bool IsId(string? value) => value is { Length: > 0 and <= 64 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':' or '.');

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static string Device(HttpContext http) => http.GetAuthenticatedDevice()!.Id;
    private static AiQueueSubmit ReadRequest(AiJob job) =>
        JsonSerializer.Deserialize<AiQueueSubmit>(job.RequestJson, ServerJson.Options)!;

    private static string? Property(string json, string key)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;
    }

    private static AiQueueView View(AiJob job) =>
        new(job.Id, job.RequestId, job.State, job.Attempt, job.Progress, job.CreatedAt, job.UpdatedAt,
            job.AvailableAt, job.FailureCode, job.ResultSha256, job.ResultSizeBytes);

    private static IResult AccessDenied(HttpContext http) =>
        ApiProblem.Forbidden(http, "ai.access_denied", "Dispozitivul nu are acces la această operație AI.");
    private static IResult SourceConflict(HttpContext http) =>
        ApiProblem.Conflict(http, "ai.source_or_access_changed", "Accesul sau versiunile surselor nu mai corespund cererii.");
    private static IResult Expired(HttpContext http) =>
        ApiProblem.Conflict(http, "ai.stale_lease", "Rezervarea este expirată sau generația nu mai este activă.");
}
