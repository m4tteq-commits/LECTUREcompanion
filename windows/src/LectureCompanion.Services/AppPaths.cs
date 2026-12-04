using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

public interface IAppPaths
{
    string RootDirectory { get; }
    string DatabasePath { get; }
    string DefaultMediaDirectory { get; }
    string RecordingsDirectory { get; }
    string SecretsDirectory { get; }
    string TrashDirectory { get; }
    string LogsDirectory { get; }
    string SettingsFilePath { get; }

    void EnsureDirectories();
}

public sealed class WindowsAppPaths : IAppPaths
{
    public WindowsAppPaths(string? rootOverride = null)
    {
        RootDirectory = rootOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LectureCompanion");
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
}

public static class MediaPathResolver
{
    public static string Resolve(IAppPaths paths, AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.MediaDirectory))
        {
            return paths.DefaultMediaDirectory;
        }

        try
        {
            return Path.GetFullPath(settings.MediaDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return paths.DefaultMediaDirectory;
        }
    }
}
