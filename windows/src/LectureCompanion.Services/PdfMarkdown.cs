using System.Text.RegularExpressions;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

internal sealed record PdfUnitEntry(
    string Unit,
    string Context,
    IReadOnlyList<string> SourceSegmentIds);

internal sealed record PdfMarkdownBlock(string Text, int HeadingLevel, bool IsBullet);

internal static class PdfMarkdown
{
    public static IReadOnlyList<PdfMarkdownBlock> Parse(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return [];
        }

        var result = new List<PdfMarkdownBlock>();
        foreach (var raw in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith('#'))
            {
                var level = line.TakeWhile(c => c == '#').Count();
                var text = line[level..].Trim().TrimStart('*', ' ');
                if (text.Length > 0)
                {
                    result.Add(new PdfMarkdownBlock(CleanInline(text), Math.Clamp(level, 1, 3), false));
                }

                continue;
            }

            if (line.StartsWith("- ", StringComparison.Ordinal) ||
                line.StartsWith("* ", StringComparison.Ordinal) ||
                line.StartsWith("• ", StringComparison.Ordinal))
            {
                result.Add(new PdfMarkdownBlock(CleanInline(line[2..].Trim()), 0, true));
                continue;
            }

            if (Regex.IsMatch(line, @"^\d+[\.\)]\s+"))
            {
                result.Add(new PdfMarkdownBlock(
                    CleanInline(Regex.Replace(line, @"^\d+[\.\)]\s+", string.Empty)), 0, true));
                continue;
            }

            result.Add(new PdfMarkdownBlock(CleanInline(line), 0, false));
        }

        return result;
    }

    public static IReadOnlyList<string> Subheadings(string? markdown) =>
        Parse(markdown)
            .Where(b => b.HeadingLevel == 2)
            .Select(b => b.Text)
            .ToArray();

    private static string CleanInline(string text) => text
        .Replace("**", string.Empty, StringComparison.Ordinal)
        .Replace("__", string.Empty, StringComparison.Ordinal)
        .Replace("`", string.Empty, StringComparison.Ordinal)
        .Replace("*", string.Empty, StringComparison.Ordinal)
        .Trim();
}

internal static class UnitExtractor
{
    private static readonly Regex NumberUnit = new(
        @"(?<![\p{L}\d])\d+(?:[.,]\d+)?\s*(?<unit>mm|cm|dm|km|m/s²|m/s2|m/s|km/h|kg/m³|kg/m3|N/m²|N/m2|mg|kg|ms|min|h|Hz|kHz|MHz|GHz|mV|kV|V|mA|A|kW|MW|W|kJ|MJ|J|kPa|MPa|GPa|Pa|mol|mmol|°C|°F|%)(?![\p{L}\d])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SymbolUnit = new(
        @"(?<![\p{L}\d])(?<unit>m/s²|m/s2|m/s|km/h|kg/m³|kg/m3|N/m²|N/m2)(?![\p{L}\d])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<PdfUnitEntry> Extract(AiLessonDocument document)
    {
        var found = new Dictionary<string, PdfUnitEntry>(StringComparer.OrdinalIgnoreCase);
        static IReadOnlyList<string> Refs(IReadOnlyList<string>? refs) => refs ?? [];
        Scan((document.Formulas ?? [])
            .SelectMany(f => new[] { (Text: f.Expression, Sources: Refs(f.SourceSegmentIds)) }
                .Concat((f.Variables ?? []).Select(v => (Text: v, Sources: Refs(f.SourceSegmentIds))))));
        Scan((document.Definitions ?? [])
            .Select(d => (Text: $"{d.Term}: {d.Definition}", Sources: Refs(d.SourceSegmentIds))));
        Scan((document.Examples ?? [])
            .Select(e => (Text: e.Text, Sources: Refs(e.SourceSegmentIds))));
        Scan((document.KeyPoints ?? [])
            .Select(k => (Text: k.Text, Sources: Refs(k.SourceSegmentIds))));
        Scan((document.Chapters ?? [])
            .SelectMany(c => new[] { (Text: c.Title, Sources: Refs(c.SourceSegmentIds)) }
                .Concat(SplitSentences(c.ContentMd).Select(t => (Text: t, Sources: Refs(c.SourceSegmentIds))))));
        return found.Values.Take(20).ToArray();

        void Scan(IEnumerable<(string Text, IReadOnlyList<string> Sources)> items)
        {
            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.Text))
                {
                    continue;
                }

                foreach (var match in NumberUnit.Matches(item.Text).Cast<Match>()
                             .Concat(SymbolUnit.Matches(item.Text).Cast<Match>()))
                {
                    var unit = match.Groups["unit"].Value.Trim();
                    if (unit.Length == 0 || found.ContainsKey(unit))
                    {
                        continue;
                    }

                    found[unit] = new PdfUnitEntry(unit, Context(item.Text, match.Value), item.Sources);
                }
            }
        }
    }

    private static IEnumerable<string> SplitSentences(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : Regex.Split(
                ParsePlain(text),
                @"(?<=[\.!?])\s+",
                RegexOptions.CultureInvariant);

    private static string ParsePlain(string markdown) =>
        string.Join(" ", PdfMarkdown.Parse(markdown).Select(b => b.Text));

    private static string Context(string text, string match)
    {
        var index = text.IndexOf(match, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return text.Length <= 170 ? text : text[..170] + "…";
        }

        var start = Math.Max(0, index - 70);
        var length = Math.Min(text.Length - start, 170);
        var snippet = text.Substring(start, length).Trim();
        return (start > 0 ? "…" : string.Empty) + snippet + (start + length < text.Length ? "…" : string.Empty);
    }
}
