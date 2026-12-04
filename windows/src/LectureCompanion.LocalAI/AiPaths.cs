namespace LectureCompanion.LocalAI;

/// <summary>
/// All engine storage lives under a single, configurable root. Models are
/// immutable after installation; partial downloads live in .part files.
/// </summary>
public sealed class AiPaths
{
    public AiPaths(string? rootOverride = null)
    {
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
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(ModelsDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(TempDirectory);
    }

    public string ModelDirectory(string modelId) =>
        Path.Combine(ModelsDirectory, SanitizeId(modelId));

    public string ModelManifest(string modelId) =>
        Path.Combine(ModelDirectory(modelId), "model.json");

    public bool IsInsideModels(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetFullPath(ModelsDirectory) + Path.DirectorySeparatorChar;
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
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
