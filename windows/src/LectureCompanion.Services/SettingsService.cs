using System.Text.Json;
using System.Text.Json.Serialization;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

public interface ISettingsService
{
    Task<AppSettings> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(AppSettings settings, CancellationToken ct = default);
}

/// <summary>
/// Preferences only. Secrets (device tokens, pairing codes, private keys)
/// belong to DPAPI/Keystore-backed stores, never to this JSON file.
/// </summary>
public sealed class JsonSettingsService(IAppPaths paths) : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(paths.SettingsFilePath))
        {
            return new AppSettings();
        }

        try
        {
            await using var stream = File.OpenRead(paths.SettingsFilePath);
            return await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, ct)
                   ?? new AppSettings();
        }
        catch (JsonException)
        {
            // Corrupted preferences must not block startup; fall back to defaults.
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        paths.EnsureDirectories();
        var tempPath = paths.SettingsFilePath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, ct);
        }

        File.Move(tempPath, paths.SettingsFilePath, overwrite: true);
    }
}
