using System.Globalization;

namespace LectureCompanion.App;

public static class AppFormats
{
    private static readonly CultureInfo Romanian = CultureInfo.GetCultureInfo("ro-RO");

    public static string Date(long unixMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(unixMs)
            .ToLocalTime()
            .ToString("dd MMM yyyy, HH:mm", Romanian);

    public static string DateShort(long unixMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(unixMs)
            .ToLocalTime()
            .ToString("dd MMM yyyy", Romanian);

    public static string Clock(long unixMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(unixMs)
            .ToLocalTime()
            .ToString("HH:mm", Romanian);

    public static string Duration(long milliseconds)
    {
        if (milliseconds <= 0)
        {
            return "—";
        }

        var time = TimeSpan.FromMilliseconds(milliseconds);
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}";
    }

    public static string Time(long milliseconds)
    {
        if (milliseconds <= 0)
        {
            return "00:00";
        }

        var time = TimeSpan.FromMilliseconds(milliseconds);
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes:00}:{time.Seconds:00}";
    }

    public static string Bytes(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        string[] units = { "B", "KB", "MB", "GB", "TB" };
        var value = (double)bytes;
        var index = 0;
        while (value >= 1024 && index < units.Length - 1)
        {
            value /= 1024;
            index++;
        }

        return $"{value:0.#} {units[index]}";
    }

    public static string SyncStatus(string? status) => status switch
    {
        "success" => "Sincronizat",
        "offline" => "Server offline",
        "error" => "Eroare de sincronizare",
        "running" => "Se sincronizează…",
        "pending_approval" => "Așteaptă aprobarea",
        "not_configured" => "Server neconfigurat",
        "not_paired" => "Dispozitiv neasociat",
        "disabled" => "Sincronizare oprită",
        "waiting_for_network" => "Așteaptă rețeaua locală",
        _ => "Niciodată",
    };

    public static string NoteKind(string kind) => kind switch
    {
        "important" => "Important",
        "question" => "Întrebare",
        "unclear" => "Nu am înțeles",
        "exam" => "Examen",
        "homework" => "Temă",
        "free_note" => "Notiță liberă",
        _ => "Notiță",
    };

    public static string BookmarkType(string type) => type switch
    {
        "important" => "Important",
        "question" => "Întrebare",
        "unclear" => "Neclar",
        "exam" => "Examen",
        "homework" => "Temă",
        _ => "Marcaj",
    };

    public static string AttachmentKind(string kind) => kind switch
    {
        "image" => "Imagine",
        "document" => "Document",
        _ => "Fișier",
    };
}
