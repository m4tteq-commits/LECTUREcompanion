namespace LectureCompanion.Server.Infrastructure;

/// <summary>
/// Owns the on-disk layout. The client never supplies a path: blob paths are
/// derived from a validated SHA-256 and upload files from a server-generated id.
/// </summary>
public sealed class BlobStorage
{
    private readonly ILogger<BlobStorage> _logger;

    public BlobStorage(ServerOptions options, ILogger<BlobStorage> logger)
    {
        _logger = logger;
        Root = Path.GetFullPath(options.BlobRoot);
    }

    public string Root { get; }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Path.Combine(Root, "blobs"));
        Directory.CreateDirectory(Path.Combine(Root, "uploads"));
    }

    public string UploadTempPath(string uploadId) =>
        Path.Combine(Root, "uploads", $"{uploadId}.part");

    public string BlobPath(string sha256) =>
        Path.Combine(Root, "blobs", sha256[..2], sha256);

    public void DeleteTemp(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Could not remove temporary upload file");
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Could not remove temporary upload file");
        }
    }

    public void MoveIntoPlace(string tempPath, string sha256)
    {
        var target = BlobPath(sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target))
        {
            DeleteTemp(tempPath);
            return;
        }

        File.Move(tempPath, target);
    }

    public long FreeBytes()
    {
        try
        {
            var root = Path.GetPathRoot(Root);
            if (string.IsNullOrEmpty(root))
            {
                return 0;
            }

            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "Could not read free disk space");
            return 0;
        }
    }
}
