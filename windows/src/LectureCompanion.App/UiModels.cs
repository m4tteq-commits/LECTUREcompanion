using LectureCompanion.Services;

namespace LectureCompanion.App;

public sealed record LectureCard(
    string Id,
    string Title,
    string CourseName,
    long RecordedAt,
    long DurationMs,
    bool HasAudio,
    bool PendingAudio,
    bool Archived,
    bool IsDuplicate,
    string SyncLabel,
    string? SyncDetail,
    int NoteCount,
    int BookmarkCount,
    string Tags)
{
    public string DateText => AppFormats.Date(RecordedAt);
    public string DurationText => AppFormats.Duration(DurationMs);
    public string TagsText => string.IsNullOrWhiteSpace(Tags) ? string.Empty : Tags;
    public bool HasTags => !string.IsNullOrWhiteSpace(Tags);
    public string AudioBadge => HasAudio ? "Audio local" : PendingAudio ? "Audio în așteptare" : "Fără audio";
    public string NoteSummary =>
        $"{NoteCount} {(NoteCount == 1 ? "notiță" : "notițe")} · " +
        $"{BookmarkCount} {(BookmarkCount == 1 ? "marcaj" : "marcaje")}";
    public bool IsPending => PendingAudio || SyncLabel == "Local" || SyncLabel == "Modificat local";

    public static LectureCard From(LectureListItem item, string? fallbackCourse = null) =>
        new(
            item.Id,
            item.Title,
            item.CourseName ?? fallbackCourse ?? "Fără materie",
            item.RecordedAt,
            item.DurationMs,
            item.HasLocalAudio,
            item.PendingAudioDownload,
            item.Archived,
            item.IsDuplicate,
            item.SyncLabel,
            item.SyncDetail,
            item.NoteCount,
            item.BookmarkCount,
            item.Tags);
}

public sealed record CourseOption(string? Id, string Title);

/// <summary>Navigation target for a citation: open the lecture and seek to the cited moment.</summary>
public sealed record LectureNavigation(string LectureId, long? PositionMs);

public sealed record SemesterRow(
    string Id,
    string Name,
    long? StartsOn,
    long? EndsOn,
    bool Archived,
    int CourseCount)
{
    public string PeriodText => StartsOn is null && EndsOn is null
        ? "Fără perioadă"
        : $"{AppFormats.DateShort(StartsOn ?? 0)} – {AppFormats.DateShort(EndsOn ?? 0)}";
}

public sealed record CourseRow(
    string Id,
    string Title,
    string? Code,
    string? Professor,
    string? Semester,
    string Tags,
    bool Archived,
    int LectureCount,
    int NoteCount)
{
    public string Subtitle => string.Join(
        " · ",
        new[] { Professor, Code, Semester }
            .Where(v => !string.IsNullOrWhiteSpace(v)));
    public string Counts =>
        $"{LectureCount} {(LectureCount == 1 ? "lecție" : "lecții")} · " +
        $"{NoteCount} {(NoteCount == 1 ? "notiță" : "notițe")}";
}

public sealed record NoteRow(
    string Id,
    string Body,
    long? TimestampMs,
    string Kind,
    bool Pending)
{
    public string TimestampText => TimestampMs is { } value ? AppFormats.Time(value) : "fără timp";
    public string KindText => AppFormats.NoteKind(Kind);
    public string SyncText => Pending ? "Local" : "Sincronizat";
}

public sealed record BookmarkRow(
    string Id,
    string Label,
    long TimestampMs,
    string Type,
    bool Pending)
{
    public string TimestampText => AppFormats.Time(TimestampMs);
    public string TypeText => AppFormats.BookmarkType(Type);
    public string SyncText => Pending ? "Local" : "Sincronizat";
}

public sealed record AttachmentRow(
    string Id,
    string OriginalFilename,
    string StoredPath,
    string MimeType,
    long SizeBytes,
    string Sha256,
    string Kind)
{
    public string SizeText => AppFormats.Bytes(SizeBytes);
    public string KindText => AppFormats.AttachmentKind(Kind);
    public string HashText => Sha256[..Math.Min(12, Sha256.Length)] + "…";
}

public sealed record SyncEventRow(string Status, string Detail, string DateText)
{
    public static SyncEventRow From(SyncEventInfo info) =>
        new(
            info.Status switch
            {
                "pushed" => "Trimis",
                "pulled" => "Primit",
                "audio_downloaded" => "Audio descărcat",
                "conflict" => "Conflict",
                "conflict_keep_local" => "Conflict: păstrat local",
                "conflict_use_server" => "Conflict: folosit serverul",
                "deleted" => "Șters",
                "rejected" => "Respins",
                "duplicate" => "Duplicat",
                _ => info.Status,
            },
            info.Detail ?? $"rev {info.Rev}",
            AppFormats.Date(info.OccurredAt));
}

public sealed record ConflictRow(
    string EntityType,
    string EntityId,
    string Title,
    string LocalPayload,
    string? ServerPayload,
    long ServerRev,
    bool ServerDeleted,
    string CreatedText)
{
    public string LocalPreview => Preview(LocalPayload);
    public string ServerPreview => ServerPayload is null
        ? "Serverul a șters această entitate."
        : Preview(ServerPayload);

    private static string Preview(string payload) =>
        payload.Length <= 800 ? payload : payload[..800] + "…";

    public static ConflictRow From(ConflictInfo info) =>
        new(
            info.EntityType,
            info.EntityId,
            info.Title,
            info.LocalPayload,
            info.ServerPayload,
            info.ServerRev,
            info.ServerDeleted,
            AppFormats.Date(info.CreatedAt));
}

public sealed record SyncEventDisplay(string Status, string Detail, string DateText, string EntityType);

public sealed record TranscriptSegmentRow(
    string Id,
    int Index,
    long StartMs,
    long EndMs,
    string Text,
    string RawText,
    double? Confidence,
    bool Uncertain)
{
    public string TimestampText => AppFormats.Time(StartMs);
    public string RawTextDisplay => $"ASR: {RawText}";
    public bool HasEdited => !string.Equals(Text, RawText, StringComparison.Ordinal);
    public string ConfidenceText => Confidence is { } value ? $"încredere {value:P0}" : string.Empty;
    public string RangeText => $"{AppFormats.Time(StartMs)}–{AppFormats.Time(EndMs)}";
}

public sealed record AiModelOption(string Id, string Label, string Role);

public sealed record LessonChapterRow(
    int Index,
    string Title,
    long StartMs,
    long EndMs,
    string Content,
    IReadOnlyList<long> SourceTimestamps,
    bool HasSource)
{
    public string RangeText => StartMs > 0 || EndMs > 0
        ? $"{AppFormats.Time(StartMs)}–{AppFormats.Time(EndMs)}"
        : "fără timestamp";
    public string SourceText => HasSource
        ? $"{SourceTimestamps.Count} surse în transcriere"
        : "fără sursă identificată";
}

public sealed record LessonPointRow(
    string Text,
    IReadOnlyList<long> SourceTimestamps,
    bool IsAiExplanation)
{
    public bool HasSource => SourceTimestamps.Count > 0;
    public string Badge => HasSource ? "Din curs" : IsAiExplanation ? "Explicație AI" : "De verificat";
}

