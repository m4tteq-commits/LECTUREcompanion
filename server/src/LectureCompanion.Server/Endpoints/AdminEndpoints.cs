using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Endpoints;

public sealed class ServerRuntime
{
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
}

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/admin/devices", ListDevices)
            .AddEndpointFilter<AdminAuthFilter>();
        app.MapPost("/api/v1/admin/devices/{deviceId}/revoke", RevokeDevice)
            .AddEndpointFilter<AdminAuthFilter>();
        app.MapGet("/api/v1/admin/status", Status)
            .AddEndpointFilter<AdminAuthFilter>();

        return app;
    }

    private static async Task<IResult> ListDevices(ServerDbContext db, CancellationToken ct)
    {
        var devices = await db.Devices
            .AsNoTracking()
            .OrderByDescending(d => d.Id)
            .ToListAsync(ct);

        var result = devices.Select(d => new DeviceSummary(
            d.Id,
            d.Name,
            d.Platform,
            d.AppVersion,
            SplitScopes(d.Scopes),
            d.RevokedAt is null ? "active" : "revoked",
            d.PairedAt,
            d.LastSeenAt,
            d.RevokedAt)).ToList();

        return Results.Json(new DevicesResponse(result), ServerJson.Options);
    }

    private static async Task<IResult> RevokeDevice(
        HttpContext http,
        string deviceId,
        ServerDbContext db,
        CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, ct);
        if (device is null)
        {
            return ApiProblem.NotFound(http, "device.not_found");
        }

        if (device.RevokedAt is null)
        {
            device.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> Status(
        ServerDbContext db,
        BlobStorage storage,
        ServerRuntime runtime,
        ServerOptions options,
        CancellationToken ct)
    {
        var latestSeq = await db.SyncChanges
            .AsNoTracking()
            .OrderByDescending(c => c.ChangeSeq)
            .Select(c => (long?)c.ChangeSeq)
            .FirstOrDefaultAsync(ct) ?? 0;

        var blobUsed = await db.Blobs.AsNoTracking().SumAsync(b => (long?)b.SizeBytes, ct) ?? 0;
        var databaseOk = await db.Database.CanConnectAsync(ct);
        var storageOk = Directory.Exists(storage.Root);

        return Results.Json(
            new AdminStatusResponse(
                databaseOk && storageOk ? "ok" : "degraded",
                options.ServerVersion,
                databaseOk ? "ok" : "unreachable",
                storageOk ? "ok" : "missing",
                latestSeq,
                blobUsed,
                storage.FreeBytes(),
                (long)(DateTimeOffset.UtcNow - runtime.StartedAt).TotalSeconds),
            ServerJson.Options);
    }

    private static string[] SplitScopes(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
