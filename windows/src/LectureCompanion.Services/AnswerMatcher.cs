using System.Globalization;
using System.Text;

namespace LectureCompanion.Services;

/// <summary>
/// Local, deterministic matcher for free-text quiz answers. It ignores case,
/// diacritics, punctuation and a small Romanian stop-word list, so a correct
/// answer worded differently is not penalised only for formatting. Accepted
/// answer variants generated with the question are checked first; otherwise
/// content-word overlap gives full or partial credit.
/// </summary>
public static class AnswerMatcher
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "un", "o", "a", "al", "ale", "ai", "lui", "și", "si", "sau", "de", "la", "în", "in", "pe",
        "cu", "pentru", "din", "este", "sunt", "sînt", "sint", "ca", "că", "ce", "care", "se",
        "mai", "fost", "fi", "fie", "prin", "după", "dupa", "între", "intre", "acest", "această",
        "aceasta", "aceste", "acesti", "acești", "lui", "ei", "ele", "el", "unui", "unei", "cel",
        "cea", "cei", "cele", "nu", "da", "dacă", "daca", "când", "cand", "unde", "cum", "să", "sa",
    };

    public sealed record MatchResult(bool IsCorrect, bool IsPartial, double Ratio, string Feedback);

    public static MatchResult Match(string? answer, string? correct, IReadOnlyList<string>? accepted = null)
    {
        var normalizedAnswer = Normalize(answer);
        if (normalizedAnswer.Length == 0)
        {
            return new MatchResult(false, false, 0, "Răspuns lipsă.");
        }

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(correct))
        {
            candidates.Add(correct!);
        }

        if (accepted is not null)
        {
            candidates.AddRange(accepted.Where(a => !string.IsNullOrWhiteSpace(a)));
        }

        foreach (var candidate in candidates)
        {
            var normalizedCandidate = Normalize(candidate);
            if (normalizedCandidate.Length == 0)
            {
                continue;
            }

            if (normalizedAnswer == normalizedCandidate)
            {
                return new MatchResult(true, false, 1, "Răspuns corect.");
            }

            if (normalizedAnswer.Contains(normalizedCandidate, StringComparison.Ordinal) ||
                normalizedCandidate.Contains(normalizedAnswer, StringComparison.Ordinal))
            {
                return new MatchResult(true, false, 1, "Răspuns corect (formulare echivalentă).");
            }
        }

        var answerTokens = Tokens(answer!);
        var best = 0.0;
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var candidateTokens = Tokens(candidate);
            if (candidateTokens.Count == 0)
            {
                continue;
            }

            var intersection = candidateTokens.Count(t => answerTokens.Contains(t));
            var ratio = intersection / (double)candidateTokens.Count;
            var jaccard = intersection / (double)Math.Max(1, answerTokens.Union(candidateTokens).Count());
            best = Math.Max(best, Math.Max(ratio, jaccard));
            if (ratio >= 0.99)
            {
                return new MatchResult(true, false, 1, "Răspuns corect (formulare echivalentă).");
            }

            // A concise answer that names all key terms (or at least two of
            // them, in any order) is semantically complete even if it omits
            // the surrounding words from the source sentence.
            if ((answerTokens.Count >= 2 && answerTokens.IsSubsetOf(candidateTokens)) ||
                (candidateTokens.Count >= 2 && candidateTokens.IsSubsetOf(answerTokens)))
            {
                return new MatchResult(true, false, 1, "Răspuns corect (formulare echivalentă).");
            }
        }

        if (best >= 0.7)
        {
            return new MatchResult(true, false, best, "Răspuns corect (formulare echivalentă).");
        }

        if (best >= 0.4)
        {
            return new MatchResult(false, true, best, "Răspuns parțial corect; lipsește o parte din ideile-cheie.");
        }

        return new MatchResult(false, false, best, "Răspunsul nu acoperă ideile-cheie din sursă.");
    }

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var lastSpace = true;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
                lastSpace = false;
            }
            else if (!lastSpace)
            {
                builder.Append(' ');
                lastSpace = true;
            }
        }

        return builder.ToString().Trim();
    }

    private static HashSet<string> Tokens(string text)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length <= 1 || StopWords.Contains(token))
            {
                continue;
            }

            tokens.Add(Stem(token));
        }

        return tokens;
    }

    /// <summary>Very small Romanian suffix stemmer, enough for lexical matching.</summary>
    private static string Stem(string token)
    {
        foreach (var suffix in new[]
                 {
                     "urilor", "elor", "iilor", "ului", "ilor", "elor", "atei", "atiei", "ția", "tia",
                     "ției", "tiei", "area", "erea", "irii", "ării", "ului", "ile", "ele", "ul", "ii",
                     "ea", "ie", "ei", "ăi", "ai", "or", "ur", "ul", "a", "e", "i", "ă",
                 })
        {
            if (token.Length > suffix.Length + 3 && token.EndsWith(suffix, StringComparison.Ordinal))
            {
                return token[..^suffix.Length];
            }
        }

        return token;
    }
}
