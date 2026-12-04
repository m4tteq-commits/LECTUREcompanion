using System.IO.Compression;
using System.Text;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class ImportPolicyTests : IDisposable
{
    private readonly TestPaths _paths = new();

    public ImportPolicyTests() => _paths.EnsureDirectories();

    [Fact]
    public void Wav_with_matching_signature_is_accepted()
    {
        var path = Fixtures.WriteWav(_paths.RootDirectory, 1500);

        var result = ImportPolicy.Validate(path);

        Assert.True(result.IsValid);
        Assert.Equal(ImportKind.Audio, result.Format!.Kind);
        Assert.Equal("audio/wav", result.Format.MimeType);
    }

    [Fact]
    public void Pdf_with_wrong_signature_is_rejected()
    {
        var path = Path.Combine(_paths.RootDirectory, "fake.pdf");
        File.WriteAllText(path, "not a pdf");

        var result = ImportPolicy.Validate(path);

        Assert.False(result.IsValid);
        Assert.Contains("nu corespunde", result.Reason);
    }

    [Fact]
    public void Unsupported_extension_is_rejected()
    {
        var path = Path.Combine(_paths.RootDirectory, "malware.exe");
        File.WriteAllBytes(path, new byte[] { 0x4D, 0x5A, 0x00, 0x00 });

        var result = ImportPolicy.Validate(path);

        Assert.False(result.IsValid);
        Assert.Contains("Extensia", result.Reason);
    }

    [Theory]
    [InlineData(".txt", "text/plain")]
    [InlineData(".md", "text/markdown")]
    public void Utf8_text_documents_are_accepted(string extension, string mime)
    {
        var path = Path.Combine(_paths.RootDirectory, "note" + extension);
        File.WriteAllText(path, "Conținut cu diacritice: ăâîșț", new UTF8Encoding(false));

        var result = ImportPolicy.Validate(path);

        Assert.True(result.IsValid);
        Assert.Equal(mime, result.Format!.MimeType);
    }

    [Fact]
    public void Invalid_utf8_text_is_rejected()
    {
        var path = Path.Combine(_paths.RootDirectory, "bad.txt");
        File.WriteAllBytes(path, new byte[] { 0xC3, 0x28, 0x41, 0x42 });

        var result = ImportPolicy.Validate(path);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Png_and_jpeg_signatures_are_checked()
    {
        var png = Path.Combine(_paths.RootDirectory, "image.png");
        File.WriteAllBytes(png, new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00,
        });
        var jpeg = Path.Combine(_paths.RootDirectory, "image.jpg");
        File.WriteAllBytes(jpeg, new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 });

        Assert.True(ImportPolicy.Validate(png).IsValid);
        Assert.True(ImportPolicy.Validate(jpeg).IsValid);
    }

    [Fact]
    public void OpenXml_requires_the_matching_part()
    {
        var docx = Path.Combine(_paths.RootDirectory, "document.docx");
        using (var archive = ZipFile.Open(docx, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "[Content_Types].xml", "<Types/>");
            WriteEntry(archive, "word/document.xml", "<document/>");
        }

        var pptx = Path.Combine(_paths.RootDirectory, "presentation.pptx");
        using (var archive = ZipFile.Open(pptx, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "[Content_Types].xml", "<Types/>");
            WriteEntry(archive, "word/document.xml", "<document/>");
        }

        Assert.True(ImportPolicy.Validate(docx).IsValid);
        Assert.False(ImportPolicy.Validate(pptx).IsValid);
    }

    [Fact]
    public void Empty_and_missing_files_are_rejected()
    {
        var empty = Path.Combine(_paths.RootDirectory, "empty.txt");
        File.WriteAllText(empty, string.Empty);

        Assert.False(ImportPolicy.Validate(empty).IsValid);
        Assert.False(ImportPolicy.Validate(Path.Combine(_paths.RootDirectory, "missing.txt")).IsValid);
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(content);
    }

    public void Dispose() => _paths.Dispose();
}

public sealed class AudioMetadataReaderTests : IDisposable
{
    private readonly TestPaths _paths = new();

    public AudioMetadataReaderTests() => _paths.EnsureDirectories();

    [Fact]
    public void Wav_duration_is_computed_from_byte_rate()
    {
        var path = Fixtures.WriteWav(_paths.RootDirectory, 1500, sampleRate: 8000);

        var probe = AudioMetadataReader.Read(path);

        Assert.InRange(probe.DurationMs, 1490, 1510);
        Assert.Equal(8000, probe.SampleRate);
        Assert.Equal(1, probe.Channels);
        Assert.Equal("wav", probe.Container);
    }

    [Fact]
    public void M4a_duration_is_read_from_mvhd()
    {
        var path = Fixtures.WriteMinimalM4a(_paths.RootDirectory, durationMs: 2500);

        var probe = AudioMetadataReader.Read(path);

        Assert.Equal(2500, probe.DurationMs);
        Assert.Equal("m4a", probe.Container);
    }

    [Fact]
    public void Unknown_container_returns_zero_without_throwing()
    {
        var path = Path.Combine(_paths.RootDirectory, "audio.bin");
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });

        var probe = AudioMetadataReader.Read(path);

        Assert.Equal(0, probe.DurationMs);
    }

    public void Dispose() => _paths.Dispose();
}

internal static class Fixtures
{
    public static string WriteWav(string directory, int durationMs, int sampleRate = 8000)
    {
        var path = Path.Combine(directory, "fixture-" + Guid.NewGuid().ToString("N") + ".wav");
        var samples = sampleRate * durationMs / 1000;
        var dataSize = samples * 2;
        var byteRate = sampleRate * 2;
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);
        for (var i = 0; i < samples; i++)
        {
            writer.Write((short)(Math.Sin(i / 20.0) * 8000));
        }

        return path;
    }

    public static string WriteMinimalM4a(string directory, int durationMs)
    {
        var path = Path.Combine(directory, "fixture-" + Guid.NewGuid().ToString("N") + ".m4a");
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream, Encoding.ASCII);

        void WriteUInt32(uint value)
        {
            writer.Write((byte)(value >> 24));
            writer.Write((byte)(value >> 16));
            writer.Write((byte)(value >> 8));
            writer.Write((byte)value);
        }

        void Box(string type, byte[] payload)
        {
            WriteUInt32((uint)(payload.Length + 8));
            writer.Write(Encoding.ASCII.GetBytes(type));
            writer.Write(payload);
        }

        using (var ftyp = new MemoryStream())
        {
            using var ftypWriter = new BinaryWriter(ftyp, Encoding.ASCII, leaveOpen: true);
            ftypWriter.Write(Encoding.ASCII.GetBytes("M4A "));
            ftypWriter.Write(new byte[] { 0, 0, 0, 0 });
            ftypWriter.Write(Encoding.ASCII.GetBytes("M4A "));
            ftypWriter.Write(Encoding.ASCII.GetBytes("isom"));
            Box("ftyp", ftyp.ToArray());
        }

        using var mvhd = new MemoryStream();
        using (var mvhdWriter = new BinaryWriter(mvhd, Encoding.ASCII, leaveOpen: true))
        {
            mvhdWriter.Write((byte)0);
            mvhdWriter.Write(new byte[] { 0, 0, 0 });
            mvhdWriter.Write(new byte[] { 0, 0, 0, 0 });
            mvhdWriter.Write(new byte[] { 0, 0, 0, 0 });
            mvhdWriter.Write(new byte[] { 0, 0, 0x03, 0xE8 }); // timescale 1000
            var duration = (uint)durationMs;
            mvhdWriter.Write(new byte[]
            {
                (byte)(duration >> 24), (byte)(duration >> 16), (byte)(duration >> 8), (byte)duration,
            });
            mvhdWriter.Write(new byte[] { 0, 0, 0, 0 });
            mvhdWriter.Write(new byte[] { 0, 0, 0, 0 });
        }

        using var moov = new MemoryStream();
        using (var moovWriter = new BinaryWriter(moov, Encoding.ASCII, leaveOpen: true))
        {
            var payload = mvhd.ToArray();
            moovWriter.Write(new byte[]
            {
                (byte)((payload.Length + 8) >> 24),
                (byte)((payload.Length + 8) >> 16),
                (byte)((payload.Length + 8) >> 8),
                (byte)(payload.Length + 8),
            });
            moovWriter.Write(Encoding.ASCII.GetBytes("mvhd"));
            moovWriter.Write(payload);
        }

        Box("moov", moov.ToArray());
        return path;
    }
}
