using System.Text.Json;
using System.Text.Json.Serialization;

namespace LectureCompanion.Core.Domain;

/// <summary>
/// Versioned contracts between the Windows UI and the local AI engine.
/// They contain no prompts or course content beyond the explicit job payload.
/// </summary>
public static class AiContract
{
    public const int Version = 1;
    public const string HeaderName = "X-Engine-Key";
    public const int DefaultPort = 8765;
    public const int MaxAsrVocabularyLength = 400;
    public const string DefaultBaseUrl = "http://127.0.0.1:8765";
}

public static class AiJobKinds
{
    public const string Transcribe = "transcribe";
    public const string Lesson = "lesson";
    public const string StudyGuide = "study_guide_v2";
    public const string Study = "study";
    public const string ModelInstall = "model_install";
}

public static class AiJobStates
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Paused = "paused";
    public const string Failed = "failed";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";

    public static bool IsTerminal(string state) =>
        state is Completed or Failed or Cancelled;
}

public static class AiModelRoles
{
    public const string Asr = "asr";
    public const string Llm = "llm";
    public const string Embedding = "embedding";
    public const string Tts = "tts";
}

public enum AiComputeMode { Automatic, Cpu, Gpu, Hybrid }

public sealed record AiExecutionOptions(AiComputeMode Mode, int GpuLayers = 12);
public sealed record AiModelImportRequest(string Path, string Role, string? DisplayName = null);
public sealed record AiEmbeddingRequest(string ModelId, IReadOnlyList<string> Texts, AiExecutionOptions? Execution = null);
public sealed record AiEmbeddingResult(IReadOnlyList<float[]> Vectors);

public sealed record AiModelFile(
    string Name,
    long SizeBytes,
    string Sha256);

public sealed record AiProfileInfo(
    string Name,
    string Label,
    string AsrModelId,
    string LlmModelId,
    long EstimatedVramBytes,
    long EstimatedRamBytes,
    string Notes,
    bool Recommended);

public sealed record AiHardwareInfo(
    string CpuName,
    int PhysicalCores,
    int LogicalProcessors,
    long TotalRamBytes,
    long AvailableRamBytes,
    string? GpuName,
    string? GpuDriver,
    long? VramTotalBytes,
    long? VramFreeBytes,
    bool CudaRuntimePresent,
    string OsVersion,
    string EngineVersion,
    long DetectedAt,
    IReadOnlyList<AiProfileInfo> Profiles);

public sealed record AiModelInfo(
    string Id,
    string Role,
    string DisplayName,
    string Description,
    string License,
    string LicenseUrl,
    string SourceUrl,
    string Repository,
    string Language,
    string Quantization,
    long TotalSizeBytes,
    IReadOnlyList<AiModelFile> Files,
    string PrimaryFile,
    int MinRamMb,
    int MinVramMb,
    string Profile,
    string Status,
    double? DownloadProgress,
    string? Error,
    string? InstalledPath,
    long? InstalledAt,
    bool Installed);

public sealed record AiModelInstallRequest(string ModelId, bool Confirm);

public sealed record AiJobInfo(
    string Id,
    string Kind,
    string State,
    double Progress,
    string Stage,
    string? ModelId,
    string? LectureId,
    string? OutputRef,
    int Attempts,
    string? Error,
    long CreatedAt,
    long UpdatedAt,
    long? StartedAt,
    long? FinishedAt,
    bool CanPause,
    bool CanResume,
    bool CanCancel,
    bool CanRetry);

public sealed record AiJobCreated(string JobId);

public sealed record AiTranscribeRequest(
    string AudioPath,
    string? AudioSha256,
    long AudioDurationMs,
    string ModelId,
    string LanguageMode,
    string? Language,
    string LectureId,
    string? LectureTitle,
    AiExecutionOptions? Execution = null,
    string? Vocabulary = null,
    bool HighAccuracy = false,
    bool ReduceRoomReverb = false);

public sealed record AiTranscriptSegment(
    string Id,
    int Index,
    long StartMs,
    long EndMs,
    string Text,
    float? Confidence,
    bool Uncertain,
    string? Language);

public sealed record AiTranscriptChunk(
    int Index,
    long StartMs,
    long EndMs,
    string State,
    long ProcessingMs,
    string? Note);

public sealed record AiTranscriptionResult(
    string Language,
    string LanguageMode,
    string ModelId,
    string AudioSha256,
    long AudioDurationMs,
    IReadOnlyList<AiTranscriptSegment> Segments,
    IReadOnlyList<AiTranscriptChunk> Chunks,
    long LoadMs,
    long ProcessingMs,
    double RealTimeFactor,
    string Runtime,
    long? PeakRamBytes,
    long? PeakVramBytes,
    string? Note);

public sealed record AiLessonTranscriptSegment(
    string Id,
    long StartMs,
    long EndMs,
    string Text,
    float? Confidence,
    bool Uncertain);

public sealed record AiLessonRequest(
    string ModelId,
    string LectureId,
    string LectureTitle,
    string? CourseName,
    string Language,
    string Level,
    string Style,
    IReadOnlyList<AiLessonTranscriptSegment> Segments,
    string? RegenerateSection = null,
    AiExecutionOptions? Execution = null);

public sealed record AiSourcedText(
    string Text,
    IReadOnlyList<string> SourceSegmentIds,
    string Origin);

public sealed record AiLessonChapter(
    string Title,
    long StartMs,
    long EndMs,
    string ContentMd,
    IReadOnlyList<string> SourceSegmentIds);

public sealed record AiDefinition(
    string Term,
    string Definition,
    IReadOnlyList<string> SourceSegmentIds);

public sealed record AiFormula(
    string Expression,
    IReadOnlyList<string> Variables,
    IReadOnlyList<string> SourceSegmentIds);

public sealed record AiGlossaryEntry(string Term, string Definition);

public sealed record AiUncertainItem(string Text, string Reason);

public sealed record AiLessonDocument(
    string Title,
    IReadOnlyList<string> ExecutiveSummary,
    IReadOnlyList<string> LearningObjectives,
    IReadOnlyList<AiLessonChapter> Chapters,
    IReadOnlyList<AiSourcedText> KeyPoints,
    IReadOnlyList<AiDefinition> Definitions,
    IReadOnlyList<AiFormula> Formulas,
    IReadOnlyList<AiSourcedText> Examples,
    IReadOnlyList<AiSourcedText> AiExamples,
    IReadOnlyList<string> OpenQuestions,
    IReadOnlyList<string> Conclusions,
    IReadOnlyList<string> ExamNotes,
    IReadOnlyList<AiGlossaryEntry> Glossary,
    IReadOnlyList<AiUncertainItem> Uncertain)
{
    public static AiLessonDocument Empty(string title) => new(
        title,
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<AiLessonChapter>(),
        Array.Empty<AiSourcedText>(),
        Array.Empty<AiDefinition>(),
        Array.Empty<AiFormula>(),
        Array.Empty<AiSourcedText>(),
        Array.Empty<AiSourcedText>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<string>(),
        Array.Empty<AiGlossaryEntry>(),
        Array.Empty<AiUncertainItem>());
}

public sealed record AiLessonResult(
    string ModelId,
    string PromptVersion,
    string Level,
    string Style,
    string Runtime,
    long LoadMs,
    long ProcessingMs,
    long GenerationMs,
    long? FirstTokenMs,
    int OutputTokensApprox,
    double TokensPerSecond,
    long? PeakRamBytes,
    long? PeakVramBytes,
    int Passes,
    int InvalidSourceRefsRemoved,
    AiLessonDocument Document,
    IReadOnlyList<string> Warnings,
    string? SectionKey = null,
    string? SectionJson = null);

public static class AiStudyKinds
{
    public const string Flashcards = "flashcards";
    public const string Quiz = "quiz";
}

public static class AiStudyOrigins
{
    public const string Course = "course";
    public const string Ai = "ai";
    public const string Verify = "verify";
}

/// <summary>
/// Study material generation is grounded in the saved lesson document plus the
/// transcript. The engine never receives audio for this step and never invents
/// a segment reference: unknown references are removed before persistence.
/// </summary>
public sealed record AiStudyRequest(
    string ModelId,
    string LectureId,
    string LectureTitle,
    string? CourseName,
    string Language,
    string Kind,
    int Count,
    string? Focus,
    string? Difficulty,
    IReadOnlyList<AiLessonTranscriptSegment> Segments,
    AiLessonDocument Lesson,
    AiExecutionOptions? Execution = null);

public sealed record AiStudyFlashcard(
    string Question,
    string Answer,
    string Category,
    int Difficulty,
    IReadOnlyList<string> SourceSegmentIds,
    string Origin);

public sealed record AiStudyQuizQuestion(
    string Kind,
    string Prompt,
    IReadOnlyList<string> Options,
    string CorrectAnswer,
    IReadOnlyList<string> AcceptedAnswers,
    string Explanation,
    IReadOnlyList<string> SourceSegmentIds,
    int Difficulty,
    string Origin);

public sealed record AiStudyResult(
    string ModelId,
    string Kind,
    string PromptVersion,
    string Runtime,
    long LoadMs,
    long ProcessingMs,
    long GenerationMs,
    int OutputTokensApprox,
    double TokensPerSecond,
    long? PeakRamBytes,
    long? PeakVramBytes,
    IReadOnlyList<AiStudyFlashcard> Flashcards,
    IReadOnlyList<AiStudyQuizQuestion> Questions,
    IReadOnlyList<string> Warnings);

public static class AiTranscriptJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
