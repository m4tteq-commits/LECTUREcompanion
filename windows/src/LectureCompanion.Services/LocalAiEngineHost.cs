using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Infrastructure;

namespace LectureCompanion.Services;

public interface ILocalAiEngineHost
{
    string BaseUrl { get; }
    Task<string> ResolveAiRootAsync(CancellationToken ct = default);
    Task<bool> IsRunningAsync(CancellationToken ct = default);
    Task EnsureRunningAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
    Task<string?> ReadKeyAsync(CancellationToken ct = default);
}

/// <summary>
/// Starts the separate local engine process on 127.0.0.1. The engine survives a
/// UI crash; when the app closes it is asked to stop gracefully.
/// </summary>
public sealed class LocalAiEngineHost(
    IAppPaths paths,
    ISettingsService settings) : ILocalAiEngineHost, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { Timeout = TimeSpan.FromSeconds(3) };
    private Process? _process;
    private string? _baseUrl;
    private string? _processRoot;

    public string BaseUrl => _baseUrl ?? throw new InvalidOperationException("Motorul AI local nu este pornit.");

    public async Task<string> ResolveAiRootAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        return string.IsNullOrWhiteSpace(current.AiRootDirectory)
            ? Path.GetFullPath(Environment.GetEnvironmentVariable("LC_AI_ROOT") ?? Path.Combine(paths.RootDirectory, "LocalAI"))
            : Path.GetFullPath(current.AiRootDirectory);
    }

    public async Task<bool> IsRunningAsync(CancellationToken ct = default)
    {
        var root = await ResolveAiRootAsync(ct);
        return await FindEngineAsync(root, ResolveEngineExecutable(), ct);
    }

    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private async Task<bool> FindEngineAsync(string root, string exe, CancellationToken ct)
    {
        var endpoint = await ReadEndpointAsync(root, exe, ct);
        if (endpoint is null) return false;

        var url = $"http://127.0.0.1:{endpoint.Port}";
        try
        {
            using var response = await _client.GetAsync($"{url}/v1/health", ct);
            if (!response.IsSuccessStatusCode) return false;
            var health = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (health.ValueKind != JsonValueKind.Object || !health.TryGetProperty("status", out var status) ||
                status.ValueKind != JsonValueKind.String || status.GetString() != "ok") return false;

            _baseUrl = url;
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException ||
                                   ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return false;
        }
    }

    private sealed record Endpoint(int Port, int Pid, long StartedTicks);

    private static async Task<Endpoint?> ReadEndpointAsync(string root, string exe, CancellationToken ct)
    {
        try
        {
            var endpointPath = Path.Combine(root, "engine-endpoint.json");
            if (OperatingSystem.IsLinux())
            {
                if (!Directory.Exists(root)) return null;
                LinuxPrivateFiles.EnsureStateDirectory(root);
                LinuxPrivateFiles.CheckStateFile(endpointPath);
            }

            var content = await File.ReadAllTextAsync(endpointPath, ct);
            var endpoint = JsonSerializer.Deserialize<Endpoint>(content, JsonSerializerOptions.Web);
            if (endpoint is not { Port: > 0 and < 65536, Pid: > 0 }) return null;
            using var process = Process.GetProcessById(endpoint.Pid);
            return !process.HasExited && LocalAiProcessIdentity.StartToken(process) == endpoint.StartedTicks &&
                string.Equals(LocalAiProcessIdentity.Executable(process), exe, PathComparison)
                ? endpoint : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public async Task EnsureRunningAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var root = await ResolveAiRootAsync(ct);
            var exe = ResolveEngineExecutable();
            if (await FindEngineAsync(root, exe, ct))
            {
                return;
            }

            if (_process is { HasExited: false } && string.Equals(_processRoot, root, PathComparison))
            {
                if (await WaitForHealthAsync(root, exe, ct))
                {
                    return;
                }
            }

            if (!File.Exists(exe))
            {
                throw new FileNotFoundException(
                    "Executabilul engine-ului AI local nu a fost găsit. Reconstruiește soluția Windows.",
                    exe);
            }

            await StopAsync(ct);
            LinuxPrivateFiles.EnsureStateDirectory(root);
            LinuxPrivateFiles.EnsureStateDirectory(Path.Combine(root, "logs"));
            var logPath = Path.Combine(root, "logs", "engine.log");
            LinuxPrivateFiles.CheckStateFile(logPath);
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("--root");
            psi.ArgumentList.Add(root);
            psi.ArgumentList.Add("--port");
            psi.ArgumentList.Add("0");
            if (OperatingSystem.IsWindows())
                ApplyCudaEnvironment(psi, await settings.LoadAsync(ct));

            _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _process.OutputDataReceived += (_, args) => AppendLog(logPath, args.Data);
            _process.ErrorDataReceived += (_, args) => AppendLog(logPath, args.Data);
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
            _processRoot = root;

            if (!await WaitForHealthAsync(root, exe, ct))
            {
                var tail = ReadLogTail(logPath);
                throw new InvalidOperationException(
                    "Engine-ul AI local nu a pornit în 45 de secunde." +
                    (string.IsNullOrWhiteSpace(tail) ? string.Empty : $"\n{tail}"));
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void ApplyCudaEnvironment(ProcessStartInfo startInfo, AppSettings current)
    {
        var directories = new List<string>();
        if (!string.IsNullOrWhiteSpace(current.CudaToolkitDirectory))
        {
            var toolkit = Path.GetFullPath(current.CudaToolkitDirectory);
            startInfo.Environment["CUDA_PATH"] = toolkit;
            directories.Add(Path.Combine(toolkit, "bin"));
        }

        if (!string.IsNullOrWhiteSpace(current.WhisperCudaDirectory))
        {
            directories.Add(Path.GetFullPath(current.WhisperCudaDirectory));
        }

        if (directories.Count > 0)
        {
            startInfo.Environment.TryGetValue("PATH", out var inherited);
            startInfo.Environment["PATH"] = string.Join(Path.PathSeparator, directories.Append(inherited));
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (_process is not { } process || _processRoot is not { } root)
        {
            return;
        }

        try
        {
            var endpoint = await ReadEndpointAsync(root, process.StartInfo.FileName, ct);
            var key = endpoint?.Pid == process.Id ? await ReadKeyAsync(root, ct) : null;
            if (key is not null && endpoint is not null)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{endpoint.Port}/v1/shutdown");
                request.Headers.Add(AiContract.HeaderName, key);
                using var response = await _client.SendAsync(request, ct);
            }
        }
        catch (Exception)
        {
            // The process may already be gone.
        }

        try
        {
            if (_process is { HasExited: false })
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _process.WaitForExitAsync(timeout.Token);
            }
        }
        catch (OperationCanceledException)
        {
            try
            {
                _process?.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
                // Best effort teardown.
            }
        }
        finally
        {
            _process?.Dispose();
            _process = null;
            _processRoot = null;
            _baseUrl = null;
        }
    }

    public async Task<string?> ReadKeyAsync(CancellationToken ct = default) =>
        await ReadKeyAsync(await ResolveAiRootAsync(ct), ct);

    private static Task<string?> ReadKeyAsync(string root, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return Task.FromResult(LocalAiKeys.ForCurrentPlatform().Read(root));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or IOException or UnauthorizedAccessException)
        {
            return Task.FromResult<string?>(null);
        }
    }

    private async Task<bool> WaitForHealthAsync(string root, string exe, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        var exitedDeadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            if (await FindEngineAsync(root, exe, ct))
            {
                return true;
            }

            if (_process is { HasExited: true } && DateTimeOffset.UtcNow >= exitedDeadline) return false;

            await Task.Delay(500, ct);
        }

        return false;
    }

    private static string ResolveEngineExecutable()
    {
        var name = OperatingSystem.IsWindows() ? "LectureCompanion.LocalAI.exe" : "LectureCompanion.LocalAI";
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "LocalAI", name),
            Path.Combine(AppContext.BaseDirectory, name),
        };
        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    private static void AppendLog(string path, string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        try
        {
            File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} {line}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Logging must never break the app.
        }
    }

    private static string ReadLogTail(string path)
    {
        try
        {
            return File.Exists(path)
                ? string.Join(Environment.NewLine, File.ReadLines(path).TakeLast(20))
                : string.Empty;
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _gate.Dispose();
        _process?.Dispose();
    }
}
