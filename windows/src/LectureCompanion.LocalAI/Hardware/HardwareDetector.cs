using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Models;

namespace LectureCompanion.LocalAI.Hardware;

public sealed record AiResourceUsage(long? PeakRamBytes, long? PeakVramBytes);

/// <summary>
/// Hardware facts are measured, never inferred from marketing specs. Missing
/// sensors are reported as null instead of fabricated values.
/// </summary>
public sealed class HardwareDetector
{
    public AiHardwareInfo Detect()
    {
        var (totalRam, availableRam) = ReadRam();
        var (cpuName, physical, logical) = OperatingSystem.IsLinux()
            ? LinuxHardware.Cpu(LinuxHardware.ReadFile, Environment.ProcessorCount)
            : (ReadCpuName(), Environment.ProcessorCount / 2, Environment.ProcessorCount);
        var (gpuName, driver, vramTotal, vramFree) = ReadNvidia();
        var cuda = CudaRuntimePresent();
        var version = typeof(HardwareDetector).Assembly.GetName().Version?.ToString(3) ?? "0.5.0";

        var profiles = ModelCatalog.Profiles.Select(profile =>
        {
            var note = profile.Notes;
            if (vramFree is { } free && free > 0)
            {
                note += free < profile.EstimatedVramBytes
                    ? $" VRAM liberă măsurată: {free / 1024 / 1024} MB; profilul va face offload pe CPU."
                    : $" VRAM liberă măsurată: {free / 1024 / 1024} MB.";
            }

            if (totalRam > 0 && totalRam < profile.EstimatedRamBytes)
            {
                note += $" RAM totală {totalRam / 1024 / 1024} MB este sub estimarea profilului.";
            }

            return profile with { Notes = note };
        }).ToList();

        return new AiHardwareInfo(
            cpuName,
            physical,
            logical,
            totalRam,
            availableRam,
            gpuName,
            driver,
            vramTotal,
            vramFree,
            cuda,
            RuntimeInformation.OSDescription,
            version,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            profiles);
    }

    public static int RecommendedCpuThreads() => OperatingSystem.IsLinux()
        ? Math.Clamp(LinuxHardware.Cpu(LinuxHardware.ReadFile, Environment.ProcessorCount).Logical, 1, 12)
        : Math.Clamp(Environment.ProcessorCount / 2, 4, 12);

    private static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return key?.GetValue("ProcessorNameString") as string ?? "CPU necunoscut";
        }
        catch (Exception)
        {
            return "CPU necunoscut";
        }
    }

    private static (long Total, long Available) ReadRam()
    {
        if (OperatingSystem.IsLinux())
            return LinuxHardware.Memory(LinuxHardware.ReadFile);
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref status))
        {
            return ((long)status.TotalPhys, (long)status.AvailPhys);
        }

        return (0, 0);
    }

    public static (long Total, long Available) RamSnapshot() => ReadRam();

    private static (string? Name, string? Driver, long? Total, long? Free) ReadNvidia()
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--query-gpu=name,driver_version,memory.total,memory.free --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
            };
            if (!process.Start())
            {
                return (null, null, null, null);
            }

            var read = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(4000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // Ignore teardown races.
                }

                return (null, null, null, null);
            }

            if (process.ExitCode != 0 || !Task.WaitAll([read, error], 500))
                return (null, null, null, null);
            var line = read.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(line))
            {
                return (null, null, null, null);
            }

            var parts = line.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length < 4)
            {
                return (null, null, null, null);
            }

            return (parts[0], parts[1], ParseMb(parts[2]), ParseMb(parts[3]));
        }
        catch (Exception)
        {
            return (null, null, null, null);
        }
    }

    public static long? VramUsedMb()
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--query-gpu=memory.used --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
            };
            if (!process.Start())
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd().Trim();
            return process.WaitForExit(2500) && long.TryParse(output, out var mb) ? mb : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static long? VramUsedMbForProcess(int pid)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--query-compute-apps=pid,used_memory --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
            };
            if (!process.Start())
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(2500))
            {
                return null;
            }

            long total = 0;
            var found = false;
            foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split(',');
                if (parts.Length < 2)
                {
                    continue;
                }

                if (int.TryParse(parts[0].Trim(), out var processId)
                    && processId == pid
                    && long.TryParse(parts[1].Trim(), out var mb))
                {
                    total += mb;
                    found = true;
                }
            }

            return found ? total : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static long? ParseMb(string value) =>
        long.TryParse(value, out var mb) ? mb * 1024 * 1024 : null;

    public static bool CudaRuntimePresent()
    {
        if (OperatingSystem.IsLinux())
        {
            var platform = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "linux-arm64" : "linux-x64";
            var native = Path.Combine(AppContext.BaseDirectory, "runtimes", platform, "native");
            return LinuxHardware.CudaAvailable(() => ReadNvidia().Driver is not null,
                [Path.Combine(native, "libggml-cuda.so"), Path.Combine(native, "cuda12", "libggml-cuda.so")],
                LinuxHardware.TryLoad);
        }

        var candidates = new[] { "cudart64_12.dll", "cudart64_13.dll" };
        var dirs = new List<string>
        {
            AppContext.BaseDirectory,
            Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "cuda12"),
            Path.Combine(AppContext.BaseDirectory, "runtimes", "cuda", "win-x64"),
        };
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        dirs.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        var cudaRoot = Environment.GetEnvironmentVariable("CUDA_PATH");
        if (!string.IsNullOrWhiteSpace(cudaRoot))
        {
            dirs.Add(Path.Combine(cudaRoot, "bin"));
        }

        foreach (var dir in dirs)
        {
            try
            {
                if (candidates.Any(c => File.Exists(Path.Combine(dir, c))))
                {
                    return true;
                }
            }
            catch (Exception)
            {
                // Invalid PATH entries are ignored.
            }
        }

        return false;
    }

    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}

/// <summary>Lightweight sampling for job metrics. It never blocks the worker.</summary>
public sealed class ResourceMonitor : IDisposable
{
    private readonly object _gate = new();
    private readonly int _pid = Environment.ProcessId;
    private Timer? _timer;
    private long _peakRamBytes;
    private long _peakVramMb;
    private bool _hasVram;
    private int _sampling;

    public void Start()
    {
        lock (_gate)
        {
            if (_timer is not null)
            {
                return;
            }

            _peakRamBytes = Math.Max(0, Environment.WorkingSet);
            _peakVramMb = 0;
            _hasVram = false;
            _timer = new Timer(_ => Sample(), null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
        }
    }

    public AiResourceUsage Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }

        Sample();
        return new AiResourceUsage(
            _peakRamBytes > 0 ? _peakRamBytes : null,
            _hasVram && _peakVramMb > 0 ? _peakVramMb * 1024 * 1024 : null);
    }

    private void Sample()
    {
        if (Interlocked.Exchange(ref _sampling, 1) == 1)
        {
            return;
        }

        try
        {
            // Working set of the engine process, not system-wide memory usage, so
            // the reported figure reflects the model load and runtime footprint.
            var workingSet = Environment.WorkingSet;
            if (workingSet > 0)
            {
                lock (_gate)
                {
                    _peakRamBytes = Math.Max(_peakRamBytes, workingSet);
                }
            }

            var vram = HardwareDetector.VramUsedMbForProcess(_pid);
            if (vram is { } mb)
            {
                lock (_gate)
                {
                    _hasVram = true;
                    _peakVramMb = Math.Max(_peakVramMb, mb);
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _sampling, 0);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
