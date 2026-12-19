namespace LectureCompanion.Server.Data;

public sealed class StudioDocumentVersion
{
    public Guid JobId { get; set; }
    public Guid VersionId { get; set; }
    public Guid? ParentId { get; set; }
    public int Revision { get; set; }
    public bool Conflict { get; set; }
    public string AuthorId { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string Payload { get; set; } = "";
    public byte[]? Pdf { get; set; }
    public string? PdfSha256 { get; set; }
}
