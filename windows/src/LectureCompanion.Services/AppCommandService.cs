using System.Globalization;
using System.Text.RegularExpressions;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

public static class AppCommandKinds
{
    public const string OpenLecture = "open_lecture";
    public const string SearchSubject = "search_subject";
    public const string NavigateChapter = "navigate_chapter";
    public const string SelectTimestamp = "select_timestamp";
    public const string ExplainSection = "explain_section";
    public const string SummarizeDocument = "summarize_document";
    public const string CrossCourseSearch = "cross_course_search";
    public const string CreateNote = "create_note";
    public const string DeleteNote = "delete_note";
    public const string StartQuiz = "start_quiz";
}

public sealed record LectureOption(
    string Id,
    string Title,
    string? CourseId,
    string? CourseTitle,
    long UpdatedAt);

public sealed record CourseOption(string Id, string Title);

public sealed record AppCommandContext(
    IReadOnlyList<LectureOption> Lectures,
    IReadOnlyList<CourseOption> Courses,
    string? CurrentLectureId = null,
    long? CurrentPositionMs = null,
    string? SelectedCourseId = null);

/// <summary>
/// A parsed command. Mutating commands always set RequiresConfirmation so the UI
/// can show a visible confirmation dialog before touching data.
/// </summary>
public sealed record AppCommand(
    string Kind,
    string Label,
    string? LectureId = null,
    string? CourseId = null,
    long? PositionMs = null,
    string? Query = null,
    string? Section = null,
    string? Prompt = null,
    string? NoteId = null,
    bool RequiresConfirmation = false,
    string? ConfirmationText = null);

public sealed record AppCommandParseResult(
    bool Recognized,
    bool Ambiguous,
    string Message,
    AppCommand? Command);

public sealed record AppCommandExecution(
    bool Executed,
    bool RequiresConfirmation,
    string Message,
    string? NavigateLectureId = null,
    long? PositionMs = null,
    string? ChatPrompt = null,
    ChatScope? Scope = null,
    string? CreatedNoteId = null);

public interface IAppCommandService
{
    AppCommandParseResult Parse(string utterance, AppCommandContext context, bool fromVoice);
    Task<AppCommandExecution> ExecuteAsync(
        AppCommand command,
        bool confirmed,
        AppCommandContext context,
        CancellationToken ct = default);
}

/// <summary>
/// Deterministic Romanian/English intent parser for the assistant. It never
/// guesses a destructive action: ambiguous references ask for reformulation and
/// every mutation is returned as a proposal that requires explicit confirmation.
/// </summary>
public sealed class AppCommandService(ILibraryService library) : IAppCommandService
{
    private static readonly (string Word, int Value)[] RomanianNumbers =
    [
        ("unu", 1), ("doi", 2), ("trei", 3), ("patru", 4), ("cinci", 5),
        ("șase", 6), ("sase", 6), ("șapte", 7), ("sapte", 7), ("opt", 8),
        ("nouă", 9), ("noua", 9), ("zece", 10),
    ];

    public AppCommandParseResult Parse(string utterance, AppCommandContext context, bool fromVoice)
    {
        var raw = (utterance ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return new AppCommandParseResult(false, false, "Comanda este goală.", null);
        }

        var text = RagText.Normalize(raw);
        var currentLecture = context.CurrentLectureId is null
            ? null
            : context.Lectures.FirstOrDefault(l => l.Id == context.CurrentLectureId);

        if (Contains(text, "deschide", "deschideti", "open") &&
            Contains(text, "lectie", "lectia", "curs", "cursul", "lecture"))
        {
            var match = ResolveLecture(text, context, currentLecture);
            if (match.Ambiguous)
            {
                return Ambiguous(match.Message);
            }

            if (match.Lecture is null)
            {
                return new AppCommandParseResult(false, true, "Nu am găsit lecția cerută. Spune titlul sau materia.", null);
            }

            return Ok(new AppCommand(
                AppCommandKinds.OpenLecture,
                $"Deschide lecția „{match.Lecture.Title}”",
                LectureId: match.Lecture.Id));
        }

        if (Contains(text, "cauta", "cautati", "search", "gaseste") &&
            Contains(text, "materie", "materia", "subject", "curs"))
        {
            var query = RemoveLead(text, "cauta", "cautati", "search", "gaseste", "in", "materia", "materie", "subject");
            return Ok(new AppCommand(
                AppCommandKinds.SearchSubject,
                $"Caută „{query}”",
                Query: query,
                CourseId: context.SelectedCourseId));
        }

        var timestamp = ParseTimestamp(raw.ToLowerInvariant());
        if (timestamp is not null && Contains(text, "minut", "secund", "timestamp", "mergi", "sari", "pozitioneaza"))
        {
            var lecture = currentLecture ?? ResolveLecture(text, context, currentLecture).Lecture;
            if (lecture is null)
            {
                return new AppCommandParseResult(true, false, "Selectează mai întâi o lecție.", null);
            }

            return Ok(new AppCommand(
                AppCommandKinds.SelectTimestamp,
                $"Mergi la {FormatTimestamp(timestamp.Value)} în „{lecture.Title}”",
                LectureId: lecture.Id,
                PositionMs: timestamp));
        }

        var chapter = ParseChapter(raw.ToLowerInvariant());
        if (chapter is not null && Contains(text, "capitol", "chapter", "sectiune", "section"))
        {
            var lecture = currentLecture ?? ResolveLecture(text, context, currentLecture).Lecture;
            if (lecture is null)
            {
                return new AppCommandParseResult(true, false, "Selectează mai întâi o lecție.", null);
            }

            return Ok(new AppCommand(
                AppCommandKinds.NavigateChapter,
                $"Navighează la capitolul {chapter}",
                LectureId: lecture.Id,
                Section: chapter.ToString()));
        }

        if (Contains(text, "explica", "explicami", "explain") &&
            Contains(text, "sectiune", "sectiunea", "formula", "formulei", "capitol", "concept", "section"))
        {
            var section = currentLecture is null ? raw : currentLecture.Title;
            return Ok(new AppCommand(
                AppCommandKinds.ExplainSection,
                "Explică secțiunea curentă",
                LectureId: currentLecture?.Id,
                Section: section,
                Prompt: $"Explică pe înțelesul meu secțiunea curentă din lecția „{section}”, folosind doar materialele mele."));
        }

        if (Contains(text, "rezuma", "rezumat", "summarize", "summary") &&
            Contains(text, "lectie", "lectia", "document", "documentul", "curs", "cursul"))
        {
            var lecture = currentLecture ?? ResolveLecture(text, context, currentLecture).Lecture;
            return Ok(new AppCommand(
                AppCommandKinds.SummarizeDocument,
                "Rezumă lecția/documentul",
                LectureId: lecture?.Id,
                Prompt: "Fă-mi un rezumat structurat al lecției curente, cu citări din materiale."));
        }

        if (Contains(text, "compara", "comparatie", "diferente", "identifica", "gaseste") &&
            (Contains(text, "cursuri", "cursurile", "materii", "materiile") || text.Contains("intre", StringComparison.Ordinal)))
        {
            return Ok(new AppCommand(
                AppCommandKinds.CrossCourseSearch,
                "Caută între cursuri",
                Query: raw,
                Prompt: $"Compară informațiile din materialele mele despre: {raw}. Spune clar ce provine din curs și ce nu găsești."));
        }

        if (Contains(text, "creeaza", "adauga", "noteaza", "noteaza") &&
            Contains(text, "notita", "nota", "note"))
        {
            var lecture = currentLecture ?? ResolveLecture(text, context, currentLecture).Lecture;
            if (lecture is null)
            {
                return new AppCommandParseResult(true, false, "Selectează lecția pentru notiță.", null);
            }

            var body = Contains(text, "ca", "cu", "textul", "spun")
                ? RemoveLead(text, "creeaza", "adauga", "noteaza", "o", "notita", "nota", "cu", "textul", "ca", "spun")
                : "Notiță creată din asistentul vocal.";
            if (body.Length == 0)
            {
                body = "Notiță creată din asistentul vocal.";
            }

            return Ok(new AppCommand(
                AppCommandKinds.CreateNote,
                "Creează o notiță",
                LectureId: lecture.Id,
                PositionMs: context.CurrentPositionMs,
                Prompt: body,
                RequiresConfirmation: true,
                ConfirmationText: $"Creez notița „{RagText.Truncate(body, 80)}” la {FormatTimestamp(context.CurrentPositionMs ?? 0)}?"));
        }

        if (Contains(text, "sterge", "elimina", "delete") && Contains(text, "notita", "nota", "note"))
        {
            return Ok(new AppCommand(
                AppCommandKinds.DeleteNote,
                "Șterge o notiță",
                LectureId: currentLecture?.Id,
                RequiresConfirmation: true,
                ConfirmationText: "Ștergerea unei notițe nu poate fi anulată. Confirmi?"));
        }

        if (Contains(text, "testeaza", "quiz", "intreaba", "exerseaza") &&
            (Contains(text, "capitol", "lectie", "lectia") || chapter is not null))
        {
            var lecture = currentLecture ?? ResolveLecture(text, context, currentLecture).Lecture;
            return Ok(new AppCommand(
                AppCommandKinds.StartQuiz,
                "Pornește un quiz",
                LectureId: lecture?.Id,
                Section: chapter?.ToString(),
                Prompt: chapter is null
                    ? "Generează un quiz scurt din lecția curentă."
                    : $"Generează un quiz din capitolul {chapter}.",
                RequiresConfirmation: true,
                ConfirmationText: "Pornesc un quiz nou pentru lecția curentă?"));
        }

        return new AppCommandParseResult(
            false,
            fromVoice,
            fromVoice
                ? "Nu am înțeles comanda. Reformulează, te rog, mai simplu."
                : "Nu am recunoscut o comandă. Poți întreba liber sau folosi „deschide lecția…”.",
            null);
    }

    public async Task<AppCommandExecution> ExecuteAsync(
        AppCommand command,
        bool confirmed,
        AppCommandContext context,
        CancellationToken ct = default)
    {
        if (command.RequiresConfirmation && !confirmed)
        {
            return new AppCommandExecution(
                false,
                true,
                command.ConfirmationText ?? "Această acțiune necesită confirmare explicită.");
        }

        switch (command.Kind)
        {
            case AppCommandKinds.OpenLecture:
            case AppCommandKinds.SelectTimestamp:
            case AppCommandKinds.NavigateChapter:
                if (command.LectureId is null)
                {
                    return new AppCommandExecution(false, false, "Nu am găsit lecția.");
                }

                return new AppCommandExecution(
                    true,
                    false,
                    command.Label,
                    NavigateLectureId: command.LectureId,
                    PositionMs: command.PositionMs,
                    Scope: new ChatScope(AiChatModes.Lecture, command.LectureId));

            case AppCommandKinds.SearchSubject:
                return new AppCommandExecution(
                    true,
                    false,
                    command.Label,
                    ChatPrompt: $"Caută în materie: {command.Query}",
                    Scope: new ChatScope(AiChatModes.Course, CourseId: command.CourseId));

            case AppCommandKinds.ExplainSection:
            case AppCommandKinds.SummarizeDocument:
            case AppCommandKinds.CrossCourseSearch:
                return new AppCommandExecution(
                    true,
                    false,
                    command.Label,
                    ChatPrompt: command.Prompt,
                    Scope: command.Kind == AppCommandKinds.CrossCourseSearch
                        ? new ChatScope(AiChatModes.All, CourseOnly: true)
                        : new ChatScope(
                            command.LectureId is null ? AiChatModes.All : AiChatModes.Lecture,
                            LectureId: command.LectureId));

            case AppCommandKinds.CreateNote:
                if (command.LectureId is null)
                {
                    return new AppCommandExecution(false, false, "Selectează lecția pentru notiță.");
                }

                var noteId = await library.CreateNoteAsync(
                    command.LectureId,
                    command.Prompt ?? "Notiță creată din asistentul vocal.",
                    command.PositionMs,
                    "quick",
                    ct);
                return new AppCommandExecution(
                    true,
                    false,
                    "Notița a fost creată.",
                    CreatedNoteId: noteId,
                    NavigateLectureId: command.LectureId,
                    PositionMs: command.PositionMs);

            case AppCommandKinds.DeleteNote:
                if (string.IsNullOrWhiteSpace(command.NoteId))
                {
                    return new AppCommandExecution(
                        false,
                        true,
                        "Selectează notița pe care vrei să o ștergi; nu șterg nimic fără o țintă clară.");
                }

                await library.DeleteNoteAsync(command.NoteId!, ct);
                return new AppCommandExecution(true, false, "Notița a fost ștearsă.");

            case AppCommandKinds.StartQuiz:
                return new AppCommandExecution(
                    true,
                    false,
                    "Quiz propus.",
                    ChatPrompt: command.Prompt,
                    Scope: new ChatScope(
                        command.LectureId is null ? AiChatModes.All : AiChatModes.Lecture,
                        LectureId: command.LectureId));

            default:
                return new AppCommandExecution(false, false, "Comanda nu este suportată.");
        }
    }

    private static (LectureOption? Lecture, bool Ambiguous, string Message) ResolveLecture(
        string normalized,
        AppCommandContext context,
        LectureOption? current)
    {
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length > 2)
            .Where(t => t is not ("lectie" or "lectia" or "curs" or "cursul" or "deschide" or "ultimul" or "ultima"))
            .ToList();
        var scored = context.Lectures
            .Select(l => new
            {
                Lecture = l,
                Score = tokens.Count(t =>
                    RagText.Normalize(l.Title).Contains(t, StringComparison.Ordinal) ||
                    RagText.Normalize(l.CourseTitle).Contains(t, StringComparison.Ordinal)),
            })
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.Lecture.UpdatedAt)
            .ToList();
        if (scored.Count > 1 && scored[0].Score == scored[1].Score)
        {
            return (null, true, "Mai multe lecții se potrivesc. Spune titlul sau materia mai exact.");
        }

        if (scored.Count > 0)
        {
            return (scored[0].Lecture, false, string.Empty);
        }

        if (current is not null)
        {
            return (current, false, string.Empty);
        }

        var recent = context.Lectures.OrderByDescending(l => l.UpdatedAt).FirstOrDefault();
        return (recent, false, string.Empty);
    }

    private static long? ParseTimestamp(string text)
    {
        var clock = Regex.Match(text, @"(?<m>\d{1,3})\s*:\s*(?<s>\d{1,2})");
        if (clock.Success)
        {
            var minutes = int.Parse(clock.Groups["m"].Value, CultureInfo.InvariantCulture);
            var seconds = int.Parse(clock.Groups["s"].Value, CultureInfo.InvariantCulture);
            if (seconds < 60)
            {
                return (minutes * 60L + seconds) * 1000L;
            }
        }

        var minute = Regex.Match(text, @"(?:minutul|minut|minute)\s*(?<m>\d{1,3})");
        if (minute.Success &&
            int.TryParse(minute.Groups["m"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return value * 60L * 1000L;
        }

        var second = Regex.Match(text, @"(?:secunda|secunde|secund)\s*(?<s>\d{1,3})");
        if (second.Success &&
            int.TryParse(second.Groups["s"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var secondsValue))
        {
            return secondsValue * 1000L;
        }

        return null;
    }

    private static int? ParseChapter(string text)
    {
        var numeric = Regex.Match(text, @"capitol(?:ul)?\s*(?<n>\d{1,2})");
        if (numeric.Success && int.TryParse(numeric.Groups["n"].Value, out var value))
        {
            return value;
        }

        foreach (var (word, number) in RomanianNumbers)
        {
            if (Regex.IsMatch(text, $@"capitol(?:ul)?\s+{Regex.Escape(word)}\b"))
            {
                return number;
            }
        }

        return null;
    }

    private static bool Contains(string text, params string[] words) =>
        words.Any(word => text.Contains(word, StringComparison.Ordinal));

    private static string RemoveLead(string text, params string[] words)
    {
        var result = text;
        foreach (var word in words)
        {
            result = Regex.Replace(result, $@"\b{Regex.Escape(word)}\b", " ", RegexOptions.IgnoreCase);
        }

        return string.Join(' ', result.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();
    }

    private static string FormatTimestamp(long ms)
    {
        var total = Math.Max(0, ms) / 1000;
        return $"{total / 60:00}:{total % 60:00}";
    }

    private static AppCommandParseResult Ok(AppCommand command) =>
        new(true, false, command.Label, command);

    private static AppCommandParseResult Ambiguous(string message) =>
        new(true, true, message, null);
}
