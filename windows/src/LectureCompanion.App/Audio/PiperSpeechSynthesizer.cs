using System.Diagnostics;
using System.Text;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;

namespace LectureCompanion.App.Audio;

/// <summary>
/// Local Piper text-to-speech. Piper is an optional external binary plus a
/// Romanian voice model; when either is missing the assistant keeps the text
/// answer and clearly reports that TTS is unavailable. Synthesis writes a
/// temporary WAV under the app cache and never contacts a service.
/// </summary>
public sealed class PiperSpeechSynthesizer(IAppPaths paths) : ISpeechSynthesizer
{
    private string _voiceName = "ro_RO/mihai/medium";
    private string _executablePath = string.Empty;
    private string? _importedVoiceDirectory;

    public void Configure(AppSettings settings)
    {
        _voiceName = string.IsNullOrWhiteSpace(settings.TtsVoice)
            ? "ro_RO/mihai/medium"
            : settings.TtsVoice.Trim();
        _executablePath = settings.PiperExecutablePath?.Trim() ?? string.Empty;
        var id = settings.TtsModelId;
        _importedVoiceDirectory = id?.StartsWith("local-", StringComparison.Ordinal) == true &&
                                  Guid.TryParseExact(id[6..], "N", out _)
            ? Path.Combine(string.IsNullOrWhiteSpace(settings.AiRootDirectory)
                ? Path.Combine(paths.RootDirectory, "LocalAI")
                : Path.GetFullPath(settings.AiRootDirectory), "models", id)
            : null;
    }

    public bool IsAvailable => ResolveExecutable() is not null && ResolveModel() is not null;

    public string? VoiceName => _importedVoiceDirectory is null ? _voiceName : Path.GetFileNameWithoutExtension(ResolveModel());

    public async Task<string> SynthesizeAsync(string text, CancellationToken ct = default)
    {
        var executable = ResolveExecutable()
            ?? throw new InvalidOperationException("Piper nu este instalat.");
        var model = ResolveModel()
            ?? throw new InvalidOperationException($"Modelul vocal „{_voiceName}” nu a fost găsit.");
        var outputDirectory = Path.Combine(paths.RootDirectory, "cache", "tts");
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, "tts-" + Guid.NewGuid().ToString("N") + ".wav");

        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.Environment["PYTHONIOENCODING"] = "utf-8";
        startInfo.ArgumentList.Add("--model");
        startInfo.ArgumentList.Add(model);
        startInfo.ArgumentList.Add("--output_file");
        startInfo.ArgumentList.Add(outputPath);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException("Piper nu a putut fi pornit.");
        }

        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        try
        {
            await process.StandardInput.WriteLineAsync(text.AsMemory(), ct);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
                // The child may already have exited.
            }

            throw;
        }

        await standardOutput;
        var error = await standardError;
        if (process.ExitCode != 0 || !File.Exists(outputPath) || new FileInfo(outputPath).Length <= 44)
        {
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(error)
                    ? "Piper nu a produs un fișier audio."
                    : $"Piper a eșuat: {error.Trim()}");
        }

        return outputPath;
    }

    private string? ResolveExecutable()
    {
        if (!string.IsNullOrWhiteSpace(_executablePath) && File.Exists(_executablePath))
        {
            return _executablePath;
        }

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "piper", "piper.exe"),
            Path.Combine(paths.RootDirectory, "piper", "piper.exe"),
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var onPath = FindOnPath("piper.exe");
        return onPath;
    }

    private string? ResolveModel()
    {
        if (_importedVoiceDirectory is { } imported)
        {
            return Directory.Exists(imported)
                ? Directory.EnumerateFiles(imported, "*.onnx").FirstOrDefault(file => File.Exists(file + ".json"))
                : null;
        }

        var voiceDirectory = Path.Combine(
            paths.RootDirectory,
            "voices",
            _voiceName.Replace('/', Path.DirectorySeparatorChar));
        var expected = Path.Combine(voiceDirectory, _voiceName.Replace('/', '-') + ".onnx");
        if (File.Exists(expected))
        {
            return expected;
        }

        if (!Directory.Exists(voiceDirectory))
        {
            var voicesRoot = Path.Combine(paths.RootDirectory, "voices");
            if (!Directory.Exists(voicesRoot))
            {
                return null;
            }

            var leading = _voiceName.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var needle = leading.Length == 0 ? _voiceName : leading[^1];
            return Directory
                .EnumerateFiles(voicesRoot, "*.onnx", SearchOption.AllDirectories)
                .FirstOrDefault(file =>
                    file.Contains(needle, StringComparison.OrdinalIgnoreCase) &&
                    file.Contains("ro", StringComparison.OrdinalIgnoreCase));
        }

        var match = Directory
            .EnumerateFiles(voiceDirectory, "*.onnx", SearchOption.AllDirectories)
            .FirstOrDefault();
        return match;
    }

    private static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim(), fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (Exception)
            {
                // Ignore malformed PATH entries.
            }
        }

        return null;
    }
}
