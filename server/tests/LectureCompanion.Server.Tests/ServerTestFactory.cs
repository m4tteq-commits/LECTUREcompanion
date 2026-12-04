using System.Net.Http.Headers;
using LectureCompanion.Server.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LectureCompanion.Server.Tests;

/// <summary>
/// Runs the real API against a throwaway SQLite database and blob directory.
/// SQLite is a test provider only; production uses PostgreSQL as configured.
/// </summary>
public class ServerTestFactory : WebApplicationFactory<Program>
{
    public const string AdminToken = "test-admin-token-0123456789abcdef";

    private readonly bool _ownsPaths;

    public ServerTestFactory()
        : this(
            Path.Combine(Path.GetTempPath(), $"lc-server-{Guid.NewGuid():N}.db"),
            Path.Combine(Path.GetTempPath(), $"lc-blobs-{Guid.NewGuid():N}"),
            ownsPaths: true)
    {
    }

    protected ServerTestFactory(string databasePath, string blobRoot, bool ownsPaths)
    {
        DatabasePath = databasePath;
        BlobRoot = blobRoot;
        _ownsPaths = ownsPaths;
    }

    public string DatabasePath { get; }
    public string BlobRoot { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Database:Provider", "sqlite");
        builder.UseSetting("Database:AutoMigrate", "true");
        builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={DatabasePath}");
        builder.UseSetting("Storage:BlobRoot", BlobRoot);
        builder.UseSetting("LC_ADMIN_TOKEN", AdminToken);
        builder.UseSetting("LC_PUBLIC_URL", "https://192.168.11.34:18443");
        builder.UseSetting("LC_TLS_CA_SPKI_SHA256", "test-ca-spki-pin");
        builder.UseSetting("Pairing:RedeemRateLimitPerTenMinutes", "1000");
        builder.UseSetting("Sync:PushRateLimitPerMinute", "1000");
    }

    public HttpClient CreateAdminClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", AdminToken);
        return client;
    }

    public HttpClient CreateDeviceClient(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
        client.DefaultRequestHeaders.Add("X-Protocol-Version", "1");
        return client;
    }

    public ServerDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ServerDbContext>()
            .UseSqlite($"Data Source={DatabasePath}")
            .Options;
        return new ServerDbContext(options);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || !_ownsPaths)
        {
            return;
        }

        SqliteConnection.ClearAllPools();
        TryDelete(DatabasePath);
        TryDeleteDirectory(BlobRoot);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of a test artefact.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of a test artefact.
        }
    }
}

/// <summary>Reuses an existing database/blob directory (restart persistence test).</summary>
public sealed class ExistingDataServerFactory(string databasePath, string blobRoot)
    : ServerTestFactory(databasePath, blobRoot, ownsPaths: false);
