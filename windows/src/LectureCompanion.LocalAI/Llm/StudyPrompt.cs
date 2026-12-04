using System.Text;
using System.Text.Json;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.LocalAI.Llm;

/// <summary>
/// Study prompts are grounded in the saved lesson document and the transcript.
/// The model is asked for sources on every card/question; the generator then
/// validates those references and falls back to deterministic lesson items when
/// the model returns nothing usable.
/// </summary>
public static class StudyPrompt
{
    public const string Version = "study-v1";

    private const string FlashcardSchema = """
        {"flashcards":[{"question":"string","answer":"string","category":"definition|concept|formula|example|application|other","difficulty":1,"sourceSegmentIds":["S1"],"origin":"course"}]}
        """;

    private const string QuizSchema = """
        {"questions":[{"kind":"multiple_choice","prompt":"string","options":["string"],"correctAnswer":"string","acceptedAnswers":["string"],"explanation":"string","sourceSegmentIds":["S1"],"difficulty":1,"origin":"course"}]}
        """;

    public static string System() => """
        Ești un generator de materiale de studiu pentru cursuri universitare în română.
        Reguli obligatorii:
        1. Folosește numai lecția și fragmentele de transcriere primite. Nu inventa fapte, cifre, formule, definiții, exemple, nume sau timestamp-uri.
        2. Fiecare card și fiecare întrebare trebuie să aibă sourceSegmentIds cu identificatori din lista primită (S1, S2, ...). Dacă nu găsești suport, nu genera elementul.
        3. Întrebările de quiz trebuie să poată fi rezolvate din lecția dată. Explicația trebuie să arate de ce răspunsul este corect, folosind aceleași surse.
        4. Pentru răspuns liber, pune în acceptedAnswers 2-5 formulări echivalente, ca să nu fie penalizată o formulare corectă diferită.
        5. Pentru grilă, oferă 3-4 variante, dintre care exact una este corectă; correctAnswer trebuie să fie identic cu una dintre variante.
        6. Pentru adevărat/fals, options sunt exact ["Adevărat","Fals"], iar correctAnswer este "Adevărat" sau "Fals".
        7. Dificultatea este un număr de la 1 (ușor) la 5 (greu).
        8. Categoria unui card este una dintre: definition, concept, formula, example, application, other.
        9. Nu atribui vorbitorilor identități reale și nu inventa diacronizare.
        10. Răspunde STRICT cu un obiect JSON valid, fără text în afara JSON, folosind exact cheile cerute.
        """;

    public static string BuildFlashcardsPrompt(AiStudyRequest request, int maxOutputTokens)
    {
        var builder = new StringBuilder();
        builder.AppendLine("GENEREAZĂ FLASHCARDS DIN LECȚIA DE MAI JOS.");
        AppendMetadata(builder, request);
        builder.AppendLine($"Număr țintă: {Math.Clamp(request.Count, 4, 30)} carduri.");
        builder.AppendLine("Concentrează-te pe definiții, concepte, formule, exemple și aplicații din curs.");
        builder.AppendLine("SCHEMA JSON:");
        builder.AppendLine(FlashcardSchema);
        builder.AppendLine($"Maximum {maxOutputTokens} tokeni. Doar JSON.");
        builder.AppendLine();
        AppendLesson(builder, request.Lesson);
        AppendTranscript(builder, request);
        return builder.ToString();
    }

    public static string BuildQuizPrompt(AiStudyRequest request, int maxOutputTokens)
    {
        var builder = new StringBuilder();
        builder.AppendLine("GENEREAZĂ UN QUIZ DIN LECȚIA DE MAI JOS.");
        AppendMetadata(builder, request);
        builder.AppendLine($"Număr țintă: {Math.Clamp(request.Count, 3, 20)} întrebări.");
        builder.AppendLine("Amestecă tipurile: multiple_choice, true_false și free_text. Fiecare întrebare trebuie să aibă explicație și surse.");
        builder.AppendLine("SCHEMA JSON:");
        builder.AppendLine(QuizSchema);
        builder.AppendLine($"Maximum {maxOutputTokens} tokeni. Doar JSON.");
        builder.AppendLine();
        AppendLesson(builder, request.Lesson);
        AppendTranscript(builder, request);
        return builder.ToString();
    }

    public static string BuildRepairPrompt(string invalidOutput) => $"""
        Răspunsul anterior nu este JSON valid. Corectează-l păstrând aceleași date și surse.
        Răspunde doar cu obiectul JSON, fără explicații.
        Răspuns anterior:
        {Truncate(invalidOutput, 5000)}
        """;

    private static void AppendMetadata(StringBuilder builder, AiStudyRequest request)
    {
        builder.AppendLine($"Titlu lecție: {request.LectureTitle}");
        if (!string.IsNullOrWhiteSpace(request.CourseName))
        {
            builder.AppendLine($"Materie: {request.CourseName}");
        }

        builder.AppendLine($"Limba: {request.Language}");
        if (!string.IsNullOrWhiteSpace(request.Focus) && request.Focus != "all")
        {
            builder.AppendLine($"Concentrare: {FocusLabel(request.Focus)}");
        }

        if (!string.IsNullOrWhiteSpace(request.Difficulty) && request.Difficulty != "mixed")
        {
            builder.AppendLine($"Dificultate cerută: {DifficultyLabel(request.Difficulty)}");
        }

        builder.AppendLine("Identificatorii din paranteze pătrate (S1, S2...) sunt singurele surse acceptate.");
    }

    private static void AppendLesson(StringBuilder builder, AiLessonDocument lesson)
    {
        var compact = new
        {
            lesson.Title,
            lesson.ExecutiveSummary,
            lesson.LearningObjectives,
            Chapters = (lesson.Chapters ?? []).Take(10).Select(c => new
            {
                c.Title,
                Content = Truncate(c.ContentMd, 420),
                c.SourceSegmentIds,
            }),
            KeyPoints = (lesson.KeyPoints ?? []).Take(14).Select(p => new { p.Text, p.SourceSegmentIds }),
            Definitions = (lesson.Definitions ?? []).Take(12).Select(d => new { d.Term, d.Definition, d.SourceSegmentIds }),
            Formulas = (lesson.Formulas ?? []).Take(10).Select(f => new { f.Expression, f.Variables, f.SourceSegmentIds }),
            Examples = (lesson.Examples ?? []).Take(8).Select(e => new { e.Text, e.SourceSegmentIds }),
            lesson.Conclusions,
            lesson.ExamNotes,
        };
        builder.AppendLine("LECȚIE (JSON):");
        builder.AppendLine(JsonSerializer.Serialize(compact));
    }

    private static void AppendTranscript(StringBuilder builder, AiStudyRequest request)
    {
        var aliases = request.Segments.Select((_, i) => $"S{i + 1}").ToList();
        var referenced = request.Lesson.Chapters?.SelectMany(c => c.SourceSegmentIds ?? [])
            .Concat(request.Lesson.KeyPoints?.SelectMany(p => p.SourceSegmentIds ?? []) ?? [])
            .Concat(request.Lesson.Definitions?.SelectMany(d => d.SourceSegmentIds ?? []) ?? [])
            .Concat(request.Lesson.Formulas?.SelectMany(f => f.SourceSegmentIds ?? []) ?? [])
            .Concat(request.Lesson.Examples?.SelectMany(e => e.SourceSegmentIds ?? []) ?? [])
            .ToHashSet(StringComparer.Ordinal) ?? [];
        var included = new HashSet<int>();
        var size = 0;
        for (var i = 0; i < request.Segments.Count && size < 5200; i++)
        {
            var segment = request.Segments[i];
            var mustInclude = referenced.Contains(segment.Id);
            var text = segment.Text.Trim();
            if (!mustInclude && included.Count >= 80)
            {
                continue;
            }

            if (!mustInclude && size > 2600)
            {
                continue;
            }

            builder.Append('[').Append(aliases[i])
                .Append(" | ").Append(FormatTime(segment.StartMs))
                .Append('-').Append(FormatTime(segment.EndMs)).Append("] ")
                .AppendLine(text);
            included.Add(i);
            size += text.Length;
        }

        if (included.Count == 0)
        {
            builder.AppendLine("(transcriere fără fragmente utile)");
        }
    }

    private static string FocusLabel(string focus) => focus switch
    {
        "definitions" => "definiții",
        "concepts" => "concepte",
        "formulas" => "formule",
        "examples" => "exemple",
        "applications" => "aplicații",
        _ => focus,
    };

    private static string DifficultyLabel(string difficulty) => difficulty switch
    {
        "easy" => "ușoară",
        "hard" => "grea",
        _ => "medie",
    };

    private static string FormatTime(long ms)
    {
        var span = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)span.TotalMinutes:00}:{span.Seconds:00}";
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max].TrimEnd() + "…";
}
