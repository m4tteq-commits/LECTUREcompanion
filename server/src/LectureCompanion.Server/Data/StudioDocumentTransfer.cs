namespace LectureCompanion.Server.Data;

public sealed class StudioDocumentShare
{
    public Guid Id { get; set; }
    public string OwnerId { get; set; } = "";
    public string RecipientId { get; set; } = "";
    public string CourseId { get; set; } = "";
    public string LectureId { get; set; } = "";
}

public sealed class StudioDocumentTransfer
{
    public Guid DocumentId { get; set; }
    public Guid Id { get; set; }
    public string AuthorId { get; set; } = "";
    public int Length { get; set; }
    public string Sha256 { get; set; } = "";
    public byte[] Bytes { get; set; } = [];
    public int Offset { get; set; }
    public long ExpiresAt { get; set; }
    public bool Completed { get; set; }
}
