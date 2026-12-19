using System.Text.Json;
using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Endpoints;

public static partial class StudioDocumentEndpoints
{
    private sealed record WriteVersion(Guid VersionId, Guid? ParentId, string Sha256, string Payload,
        string? PdfSha256 = null, byte[]? Pdf = null);
    private sealed record VersionHeader(Guid VersionId, Guid? ParentId, int Revision, bool Conflict,
        string Sha256, string? PdfSha256);

    public static void MapStudioDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var route = app.MapGroup("/api/v1/ai/documents");
        MapTransfers(route);
        route.MapGet("/{id:guid}/share-recipients", ShareRecipients).RequireProtocolV1().RequireDeviceScope("ai:complete");
        route.MapPut("/{id:guid}/share", Share).RequireProtocolV1().RequireDeviceScope("ai:complete");
        route.MapGet("/", List).RequireProtocolV1().RequireDeviceScope("ai:read");
        route.MapGet("/{id:guid}/versions", History).RequireProtocolV1().RequireDeviceScope("ai:read");
        route.MapGet("/{id:guid}/versions/{version:guid}", Read).RequireProtocolV1().RequireDeviceScope("ai:read");
        route.MapGet("/{id:guid}/versions/{version:guid}/pdf", Pdf).RequireProtocolV1().RequireDeviceScope("ai:read");
        route.MapGet("/{id:guid}/host/versions", HostHistory).RequireProtocolV1().RequireDeviceScope("ai:complete");
        route.MapGet("/{id:guid}/host/versions/{version:guid}", HostRead).RequireProtocolV1().RequireDeviceScope("ai:complete");
        route.MapPut("/{id:guid}/host", (Guid id, WriteVersion body, HttpContext http, ServerOptions options,
            ServerDbContext db, CancellationToken ct) => Write(id, body, http, options, db, true, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:complete");
        route.MapPut("/{id:guid}/edit", (Guid id, WriteVersion body, HttpContext http, ServerOptions options,
            ServerDbContext db, CancellationToken ct) => Write(id, body, http, options, db, false, ct))
            .RequireProtocolV1().RequireDeviceScope("ai:submit");
    }

    private sealed class DocumentAccess
    {
        public Guid Id { get; init; }
        public required string RecipientId { get; init; }
        public required string CourseId { get; init; }
        public required string LectureId { get; init; }
    }

    private static IQueryable<DocumentAccess> Accessible(ServerDbContext db, string host) =>
        db.AiJobs.Where(j => j.State == "completed")
            .Select(j => new { j.Id, RecipientId = j.RequesterId, j.CourseId, j.LectureId })
            .Concat(db.StudioDocumentShares.Where(s => s.OwnerId == host)
                .Select(s => new { s.Id, s.RecipientId, s.CourseId, s.LectureId }))
            .Where(s => db.AiCourseGrants.Any(g => g.DeviceId == s.RecipientId && g.CourseId == s.CourseId) &&
                db.Devices.Any(d => d.Id == s.RecipientId && d.Platform == "android" && d.PairedAt != null && d.RevokedAt == null))
            .Select(s => new DocumentAccess { Id = s.Id, RecipientId = s.RecipientId, CourseId = s.CourseId, LectureId = s.LectureId });

    private static IQueryable<DocumentAccess> AuthorizedJobs(ServerDbContext db, HttpContext http) =>
        Accessible(db, http.RequestServices.GetRequiredService<ServerOptions>().AiHostDeviceId ?? "")
            .Where(s => s.RecipientId == http.GetAuthenticatedDevice()!.Id);

    private static async Task<IResult> List(string lectureId, HttpContext http, ServerDbContext db, CancellationToken ct) =>
        Results.Ok(await AuthorizedJobs(db, http).Where(job => job.LectureId == lectureId &&
            db.StudioDocumentVersions.Any(v => v.JobId == job.Id)).OrderBy(job => job.Id)
            .Select(job => new { documentId = job.Id, job.CourseId, job.LectureId }).ToArrayAsync(ct));

    private static async Task<IResult> History(Guid id, int? after, HttpContext http, ServerDbContext db, CancellationToken ct)
    {
        if (!await AuthorizedJobs(db, http).AnyAsync(job => job.Id == id, ct))
            return Results.NotFound();
        return await Headers(id, after, db, ct);
    }

    private static async Task<IResult> Headers(Guid id, int? after, ServerDbContext db, CancellationToken ct) =>
        Results.Ok(await db.StudioDocumentVersions.Where(v => v.JobId == id && v.Revision > (after ?? 0))
            .OrderBy(v => v.Revision).Take(100).Select(v => new VersionHeader(v.VersionId, v.ParentId, v.Revision,
                v.Conflict, v.Sha256, v.PdfSha256)).ToArrayAsync(ct));

    private static async Task<IResult> HostHistory(Guid id, int? after, HttpContext http,
        ServerOptions options, ServerDbContext db, CancellationToken ct) =>
        await HostCanRead(id, http, options, db, ct) ? await Headers(id, after, db, ct) : Results.NotFound();

    private static async Task<IResult> HostRead(Guid id, Guid version, HttpContext http,
        ServerOptions options, ServerDbContext db, CancellationToken ct) =>
        await HostCanRead(id, http, options, db, ct) &&
        await db.StudioDocumentVersions.Where(v => v.JobId == id && v.VersionId == version)
            .Select(v => new { v.Payload, v.Sha256 }).SingleOrDefaultAsync(ct) is { } result
            ? Results.Ok(result) : Results.NotFound();

    private static async Task<bool> HostCanRead(Guid id, HttpContext http, ServerOptions options, ServerDbContext db, CancellationToken ct)
    {
        var caller = http.GetAuthenticatedDevice()!.Id;
        return caller == options.AiHostDeviceId &&
            await db.Devices.AnyAsync(d => d.Id == caller && d.Platform == "windows" && d.PairedAt != null && d.RevokedAt == null, ct) &&
            await Accessible(db, caller).AnyAsync(j => j.Id == id, ct);
    }

    private static IQueryable<StudioDocumentVersion> VisibleVersion(Guid id, Guid version, HttpContext http, ServerDbContext db) =>
        from v in db.StudioDocumentVersions
        join job in AuthorizedJobs(db, http) on v.JobId equals job.Id
        where v.JobId == id && v.VersionId == version
        select v;

    private static async Task<IResult> Read(Guid id, Guid version, HttpContext http, ServerDbContext db, CancellationToken ct) =>
        await VisibleVersion(id, version, http, db).Select(v => new { v.Payload, v.Sha256 }).SingleOrDefaultAsync(ct) is { } result
            ? Results.Ok(result) : Results.NotFound();

    private static async Task<IResult> Pdf(Guid id, Guid version, HttpContext http, ServerDbContext db, CancellationToken ct) =>
        await VisibleVersion(id, version, http, db).Select(v => v.Pdf).SingleOrDefaultAsync(ct) is { } bytes
            ? Results.File(bytes, "application/pdf", enableRangeProcessing: true) : Results.NotFound();

    private static async Task<IResult> Write(Guid id, WriteVersion body, HttpContext http, ServerOptions options,
        ServerDbContext db, bool host, CancellationToken ct)
    {
        var caller = http.GetAuthenticatedDevice()!.Id;
        if (body.VersionId == Guid.Empty || body.Payload is not { Length: > 0 and <= 6_000_000 } ||
            body.Sha256 != Secrets.Sha256Hex(body.Payload) || body.Pdf is { Length: > 12_000_000 })
            return Results.BadRequest();
        if (host && (caller != options.AiHostDeviceId || !await db.Devices.AnyAsync(d =>
            d.Id == caller && d.Platform == "windows" && d.PairedAt != null && d.RevokedAt == null, ct)))
            return Results.NotFound();
        if (!host && !await db.Devices.AnyAsync(d => d.Id == caller && d.Platform == "android" && d.PairedAt != null, ct))
            return Results.NotFound();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // A no-op row update serializes writes for the same document, including the first version.
        var jobs = host ? Accessible(db, caller) : AuthorizedJobs(db, http);
        if (await jobs.SingleOrDefaultAsync(job => job.Id == id, ct) is not { } job)
            return Results.NotFound();
        if (await db.AiJobs.Where(j => j.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.UpdatedAt, j => j.UpdatedAt), ct) == 0)
            await db.StudioDocumentShares.Where(j => j.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(j => j.OwnerId, j => j.OwnerId), ct);
        if (!await jobs.AnyAsync(j => j.Id == id, ct))
            return Results.NotFound();
        var versions = db.StudioDocumentVersions.Where(v => v.JobId == id);
        var existing = await versions.SingleOrDefaultAsync(v => v.VersionId == body.VersionId, ct);
        if (existing is not null)
            return existing.AuthorId == caller && existing.Sha256 == body.Sha256 && existing.ParentId == body.ParentId &&
                existing.PdfSha256 == body.PdfSha256 ? Results.Ok(Header(existing)) : Results.Conflict();

        var latest = await versions.OrderByDescending(v => v.Revision).Select(v => (int?)v.Revision).FirstOrDefaultAsync(ct) ?? 0;
        var head = await versions.Where(v => !v.Conflict).OrderByDescending(v => v.Revision).FirstOrDefaultAsync(ct);
        var parent = body.ParentId is { } parentId ? await versions.SingleOrDefaultAsync(v => v.VersionId == parentId, ct) : null;
        if ((latest > 0 && parent is null) || (!host && parent is null))
            return Results.Conflict();

        var resolvesConflict = false;
        try
        {
            using var json = JsonDocument.Parse(body.Payload);
            var p = json.RootElement;
            if (p.GetProperty("contractVersion").GetInt32() != 1 || p.GetProperty("documentId").GetGuid() != id ||
                p.GetProperty("jobId").GetGuid() != id || p.GetProperty("courseId").GetString() != job.CourseId ||
                p.GetProperty("lectureId").GetString() != job.LectureId)
                return Results.BadRequest();
            if (host)
            {
                if (!ValidHost(p, body))
                    return Results.BadRequest();
                var original = await versions.Where(v => v.Revision == 1).Select(v => v.Payload).SingleOrDefaultAsync(ct);
                if (original is not null)
                {
                    using var first = JsonDocument.Parse(original);
                    if (first.RootElement.GetProperty("snapshotSha256").GetString() != p.GetProperty("snapshotSha256").GetString() ||
                        first.RootElement.GetProperty("snapshot").GetRawText() != p.GetProperty("snapshot").GetRawText())
                        return Results.Conflict();
                }
            }
            else
            {
                var anchor = parent!;
                for (var depth = 0; depth < 256; depth++)
                {
                    using var candidate = JsonDocument.Parse(anchor.Payload);
                    if (candidate.RootElement.TryGetProperty("fields", out _))
                        break;
                    if (anchor.ParentId is not { } ancestor)
                        return Results.BadRequest();
                    anchor = await versions.SingleAsync(v => v.VersionId == ancestor, ct);
                }
                using var baseline = JsonDocument.Parse(anchor.Payload);
                if (!ValidEdit(p, baseline.RootElement, body))
                    return Results.BadRequest();
                if (p.TryGetProperty("resolveAgainst", out var resolution))
                {
                    if (!parent!.Conflict || head?.VersionId != resolution.GetGuid())
                        return Results.Conflict();
                    resolvesConflict = true;
                }
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Results.BadRequest();
        }
        var row = new StudioDocumentVersion
        {
            JobId = id, VersionId = body.VersionId, ParentId = body.ParentId, Revision = latest + 1,
            AuthorId = caller, Conflict = !resolvesConflict && head?.VersionId != body.ParentId, Payload = body.Payload,
            Sha256 = body.Sha256, Pdf = body.Pdf, PdfSha256 = body.PdfSha256,
        };
        db.StudioDocumentVersions.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(Header(row));
    }

    private static bool ValidHost(JsonElement p, WriteVersion body)
    {
        var snapshot = p.GetProperty("snapshot");
        var approval = p.GetProperty("academicStatus").GetString();
        var canPrint = p.GetProperty("canPrint").GetBoolean();
        if (snapshot.GetProperty("sha256").GetString() != p.GetProperty("snapshotSha256").GetString() ||
            p.GetProperty("document").ValueKind != JsonValueKind.Object || p.GetProperty("fields").ValueKind != JsonValueKind.Array ||
            p.GetProperty("assessment").ValueKind != JsonValueKind.Object ||
            approval is not ("draft" or "review" or "blocked" or "approved") || canPrint != (approval == "approved"))
            return false;
        if (body.Pdf is null)
            return body.PdfSha256 is null && p.GetProperty("pdf").ValueKind == JsonValueKind.Null;
        return canPrint && body.Pdf.AsSpan().StartsWith("%PDF-"u8) &&
            p.GetProperty("pdf").GetProperty("sha256").GetString() == body.PdfSha256 &&
            p.GetProperty("pdf").GetProperty("bytes").GetInt32() == body.Pdf.Length &&
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(body.Pdf)) == body.PdfSha256;
    }

    private static bool ValidEdit(JsonElement p, JsonElement baseline, WriteVersion body)
    {
        // Android can replace only values of pre-existing editor fields. All evidence stays in the parent.
        var allowed = new HashSet<string>(["contractVersion", "documentId", "jobId", "courseId", "lectureId", "edits"]);
        if (p.TryGetProperty("resolveAgainst", out _))
            allowed.Add("resolveAgainst");
        if (body.Pdf is not null || body.PdfSha256 is not null || p.EnumerateObject().Any(prop => !allowed.Remove(prop.Name)) ||
            allowed.Count != 0 || !baseline.TryGetProperty("fields", out var fields))
            return false;
        var validKeys = fields.EnumerateArray().Select(v => v.GetProperty("key").GetString()).ToHashSet(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var edits = p.GetProperty("edits");
        return edits.GetArrayLength() <= 200 && (edits.GetArrayLength() > 0 || p.TryGetProperty("resolveAgainst", out _)) &&
            edits.EnumerateArray().All(edit =>
            edit.EnumerateObject().Count() == 2 && edit.GetProperty("key").GetString() is { } key && validKeys.Contains(key) &&
            keys.Add(key) && edit.GetProperty("value").GetString() is { Length: <= 12000 });
    }

    private static VersionHeader Header(StudioDocumentVersion v) =>
        new(v.VersionId, v.ParentId, v.Revision, v.Conflict, v.Sha256, v.PdfSha256);
}
