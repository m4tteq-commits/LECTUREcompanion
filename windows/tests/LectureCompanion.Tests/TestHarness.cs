using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Services;

namespace LectureCompanion.Tests;

internal sealed class TestHarness : IDisposable
{
    public TestHarness(bool offlineOnly = false, bool paired = true)
    {
        Paths = new TestPaths();
        Paths.EnsureDirectories();
        Factory = TestDbContextFactory.For(Paths.DatabasePath);
        using (var db = Factory.CreateDbContext())
        {
            DatabaseInitializer.InitializeAsync(db).GetAwaiter().GetResult();
        }

        Settings = new MemorySettingsService(new AppSettings
        {
            ServerUrl = "https://example.test",
            ServerPort = 18443,
            TlsCaPin = string.Empty,
            OfflineOnly = offlineOnly,
            AutomaticSync = true,
            SyncOnWifiOnly = false,
        });
        Secrets = new MemorySecretStore();
        if (paired)
        {
            Secrets.Set("device-token", "test-token");
        }

        Media = new MediaLibrary(Paths, Settings);
        Library = new LibraryService(Factory, Media);
        Import = new ImportService(Factory, Media);
        Api = new FakeSyncApi();
        Sync = new SyncService(Factory, Media, Settings, Secrets, Api, new NoopNetworkStatus());
    }

    public TestPaths Paths { get; }
    public TestDbContextFactory Factory { get; }
    public MemorySettingsService Settings { get; }
    public MemorySecretStore Secrets { get; }
    public MediaLibrary Media { get; }
    public LibraryService Library { get; }
    public ImportService Import { get; }
    public FakeSyncApi Api { get; }
    public SyncService Sync { get; }

    public void Dispose()
    {
        Sync.Dispose();
        Paths.Dispose();
    }
}
