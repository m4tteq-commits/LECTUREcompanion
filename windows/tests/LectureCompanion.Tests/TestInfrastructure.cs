using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Tests;

internal sealed class TestPaths : IAppPaths, IDisposable
{
    public TestPaths()
    {
        RootDirectory = Path.Combine(Path.GetTempPath(), "lc-win-" + Guid.NewGuid().ToString("N"));
    }

    public string RootDirectory { get; }
    public string DatabasePath => Path.Combine(RootDirectory, "lecturecompanion.db");
    public string DefaultMediaDirectory => Path.Combine(RootDirectory, "media");
    public string RecordingsDirectory => DefaultMediaDirectory;
    public string SecretsDirectory => Path.Combine(RootDirectory, "secrets");
    public string TrashDirectory => Path.Combine(RootDirectory, "trash");
    public string LogsDirectory => Path.Combine(RootDirectory, "logs");
    public string SettingsFilePath => Path.Combine(RootDirectory, "settings.json");

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(DefaultMediaDirectory);
        Directory.CreateDirectory(SecretsDirectory);
        Directory.CreateDirectory(TrashDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of the temporary test directory.
        }
    }
}

internal sealed class TestDbContextFactory(DbContextOptions<LectureCompanionDbContext> options)
    : IDbContextFactory<LectureCompanionDbContext>
{
    public LectureCompanionDbContext CreateDbContext() => new(options);

    public Task<LectureCompanionDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());

    public static TestDbContextFactory For(string databasePath) =>
        new(LectureCompanionDbContext.Options(databasePath));
}

internal sealed class MemorySettingsService(AppSettings? initial = null) : ISettingsService
{
    public AppSettings Current { get; private set; } = initial ?? new AppSettings();

    public Task<AppSettings> LoadAsync(CancellationToken ct = default) => Task.FromResult(Current);

    public Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        Current = settings;
        return Task.CompletedTask;
    }
}

internal sealed class MemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    public bool IsAvailable => true;

    public Task SaveAsync(string name, string secret, CancellationToken ct = default)
    {
        _values[name] = secret;
        return Task.CompletedTask;
    }

    public Task<string?> LoadAsync(string name, CancellationToken ct = default) =>
        Task.FromResult(_values.GetValueOrDefault(name));

    public Task DeleteAsync(string name, CancellationToken ct = default)
    {
        _values.Remove(name);
        return Task.CompletedTask;
    }

    public void Set(string name, string value) => _values[name] = value;
}

internal sealed class NoopNetworkStatus : INetworkStatus
{
    public bool IsWifiOrLan() => true;
}
