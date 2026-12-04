using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lc-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Missing_file_returns_defaults()
    {
        var service = new JsonSettingsService(new WindowsAppPaths(_root));

        var settings = await service.LoadAsync();

        Assert.Equal(string.Empty, settings.ServerUrl);
        Assert.Equal(18443, settings.ServerPort);
        Assert.False(settings.OfflineOnly);
        Assert.True(settings.SyncOnWifiOnly);
        Assert.Equal(AiProfile.Balanced, settings.AiProfile);
    }

    [Fact]
    public async Task Roundtrip_preserves_every_field()
    {
        var service = new JsonSettingsService(new WindowsAppPaths(_root));
        var original = new AppSettings
        {
            ServerUrl = "https://192.168.1.134:18443",
            ServerPort = 18443,
            Language = AppLanguage.English,
            StoragePath = "D:/LectureCompanion",
            AiProfile = AiProfile.Quality,
            OfflineOnly = false,
            SyncOnWifiOnly = false,
        };

        await service.SaveAsync(original);
        var loaded = await service.LoadAsync();

        Assert.Equal(original, loaded);
    }

    [Fact]
    public async Task Corrupted_file_falls_back_to_defaults()
    {
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "settings.json"), "{ not json");
        var service = new JsonSettingsService(new WindowsAppPaths(_root));

        var settings = await service.LoadAsync();

        Assert.Equal(new AppSettings(), settings);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
