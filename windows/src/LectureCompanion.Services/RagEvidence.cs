namespace LectureCompanion.Services;

/// <summary>
/// Decides whether a retrieved fragment is real evidence for a question.
///
/// The local embedding is a lexical feature hash (see <see cref="HashedTextEmbedder"/>),
/// so common words alone can push the cosine score over a fixed threshold even
/// when the question shares no topic with the material. Phase 7 acceptance found
/// an off-topic question ("rețeta de sarmale…") being answered from a data
/// structures lecture because "care/este/de/cu" inflated the vector score.
///
/// A hit is evidence when FTS matched (the expression ANDs every token) or when
/// at least one query content token (non-stopword, length >= 3) occurs in the
/// fragment. A question made only of stopwords has no evidence and is refused.
/// The vector score is only a ranking signal: a fixed cosine threshold accepted
/// the wrong lecture (0.188 on an unrelated fragment) while rejecting a correct
/// paraphrase that shared an exact word but scored 0.160.
/// </summary>
public static class RagEvidence
{
    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        // Romanian function words (already diacritic-folded).
        "a", "acest", "aceasta", "acolo", "acum", "ai", "aici", "al", "ale",
        "alt", "alta", "am", "ar", "are", "as", "asta", "astfel", "au", "avea", "avem",
        "ca", "care", "cat", "ce", "cea", "cei", "cel", "cele", "ceva", "cine", "cu",
        "cum", "cand", "catre", "cate", "cati", "dar", "de", "deci", "despre", "din",
        "doar", "dupa", "e", "ea", "ei", "el", "ele", "este", "eu", "fara", "fie",
        "fiecare", "fi", "fost", "foarte", "in", "intr", "intre", "iar", "ii", "il",
        "la", "le", "lui", "mai", "mi", "ne", "noi", "nu", "o", "pe", "pana", "pentru",
        "prin", "sa", "sau", "se", "si", "sint", "sunt", "ta", "te", "ti", "tot", "toate",
        "tu", "un", "una", "unei", "unui", "va", "voi", "vom", "vor", "vostru",
        // English function words, for mixed-language questions.
        "an", "and", "are", "as", "at", "be", "been", "by", "did", "do", "does", "for",
        "from", "he", "how", "in", "is", "it", "my", "of", "on", "or", "she", "that",
        "the", "they", "this", "to", "was", "we", "were", "what", "when", "where",
        "which", "who", "why", "with", "you", "your",
    };

    public static bool IsSupported(string? query, RagHit hit)
    {
        var content = ContentTokens(query);
        if (content.Count == 0)
        {
            return false;
        }

        if (hit.FtsMatch)
        {
            // FTS ANDs every token, so the content tokens are already present.
            return true;
        }

        return ContainsAny(hit.Text, content);
    }

    public static IReadOnlyList<string> ContentTokens(string? query)
    {
        var normalized = RagText.Normalize(query);
        if (normalized.Length == 0)
        {
            return [];
        }

        return normalized
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(token => token.Length >= 3 && !Stopwords.Contains(token))
            .Distinct(StringComparer.Ordinal)
            .Take(16)
            .ToList();
    }

    private static bool ContainsAny(string? text, IReadOnlyList<string> tokens)
    {
        var normalized = RagText.Normalize(text);
        if (normalized.Length == 0)
        {
            return false;
        }

        foreach (var token in tokens)
        {
            // Substring match tolerates simple inflection (nod -> nodul, noduri;
            // arbore -> arbori is handled by the shared root).
            if (normalized.Contains(token, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
