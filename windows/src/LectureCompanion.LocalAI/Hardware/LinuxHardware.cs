using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

[assembly: InternalsVisibleTo("LectureCompanion.Tests")]

namespace LectureCompanion.LocalAI.Hardware;

internal static class LinuxHardware
{
    internal static (long Total, long Available) Memory(Func<string, string?> read)
    {
        var meminfo = Fields(read("/proc/meminfo"));
        if (!meminfo.TryGetValue("MemTotal", out var size))
            return (0, 0);
        var total = KiB(size);
        var available = KiB(meminfo.GetValueOrDefault("MemAvailable", "0"));
        foreach (var group in Cgroups(read))
        {
            if (long.TryParse(read(group.TrimEnd('/') + "/memory.max"), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var limit) && limit >= 0)
            {
                total = Math.Min(total, limit);
                if (long.TryParse(read(group.TrimEnd('/') + "/memory.current"), NumberStyles.None,
                        CultureInfo.InvariantCulture, out var current) && current >= 0)
                    available = Math.Min(available, Math.Max(0, limit - current));
            }
        }
        return (total, Math.Min(total, available));
    }

    internal static (string Name, int Physical, int Logical) Cpu(Func<string, string?> read, int processorCount)
    {
        var info = read("/proc/cpuinfo") ?? "";
        var allowed = CpuList(Fields(read("/proc/self/status")).GetValueOrDefault("Cpus_allowed_list", ""));
        var blocks = Regex.Split(info.Trim(), @"\r?\n\s*\r?\n").Select(Fields).ToArray();
        // Keep the actual cpuset so a quota does not select arbitrary first CPUs.
        var topology = blocks.Where(row => allowed.Count == 0 ||
            int.TryParse(row.GetValueOrDefault("processor"), out var cpu) && allowed.Contains(cpu)).ToArray();
        var logical = Math.Max(1, allowed.Count == 0 ? processorCount : Math.Min(processorCount, allowed.Count));
        foreach (var group in Cgroups(read))
        {
            var limit = (read(group.TrimEnd('/') + "/cpu.max") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (limit.Length == 2 && long.TryParse(limit[0], out var quota) && quota > 0 &&
                long.TryParse(limit[1], out var period) && period > 0)
                logical = Math.Min(logical, (int)Math.Clamp(Math.Ceiling((double)quota / period), 1, int.MaxValue));
        }
        var cores = topology.Where(row => row.ContainsKey("physical id") && row.ContainsKey("core id"))
            .Select(row => (row["physical id"], row["core id"])).Distinct().Count();
        var named = topology.FirstOrDefault(row => row.ContainsKey("model name"));
        return (named?.GetValueOrDefault("model name") ?? RuntimeInformation.ProcessArchitecture.ToString(),
            cores > 0 && topology.All(row => row.ContainsKey("physical id") && row.ContainsKey("core id"))
                ? Math.Min(cores, logical) : 0, logical);
    }

    private static HashSet<int> CpuList(string formatted)
    {
        var cpus = new HashSet<int>();
        foreach (var range in formatted.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = range.Trim().Split('-');
            if (ends.Length is < 1 or > 2 || !int.TryParse(ends[0], out var first) || first < 0 ||
                !int.TryParse(ends[^1], out var last) || last < first || last > 65535)
                continue;
            for (var cpu = first; cpu <= last; cpu++) cpus.Add(cpu);
        }
        return cpus;
    }

    private static Dictionary<string, string> Fields(string? block)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in (block ?? "").Split('\n'))
        {
            var separator = line.IndexOf(':');
            if (separator > 0)
                fields.TryAdd(line[..separator].Trim(), line[(separator + 1)..].Trim());
        }
        return fields;
    }

    private static long KiB(string literal) =>
        long.TryParse(literal.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
            NumberStyles.None, CultureInfo.InvariantCulture, out var size)
            && size >= 0 && size <= long.MaxValue / 1024 ? size * 1024 : 0;

    private static IEnumerable<string> Cgroups(Func<string, string?> read)
    {
        var group = (read("/proc/self/cgroup") ?? "").Split('\n')
            .FirstOrDefault(line => line.StartsWith("0::", StringComparison.Ordinal))?[3..];
        if (group is null)
            yield break;

        foreach (var line in (read("/proc/self/mountinfo") ?? "").Split('\n'))
        {
            var info = line.Split(" - ", 2);
            if (info.Length != 2 || !info[1].StartsWith("cgroup2 ", StringComparison.Ordinal))
                continue;
            var fields = info[0].Split(' ');
            if (fields.Length < 5)
                continue;
            var root = Unescape(fields[3]);
            var mount = Unescape(fields[4]);
            if (group != root && root != "/" && !group.StartsWith(root + "/", StringComparison.Ordinal))
                continue;
            var suffix = group[root.Length..].TrimStart('/');
            if (suffix.Split('/').Any(part => part is "." or ".."))
                continue;
            var current = suffix.Length == 0 ? mount : mount.TrimEnd('/') + "/" + suffix;
            while (current == mount || current.StartsWith(mount.TrimEnd('/') + "/", StringComparison.Ordinal))
            {
                yield return current;
                if (current == mount) break;
                current = current[..current.LastIndexOf('/')];
                if (current.Length == 0) current = "/";
            }
            yield break;
        }
    }

    private static string Unescape(string field) => Regex.Replace(field, @"\\([0-7]{3})",
        match => ((char)Convert.ToInt32(match.Groups[1].Value, 8)).ToString());

    internal static string? ReadFile(string path)
    {
        try { return File.ReadAllText(path).Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static bool CudaAvailable(Func<bool> driverAvailable, IEnumerable<string> backends, Func<string, bool> canLoad) =>
        backends.Any(backend => Path.GetFileName(backend) == "libggml-cuda.so" && File.Exists(backend)) &&
        driverAvailable() && canLoad("libcuda.so.1") &&
        (canLoad("libcudart.so.12") || canLoad("libcudart.so.13")) && backends.Any(canLoad);

    internal static bool TryLoad(string name)
    {
        if (!NativeLibrary.TryLoad(name, out var library))
            return false;
        NativeLibrary.Free(library);
        return true;
    }
}
