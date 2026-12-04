namespace LectureCompanion.Services;

public sealed record SemesterInfo(
    string Id,
    string Name,
    long? StartsOn,
    long? EndsOn,
    bool Archived,
    int CourseCount);

public sealed record CourseInfo(
    string Id,
    string Title,
    string? Code,
    string? Professor,
    string? Semester,
    string Tags,
    long? ColorArgb,
    bool Archived,
    int LectureCount,
    int NoteCount);

public sealed record LectureQuery(
    string? Search = null,
    string? CourseId = null,
    bool IncludeArchived = false,
    bool OnlyWithAudio = false,
    bool OnlyPendingAudio = false,
    string Sort = "recent");

public sealed record LectureListItem(
    string Id,
    string Title,
    string? CourseId,
    string? CourseName,
    long RecordedAt,
    long DurationMs,
    string State,
    string Tags,
    bool Archived,
    bool HasLocalAudio,
    bool PendingAudioDownload,
    bool IsDuplicate,
    int NoteCount,
    int BookmarkCount,
    string SyncLabel,
    string SyncDetail,
    long Rev,
    long? SyncedRev);

public sealed record NoteInfo(
    string Id,
    string LectureId,
    string Body,
    long? TimestampMs,
    string Kind,
    long CreatedAt,
    long UpdatedAt,
    bool Pending);

public sealed record BookmarkInfo(
    string Id,
    string LectureId,
    string Label,
    string Type,
    long TimestampMs,
    long CreatedAt,
    bool Pending);

public sealed record AttachmentInfo(
    string Id,
    string LectureId,
    string Kind,
    string OriginalFilename,
    string StoredPath,
    string MimeType,
    long SizeBytes,
    string Sha256,
    long CreatedAt);

public sealed record SyncEventInfo(
    string Id,
    string EntityType,
    string EntityId,
    string Status,
    long Rev,
    string? Detail,
    long OccurredAt);

public sealed record LectureDetailInfo(
    LectureListItem Lecture,
    CourseInfo? Course,
    string? AudioPath,
    IReadOnlyList<NoteInfo> Notes,
    IReadOnlyList<BookmarkInfo> Bookmarks,
    IReadOnlyList<AttachmentInfo> Attachments,
    IReadOnlyList<SyncEventInfo> SyncEvents);

public sealed record SearchHit(
    string EntityType,
    string EntityId,
    string Title,
    string Subtitle,
    string Snippet,
    string? LectureId);

public sealed record StorageInfo(long FreeBytes, long UsedBytes, string MediaRoot);

public sealed record DuplicateGroup(string Key, IReadOnlyList<LectureListItem> Lectures);

public sealed record DashboardInfo(
    int ActiveCourses,
    int Lectures,
    int ArchivedLectures,
    int Notes,
    int PendingUploads,
    int PendingDownloads,
    int Conflicts,
    int NewRecordingsLast7Days,
    int DuplicateGroups,
    string? LastSyncStatus,
    long? LastSyncAt,
    IReadOnlyList<LectureListItem> RecentLectures,
    IReadOnlyList<CourseInfo> ActiveCoursesList,
    StorageInfo Storage)
{
    /// <summary>The dashboard links to the AI page; model installation state lives in the engine.</summary>
    public bool AiConfigured => false;
}
