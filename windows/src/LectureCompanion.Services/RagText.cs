using System.Security.Cryptography;
using System.Text;

namespace LectureCompanion.Services;

/// <summary>
/// Local text helpers for indexing, retrieval and citations. Nothing here calls
/// a network service; the embedding is a deterministic feature-hash vector, so
/// indexing and search work with no downloaded model.
/// </summary>
public static class RagText
{
    private static readonly char[] Diacritics =
    [
        'ă', 'â', 'î', 'ș', 'ț', 'ş', 'ţ', 'á', 'à', 'ä', 'é', 'è', 'ë', 'í', 'ì', 'ï',
        'ó', 'ò', 'ö', 'ú', 'ù', 'ü', 'ç', 'ñ',
    ];

    private static readonly char[] Folded =
    [
        'a', 'a', 'i', 's', 't', 's', 't', 'a', 'a', 'a', 'e', 'e', 'e', 'i', 'i', 'i',
        'o', 'o', 'o', 'u', 'u', 'u', 'c', 'n',
    ];

    /// <summary>Lowercase, fold Romanian and common Latin diacritics, drop punctuation.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var ch in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch) || char.IsWhiteSpace(ch))
            {
                builder.Append(ch);
            }
            else if (ch is '-' or '_' or '/')
            {
                builder.Append(' ');
            }
        }

        var folded = builder.ToString();
        for (var i = 0; i < Diacritics.Length; i++)
        {
            folded = folded.Replace(Diacritics[i], Folded[i]);
        }

        return string.Join(' ', folded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static string StableHash(string? value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string Truncate(string? value, int max)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= max ? text : text[..max].TrimEnd() + "…";
    }

    /// <summary>
    /// Splits text on sentence/paragraph boundaries into overlapping chunks that
    /// are large enough for the LLM but small enough for precise citations.
    /// </summary>
    public static IReadOnlyList<string> Chunk(string? value, int maxChars = 900, int overlapChars = 120)
    {
        var text = (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (text.Length == 0)
        {
            return [];
        }

        if (text.Length <= maxChars)
        {
            return [text];
        }

        var sentences = SplitSentences(text);
        var chunks = new List<string>();
        var current = new StringBuilder();
        foreach (var sentence in sentences)
        {
            if (current.Length > 0 && current.Length + sentence.Length + 1 > maxChars)
            {
                chunks.Add(current.ToString().Trim());
                var overlap = Tail(current.ToString(), overlapChars);
                current.Clear();
                if (overlap.Length > 0)
                {
                    current.Append(overlap).Append(' ');
                }
            }

            current.Append(sentence).Append(' ');
        }

        if (current.ToString().Trim() is { Length: > 0 } tail)
        {
            chunks.Add(tail.Trim());
        }

        return Deduplicate(chunks);
    }

    public static IReadOnlyList<string> Deduplicate(IEnumerable<string> chunks)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var chunk in chunks)
        {
            var trimmed = chunk.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            var key = Normalize(trimmed);
            if (seen.Add(key))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    private static List<string> SplitSentences(string text)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in text)
        {
            current.Append(ch);
            if (ch is '.' or '!' or '?' or ';' or '\n')
            {
                var sentence = current.ToString().Trim();
                if (sentence.Length > 0)
                {
                    result.Add(sentence);
                }

                current.Clear();
            }
        }

        if (current.ToString().Trim() is { Length: > 0 } tail)
        {
            result.Add(tail);
        }

        return result;
    }

    private static string Tail(string value, int max)
    {
        if (value.Length <= max)
        {
            return value;
        }

        var slice = value[^max..];
        var space = slice.IndexOf(' ');
        return space >= 0 ? slice[(space + 1)..] : slice;
    }
}

/// <summary>
/// Deterministic local embedding: words plus character trigrams are feature-hashed
/// into a fixed vector and L2-normalised. This is the fallback when the
/// library has no compatible vectors from the selected embedding model.
/// </summary>
public sealed class HashedTextEmbedder
{
    public const int Dimensions = 384;

    public float[] Embed(string? text)
    {
        var vector = new float[Dimensions];
        var normalized = RagText.Normalize(text);
        if (normalized.Length == 0)
        {
            return vector;
        }

        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var word in words)
        {
            Add(vector, "w:" + word, 1.0f);
            var padded = "#" + word + "#";
            for (var i = 0; i + 3 <= padded.Length; i++)
            {
                Add(vector, "g:" + padded.Substring(i, 3), 0.35f);
            }
        }

        var norm = 0.0;
        for (var i = 0; i < vector.Length; i++)
        {
            norm += vector[i] * vector[i];
        }

        if (norm > 0)
        {
            var scale = (float)(1.0 / Math.Sqrt(norm));
            for (var i = 0; i < vector.Length; i++)
            {
                vector[i] *= scale;
            }
        }

        return vector;
    }

    public static double Cosine(float[]? left, float[]? right)
    {
        if (left is null || right is null || left.Length != right.Length || left.Length == 0)
        {
            return 0;
        }

        var dot = 0.0;
        var leftNorm = 0.0;
        var rightNorm = 0.0;
        for (var i = 0; i < left.Length; i++)
        {
            var x = (double)left[i];
            var y = (double)right[i];
            dot += x * y;
            leftNorm += x * x;
            rightNorm += y * y;
        }

        var denominator = Math.Sqrt(leftNorm * rightNorm);
        return denominator > 0 && double.IsFinite(denominator) ? Math.Clamp(dot / denominator, -1, 1) : 0;
    }

    public static byte[] Serialize(float[] vector)
    {
        var bytes = new byte[vector.Length * sizeof(float)];
        Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    public static float[] Deserialize(byte[]? bytes)
    {
        if (bytes is null || bytes.Length % sizeof(float) != 0)
        {
            return [];
        }

        var vector = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, vector, 0, bytes.Length);
        return vector;
    }

    private static void Add(float[] vector, string token, float weight)
    {
        var hash = Fnv1a(token);
        var index = (int)(hash % (uint)vector.Length);
        var sign = (hash & 0x80000000) == 0 ? 1f : -1f;
        vector[index] += sign * weight;
    }

    private static uint Fnv1a(string value)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var ch in value)
            {
                hash ^= ch;
                hash *= 16777619u;
            }

            return hash;
        }
    }
}
