using System.IO.Compression;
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

    private static IReadOnlyList<ExtractedSection> ExtractPdf(string path)
    {
        var result = new List<ExtractedSection>();
        using var document = PdfDocument.Open(path);
        foreach (var page in document.GetPages())
        {
            var text = Clean(page.Text);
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
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = archive.GetEntry("word/document.xml");
        if (entry is null)
        {
            return [];
        }

        await using var xmlStream = entry.Open();
        var document = await XDocument.LoadAsync(xmlStream, LoadOptions.None, ct);
        var paragraphs = new List<string>();
        foreach (var paragraph in document.Descendants(WordNs + "p"))
        {
            var text = Clean(string.Join(string.Empty, paragraph.Descendants(WordNs + "t").Select(t => t.Value)));
            if (text.Length > 0)
            {
                paragraphs.Add(text);
            }
        }

        return paragraphs.Count == 0
            ? []
            : [new ExtractedSection(string.Join("\n\n", paragraphs), null, "Document")];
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

    private static async Task<IReadOnlyList<ExtractedSection>> ExtractPlainTextAsync(string path, CancellationToken ct)
    {
        var text = Clean(await File.ReadAllTextAsync(path, Encoding.UTF8, ct));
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
