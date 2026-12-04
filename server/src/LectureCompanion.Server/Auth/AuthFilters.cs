using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Server.Auth;

public sealed class DeviceScopeFilter(string requiredScope) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var header = http.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return ApiProblem.Unauthorized(http, "auth.missing_token", "Lipsește tokenul de dispozitiv.");
        }

        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Schema de autentificare nu este acceptată.");
        }

        var token = header["Bearer ".Length..].Trim();
        if (token.Length is < 16 or > 256)
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Token invalid.");
        }

        var db = http.RequestServices.GetRequiredService<ServerDbContext>();
        var hash = Secrets.Sha256Hex(token);
        var device = await db.Devices
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.TokenHash == hash, http.RequestAborted);

        if (device is null)
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Token necunoscut.");
        }

        if (device.RevokedAt is not null)
        {
            return ApiProblem.Unauthorized(http, "auth.revoked", "Dispozitivul a fost revocat.");
        }

        var scopes = SplitScopes(device.Scopes);
        if (!scopes.Contains(requiredScope, StringComparer.Ordinal))
        {
            return ApiProblem.Forbidden(
                http,
                "auth.insufficient_scope",
                $"Tokenul nu are scope-ul {requiredScope}.");
        }

        var now = DateTimeOffset.UtcNow;
        if (device.LastSeenAt is null || device.LastSeenAt < now.AddSeconds(-60))
        {
            // Throttled write: avoid a database update on every request.
            await db.Devices
                .Where(d => d.Id == device.Id)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(d => d.LastSeenAt, now),
                    http.RequestAborted);
        }

        http.Items[AuthenticatedDevice.HttpContextKey] =
            new AuthenticatedDevice(device.Id, device.Name, scopes);
        return await next(context);
    }

    public static string[] SplitScopes(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public sealed class AdminAuthFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var options = http.RequestServices.GetRequiredService<ServerOptions>();
        if (string.IsNullOrWhiteSpace(options.AdminToken))
        {
            return ApiProblem.Create(
                http,
                StatusCodes.Status503ServiceUnavailable,
                "admin.not_configured",
                "Administrarea nu este configurată",
                "Setează LC_ADMIN_TOKEN în mediul serverului.");
        }

        var header = http.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return ApiProblem.Unauthorized(http, "auth.missing_token", "Lipsește tokenul de admin.");
        }

        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Schema de autentificare nu este acceptată.");
        }

        var token = header["Bearer ".Length..].Trim();
        if (!Secrets.FixedEquals(token, options.AdminToken))
        {
            return ApiProblem.Unauthorized(http, "auth.invalid_token", "Token de admin invalid.");
        }

        return await next(context);
    }
}

public sealed class ProtocolVersionFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var value = http.Request.Headers["X-Protocol-Version"].ToString();
        if (!string.Equals(value, ServerOptions.ProtocolVersion, StringComparison.Ordinal))
        {
            return ApiProblem.Create(
                http,
                StatusCodes.Status400BadRequest,
                "protocol.unsupported",
                "Versiune de protocol necunoscută",
                $"Headerul X-Protocol-Version trebuie să fie {ServerOptions.ProtocolVersion}.");
        }

        return await next(context);
    }
}

public static class AuthEndpointExtensions
{
    public static RouteHandlerBuilder RequireDeviceScope(this RouteHandlerBuilder builder, string scope)
    {
        builder.AddEndpointFilter(new DeviceScopeFilter(scope));
        return builder;
    }

    public static RouteHandlerBuilder RequireProtocolV1(this RouteHandlerBuilder builder)
    {
        builder.AddEndpointFilter(new ProtocolVersionFilter());
        return builder;
    }
}
