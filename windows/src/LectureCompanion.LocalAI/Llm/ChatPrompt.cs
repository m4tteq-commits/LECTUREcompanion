using System.Text;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.LocalAI.Llm;

/// <summary>
/// Grounded chat prompt. The model receives only the excerpts the UI already
/// retrieved and must cite them by index; unknown indexes are removed by
/// ChatGenerator before the answer is persisted.
/// </summary>
public static class ChatPrompt
{
    public const string Version = "chat-v1";

    public static string System() =>
        """
        Ești un asistent de studiu local pentru un student. Răspunde în limba română,
        clar și concis. Folosește EXCLUSIV fragmentele numerotate primite. Nu inventa
        fapte, definiții, surse, pagini sau timestamp-uri. Fiecare propoziție care se
        bazează pe un fragment trebuie să includă indexul fragmentului în
        citationIndexes. Dacă fragmentele nu conțin răspunsul, setează
        "insufficient": true și nu inventa. Poți adăuga o scurtă explicație proprie
        doar dacă o marchezi cu origin "ai"; informația care trebuie verificată are
        origin "verify". Răspunde STRICT cu JSON:
        {"insufficient": false, "segments": [{"text": "...", "origin": "course|ai|general|verify", "citationIndexes": [1]}]}
        """;

    public static string Build(AiChatRequest request)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"Context: {ModeLabel(request.Mode)}.");
        builder.AppendLine($"Întrebarea studentului: {request.Question}");
        if (request.History.Count > 0)
        {
            builder.AppendLine("Istoric recent (nu îl cita ca sursă):");
            foreach (var message in request.History.TakeLast(6))
            {
                builder.AppendLine($"- {message.Role}: {RagTrim(message.Content, 240)}");
            }
        }

        if (request.Context.Count == 0)
        {
            builder.AppendLine(
                "Nu există fragmente din curs. Răspunde din cunoștințe generale, " +
                "marchează fiecare propoziție cu origin \"general\" și nu pretinde " +
                "că informația provine din curs.");
            return builder.ToString();
        }

        builder.AppendLine("Fragmente disponibile:");
        for (var i = 0; i < request.Context.Count; i++)
        {
            var chunk = request.Context[i];
            var location = chunk.StartMs is { } start
                ? $"timestamp {FormatTimestamp(start)}"
                : chunk.Page is { } page
                    ? $"pagina {page}"
                    : chunk.Section ?? "fragment";
            builder.AppendLine($"[{i + 1}] ({chunk.Title} · {location} · origin={chunk.Origin})");
            builder.AppendLine(RagTrim(chunk.Text, 1600));
            builder.AppendLine();
        }

        builder.AppendLine(
            "Răspunde doar din fragmentele de mai sus. Dacă răspunsul nu este acolo, " +
            "setează insufficient=true. Nu adăuga timestamp-uri sau pagini care nu apar în fragmente.");
        return builder.ToString();
    }

    public static string BuildRepairPrompt(string raw) =>
        """
        Răspunsul anterior nu este JSON valid. Rescrie-l STRICT ca JSON cu schema:
        {"insufficient": false, "segments": [{"text": "...", "origin": "course|ai|general|verify", "citationIndexes": [1]}]}
        Păstrează doar informația care apare în fragmentele primite. Răspuns anterior:
        """ + RagTrim(raw, 1200);

    private static string ModeLabel(string mode) => mode switch
    {
        AiChatModes.Lecture => "o singură lecție",
        AiChatModes.Course => "o materie",
        _ => "toate materiile",
    };

    public static string FormatTimestamp(long ms)
    {
        var total = Math.Max(0, ms) / 1000;
        return $"{total / 60:00}:{total % 60:00}";
    }

    private static string RagTrim(string? value, int max)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= max ? text : text[..max].TrimEnd() + "…";
    }
}
