using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

public interface ILocalAiEngineHost
{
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
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(3) };
    private Process? _process;
    private bool _startedByUs;

    public async Task<string> ResolveAiRootAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        return string.IsNullOrWhiteSpace(current.AiRootDirectory)
            ? Path.Combine(paths.RootDirectory, "LocalAI")
            : Path.GetFullPath(current.AiRootDirectory);
    }

    public async Task<bool> IsRunningAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await _client.GetAsync($"{AiContract.DefaultBaseUrl}/v1/health", ct);
            return response.IsSuccessStatusCode;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public async Task EnsureRunningAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (await IsRunningAsync(ct))
            {
                return;
            }

            var existing = Process.GetProcessesByName("LectureCompanion.LocalAI");
            if (existing.Length > 0)
            {
                // Another instance is starting; wait for its health endpoint.
                if (await WaitForHealthAsync(TimeSpan.FromSeconds(20), ct))
                {
                    return;
                }
            }

            var exe = ResolveEngineExecutable();
            if (!File.Exists(exe))
            {
                throw new FileNotFoundException(
                    "Executabilul engine-ului AI local nu a fost găsit. Reconstruiește soluția Windows.",
                    exe);
            }

            var root = await ResolveAiRootAsync(ct);
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "logs"));
            var logPath = Path.Combine(root, "logs", "engine.log");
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
            psi.ArgumentList.Add(AiContract.DefaultPort.ToString());

            _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _process.OutputDataReceived += (_, args) => AppendLog(logPath, args.Data);
            _process.ErrorDataReceived += (_, args) => AppendLog(logPath, args.Data);
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
            _startedByUs = true;

            if (!await WaitForHealthAsync(TimeSpan.FromSeconds(45), ct))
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

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (!_startedByUs)
        {
            return;
        }

        try
        {
            var key = await ReadKeyAsync(ct);
            if (key is not null)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{AiContract.DefaultBaseUrl}/v1/shutdown");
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
            _startedByUs = false;
        }
    }

    public async Task<string?> ReadKeyAsync(CancellationToken ct = default)
    {
        var root = await ResolveAiRootAsync(ct);
        var keyFile = Path.Combine(root, "engine.key");
        if (!File.Exists(keyFile))
        {
            return null;
        }

        try
        {
            var blob = Convert.FromBase64String((await File.ReadAllTextAsync(keyFile, ct)).Trim());
            return Encoding.UTF8.GetString(LocalAiDpapi.Unprotect(blob));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or IOException)
        {
            return null;
        }
    }

    private async Task<bool> WaitForHealthAsync(TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            if (await IsRunningAsync(ct))
            {
                return true;
            }

            await Task.Delay(500, ct);
        }

        return false;
    }

    private static string ResolveEngineExecutable()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "LocalAI", "LectureCompanion.LocalAI.exe"),
            Path.Combine(AppContext.BaseDirectory, "LectureCompanion.LocalAI.exe"),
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

internal static class LocalAiDpapi
{
    public static byte[] Unprotect(byte[] data)
    {
        var input = new DataBlob(data);
        var output = new DataBlob();
        try
        {
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref output))
            {
                throw new CryptographicException(Marshal.GetLastWin32Error());
            }

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            input.Dispose();
            if (output.Data != IntPtr.Zero)
            {
                LocalFree(output.Data);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob : IDisposable
    {
        public int Size;
        public IntPtr Data;

        public DataBlob(byte[] bytes)
        {
            Size = bytes.Length;
            Data = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, Data, bytes.Length);
        }

        public void Dispose()
        {
            if (Data != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(Data);
                Data = IntPtr.Zero;
                Size = 0;
            }
        }
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        ref DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
