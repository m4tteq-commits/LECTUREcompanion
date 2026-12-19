using System.Security.Cryptography;
using System.Text.Json;
using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Endpoints;

public static partial class StudioDocumentEndpoints
{
    private const int ChunkBytes = 256 * 1024;
    private const int TransferBytes = 26 * 1024 * 1024;
    private sealed record TransferRequest(int Length, string Sha256);
    private sealed record ShareRequest(string RecipientId, string CourseId, string LectureId);

    private static async Task<IResult> ShareRecipients(Guid id, string courseId, string lectureId, HttpContext http,
        ServerOptions options, ServerDbContext db, CancellationToken ct)
    {
        var caller = http.GetAuthenticatedDevice()!.Id;
        if (caller != options.AiHostDeviceId || !await db.Devices.AnyAsync(d =>
                d.Id == caller && d.Platform == "windows" && d.PairedAt != null && d.RevokedAt == null, ct))
            return Results.NotFound();

        var lecture = await db.SyncEntities.Where(e => e.EntityType == "lecture" && e.EntityId == lectureId && e.DeletedAt == null)
            .Select(e => e.Payload).SingleOrDefaultAsync(ct);
        var course = await db.SyncEntities.Where(e => e.EntityType == "course" && e.EntityId == courseId && e.DeletedAt == null)
            .Select(e => e.Payload).SingleOrDefaultAsync(ct);
        if (lecture is null || course is null)
            return Results.NotFound();
        using var lectureData = JsonDocument.Parse(lecture);
        if (!lectureData.RootElement.TryGetProperty("course_id", out var owner) || owner.GetString() != courseId)
            return Results.NotFound();
        using var courseData = JsonDocument.Parse(course);
        var title = courseData.RootElement.TryGetProperty("title", out var label) && label.ValueKind == JsonValueKind.String
            ? label.GetString() : courseId;
        var existing = await db.StudioDocumentShares.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (existing is not null && (existing.OwnerId != caller || existing.CourseId != courseId || existing.LectureId != lectureId))
            return Results.NotFound();
        var isQueueDocument = await db.AiJobs.AnyAsync(j => j.Id == id, ct);
        var devices = await db.Devices.Where(d => d.Platform == "android" && d.PairedAt != null && d.RevokedAt == null)
            .OrderBy(d => d.Name).ThenBy(d => d.Id).Select(d => new
            {
                d.Id, d.Name,
                HasCourseGrant = db.AiCourseGrants.Any(g => g.DeviceId == d.Id && g.CourseId == courseId),
            }).ToArrayAsync(ct);
        return Results.Ok(new
        {
            courseId, courseTitle = title,
            recipients = devices.Select(d => new
            {
                d.Id, d.Name, d.HasCourseGrant,
                Eligible = d.HasCourseGrant && !isQueueDocument && (existing is null || existing.RecipientId == d.Id),
            }).ToArray(),
        });
    }

    private static void MapTransfers(RouteGroupBuilder route)
    {
        foreach (var host in new[] { true, false })
        {
            var scope = host ? "ai:complete" : "ai:submit";
            var transfers = route.MapGroup(host ? "/{id:guid}/host/transfers" : "/{id:guid}/edit/transfers");
            transfers.MapPut("/{transfer:guid}", (Guid id, Guid transfer, TransferRequest request, HttpContext http,
                ServerOptions options, ServerDbContext db, TimeProvider clock, CancellationToken ct) => Begin(id, transfer, request, http, options, db, clock, host, ct))
                .RequireProtocolV1().RequireDeviceScope(scope);
            transfers.MapPut("/{transfer:guid}/chunks/{offset:int}", (Guid id, Guid transfer, int offset,
                HttpContext http, ServerOptions options, ServerDbContext db, TimeProvider clock, CancellationToken ct) =>
                Append(id, transfer, offset, http, options, db, clock, host, ct)).RequireProtocolV1().RequireDeviceScope(scope);
            transfers.MapPost("/{transfer:guid}/complete", (Guid id, Guid transfer,
                HttpContext http, ServerOptions options, ServerDbContext db, TimeProvider clock, CancellationToken ct) =>
                Finish(id, transfer, http, options, db, clock, host, ct)).RequireProtocolV1().RequireDeviceScope(scope);
        }
    }

    private static async Task<IResult> Share(Guid id, ShareRequest request, HttpContext http, ServerOptions options,
        ServerDbContext db, CancellationToken ct)
    {
        var caller = http.GetAuthenticatedDevice()!.Id;
        if (id == Guid.Empty || request.RecipientId is not { Length: > 0 and <= 64 } ||
            request.CourseId is not { Length: > 0 and <= 64 } || request.LectureId is not { Length: > 0 and <= 64 })
            return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM devices WHERE id = {caller} FOR UPDATE", ct);
        if (caller != options.AiHostDeviceId || !await db.Devices.AnyAsync(d =>
                d.Id == caller && d.Platform == "windows" && d.PairedAt != null && d.RevokedAt == null, ct) ||
            !await db.Devices.AnyAsync(d => d.Id == request.RecipientId && d.Platform == "android" &&
                d.PairedAt != null && d.RevokedAt == null, ct) ||
            !await db.AiCourseGrants.AnyAsync(g => g.DeviceId == request.RecipientId && g.CourseId == request.CourseId, ct))
            return Results.NotFound();
        var lecture = await db.SyncEntities.Where(e => e.EntityType == "lecture" && e.EntityId == request.LectureId && e.DeletedAt == null)
            .Select(e => e.Payload).SingleOrDefaultAsync(ct);
        if (lecture is null || !await db.SyncEntities.AnyAsync(e => e.EntityType == "course" &&
            e.EntityId == request.CourseId && e.DeletedAt == null, ct))
            return Results.NotFound();
        using var metadata = JsonDocument.Parse(lecture);
        if (!metadata.RootElement.TryGetProperty("course_id", out var course) || course.GetString() != request.CourseId)
            return Results.NotFound();
        if (await db.AiJobs.AnyAsync(j => j.Id == id, ct))
            return Results.Conflict();
        var existing = await db.StudioDocumentShares.FindAsync([id], ct);
        if (existing is not null)
            return existing.OwnerId == caller && existing.RecipientId == request.RecipientId &&
                existing.CourseId == request.CourseId && existing.LectureId == request.LectureId ? Results.NoContent() : Results.Conflict();
        db.StudioDocumentShares.Add(new() { Id = id, OwnerId = caller, RecipientId = request.RecipientId,
            CourseId = request.CourseId, LectureId = request.LectureId });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private static Task<bool> TransferAllowed(Guid id, HttpContext http, ServerOptions options,
        ServerDbContext db, bool host, CancellationToken ct) => host
            ? HostCanRead(id, http, options, db, ct)
            : AuthorizedJobs(db, http).AnyAsync(j => j.Id == id, ct);

    private static IQueryable<StudioDocumentTransfer> TransferRows(Guid id, Guid transfer, string caller, ServerDbContext db) =>
        db.StudioDocumentTransfers.Where(t => t.DocumentId == id && t.Id == transfer && t.AuthorId == caller);

    private static async Task<IResult> Begin(Guid id, Guid transfer, TransferRequest request, HttpContext http,
        ServerOptions options, ServerDbContext db, TimeProvider clock, bool host, CancellationToken ct)
    {
        if (transfer == Guid.Empty || request.Length is < 1 or > TransferBytes ||
            request.Sha256 is not { Length: 64 } || !request.Sha256.All(char.IsAsciiHexDigitLower))
            return Results.BadRequest();
        var caller = http.GetAuthenticatedDevice()!.Id;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM devices WHERE id = {caller} FOR UPDATE", ct);
        if (!await TransferAllowed(id, http, options, db, host, ct))
            return Results.NotFound();
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        await db.StudioDocumentTransfers.Where(t => t.AuthorId == caller && t.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        var row = await TransferRows(id, transfer, caller, db).SingleOrDefaultAsync(ct);
        if (row is null)
        {
            if (await db.StudioDocumentTransfers.CountAsync(t => t.AuthorId == caller && !t.Completed, ct) >= 8)
                return Results.StatusCode(429);
            row = new() { DocumentId = id, Id = transfer, AuthorId = caller, Length = request.Length, Sha256 = request.Sha256,
                ExpiresAt = now + 172800 };
            db.StudioDocumentTransfers.Add(row);
            await db.SaveChangesAsync(ct);
        }
        if (row.Length != request.Length || row.Sha256 != request.Sha256)
            return Results.Conflict();
        await tx.CommitAsync(ct);
        return Results.Ok(new { offset = row.Offset, chunkBytes = ChunkBytes });
    }

    private static async Task<IResult> Append(Guid id, Guid transfer, int offset, HttpContext http,
        ServerOptions options, ServerDbContext db, TimeProvider clock, bool host, CancellationToken ct)
    {
        if (offset < 0 || http.Request.ContentLength is not > 0 or > ChunkBytes)
            return Results.BadRequest();
        var bytes = new byte[(int)http.Request.ContentLength.Value];
        await http.Request.Body.ReadExactlyAsync(bytes, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var caller = http.GetAuthenticatedDevice()!.Id;
        var rows = TransferRows(id, transfer, caller, db);
        if (!await TransferAllowed(id, http, options, db, host, ct) ||
            await rows.ExecuteUpdateAsync(s => s.SetProperty(t => t.Offset, t => t.Offset), ct) != 1)
            return Results.NotFound();
        var row = await rows.SingleAsync(ct);
        if (row.ExpiresAt <= clock.GetUtcNow().ToUnixTimeSeconds() || row.Completed)
            return Results.NotFound();
        if (offset > row.Offset || offset > row.Length - bytes.Length)
            return Results.Conflict(new { offset = row.Offset });
        if (offset < row.Offset)
            return offset + bytes.Length <= row.Offset && row.Bytes.AsSpan(offset, bytes.Length).SequenceEqual(bytes)
                ? Results.Ok(new { offset = row.Offset }) : Results.Conflict(new { offset = row.Offset });

        row.Bytes = [.. row.Bytes, .. bytes];
        row.Offset += bytes.Length;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { offset = row.Offset });
    }

    private static async Task<IResult> Finish(Guid id, Guid transfer, HttpContext http,
        ServerOptions options, ServerDbContext db, TimeProvider clock, bool host, CancellationToken ct)
    {
        var caller = http.GetAuthenticatedDevice()!.Id;
        if (!await TransferAllowed(id, http, options, db, host, ct))
            return Results.NotFound();
        var rows = TransferRows(id, transfer, caller, db);
        var row = await rows.AsNoTracking().SingleOrDefaultAsync(ct);
        if (row is null || row.Completed)
        {
            var published = await db.StudioDocumentVersions.AsNoTracking().SingleOrDefaultAsync(
                v => v.JobId == id && v.VersionId == transfer && v.AuthorId == caller, ct);
            return published is null ? Results.NotFound() : Results.Ok(Header(published));
        }
        if (row.ExpiresAt <= clock.GetUtcNow().ToUnixTimeSeconds() || row.Offset != row.Length ||
            Convert.ToHexStringLower(SHA256.HashData(row.Bytes)) != row.Sha256)
            return Results.Conflict();
        WriteVersion? version;
        try { version = JsonSerializer.Deserialize<WriteVersion>(row.Bytes, ServerJson.Options); }
        catch (JsonException) { return Results.BadRequest(); }
        if (version?.VersionId != transfer)
            return Results.BadRequest();
        var result = await Write(id, version, http, options, db, host, ct);
        if (result is IStatusCodeHttpResult { StatusCode: 200 })
            await rows.ExecuteUpdateAsync(s => s.SetProperty(t => t.Completed, true)
                .SetProperty(t => t.Bytes, Array.Empty<byte>()), ct);
        return result;
    }
}
