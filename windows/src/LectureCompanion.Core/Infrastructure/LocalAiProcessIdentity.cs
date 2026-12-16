using System.Diagnostics;
using System.Globalization;

namespace LectureCompanion.Core.Infrastructure;

public static class LocalAiProcessIdentity
{
    public static long StartToken(Process process)
    {
        if (!OperatingSystem.IsLinux())
            return process.StartTime.ToUniversalTime().Ticks;

        // Field 22 is measured since boot. The command name may contain spaces and parentheses.
        var stat = File.ReadAllText($"/proc/{process.Id}/stat");
        var commandEnd = stat.LastIndexOf(')');
        var fields = stat[(commandEnd + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (commandEnd < 0 || fields.Length <= 19 ||
            !long.TryParse(fields[19], NumberStyles.None, CultureInfo.InvariantCulture, out var startToken))
            throw new InvalidDataException("Identitatea procesului LocalAI Linux nu a putut fi citită.");

        return startToken;
    }

    public static string? Executable(Process process) => OperatingSystem.IsLinux()
        ? File.ResolveLinkTarget($"/proc/{process.Id}/exe", returnFinalTarget: false)?.FullName
        : process.MainModule?.FileName;
}
