using LectureCompanion.Core.Domain;

namespace LectureCompanion.Data.Entities;

/// <summary>
/// Local semester grouping. Semesters are a Windows-side organisational aid
/// in Phase 4; a course also carries the semester name in its synced payload,
/// so Android and the server see the same label without a new entity type.
/// </summary>
public sealed class SemesterEntity
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public long? StartsOn { get; set; }
    public long? EndsOn { get; set; }
    public long? ArchivedAt { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

public sealed class CourseEntity
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public string? Code { get; set; }
    public string? Professor { get; set; }
    public string? Semester { get; set; }
    /// <summary>Normalized comma-separated tags; payload uses a JSON array.</summary>
    public string? Tags { get; set; }
    public long? ColorArgb { get; set; }
    public long? ArchivedAt { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public long Rev { get; set; }
    public long? SyncedRev { get; set; }
    public long? DeletedAt { get; set; }
}

public sealed class LectureEntity
{
    public required string Id { get; set; }
    public string? CourseId { get; set; }
    public required string Title { get; set; }
    public long RecordedAt { get; set; }
    public long DurationMs { get; set; }
    public LectureState State { get; set; }
    public bool Interrupted { get; set; }
    public long? ArchivedAt { get; set; }
    public string? Tags { get; set; }

    /// <summary>SHA-256 of the audio blob as declared by the server/Android.</summary>
    public string? AudioSha256 { get; set; }
    public long? AudioSizeBytes { get; set; }
    public string? AudioMimeType { get; set; }
    public string? AudioFilename { get; set; }

    /// <summary>Local path after a verified download or a local import.</summary>
    public string? PlaybackPath { get; set; }

    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public long Rev { get; set; }
    public long? SyncedRev { get; set; }
    public long? DeletedAt { get; set; }
}

public sealed class NoteEntity
{
    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public required string Body { get; set; }
    public long? TimestampMs { get; set; }
    /// <summary>Canonical lowercase kind: quick, important, question, unclear, exam, homework.</summary>
    public required string Kind { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public long Rev { get; set; }
    public long? SyncedRev { get; set; }
    public long? DeletedAt { get; set; }
}

public sealed class BookmarkEntity
{
    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public required string Label { get; set; }
    /// <summary>Canonical lowercase type: free_note, important, question, unclear, exam, homework.</summary>
    public required string Type { get; set; }
    public long TimestampMs { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public long Rev { get; set; }
    public long? SyncedRev { get; set; }
    public long? DeletedAt { get; set; }
}

public sealed class RecordingSegmentEntity
{
    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public int Index { get; set; }
    public long StartMs { get; set; }
    public long EndMs { get; set; }
    public long SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    public required string FileName { get; set; }
    public string State { get; set; } = "finalized";
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    public long Rev { get; set; }
    public long? SyncedRev { get; set; }
    public long? DeletedAt { get; set; }
}

/// <summary>
/// Local-only attachment. The Phase 3 server has no attachment entity type, so
/// attachments are deliberately not presented as synchronised.
/// </summary>
public sealed class AttachmentEntity
{
    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public required string Kind { get; set; }
    public required string OriginalFilename { get; set; }
    public required string StoredPath { get; set; }
    public required string MimeType { get; set; }
    public long SizeBytes { get; set; }
    public required string Sha256 { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

public sealed class SyncMetaEntity
{
    public required string Key { get; set; }
    public string Value { get; set; } = string.Empty;
}

public sealed class SyncOutboxEntity
{
    public const string StatePending = "pending";
    public const string StateInFlight = "in_flight";
    public const string StateRejected = "rejected";
    public const string StateConflict = "conflict";

    public required string OpId { get; set; }
    public required string EntityType { get; set; }
    public required string EntityId { get; set; }
    public required string Op { get; set; }
    public long BaseRev { get; set; }
    public long LocalRev { get; set; }
    public string State { get; set; } = StatePending;
    public int Attempts { get; set; }
    public long NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public long CreatedAt { get; set; }
}

public sealed class SyncConflictEntity
{
    public required string EntityType { get; set; }
    public required string EntityId { get; set; }
    public required string LocalPayload { get; set; }
    public string? ServerPayload { get; set; }
    public long ServerRev { get; set; }
    public bool ServerDeleted { get; set; }
    public long CreatedAt { get; set; }
}

public sealed class BlobUploadEntity
{
    public const string StatePending = "pending";
    public const string StateUploading = "uploading";
    public const string StateCompleted = "completed";
    public const string StateFailed = "failed";

    public required string Sha256 { get; set; }
    public required string EntityType { get; set; }
    public required string EntityId { get; set; }
    public required string FilePath { get; set; }
    public required string FileName { get; set; }
    public required string MimeType { get; set; }
    public long SizeBytes { get; set; }
    public string State { get; set; } = StatePending;
    public string? UploadId { get; set; }
    public long Offset { get; set; }
    public int Attempts { get; set; }
    public long NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

/// <summary>Append-only, per-entity sync trace shown in the lecture detail view.</summary>
public sealed class SyncEventEntity
{
    public required string Id { get; set; }
    public required string EntityType { get; set; }
    public required string EntityId { get; set; }
    public string Status { get; set; } = string.Empty;
    public long Rev { get; set; }
    public string? Detail { get; set; }
    public long OccurredAt { get; set; }
}

/// <summary>
/// Local-only ASR transcript for a lecture. The audio file and the raw segment
/// text are never modified by editing; corrections live in TextEdited.
/// </summary>
public sealed class AiTranscriptEntity
{
    public const string StateProcessing = "processing";
    public const string StateCompleted = "completed";
    public const string StateFailed = "failed";

    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public required string JobId { get; set; }
    public string? AudioSha256 { get; set; }
    public string? AudioPath { get; set; }
    public string Language { get; set; } = "auto";
    public string LanguageMode { get; set; } = "auto";
    public required string ModelId { get; set; }
    public string Status { get; set; } = StateProcessing;
    public string? Runtime { get; set; }
    public long? ProcessingMs { get; set; }
    public double? RealTimeFactor { get; set; }
    public int SegmentCount { get; set; }
    public string? Error { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

public sealed class AiTranscriptSegmentEntity
{
    public required string Id { get; set; }
    public required string TranscriptId { get; set; }
    public int SegmentIndex { get; set; }
    public long StartMs { get; set; }
    public long EndMs { get; set; }
    public required string TextRaw { get; set; }
    public string? TextEdited { get; set; }
    public double? Confidence { get; set; }
    public bool Uncertain { get; set; }
    public string? Language { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

public sealed class AiLessonGenerationEntity
{
    public const string StateProcessing = "processing";
    public const string StateCompleted = "completed";
    public const string StateFailed = "failed";

    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public required string TranscriptId { get; set; }
    public required string JobId { get; set; }
    public required string ModelId { get; set; }
    public required string Level { get; set; }
    public required string Style { get; set; }
    public required string PromptVersion { get; set; }
    public string Status { get; set; } = StateProcessing;
    public string? DocumentJson { get; set; }
    public string? Error { get; set; }
    public long? LoadMs { get; set; }
    public long? ProcessingMs { get; set; }
    public long? FirstTokenMs { get; set; }
    public double? TokensPerSecond { get; set; }
    public int Passes { get; set; }
    public int InvalidSourceRefsRemoved { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

/// <summary>History of single-section regenerations; the previous document is kept in the prior rows.</summary>
public sealed class AiLessonSectionVersionEntity
{
    public required string Id { get; set; }
    public required string GenerationId { get; set; }
    public required string SectionKey { get; set; }
    public string? ContentJson { get; set; }
    public long CreatedAt { get; set; }
}

/// <summary>
/// Local-only metadata for a flashcards or quiz generation job. The generated
/// material is stored in the study tables; this row only tracks the job and its
/// provenance so the UI can poll and retry without duplicating content.
/// </summary>
public sealed class AiStudyGenerationEntity
{
    public const string StateProcessing = "processing";
    public const string StateCompleted = "completed";
    public const string StateFailed = "failed";

    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public required string LessonGenerationId { get; set; }
    public required string JobId { get; set; }
    public required string Kind { get; set; }
    public required string ModelId { get; set; }
    public string Status { get; set; } = StateProcessing;
    public string? Error { get; set; }
    public string? Focus { get; set; }
    public string? Difficulty { get; set; }
    public int RequestedCount { get; set; }
    public int ProducedCount { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

/// <summary>
/// A grounded study card. SourceSegmentIdsJson is a JSON array of transcript
/// segment ids; an empty array is persisted explicitly and rendered as
/// "De verificat", never as a course assertion.
/// </summary>
public sealed class StudyFlashcardEntity
{
    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public string? LessonGenerationId { get; set; }
    public string? StudyGenerationId { get; set; }
    public required string Question { get; set; }
    public required string Answer { get; set; }
    public required string Category { get; set; }
    public int Difficulty { get; set; } = 3;
    public string SourceSegmentIdsJson { get; set; } = "[]";
    /// <summary>course, ai or verify.</summary>
    public string Origin { get; set; } = "course";
    public bool IsDifficult { get; set; }
    public bool IsArchived { get; set; }
    public int RepetitionCount { get; set; }
    public int LapseCount { get; set; }
    public int ReviewCount { get; set; }
    public int CorrectCount { get; set; }
    public double IntervalDays { get; set; }
    public double EaseFactor { get; set; } = 2.5;
    public long DueAt { get; set; }
    public long? LastReviewedAt { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

public sealed class StudyFlashcardReviewEntity
{
    public required string Id { get; set; }
    public required string FlashcardId { get; set; }
    /// <summary>again, hard, good or easy.</summary>
    public required string Rating { get; set; }
    public bool WasCorrect { get; set; }
    public long ReviewedAt { get; set; }
    public double PreviousIntervalDays { get; set; }
    public double NewIntervalDays { get; set; }
    public double EaseFactor { get; set; }
    public long DueAt { get; set; }
}

public sealed class StudyQuizEntity
{
    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public string? LessonGenerationId { get; set; }
    public string? StudyGenerationId { get; set; }
    public required string Title { get; set; }
    public required string Category { get; set; }
    /// <summary>ai, manual or fallback.</summary>
    public string Source { get; set; } = "ai";
    public int QuestionCount { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

/// <summary>
/// One grounded question. MCQ and true/false answers are exact; free-text
/// answers are matched locally against CorrectAnswer/AcceptedAnswers plus
/// content-word overlap (see AnswerMatcher), so a correct paraphrase is not
/// penalised just because it is worded differently.
/// </summary>
public sealed class StudyQuizQuestionEntity
{
    public required string Id { get; set; }
    public required string QuizId { get; set; }
    public int SortOrder { get; set; }
    /// <summary>multiple_choice, true_false or free_text.</summary>
    public required string Kind { get; set; }
    public required string Prompt { get; set; }
    public string? OptionsJson { get; set; }
    public required string CorrectAnswer { get; set; }
    public string? AcceptedAnswersJson { get; set; }
    public string? Explanation { get; set; }
    public string SourceSegmentIdsJson { get; set; } = "[]";
    public int Difficulty { get; set; } = 3;
    public double Points { get; set; } = 1;
    public string Origin { get; set; } = "course";
}

public sealed class StudyQuizAttemptEntity
{
    public required string Id { get; set; }
    public required string QuizId { get; set; }
    public required string LectureId { get; set; }
    public long StartedAt { get; set; }
    public long? CompletedAt { get; set; }
    public double Score { get; set; }
    public double MaxScore { get; set; }
    public int CorrectCount { get; set; }
    public int QuestionCount { get; set; }
    public long CreatedAt { get; set; }
}

public sealed class StudyQuizAnswerEntity
{
    public required string Id { get; set; }
    public required string AttemptId { get; set; }
    public required string QuestionId { get; set; }
    public string AnswerText { get; set; } = string.Empty;
    public bool IsCorrect { get; set; }
    public double AwardedPoints { get; set; }
    public string? Feedback { get; set; }
    public long CreatedAt { get; set; }
}

/// <summary>
/// One indexed source document (a whole transcript, a lesson generation, a note,
/// an attachment or a study material). The id is deterministic per source so a
/// rebuild updates instead of duplicating.
/// </summary>
public sealed class RagDocumentEntity
{
    public required string Id { get; set; }
    /// <summary>transcript, lesson, note, attachment, study or explanation.</summary>
    public required string SourceType { get; set; }
    public required string SourceId { get; set; }
    public string? LectureId { get; set; }
    public string? CourseId { get; set; }
    public required string Title { get; set; }
    public string? ContentHash { get; set; }
    public string? MetadataJson { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

/// <summary>
/// A ranked fragment. The text is the unit of full-text and vector retrieval.
/// Embedding is a little-endian float32 vector produced locally by
/// HashedTextEmbedder (see docs/RAG_AND_SEARCH.md); it never leaves the device.
/// </summary>
public sealed class RagChunkEntity
{
    public required string Id { get; set; }
    public required string DocumentId { get; set; }
    public int ChunkIndex { get; set; }
    public string? Section { get; set; }
    public long? StartMs { get; set; }
    public long? EndMs { get; set; }
    public int? Page { get; set; }
    public required string Text { get; set; }
    /// <summary>course, ai, general or verify.</summary>
    public string Origin { get; set; } = "course";
    public string? SourceSegmentIdsJson { get; set; }
    public byte[]? Embedding { get; set; }
    public int EmbeddingDim { get; set; }
    public byte[]? SemanticEmbedding { get; set; }
    public string? SemanticModelId { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

/// <summary>
/// A local chat thread. Conversations never leave the device and can be archived
/// or deleted without touching the indexed course material.
/// </summary>
public sealed class ChatConversationEntity
{
    public required string Id { get; set; }
    public string Title { get; set; } = "Conversație nouă";
    public bool IsArchived { get; set; }
    /// <summary>Optional persisted default scope: lecture, course or all.</summary>
    public string? ScopeJson { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

/// <summary>
/// One message in a conversation. Assistant messages keep the citation and
/// provenance segments as JSON so the answer can be re-rendered exactly.
/// </summary>
public sealed class ChatMessageEntity
{
    public required string Id { get; set; }
    public required string ConversationId { get; set; }
    /// <summary>user or assistant.</summary>
    public required string Role { get; set; }
    public required string Content { get; set; }
    public string? CitationsJson { get; set; }
    public string? SegmentsJson { get; set; }
    public string Mode { get; set; } = "all";
    public bool InsufficientEvidence { get; set; }
    public bool IsVoice { get; set; }
    public long CreatedAt { get; set; }

    public ChatConversationEntity? Conversation { get; set; }
}

/// <summary>Append-only history of PDF exports. The PDF file is left exactly where the user saved it.</summary>
public sealed class PdfExportEntity
{
    public required string Id { get; set; }
    public required string LectureId { get; set; }
    public string? LessonGenerationId { get; set; }
    public required string Template { get; set; }
    public required string FileName { get; set; }
    public required string FilePath { get; set; }
    public long SizeBytes { get; set; }
    public required string Sha256 { get; set; }
    public int PageCount { get; set; }
    public string? OptionsJson { get; set; }
    public long CreatedAt { get; set; }
}
