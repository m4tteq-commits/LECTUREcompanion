namespace LectureCompanion.Core.Domain;

public enum LectureState
{
    Draft = 0,
    Recording = 1,
    Recorded = 2,
    Transcribed = 3,
    Ready = 4,
    Archived = 5,
}

public sealed record Course(
    string Id,
    string Title,
    string? Code,
    long? ColorArgb,
    long CreatedAt,
    long UpdatedAt,
    long Rev = 1,
    long? DeletedAt = null);

public sealed record Lecture(
    string Id,
    string? CourseId,
    string Title,
    long RecordedAt,
    long DurationMs,
    LectureState State,
    long CreatedAt,
    long UpdatedAt,
    long Rev = 1,
    long? DeletedAt = null);

public sealed record Note(
    string Id,
    string LectureId,
    string Body,
    long? TimestampMs,
    long CreatedAt,
    long UpdatedAt,
    long Rev = 1,
    long? DeletedAt = null);

public sealed record Bookmark(
    string Id,
    string LectureId,
    string Label,
    long TimestampMs,
    long CreatedAt,
    long UpdatedAt,
    long Rev = 1,
    long? DeletedAt = null);

public sealed record RecordingSegment(
    string Id,
    string LectureId,
    int Index,
    long StartMs,
    long EndMs,
    long SizeBytes,
    string? Sha256,
    string FileName,
    long CreatedAt);
