using System.Text.Json;
using System.Text.Json.Serialization;
using LectureCompanion.Server.Auth;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Endpoints;
using LectureCompanion.Server.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var options = ServerOptions.FromConfiguration(builder.Configuration);
var databaseProvider = (builder.Configuration["Database:Provider"] ?? "postgres").Trim().ToLowerInvariant();
var databaseConnectionString = builder.Configuration.GetConnectionString("Sqlite");
if (string.IsNullOrWhiteSpace(databaseConnectionString))
{
    databaseConnectionString = builder.Configuration["Database:ConnectionString"];
}

if (builder.Environment.IsProduction())
{
    if (string.IsNullOrWhiteSpace(options.AdminToken) || options.AdminToken.Length < 24)
    {
        throw new InvalidOperationException(
            "LC_ADMIN_TOKEN is required in Production and must contain at least 24 characters.");
    }
}

builder.WebHost.ConfigureKestrel(server =>
{
    // Blob chunks are capped at 8 MiB by configuration; leave room for the
    // sync push body and protocol overhead.
    server.Limits.MaxRequestBodySize = 32L * 1024 * 1024;
});

builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    json.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

builder.Services.AddDbContext<ServerDbContext>(db =>
{
    if (databaseProvider == "sqlite")
    {
        db.UseSqlite(
            string.IsNullOrWhiteSpace(databaseConnectionString)
                ? "Data Source=lecturecompanion.db"
                : databaseConnectionString);
    }
    else
    {
        var connectionString = builder.Configuration.GetConnectionString("Postgres")
                               ?? ServerDbContext.DefaultLocalConnectionString;
        db.UseNpgsql(connectionString);
    }
});

builder.Services.AddSingleton(options);
builder.Services.AddSingleton<BlobStorage>();
builder.Services.AddSingleton<SlidingWindowRateLimiter>();
builder.Services.AddSingleton<ServerRuntime>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AiJobQueue>();

builder.Services.AddSingleton<StudioDocumentCleanupService>();
builder.Services.AddHostedService(
    sp => sp.GetRequiredService<StudioDocumentCleanupService>());

var app = builder.Build();

// Caddy terminates TLS and forwards the original scheme/host. The API port is
// never published outside the Docker network, so accepting the internal proxy
// is safe; the public URL is still pinned in configuration for QR payloads.
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor
                       | ForwardedHeaders.XForwardedProto
                       | ForwardedHeaders.XForwardedHost,
};
forwardedHeaders.KnownIPNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);

app.Use(async (context, next) =>
{
    var requestId = context.Request.Headers["X-Request-Id"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 128)
    {
        requestId = Guid.NewGuid().ToString();
    }

    context.TraceIdentifier = requestId;
    context.Response.Headers["X-Request-Id"] = requestId;
    context.Response.Headers["X-Protocol-Version"] = ServerOptions.ProtocolVersion;
    context.Response.Headers["Cache-Control"] = "no-store";

    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler();
}

app.MapGet("/healthz", () => Results.Ok(new HealthResponse("ok", "lecturecompanion-server")))
   .WithName("Health");

app.MapGet("/readyz", async (ServerDbContext db, BlobStorage storage, CancellationToken ct) =>
{
    try
    {
        var dbReady = await db.Database.CanConnectAsync(ct);
        var storageReady = Directory.Exists(storage.Root);
        return dbReady && storageReady
            ? Results.Ok(new HealthResponse("ready", "lecturecompanion-server"))
            : Results.Json(
                new HealthResponse("not_ready", "lecturecompanion-server"),
                statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        // Readiness must not leak connection details.
        return Results.Json(
            new HealthResponse("not_ready", "lecturecompanion-server"),
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
})
.WithName("Ready");

app.MapGet(
        "/api/v1/version",
        () => Results.Ok(new VersionResponse("lecturecompanion-server", options.ServerVersion, "v1")))
   .WithName("Version");

app.MapPairingEndpoints();
app.MapAdminEndpoints();
app.MapSyncEndpoints();
app.MapBlobEndpoints();
app.MapAiQueueEndpoints();
app.MapStudioDocumentEndpoints();

await using (var scope = app.Services.CreateAsyncScope())
{
    var storage = scope.ServiceProvider.GetRequiredService<BlobStorage>();
    storage.EnsureCreated();

    var autoMigrate = builder.Configuration.GetValue("Database:AutoMigrate", true);
    if (autoMigrate)
    {
        var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
        if (databaseProvider == "sqlite")
        {
            await db.Database.EnsureCreatedAsync();
        }
        else
        {
            await db.Database.MigrateAsync();
        }
    }
}

app.Run();

public partial class Program;
