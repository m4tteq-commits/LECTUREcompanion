using QuestPDF.Infrastructure;

namespace LectureCompanion.Services;

internal sealed record PdfTheme(
    Color Accent,
    Color Cover,
    Color CoverText,
    Color CoverMuted,
    Color Ink,
    Color Muted,
    Color Line,
    Color Card,
    Color Course,
    Color Ai,
    Color Verify)
{
    public static PdfTheme Create(string? template, string? accentHex, long? courseColor)
    {
        var normalized = PdfTemplates.Normalize(template);
        var accent = TryParseHex(accentHex)
                     ?? TryParseArgb(courseColor)
                     ?? normalized switch
                     {
                         PdfTemplates.StudyGuide => Color.FromHex("#2B5F9E"),
                         PdfTemplates.ExamSheet => Color.FromHex("#8A4B2A"),
                         _ => Color.FromHex("#2F6F62"),
                     };
        return new PdfTheme(
            accent,
            Color.FromHex("#171A1F"),
            Color.FromHex("#E7EAEE"),
            Color.FromHex("#98A2B3"),
            Color.FromHex("#20242B"),
            Color.FromHex("#5C6573"),
            Color.FromHex("#D8DDE5"),
            Color.FromHex("#F6F7F9"),
            Color.FromHex("#2E7D5B"),
            Color.FromHex("#3E6FB0"),
            Color.FromHex("#B06A1E"));
    }

    public Color AccentFor(string badge) => badge switch
    {
        "Explicație AI" => Ai,
        "De verificat" => Verify,
        "Din curs" => Course,
        _ => Accent,
    };

    private static Color? TryParseHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return null;
        }

        try
        {
            return Color.FromHex(hex.StartsWith('#') ? hex : "#" + hex);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Color? TryParseArgb(long? value)
    {
        if (value is not { } argb)
        {
            return null;
        }

        var a = (byte)((argb >> 24) & 0xFF);
        var r = (byte)((argb >> 16) & 0xFF);
        var g = (byte)((argb >> 8) & 0xFF);
        var b = (byte)(argb & 0xFF);
        return a == 0 ? Color.FromRGB(r, g, b) : Color.FromARGB(a, r, g, b);
    }
}
