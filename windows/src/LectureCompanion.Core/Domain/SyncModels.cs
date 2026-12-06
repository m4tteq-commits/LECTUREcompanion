namespace LectureCompanion.Core.Domain;

public sealed record SyncStatusDto(
    int ProtocolVersion,
    long LatestChangeSeq,
    long MaxChunkBytes,
    int MaxPushOps,
    long MaxBlobBytes,
    long BlobFreeBytes,
    long BlobUsedBytes);

public sealed record PushOperation(
    string OpId,
    string EntityType,
    string EntityId,
    string Op,
    long BaseRev,
    string? PayloadJson);

public sealed record PushResult(
    string OpId,
    string Status,
    long? Rev,
    long? ChangeSeq,
    string? CurrentJson,
    string? Detail,
    bool CurrentDeleted);

public sealed record PushResponse(
    string? ServerTime,
    IReadOnlyList<PushResult> Results);

public sealed record ChangeItem(
    long ChangeSeq,
    string EntityType,
    string EntityId,
    string Op,
    long Rev,
    bool Deleted,
    string? PayloadJson);

public sealed record ChangesPage(
    long NextSince,
    bool HasMore,
    IReadOnlyList<ChangeItem> Changes);

public sealed record UploadSessionDto(
    string UploadId,
    long Offset,
    long ChunkSize,
    string? ExpiresAt);

public sealed record BlobCompleteDto(
    string BlobId,
    bool Verified,
    long SizeBytes);

public sealed record DownloadResult(
    long BytesWritten,
    long TotalBytes,
    bool Resumed);

public sealed record RedeemResult(
    string PairingId,
    string PairingSecret,
    string Status,
    string? ExpiresAt);

public sealed record TokenResult(
    string? Status,
    string? DeviceId,
    string? Token,
    IReadOnlyList<string> Scopes,
    string? ServerTime);

public static class SyncEntityTypes
{
    public const string Course = "course";
    public const string Lecture = "lecture";
    public const string Note = "note";
    public const string Bookmark = "bookmark";
    public const string RecordingSegment = "recording_segment";
    public const string StudyMaterial = "study_material";

    public static readonly string[] All =
    {
        Course,
        Lecture,
        Note,
        Bookmark,
        RecordingSegment,
        StudyMaterial,
    };

    public static int Priority(string? type) => type switch
    {
        Course => 0,
        Lecture => 1,
        Note or Bookmark => 2,
        RecordingSegment or StudyMaterial => 3,
        _ => 99,
    };
}

public static class SyncStates
{
    public const string Idle = "idle";
    public const string PendingApproval = "pending_approval";
    public const string Running = "running";
    public const string Success = "success";
    public const string Offline = "offline";
    public const string Error = "error";
    public const string Disabled = "disabled";
    public const string NotConfigured = "not_configured";
    public const string NotPaired = "not_paired";
}
