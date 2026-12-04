using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Endpoints;

public static class PairingEndpoints
{
    public static IEndpointRouteBuilder MapPairingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/admin/pairing-codes", CreatePairingCode)
            .AddEndpointFilter<AdminAuthFilter>();
        app.MapGet("/api/v1/admin/pairing-codes", ListPairingCodes)
            .AddEndpointFilter<AdminAuthFilter>();
        app.MapPost("/api/v1/admin/pairing-codes/{pairingId}/approve", ApprovePairing)
            .AddEndpointFilter<AdminAuthFilter>();
        app.MapPost("/api/v1/admin/pairing-codes/{pairingId}/deny", DenyPairing)
            .AddEndpointFilter<AdminAuthFilter>();

        app.MapPost("/api/v1/pairing/redeem", RedeemPairing);
        app.MapPost("/api/v1/pairing/{pairingId}/token", IssueToken);

        app.MapPost("/api/v1/devices/self/token/rotate", RotateToken)
            .RequireProtocolV1()
            .RequireDeviceScope("sync:read");
        app.MapPost("/api/v1/devices/self/revoke", RevokeSelf)
            .RequireProtocolV1()
            .RequireDeviceScope("sync:read");

        return app;
    }

    private static async Task<IResult> CreatePairingCode(
        HttpContext http,
        CreatePairingCodeRequest request,
        ServerDbContext db,
        ServerOptions options,
        CancellationToken ct)
    {
        var label = string.IsNullOrWhiteSpace(request.Label) ? "Dispozitiv nou" : request.Label.Trim();
        if (label.Length > 200)
        {
            return ApiProblem.Validation(http, "label are maximum 200 de caractere.");
        }

        var ttl = request.ExpiresInSeconds ?? options.PairingCodeTtlSeconds;
        if (ttl is < 60 or > 3600)
        {
            return ApiProblem.Validation(http, "expires_in_seconds trebuie să fie între 60 și 3600.");
        }

        string code = "";
        string codeHash = "";
        for (var attempt = 0; attempt < 8; attempt++)
        {
            code = Secrets.NewPairingCode();
            codeHash = Secrets.Sha256Hex(Secrets.NormalizePairingCode(code));
            var exists = await db.PairingCodes.AnyAsync(p => p.CodeHash == codeHash, ct);
            if (!exists)
            {
                break;
            }

            code = "";
        }

        if (code.Length == 0)
        {
            return ApiProblem.Create(
                http,
                StatusCodes.Status503ServiceUnavailable,
                "pairing.code_generation_failed",
                "Nu s-a putut genera codul",
                "Reîncearcă.");
        }

        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddSeconds(ttl);
        var pairing = new PairingCodeEntity
        {
            Id = Guid.CreateVersion7().ToString(),
            CodeHash = codeHash,
            Label = label,
            Status = "pending",
            DeviceName = "",
            DevicePlatform = "",
            AppVersion = "",
            Scopes = string.Join(',', ServerOptions.DefaultDeviceScopes),
            CreatedAt = now,
            ExpiresAt = expiresAt,
        };
        db.PairingCodes.Add(pairing);
        await db.SaveChangesAsync(ct);

        var publicUrl = ResolvePublicUrl(http, options);
        var qr = $"lecturecompanion://pair?u={Uri.EscapeDataString(publicUrl)}&c={Uri.EscapeDataString(code)}";
        if (!string.IsNullOrWhiteSpace(options.TlsCaSpkiSha256))
        {
            qr += $"&fp={Uri.EscapeDataString("SHA256:" + options.TlsCaSpkiSha256)}";
        }

        // The code is returned once and never written to logs.
        return Results.Json(
            new PairingCodeResponse(pairing.Id, code, expiresAt, qr),
            ServerJson.Options,
            statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> ListPairingCodes(
        ServerDbContext db,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        // UUIDv7 ids are time-ordered, and SQLite cannot ORDER BY DateTimeOffset.
        var rows = await db.PairingCodes
            .AsNoTracking()
            .OrderByDescending(p => p.Id)
            .Take(100)
            .ToListAsync(ct);

        var result = rows.Select(p => new PairingCodeSummary(
            p.Id,
            p.Label,
            EffectiveStatus(p, now),
            p.CreatedAt,
            p.ExpiresAt,
            string.IsNullOrWhiteSpace(p.DeviceName) ? null : p.DeviceName,
            string.IsNullOrWhiteSpace(p.DevicePlatform) ? null : p.DevicePlatform)).ToList();

        return Results.Json(result, ServerJson.Options);
    }

    private static async Task<IResult> ApprovePairing(
        HttpContext http,
        string pairingId,
        ApprovePairingRequest? request,
        ServerDbContext db,
        CancellationToken ct)
    {
        var pairing = await db.PairingCodes.FirstOrDefaultAsync(p => p.Id == pairingId, ct);
        if (pairing is null)
        {
            return ApiProblem.NotFound(http, "pairing.not_found");
        }

        var now = DateTimeOffset.UtcNow;
        if (pairing.ExpiresAt < now)
        {
            return ApiProblem.Gone(http, "pairing.expired", "Cererea de asociere a expirat.");
        }

        if (pairing.Status is "denied")
        {
            return ApiProblem.Conflict(http, "pairing.denied", "Cererea a fost refuzată.");
        }

        if (pairing.Status is "used")
        {
            return ApiProblem.Conflict(http, "pairing.used", "Tokenul a fost deja emis.");
        }

        if (pairing.RedeemedAt is null)
        {
            return ApiProblem.Conflict(
                http,
                "pairing.not_redeemed",
                "Dispozitivul trebuie să introducă mai întâi codul.");
        }

        var scopes = (request?.Scopes is { Length: > 0 } requested
                ? requested
                : ServerOptions.DefaultDeviceScopes)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var invalid = scopes.FirstOrDefault(s => !ServerOptions.AllowedScopes.Contains(s, StringComparer.Ordinal));
        if (invalid is not null)
        {
            return ApiProblem.Validation(http, $"Scope necunoscut: {invalid}.");
        }

        if (scopes.Length == 0)
        {
            return ApiProblem.Validation(http, "Este necesar cel puțin un scope.");
        }

        if (pairing.Status is "approved")
        {
            return Results.Json(
                new ApprovePairingResponse(
                    pairing.Id,
                    pairing.Status,
                    pairing.Scopes.Split(',', StringSplitOptions.RemoveEmptyEntries),
                    pairing.ExpiresAt),
                ServerJson.Options);
        }

        pairing.Status = "approved";
        pairing.Scopes = string.Join(',', scopes);
        pairing.ApprovedAt = now;
        await db.SaveChangesAsync(ct);

        return Results.Json(
            new ApprovePairingResponse(pairing.Id, pairing.Status, scopes, pairing.ExpiresAt),
            ServerJson.Options);
    }

    private static async Task<IResult> DenyPairing(
        HttpContext http,
        string pairingId,
        ServerDbContext db,
        CancellationToken ct)
    {
        var pairing = await db.PairingCodes.FirstOrDefaultAsync(p => p.Id == pairingId, ct);
        if (pairing is null)
        {
            return ApiProblem.NotFound(http, "pairing.not_found");
        }

        if (pairing.Status is "used")
        {
            return ApiProblem.Conflict(http, "pairing.used", "Tokenul a fost deja emis.");
        }

        pairing.Status = "denied";
        pairing.DeniedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RedeemPairing(
        HttpContext http,
        RedeemPairingRequest request,
        ServerDbContext db,
        ServerOptions options,
        SlidingWindowRateLimiter limiter,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!limiter.TryAcquire($"redeem:{ip}", options.RedeemRateLimitPerTenMinutes, TimeSpan.FromMinutes(10), now))
        {
            http.Response.Headers.RetryAfter = "600";
            return ApiProblem.RateLimited(http);
        }

        var normalized = Secrets.NormalizePairingCode(request.Code);
        if (normalized.Length != 8)
        {
            return ApiProblem.Create(
                http,
                StatusCodes.Status404NotFound,
                "pairing.code_invalid",
                "Cod invalid",
                "Codul introdus nu există.");
        }

        var hash = Secrets.Sha256Hex(normalized);
        var pairing = await db.PairingCodes.FirstOrDefaultAsync(p => p.CodeHash == hash, ct);
        if (pairing is null)
        {
            return ApiProblem.Create(
                http,
                StatusCodes.Status404NotFound,
                "pairing.code_invalid",
                "Cod invalid",
                "Codul introdus nu există.");
        }

        if (pairing.ExpiresAt < now)
        {
            return ApiProblem.Gone(http, "pairing.code_expired", "Codul a expirat.");
        }

        if (pairing.Status is "denied")
        {
            return ApiProblem.Conflict(http, "pairing.code_used", "Codul nu mai este disponibil.");
        }

        if (pairing.RedeemedAt is not null || pairing.Status is not "pending")
        {
            return ApiProblem.Conflict(http, "pairing.code_used", "Codul a fost deja folosit.");
        }

        var device = request.Device;
        var name = device?.Name?.Trim();
        var platform = device?.Platform?.Trim().ToLowerInvariant();
        var appVersion = device?.AppVersion?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            return ApiProblem.Validation(http, "device.name este obligatoriu (maximum 200 de caractere).");
        }

        if (string.IsNullOrWhiteSpace(platform) || platform.Length > 32)
        {
            return ApiProblem.Validation(http, "device.platform este obligatoriu (maximum 32 de caractere).");
        }

        if (appVersion.Length > 32)
        {
            return ApiProblem.Validation(http, "device.app_version are maximum 32 de caractere.");
        }

        var secret = Secrets.RandomToken();
        pairing.SecretHash = Secrets.Sha256Hex(secret);
        pairing.DeviceName = name;
        pairing.DevicePlatform = platform;
        pairing.AppVersion = appVersion;
        pairing.RedeemedAt = now;
        pairing.Status = "pending_approval";
        await db.SaveChangesAsync(ct);

        return Results.Json(
            new RedeemPairingResponse(pairing.Id, secret, pairing.Status, pairing.ExpiresAt),
            ServerJson.Options,
            statusCode: StatusCodes.Status202Accepted);
    }

    private static async Task<IResult> IssueToken(
        HttpContext http,
        string pairingId,
        ServerDbContext db,
        ServerOptions options,
        CancellationToken ct)
    {
        var secret = http.Request.Headers["X-Pairing-Secret"].ToString();
        if (string.IsNullOrWhiteSpace(secret))
        {
            return ApiProblem.Unauthorized(http, "pairing.secret_missing", "Lipsește X-Pairing-Secret.");
        }

        var pairing = await db.PairingCodes
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pairingId, ct);
        if (pairing is null)
        {
            return ApiProblem.NotFound(http, "pairing.not_found");
        }

        if (pairing.SecretHash is null || !Secrets.HashEquals(secret, pairing.SecretHash))
        {
            return ApiProblem.Unauthorized(http, "pairing.secret_invalid", "Secretul de asociere este invalid.");
        }

        var now = DateTimeOffset.UtcNow;
        if (pairing.ExpiresAt < now)
        {
            return ApiProblem.Gone(http, "pairing.expired", "Cererea de asociere a expirat.");
        }

        switch (pairing.Status)
        {
            case "pending_approval":
                return Results.Json(
                    new { status = "pending_approval" },
                    ServerJson.Options,
                    statusCode: StatusCodes.Status202Accepted);
            case "denied":
                return ApiProblem.Forbidden(http, "pairing.denied", "Cererea a fost refuzată.");
            case "used":
                return ApiProblem.Conflict(http, "pairing.used", "Tokenul a fost deja emis.");
            case "issuing":
                return ApiProblem.Conflict(http, "pairing.used", "Tokenul este în curs de emitere.");
            case "approved":
                break;
            default:
                return ApiProblem.Conflict(http, "pairing.not_approved", "Cererea nu este aprobată.");
        }

        var scopes = pairing.Scopes.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (scopes.Length == 0)
        {
            scopes = ServerOptions.DefaultDeviceScopes;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var claimed = await db.PairingCodes
            .Where(p => p.Id == pairing.Id && p.Status == "approved")
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(p => p.Status, "issuing")
                    .SetProperty(p => p.UsedAt, now),
                ct);

        if (claimed == 0)
        {
            await transaction.RollbackAsync(ct);
            return ApiProblem.Conflict(http, "pairing.used", "Tokenul a fost deja emis.");
        }

        var token = Secrets.RandomToken();
        var deviceId = Guid.CreateVersion7().ToString();
        db.Devices.Add(new DeviceEntity
        {
            Id = deviceId,
            Name = pairing.DeviceName,
            Platform = pairing.DevicePlatform,
            AppVersion = pairing.AppVersion,
            TokenHash = Secrets.Sha256Hex(token),
            TokenPrefix = Secrets.TokenPrefix(token) ?? "",
            Scopes = string.Join(',', scopes),
            CreatedAt = now,
            PairedAt = now,
            LastSeenAt = now,
        });

        await db.PairingCodes
            .Where(p => p.Id == pairing.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(p => p.Status, "used")
                    .SetProperty(p => p.DeviceId, deviceId),
                ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Results.Json(
            new PairingTokenResponse(null, deviceId, token, scopes, now),
            ServerJson.Options);
    }

    private static async Task<IResult> RotateToken(
        HttpContext http,
        ServerDbContext db,
        CancellationToken ct)
    {
        var authenticated = http.GetAuthenticatedDevice();
        if (authenticated is null)
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Dispozitiv necunoscut.");
        }

        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == authenticated.Id, ct);
        if (device is null)
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Dispozitiv necunoscut.");
        }

        var token = Secrets.RandomToken();
        device.TokenHash = Secrets.Sha256Hex(token);
        device.TokenPrefix = Secrets.TokenPrefix(token) ?? "";
        await db.SaveChangesAsync(ct);

        return Results.Json(
            new RotateTokenResponse(
                device.Id,
                token,
                device.Scopes.Split(',', StringSplitOptions.RemoveEmptyEntries),
                DateTimeOffset.UtcNow),
            ServerJson.Options);
    }

    private static async Task<IResult> RevokeSelf(
        HttpContext http,
        ServerDbContext db,
        CancellationToken ct)
    {
        var authenticated = http.GetAuthenticatedDevice();
        if (authenticated is null)
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Dispozitiv necunoscut.");
        }

        var now = DateTimeOffset.UtcNow;
        await db.Devices
            .Where(d => d.Id == authenticated.Id && d.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(d => d.RevokedAt, now),
                ct);

        return Results.NoContent();
    }

    private static string ResolvePublicUrl(HttpContext http, ServerOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.PublicUrl))
        {
            return options.PublicUrl;
        }

        return $"{http.Request.Scheme}://{http.Request.Host}";
    }

    private static string EffectiveStatus(PairingCodeEntity pairing, DateTimeOffset now)
    {
        if (pairing.Status is "used" or "denied")
        {
            return pairing.Status;
        }

        if (pairing.ExpiresAt < now)
        {
            return "expired";
        }

        return pairing.Status;
    }
}
