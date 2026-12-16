using System.Text;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.LocalAI.Llm;

/// <summary>
/// Prompt text is versioned. It never asks for quotes or facts that are not in
/// the transcript; unsupported material must go to "uncertain".
/// </summary>
public static class LessonPrompt
{
    public const string Version = "lesson-v2";

    private const string Schema = """
        {
          "title": "string",
          "executiveSummary": ["string"],
          "learningObjectives": ["string"],
          "chapters": [{"title": "string", "startMs": 0, "endMs": 0, "contentMd": "string", "sourceSegmentIds": ["S1"]}],
          "keyPoints": [{"text": "string", "sourceSegmentIds": ["S1"], "origin": "course"}],
          "definitions": [{"term": "string", "definition": "string", "sourceSegmentIds": ["S1"]}],
          "formulas": [{"expression": "string", "variables": ["string"], "sourceSegmentIds": ["S1"]}],
          "examples": [{"text": "string", "sourceSegmentIds": ["S1"], "origin": "course"}],
          "aiExamples": [{"text": "string", "sourceSegmentIds": [], "origin": "ai"}],
          "openQuestions": ["string"],
          "conclusions": ["string"],
          "examNotes": ["string"],
          "glossary": [{"term": "string", "definition": "string"}],
          "uncertain": [{"text": "string", "reason": "string"}]
        }
        """;

    private const string ExtractionSchema = """
        {
          "chapters": [{"title": "string", "startMs": 0, "endMs": 0, "contentMd": "string", "sourceSegmentIds": ["S1"]}],
          "keyPoints": [{"text": "string", "sourceSegmentIds": ["S1"], "origin": "course"}],
          "definitions": [{"term": "string", "definition": "string", "sourceSegmentIds": ["S1"]}],
          "formulas": [{"expression": "string", "variables": ["string"], "sourceSegmentIds": ["S1"]}],
          "examples": [{"text": "string", "sourceSegmentIds": ["S1"], "origin": "course"}],
          "aiExamples": [{"text": "string", "sourceSegmentIds": [], "origin": "ai"}],
          "uncertain": [{"text": "string", "reason": "string"}]
        }
        """;

    public static string System() => """
        Ești un asistent de studiu care structurează transcrieri de curs în română.
        Reguli obligatorii:
        1. Folosește numai informația din transcrierea primită. Nu inventa fapte, cifre, formule, citate, nume, referințe sau timestamp-uri.
        2. Fiecare element din chapters, keyPoints, definitions, formulas și examples trebuie să aibă sourceSegmentIds cu identificatori din lista primită (S1, S2, ...). Dacă nu există suport în transcriere, pune elementul în uncertain, nu în secțiunile cu sursă.
        3. executiveSummary, learningObjectives, conclusions, examNotes și glossary sunt sinteze ale tale; scrie-le clar, fără să pretinzi că ar fi citate.
        4. aiExamples conține numai exemple create de tine, cu origin "ai". Exemplele din curs au origin "course".
        5. Nu atribui vorbitorilor identități reale și nu inventa diarizare.
        6. Răspunde STRICT cu un obiect JSON valid, fără text în afara JSON, folosind exact cheile cerute.
        7. Dacă un segment este marcat ASR de verificat, tratează-l ca indiciu. Afirmațiile bazate exclusiv pe astfel de segmente merg în uncertain.
        8. Explică fiecare concept întâi prin definiție, apoi prin mecanism și, dacă există în sursă, prin exemplu. Scrie paragrafe scurte. Evită definițiile circulare și repetarea rezumatului în capitole.
        """;

    public static string BuildDocumentPrompt(
        AiLessonRequest request,
        IReadOnlyList<PromptSegment> segments,
        int maxOutputTokens)
    {
        var builder = new StringBuilder();
        builder.AppendLine("STRUCTUREAZĂ LECȚIA.");
        AppendMetadata(builder, request);
        builder.AppendLine("Nivel: " + LevelInstruction(request.Level));
        builder.AppendLine("Stil: " + StyleInstruction(request.Style));
        builder.AppendLine("În contentMd folosește paragrafe și subtitluri ## doar când fac explicația mai ușor de urmărit. Pentru formule, precizează ce reprezintă simbolurile dacă sunt explicate în curs. În recapitulare, pune întrebări concrete al căror răspuns se poate găsi în lecție.");
        builder.AppendLine();
        builder.AppendLine("SCHEMA JSON (toate cheile sunt obligatorii; folosește liste goale când nu există conținut):");
        builder.AppendLine(Schema);
        builder.AppendLine($"Limite: maximum {maxOutputTokens} tokeni. Răspunde doar cu JSON.");
        builder.AppendLine();
        AppendTranscript(builder, segments);
        return builder.ToString();
    }

    public static string BuildExtractionPrompt(AiLessonRequest request, IReadOnlyList<PromptSegment> segments)
    {
        var builder = new StringBuilder();
        builder.AppendLine("EXTRAE STRUCTURA PARȚIALĂ DIN ACEST FRAGMENT DE CURS.");
        AppendMetadata(builder, request);
        builder.AppendLine("Nu sintetiza întreaga lecție. Extrage numai ce este susținut de fragmentele de mai jos.");
        builder.AppendLine("Păstrează definițiile, pașii explicați, ipotezele și exemplele distinctive ale fragmentului.");
        builder.AppendLine("SCHEMA JSON:");
        builder.AppendLine(ExtractionSchema);
        builder.AppendLine("Răspunde doar cu JSON, maximum 900 tokeni.");
        builder.AppendLine();
        AppendTranscript(builder, segments);
        return builder.ToString();
    }

    public static string BuildSynthesisPrompt(
        AiLessonRequest request,
        string compactExtraction,
        int maxOutputTokens)
    {
        var builder = new StringBuilder();
        builder.AppendLine("SINTEZA FINALĂ A LECȚIEI.");
        AppendMetadata(builder, request);
        builder.AppendLine("Mai jos este extrasul verificat din transcriere. Produ doar câmpurile de sinteză cerute.");
        builder.AppendLine("Prioritizează conceptele distincte, ordonează obiectivele de la înțelegere la aplicare și formulează întrebări de autoevaluare. Glosarul explică pe scurt termenii deja folosiți în material.");
        builder.AppendLine("""
            {
              "title": "string",
              "executiveSummary": ["string"],
              "learningObjectives": ["string"],
              "openQuestions": ["string"],
              "conclusions": ["string"],
              "examNotes": ["string"],
              "glossary": [{"term": "string", "definition": "string"}],
              "uncertain": [{"text": "string", "reason": "string"}]
            }
            """);
        builder.AppendLine($"Maximum {maxOutputTokens} tokeni. Doar JSON.");
        builder.AppendLine("EXTRAS:");
        builder.AppendLine(compactExtraction);
        return builder.ToString();
    }

    public static string BuildSectionPrompt(
        AiLessonRequest request,
        string sectionKey,
        IReadOnlyList<PromptSegment> segments,
        int maxOutputTokens)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"REGENEREAZĂ DOAR SECȚIUNEA '{sectionKey}'.");
        AppendMetadata(builder, request);
        builder.AppendLine("Păstrează regulile de grounding. Răspunde cu:");
        builder.AppendLine("""{"sectionKey":"<cheie>","content": <conținutul secțiunii>}""");
        builder.AppendLine(sectionKey switch
        {
            "executiveSummary" or "learningObjectives" or "openQuestions" or "conclusions" or "examNotes" =>
                "content este o listă de string-uri.",
            "chapters" or "keyPoints" or "definitions" or "formulas" or "examples" or "aiExamples" or "glossary" or "uncertain" =>
                "content este o listă de obiecte conform schemei secțiunii.",
            _ when sectionKey.StartsWith("chapter:", StringComparison.Ordinal) =>
                "content este un singur obiect de capitol, cu sourceSegmentIds.",
            _ => "content este lista sau obiectul cerut de cheie.",
        });
        builder.AppendLine($"Maximum {maxOutputTokens} tokeni. Doar JSON.");
        builder.AppendLine();
        AppendTranscript(builder, segments);
        return builder.ToString();
    }

    public static string BuildRepairPrompt(string invalidOutput) => $"""
        Răspunsul anterior nu este JSON valid. Corectează-l păstrând aceleași date și surse.
        Răspunde doar cu obiectul JSON, fără explicații.
        Răspuns anterior:
        {Truncate(invalidOutput, 5000)}
        """;

    private static void AppendMetadata(StringBuilder builder, AiLessonRequest request)
    {
        builder.AppendLine($"Titlu lecție: {request.LectureTitle}");
        if (!string.IsNullOrWhiteSpace(request.CourseName))
        {
            builder.AppendLine($"Materie: {request.CourseName}");
        }

        builder.AppendLine($"Limba: {request.Language}");
        builder.AppendLine("Identificatorii din paranteze pătrate (S1, S2...) sunt singurele surse acceptate în sourceSegmentIds.");
    }

    private static void AppendTranscript(StringBuilder builder, IReadOnlyList<PromptSegment> segments)
    {
        builder.AppendLine("TRANSCRIERE (fiecare rând: [id | start-end] text):");
        foreach (var segment in segments)
        {
            builder.Append('[').Append(segment.Alias)
                .Append(" | ").Append(FormatTime(segment.StartMs))
                .Append('-').Append(FormatTime(segment.EndMs)).Append("] ");
            if (segment.Uncertain)
            {
                builder.Append("[ASR de verificat] ");
            }
            builder.AppendLine(segment.Text);
        }
    }

    private static string LevelInstruction(string level) => level switch
    {
        "short" => "scurt: 3-5 idei, maximum 4 capitole, text concis.",
        "deep" => "aprofundat: 8-12 idei, capitole detaliate, definiții și exemple acolo unde există sursă.",
        _ => "echilibrat: 5-8 idei, capitole clare, fără repetiții.",
    };

    private static string StyleInstruction(string style) => style switch
    {
        "study_guide" => "ghid de studiu, cu întrebări și pași de recapitulare.",
        "exam_sheet" => "fișă de examen, concentrată pe definiții, formule și capcane.",
        _ => "notițe de curs, structurate pe capitole.",
    };

    private static string FormatTime(long ms)
    {
        var span = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)span.TotalMinutes:00}:{span.Seconds:00}";
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}

public sealed record PromptSegment(string Alias, long StartMs, long EndMs, string Text, bool Uncertain = false);
