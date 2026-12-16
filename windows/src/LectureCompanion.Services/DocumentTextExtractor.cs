using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Text;
using System.Xml.Linq;
using LectureCompanion.Data.Entities;
using UglyToad.PdfPig;

namespace LectureCompanion.Services;

public sealed record ExtractedSection(string Text, int? Page, string? Section);

/// <summary>
/// Local text extraction for the supported attachments. Nothing is uploaded:
/// PDF pages are read with PdfPig, DOCX/PPTX with System.IO.Compression and the
/// original file stays in the local media library.
/// </summary>
public sealed class DocumentTextExtractor
{
    private static readonly XNamespace WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace DrawingNs = "http://schemas.openxmlformats.org/drawingml/2006/main";

    public async Task<IReadOnlyList<ExtractedSection>> ExtractAsync(
        AttachmentEntity attachment,
        CancellationToken ct = default)
    {
        try
        {
            var extension = Path.GetExtension(attachment.OriginalFilename).ToLowerInvariant();
            return extension switch
            {
                ".pdf" => ExtractPdf(attachment.StoredPath),
                ".docx" => await ExtractDocxAsync(attachment.StoredPath, ct),
                ".pptx" => ExtractPptx(attachment.StoredPath, ct),
                ".txt" or ".md" => await ExtractPlainTextAsync(attachment.StoredPath, ct),
                _ => [],
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return [];
        }
    }

    internal async Task<VerifiedAttachment> ExtractVerifiedAsync(AttachmentEntity attachment, CancellationToken ct,
        bool requireEveryPdfPage = false)
    {
        try
        {
            await using var stream = File.OpenRead(attachment.StoredPath);
            var hash = await HashAsync(stream, ct);
            if (!string.Equals(hash, attachment.Sha256, StringComparison.OrdinalIgnoreCase))
                return new(hash, [], "content_hash_mismatch");

            stream.Position = 0;
            var extension = Path.GetExtension(attachment.OriginalFilename).ToLowerInvariant();
            IReadOnlyList<ExtractedSection> sections = extension switch
            {
                ".pdf" => ExtractPdf(stream, requireEveryPdfPage),
                ".docx" => await ExtractDocxAsync(stream, separateParagraphs: true, ct),
                ".pptx" => ExtractVerifiedSlides(stream, ct),
                ".txt" or ".md" => await ExtractPlainTextAsync(stream, ct),
                _ => [],
            };

            stream.Position = 0;
            if (await HashAsync(stream, ct) != hash)
                return new(null, [], "content_changed_during_capture");
            return new(hash, sections, sections.Count == 0 ? "no_verifiable_text" : null);
        }
        catch (FileNotFoundException)
        {
            return new(null, [], "missing");
        }
        catch (DirectoryNotFoundException)
        {
            return new(null, [], "missing");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or XmlException or ArgumentException or InvalidOperationException or NotSupportedException
            || ex.GetType().Namespace?.StartsWith("UglyToad.PdfPig", StringComparison.Ordinal) == true)
        {
            return new(null, [], "extraction_failed");
        }
    }

    private static async Task<string> HashAsync(Stream stream, CancellationToken ct) =>
        Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));

    private static IReadOnlyList<ExtractedSection> ExtractPdf(string path)
    {
        using var stream = File.OpenRead(path);
        return ExtractPdf(stream);
    }

    private static IReadOnlyList<ExtractedSection> ExtractPdf(Stream stream, bool requireEveryPage = false)
    {
        var result = new List<ExtractedSection>();
        using var document = PdfDocument.Open(stream);
        foreach (var page in document.GetPages())
        {
            var text = Clean(page.Text);
            if (requireEveryPage && text.Length == 0)
                throw new InvalidDataException("A selected PDF page has no extractable text.");
            if (text.Length > 0)
            {
                result.Add(new ExtractedSection(text, page.Number, $"Pagina {page.Number}"));
            }
        }

        return result;
    }

    private static async Task<IReadOnlyList<ExtractedSection>> ExtractDocxAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return await ExtractDocxAsync(stream, separateParagraphs: false, ct);
    }

    private static async Task<IReadOnlyList<ExtractedSection>> ExtractDocxAsync(
        Stream stream, bool separateParagraphs, CancellationToken ct)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var entry = archive.GetEntry("word/document.xml");
        if (entry is null)
        {
            return [];
        }

        await using var xmlStream = entry.Open();
        var document = await XDocument.LoadAsync(xmlStream, LoadOptions.None, ct);
        var paragraphs = new List<ExtractedSection>();
        var ordinal = 0;
        foreach (var paragraph in document.Descendants(WordNs + "p"))
        {
            ordinal++;
            var text = Clean(string.Join(string.Empty, paragraph.Descendants(WordNs + "t").Select(t => t.Value)));
            if (text.Length > 0)
            {
                paragraphs.Add(new ExtractedSection(text, null, $"word/document.xml#p{ordinal}"));
            }
        }

        if (separateParagraphs)
            return paragraphs;
        return paragraphs.Count == 0
            ? []
            : [new ExtractedSection(string.Join("\n\n", paragraphs.Select(paragraph => paragraph.Text)), null, "Document")];
    }

    private static IReadOnlyList<ExtractedSection> ExtractPptx(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var result = new List<ExtractedSection>();
        var slides = archive.Entries
            .Select(entry => (Entry: entry, Match: System.Text.RegularExpressions.Regex.Match(
                entry.FullName,
                @"^ppt/slides/slide(?<number>\d+)\.xml$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
            .Where(item => item.Match.Success)
            .OrderBy(item => int.Parse(item.Match.Groups["number"].Value))
            .ToList();
        foreach (var (entry, match) in slides)
        {
            using var slideStream = entry.Open();
            var document = XDocument.Load(slideStream);
            var text = Clean(string.Join(" ", document.Descendants(DrawingNs + "t").Select(t => t.Value)));
            if (text.Length > 0)
            {
                var number = int.Parse(match.Groups["number"].Value);
                result.Add(new ExtractedSection(text, number, $"Slide {number}"));
            }
        }

        return result;
    }

    private static IReadOnlyList<ExtractedSection> ExtractVerifiedSlides(Stream stream, CancellationToken ct)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var presentation = ReadXml(archive, "ppt/presentation.xml");
        var relationships = ReadXml(archive, "ppt/_rels/presentation.xml.rels");
        if (presentation is null || relationships?.Root is null)
            return [];

        var slideRelationships = relationships.Root.Elements()
            .Where(item => item.Name.LocalName == "Relationship" &&
                ((string?)item.Attribute("Type"))?.EndsWith("/slide", StringComparison.Ordinal) == true &&
                (string?)item.Attribute("TargetMode") != "External")
            .ToDictionary(item => (string?)item.Attribute("Id") ?? "", item => (string?)item.Attribute("Target") ?? "",
                StringComparer.Ordinal);
        var slideList = presentation.Root?.Elements().SingleOrDefault(item => item.Name.LocalName == "sldIdLst");
        if (slideList is null)
            return [];

        var sections = new List<ExtractedSection>();
        var ordinal = 0;
        foreach (var slide in slideList.Elements().Where(item => item.Name.LocalName == "sldId"))
        {
            ct.ThrowIfCancellationRequested();
            ordinal++;
            var id = slide.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == "id" &&
                attribute.Name.Namespace != XNamespace.None)?.Value;
            if (id is null || !slideRelationships.TryGetValue(id, out var target) || target.Length == 0 ||
                target.Split('/').Any(part => part is "." or "..") || target.Contains(':') || target.Contains('\\'))
                throw new InvalidDataException("A slide relationship could not be resolved locally.");

            var document = ReadXml(archive, target[0] == '/' ? target[1..] : $"ppt/{target}")
                ?? throw new InvalidDataException("A slide part could not be read.");
            var text = Clean(string.Join(" ", document.Descendants(DrawingNs + "t").Select(item => item.Value)));
            if (text.Length != 0)
                sections.Add(new ExtractedSection(text, ordinal, $"Slide {ordinal}"));
        }

        return sections;
    }

    private static XDocument? ReadXml(ZipArchive archive, string entryName)
    {
        var entry = archive.GetEntry(entryName);
        if (entry is null)
            return null;
        using var input = entry.Open();
        return XDocument.Load(input);
    }

    private static async Task<IReadOnlyList<ExtractedSection>> ExtractPlainTextAsync(string path, CancellationToken ct)
    {
        var text = Clean(await File.ReadAllTextAsync(path, Encoding.UTF8, ct));
        return text.Length == 0 ? [] : [new ExtractedSection(text, null, "Document")];
    }

    private static async Task<IReadOnlyList<ExtractedSection>> ExtractPlainTextAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        var text = Clean(await reader.ReadToEndAsync(ct));
        return text.Length == 0 ? [] : [new ExtractedSection(text, null, "Document")];
    }

    private static string Clean(string? value) =>
        string.Join(
            ' ',
            (value ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

internal sealed record VerifiedAttachment(string? Sha256, IReadOnlyList<ExtractedSection> Sections, string? Issue);
