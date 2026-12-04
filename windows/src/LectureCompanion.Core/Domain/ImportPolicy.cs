using System.IO.Compression;
using System.Text;

namespace LectureCompanion.Core.Domain;

public enum ImportKind
{
    Audio = 0,
    Document = 1,
    Image = 2,
}

public sealed record ImportFormat(
    string Extension,
    ImportKind Kind,
    string MimeType);

public sealed record ImportValidationResult(
    bool IsValid,
    string? Reason,
    ImportFormat? Format,
    long SizeBytes);

/// <summary>
/// Local import policy. Validation is deliberately conservative: extension,
/// size and file signature must all agree. The source file is only read.
/// </summary>
public static class ImportPolicy
{
    public const long MaxBytes = 2L * 1024 * 1024 * 1024;

    private static readonly Dictionary<string, ImportFormat> Supported =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".m4a"] = new(".m4a", ImportKind.Audio, "audio/mp4"),
            [".aac"] = new(".aac", ImportKind.Audio, "audio/aac"),
            [".mp3"] = new(".mp3", ImportKind.Audio, "audio/mpeg"),
            [".wav"] = new(".wav", ImportKind.Audio, "audio/wav"),
            [".flac"] = new(".flac", ImportKind.Audio, "audio/flac"),
            [".pdf"] = new(".pdf", ImportKind.Document, "application/pdf"),
            [".docx"] = new(
                ".docx",
                ImportKind.Document,
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            [".pptx"] = new(
                ".pptx",
                ImportKind.Document,
                "application/vnd.openxmlformats-officedocument.presentationml.presentation"),
            [".txt"] = new(".txt", ImportKind.Document, "text/plain"),
            [".md"] = new(".md", ImportKind.Document, "text/markdown"),
            [".jpg"] = new(".jpg", ImportKind.Image, "image/jpeg"),
            [".jpeg"] = new(".jpeg", ImportKind.Image, "image/jpeg"),
            [".png"] = new(".png", ImportKind.Image, "image/png"),
            [".webp"] = new(".webp", ImportKind.Image, "image/webp"),
            [".gif"] = new(".gif", ImportKind.Image, "image/gif"),
            [".bmp"] = new(".bmp", ImportKind.Image, "image/bmp"),
            [".heic"] = new(".heic", ImportKind.Image, "image/heic"),
        };

    public static IReadOnlyCollection<string> SupportedExtensions =>
        Supported.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();

    public static IReadOnlyCollection<string> AudioExtensions =>
        Supported.Values.Where(v => v.Kind == ImportKind.Audio)
            .Select(v => v.Extension).OrderBy(x => x).ToArray();

    public static IReadOnlyCollection<string> DocumentExtensions =>
        Supported.Values.Where(v => v.Kind == ImportKind.Document)
            .Select(v => v.Extension).OrderBy(x => x).ToArray();

    public static IReadOnlyCollection<string> ImageExtensions =>
        Supported.Values.Where(v => v.Kind == ImportKind.Image)
            .Select(v => v.Extension).OrderBy(x => x).ToArray();

    public static ImportFormat? FindFormat(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Length == 0 ? null : Supported.GetValueOrDefault(extension);
    }

    public static ImportValidationResult Validate(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new ImportValidationResult(false, "Calea fișierului este goală.", null, 0);
        }

        FileInfo info;
        try
        {
            info = new FileInfo(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new ImportValidationResult(false, "Calea fișierului nu este validă.", null, 0);
        }

        if (!info.Exists)
        {
            return new ImportValidationResult(false, "Fișierul nu există.", null, 0);
        }

        if (info.LinkTarget is not null)
        {
            return new ImportValidationResult(false, "Simbolurile de legătură nu sunt acceptate.", null, info.Length);
        }

        if (info.Length <= 0)
        {
            return new ImportValidationResult(false, "Fișierul este gol.", null, info.Length);
        }

        if (info.Length > MaxBytes)
        {
            return new ImportValidationResult(
                false,
                $"Fișierul depășește limita de {MaxBytes / (1024 * 1024)} MiB.",
                null,
                info.Length);
        }

        var format = FindFormat(path);
        if (format is null)
        {
            return new ImportValidationResult(
                false,
                $"Extensia nu este acceptată. Formate permise: {string.Join(", ", SupportedExtensions)}.",
                null,
                info.Length);
        }

        if (!SignatureMatches(path, format))
        {
            return new ImportValidationResult(
                false,
                $"Conținutul fișierului nu corespunde extensiei {format.Extension}.",
                format,
                info.Length);
        }

        return new ImportValidationResult(true, null, format, info.Length);
    }

    private static bool SignatureMatches(string path, ImportFormat format)
    {
        var header = new byte[64];
        int read;
        using (var stream = File.OpenRead(path))
        {
            read = stream.Read(header, 0, header.Length);
        }

        if (read < 4)
        {
            return false;
        }

        static bool StartsWith(byte[] data, int length, params byte[] prefix) =>
            length >= prefix.Length && data.AsSpan(0, prefix.Length).SequenceEqual(prefix);

        static bool Ascii(byte[] data, int length, int offset, string text) =>
            length >= offset + text.Length &&
            Encoding.ASCII.GetString(data, offset, text.Length) == text;

        return format.Extension.ToLowerInvariant() switch
        {
            ".m4a" or ".heic" => Ascii(header, read, 4, "ftyp"),
            ".aac" => read >= 2 && header[0] == 0xFF && (header[1] & 0xF0) == 0xF0,
            ".mp3" => Ascii(header, read, 0, "ID3") ||
                      (read >= 2 && header[0] == 0xFF && (header[1] & 0xE0) == 0xE0),
            ".wav" => Ascii(header, read, 0, "RIFF") && Ascii(header, read, 8, "WAVE"),
            ".flac" => Ascii(header, read, 0, "fLaC"),
            ".pdf" => Ascii(header, read, 0, "%PDF-"),
            ".docx" => IsOpenXml(path, "word/document.xml"),
            ".pptx" => IsOpenXml(path, "ppt/presentation.xml"),
            ".jpg" or ".jpeg" => StartsWith(header, read, 0xFF, 0xD8, 0xFF),
            ".png" => StartsWith(header, read, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A),
            ".webp" => Ascii(header, read, 0, "RIFF") && Ascii(header, read, 8, "WEBP"),
            ".gif" => Ascii(header, read, 0, "GIF87a") || Ascii(header, read, 0, "GIF89a"),
            ".bmp" => Ascii(header, read, 0, "BM"),
            ".txt" or ".md" => IsUtf8(path),
            _ => false,
        };
    }

    private static bool IsOpenXml(string path, string requiredEntry)
    {
        try
        {
            using var archive = ZipFile.OpenRead(path);
            return archive.GetEntry("[Content_Types].xml") is not null &&
                   archive.GetEntry(requiredEntry) is not null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool IsUtf8(string path)
    {
        try
        {
            var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            using var reader = new StreamReader(path, strict, detectEncodingFromByteOrderMarks: true);
            var buffer = new char[8192];
            _ = reader.Read(buffer, 0, buffer.Length);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }
}
