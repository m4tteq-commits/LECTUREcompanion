namespace LectureCompanion.Data.Entities;

public sealed class StudyMaterialSyncEntity
{
    public required string Id { get; set; }
    public string? LectureId { get; set; }
    public string? Kind { get; set; }
    public string? Title { get; set; }
    public long CreatedAt { get; set; }
    public string? Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public long Rev { get; set; }
    public long? SyncedRev { get; set; }
    public bool Deleted { get; set; }

    // The fingerprint of the last observed local source, including when a
    // conflict was resolved by accepting the server revision.
    public string? LocalSourceSha256 { get; set; }
}
