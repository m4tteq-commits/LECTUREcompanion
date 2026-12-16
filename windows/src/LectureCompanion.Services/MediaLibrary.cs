using System.Buffers;
using System.Security.Cryptography;
using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

public sealed record DownloadPaths(string TargetFile, string PartFile);

public interface IMediaLibrary
{
    Task<string> ResolveRootAsync(CancellationToken ct = default);
    Task<string> LectureDirectoryAsync(string lectureId, CancellationToken ct = default);
    Task<string> AudioFilePathAsync(string lectureId, string extension, CancellationToken ct = default);
    Task<DownloadPaths> DownloadPathsAsync(string lectureId, CancellationToken ct = default);
    Task<string> AttachmentFilePathAsync(
        string lectureId,
        string sha256,
        string extension,
        CancellationToken ct = default);
    Task MoveLectureToTrashAsync(string lectureId, CancellationToken ct = default);
    Task<bool> HasFreeSpaceAsync(long requiredBytes, long marginBytes, CancellationToken ct = default);
    Task<long> FreeBytesAsync(CancellationToken ct = default);
    Task<long> UsedBytesAsync(CancellationToken ct = default);
}

public sealed class MediaLibrary(IAppPaths paths, ISettingsService settings) : IMediaLibrary
{
    public async Task<string> ResolveRootAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        var root = MediaPathResolver.Resolve(paths, current);
        Directory.CreateDirectory(root);
        return root;
    }

    public async Task<string> LectureDirectoryAsync(string lectureId, CancellationToken ct = default)
    {
        var root = await ResolveRootAsync(ct);
        var directory = Path.Combine(root, SanitizeSegment(lectureId));
        Directory.CreateDirectory(directory);
        return directory;
    }

    public async Task<string> AudioFilePathAsync(
        string lectureId,
        string extension,
        CancellationToken ct = default)
    {
        var directory = Path.Combine(await LectureDirectoryAsync(lectureId, ct), "audio");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "audio" + NormalizeExtension(extension));
    }

    public async Task<DownloadPaths> DownloadPathsAsync(
        string lectureId,
        CancellationToken ct = default)
    {
        var directory = Path.Combine(await LectureDirectoryAsync(lectureId, ct), "audio");
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, "lecture.m4a");
        return new DownloadPaths(target, target + ".download.part");
    }

    public async Task<string> AttachmentFilePathAsync(
        string lectureId,
        string sha256,
        string extension,
        CancellationToken ct = default)
    {
        var directory = Path.Combine(await LectureDirectoryAsync(lectureId, ct), "attachments");
        Directory.CreateDirectory(directory);
        var safeHash = new string(sha256.Where(char.IsAsciiLetterOrDigit).ToArray());
        return Path.Combine(directory, safeHash + NormalizeExtension(extension));
    }

    public async Task MoveLectureToTrashAsync(string lectureId, CancellationToken ct = default)
    {
        var root = await ResolveRootAsync(ct);
        var source = Path.Combine(root, SanitizeSegment(lectureId));
        if (!Directory.Exists(source))
        {
            return;
        }

        var trashRoot = Path.Combine(root, ".trash");
        Directory.CreateDirectory(trashRoot);
        var target = Path.Combine(
            trashRoot,
            $"{SanitizeSegment(lectureId)}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
        try
        {
            Directory.Move(source, target);
        }
        catch (IOException)
        {
            Directory.CreateDirectory(target);
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }
        }
    }

    public async Task<bool> HasFreeSpaceAsync(
        long requiredBytes,
        long marginBytes,
        CancellationToken ct = default)
    {
        var free = await FreeBytesAsync(ct);
        return free >= requiredBytes + marginBytes;
    }

    public async Task<long> FreeBytesAsync(CancellationToken ct = default)
    {
        try
        {
            var root = await ResolveRootAsync(ct);
            var drive = new DriveInfo(Path.GetPathRoot(root)!);
            return drive.AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public async Task<long> UsedBytesAsync(CancellationToken ct = default)
    {
        try
        {
            var root = await ResolveRootAsync(ct);
            return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Sum(file =>
                {
                    try
                    {
                        return new FileInfo(file).Length;
                    }
                    catch (IOException)
                    {
                        return 0;
                    }
                });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public static async Task<(string Sha256, long SizeBytes)> ComputeSha256Async(
        string filePath,
        CancellationToken ct = default)
    {
        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            useAsync: true);
        using var sha = SHA256.Create();
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
            {
                sha.TransformBlock(buffer, 0, read, null, 0);
                total += read;
            }

            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return (Convert.ToHexString(sha.Hash!).ToLowerInvariant(), total);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public static async Task<(string Sha256, long SizeBytes)> CopyWithHashAsync(
        string source,
        string target,
        string expectedSha256,
        bool overwrite = false,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using var input = new FileStream(
            source,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            useAsync: true);
        var staging = $"{target}.{Guid.NewGuid():N}.part";
        using var sha = SHA256.Create();
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            long total = 0;
            await using (var output = new FileStream(
                staging,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                useAsync: true))
            {
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    sha.TransformBlock(buffer, 0, read, null, 0);
                    total += read;
                }
            }

            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            var actualSha256 = Convert.ToHexStringLower(sha.Hash!);
            if (!actualSha256.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Fișierul s-a modificat în timpul importului.");
            }

            ct.ThrowIfCancellationRequested();
            File.Move(staging, target, overwrite);
            return (actualSha256, total);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            try
            {
                File.Delete(staging);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep the original import error if cleanup fails.
            }
        }
    }

    private static string SanitizeSegment(string value)
    {
        var safe = new string(value.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
        return safe.Length == 0 ? "unknown" : safe;
    }

    private static string NormalizeExtension(string extension)
    {
        var trimmed = extension.StartsWith('.') ? extension : "." + extension;
        return trimmed.Length is > 1 and <= 10 && trimmed[1..].All(char.IsAsciiLetterOrDigit)
            ? trimmed.ToLowerInvariant()
            : ".bin";
    }
}
