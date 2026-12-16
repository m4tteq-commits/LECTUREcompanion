using LectureCompanion.Data.Entities;

namespace LectureCompanion.Services;

public static class PdfTemplates
{
    public const string LectureNotes = "lecture_notes";
    public const string StudyGuide = "study_guide";
    public const string StudyGuideV2 = "study_guide_v2";
    public const string ExamSheet = "exam_sheet";

    public static bool IsValid(string? template) =>
        template is LectureNotes or StudyGuide or ExamSheet;

    public static string Normalize(string? template) =>
        IsValid(template) ? template! : LectureNotes;

    public static string Label(string template) => template switch
    {
        StudyGuide or StudyGuideV2 => "Material de învățare",
        ExamSheet => "Fișă de examen",
        _ => "Notițe de curs",
    };

    public static string Description(string template) => template switch
    {
        StudyGuide => "Explicații detaliate, definiții, exemple și recapitulare.",
        ExamSheet => "Formule, concepte-cheie, întrebări și recapitulare rapidă.",
        _ => "Compact, ușor de adnotat și imprimat.",
    };
}

public static class PdfSections
{
    public const string Summary = "summary";
    public const string Objectives = "objectives";
    public const string Chapters = "chapters";
    public const string KeyPoints = "keyPoints";
    public const string Definitions = "definitions";
    public const string Formulas = "formulas";
    public const string Units = "units";
    public const string Examples = "examples";
    public const string AiExamples = "aiExamples";
    public const string Conclusions = "conclusions";
    public const string Review = "review";
    public const string Glossary = "glossary";
    public const string Uncertain = "uncertain";
    public const string Transcript = "transcript";
    public const string Flashcards = "flashcards";
    public const string Quiz = "quiz";

    public static IReadOnlyList<string> Defaults(string template) => template switch
    {
        PdfTemplates.ExamSheet =>
        [
            KeyPoints, Definitions, Formulas, Units, Examples, Review, Conclusions, Uncertain,
        ],
        PdfTemplates.StudyGuide =>
        [
            Summary, Objectives, Chapters, KeyPoints, Definitions, Formulas, Units,
            Examples, AiExamples, Glossary, Conclusions, Review, Uncertain,
        ],
        _ =>
        [
            Summary, Objectives, Chapters, KeyPoints, Definitions, Formulas, Units,
            Examples, Conclusions, Uncertain,
        ],
    };

    public static string Label(string section) => section switch
    {
        Summary => "Rezumat",
        Objectives => "Obiective de învățare",
        Chapters => "Capitole",
        KeyPoints => "Concepte importante",
        Definitions => "Definiții",
        Formulas => "Formule",
        Units => "Unități de măsură",
        Examples => "Exemple din curs",
        AiExamples => "Explicații și exemple AI",
        Conclusions => "Concluzii",
        Review => "Recapitulare",
        Glossary => "Glosar",
        Uncertain => "Pasaje de verificat",
        Transcript => "Transcriere integrală",
        Flashcards => "Flashcards",
        Quiz => "Quiz de verificare",
        _ => section,
    };
}

public sealed record PdfExportOptions(
    string Template = PdfTemplates.LectureNotes,
    string? CoverTitle = null,
    string? CoverSubtitle = null,
    string? AccentColor = null,
    bool IncludeTranscript = false,
    bool IncludeFlashcards = false,
    bool IncludeQuiz = false,
    IReadOnlyList<string>? Sections = null,
    string? FooterNote = null)
{
    public static PdfExportOptions ForTemplate(string template) => new(Template: template);

    public IReadOnlyList<string> EffectiveSections()
    {
        var selected = Sections is { Count: > 0 }
            ? Sections
            : PdfSections.Defaults(PdfTemplates.Normalize(Template));
        var result = selected
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (IncludeTranscript && !result.Contains(PdfSections.Transcript))
        {
            result.Add(PdfSections.Transcript);
        }

        if (IncludeFlashcards && !result.Contains(PdfSections.Flashcards))
        {
            result.Add(PdfSections.Flashcards);
        }

        if (IncludeQuiz && !result.Contains(PdfSections.Quiz))
        {
            result.Add(PdfSections.Quiz);
        }

        return result;
    }
}

public sealed record StudyGuidePdfOptions(string? CoverSubtitle = null, string? AccentColor = null,
    string? FooterNote = null, bool ConfirmOverwrite = false);

public sealed record PdfExportResult(
    string FilePath,
    string FileName,
    long SizeBytes,
    string Sha256,
    int PageCount,
    bool Verified,
    IReadOnlyList<string> Warnings);

public interface IPdfExportService
{
    Task<PdfExportResult> ExportAsync(
        string lectureId,
        PdfExportOptions options,
        string outputPath,
        CancellationToken ct = default);
    Task<PdfExportResult> ExportStudyGuideAsync(string lectureId, string jobId, StudyGuidePdfOptions options,
        string outputPath, CancellationToken ct = default);
    Task<PdfExportResult> ExportEditedStudyGuideAsync(StudioDocument document, StudyGuidePdfOptions options,
        string outputPath, bool preview = false, CancellationToken ct = default);
    Task<IReadOnlyList<PdfExportEntity>> GetHistoryAsync(
        string lectureId,
        CancellationToken ct = default);
    string SuggestFileName(string lectureTitle, string template);
}
