using System.Text;

namespace LectureCompanion.Core.Domain;

public static class SearchText
{
    /// <summary>
    /// Builds a safe FTS5 query from free text. Each token becomes a quoted
    /// prefix term; punctuation and FTS operators from user input never reach
    /// the MATCH expression.
    /// </summary>
    public static string? BuildFtsQuery(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in input.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
                if (current.Length >= 48)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }

            if (tokens.Count >= 8)
            {
                break;
            }
        }

        if (current.Length > 0 && tokens.Count < 8)
        {
            tokens.Add(current.ToString());
        }

        if (tokens.Count == 0)
        {
            return null;
        }

        return string.Join(" AND ", tokens.Select(t => $"\"{t.Replace("\"", string.Empty)}\"*"));
    }

    public static string NormalizeTags(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags))
        {
            return string.Empty;
        }

        return string.Join(
            ", ",
            tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(t => t.Trim().ToLowerInvariant())
                .Where(t => t.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Take(20));
    }

    public static IReadOnlyList<string> SplitTags(string? tags) =>
        string.IsNullOrWhiteSpace(tags)
            ? Array.Empty<string>()
            : NormalizeTags(tags)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
