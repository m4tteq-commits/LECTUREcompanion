using LectureCompanion.Core.Infrastructure;

namespace LectureCompanion.LocalAI;

/// <summary>
/// All engine storage lives under a single, configurable root. Models are
/// immutable after installation; partial downloads live in .part files.
/// </summary>
public sealed class AiPaths
{
    public AiPaths(string? rootOverride = null)
    {
        if (OperatingSystem.IsLinux() && (string.IsNullOrWhiteSpace(rootOverride) || !Path.IsPathFullyQualified(rootOverride)))
            throw new ArgumentException("LocalAI pe Linux necesită o cale de stare absolută prin --root sau LC_AI_ROOT.", nameof(rootOverride));
        Root = Path.GetFullPath(rootOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LectureCompanion",
            "LocalAI"));
    }

    public string Root { get; }
    public string ModelsDirectory => Path.Combine(Root, "models");
    public string CacheDirectory => Path.Combine(Root, "cache");
    public string LogsDirectory => Path.Combine(Root, "logs");
    public string JobsDatabase => Path.Combine(Root, "jobs.db");
    public string EngineKeyFile => Path.Combine(Root, "engine.key");
    public string TempDirectory => Path.Combine(CacheDirectory, "tmp");

    public void EnsureDirectories()
    {
        LinuxPrivateFiles.EnsureStateDirectory(Root);
        LinuxPrivateFiles.EnsureStateDirectory(ModelsDirectory);
        LinuxPrivateFiles.EnsureStateDirectory(CacheDirectory);
        LinuxPrivateFiles.EnsureStateDirectory(LogsDirectory);
        LinuxPrivateFiles.EnsureStateDirectory(TempDirectory);
    }

    public string ModelDirectory(string modelId) =>
        Path.Combine(ModelsDirectory, SanitizeId(modelId));

    public string ModelManifest(string modelId) =>
        Path.Combine(ModelDirectory(modelId), "model.json");

    public bool IsInsideModels(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetFullPath(ModelsDirectory) + Path.DirectorySeparatorChar;
        return OperatingSystem.IsLinux() ? LinuxPrivateFiles.IsWithinDirectory(ModelsDirectory, full) :
            full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static string SanitizeId(string value)
    {
        var safe = new string(value.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.').ToArray());
        if (safe.Length == 0 || safe is "." or "..")
        {
            throw new ArgumentException("Identificator de model invalid.", nameof(value));
        }

        return safe;
    }
}
