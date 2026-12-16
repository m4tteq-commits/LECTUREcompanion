using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Data.Entities;

[assembly: InternalsVisibleTo("LectureCompanion.Tests")]

namespace LectureCompanion.Services;

internal sealed record AiHostSource(string Type, string Id, long Revision, string? Sha256);
internal sealed record AiHostOptions(bool IncludePracticalExamples, bool IncludeDiagrams, bool IncludeTables, bool FullDetail);
internal sealed record AiHostRequest(Guid RequestId, string CourseId, string LectureId, long LectureRevision,
    AiHostSource[] Sources, AiHostOptions Options);
internal sealed record AiHostManifestEntry(AiHostSource Source, string Payload, string PayloadSha256);

internal sealed class AiHostSources(DocumentTextExtractor extractor)
{
    internal const int MaximumBlobBytes = 32 * 1024 * 1024;
    private static readonly JsonSerializerOptions TranscriptJson = new(JsonSerializerDefaults.Web);

    internal static void Verify(AiHostRequest request, AiHostManifestEntry[] manifest)
    {
        if (request.Sources.Length == 0 || !request.Sources.SequenceEqual(manifest.Select(entry => entry.Source)))
            throw new InvalidDataException("Remote manifest does not match the selected sources.");
        foreach (var entry in manifest)
        {
            if (StudyGuideSourceFragment.HashText(entry.Payload) != entry.PayloadSha256)
                throw new InvalidDataException("Remote source manifest hash does not match.");
            using var json = JsonDocument.Parse(entry.Payload);
            if (entry.Source.Type is "lecture" or "recording_segment")
                throw new InvalidDataException("Raw audio requires a pinned, synchronized transcript.");
            var expectedLectureKey = entry.Source.Type == "study_material" ? "lectureId" : "lecture_id";
            if (Text(json.RootElement, expectedLectureKey) != request.LectureId)
                throw new InvalidDataException("Remote source belongs to a different lecture.");
        }
    }

    internal async Task<CapturedStudyGuideSources> CaptureAsync(AiHostRequest request, AiHostManifestEntry[] manifest,
        string directory, Func<string, string, CancellationToken, Task> download, CancellationToken ct)
    {
        var fragments = ImmutableArray.CreateBuilder<StudyGuideSourceFragment>();
        var versions = ImmutableArray.CreateBuilder<StudyGuideMaterialVersion>();
        var counts = new Dictionary<char, int>();
        foreach (var entry in manifest)
        {
            using var json = JsonDocument.Parse(entry.Payload);
            var payload = json.RootElement;
            var source = entry.Source;
            var revision = source.Revision.ToString(CultureInfo.InvariantCulture);
            var before = fragments.Count;
            var hash = source.Sha256 ?? entry.PayloadSha256;
            StudyGuideMaterialId material;
            switch (source.Type)
            {
                case "note":
                    material = new(StudyGuideMaterialKind.Note, source.Id);
                    var timestamp = OptionalLong(payload, "timestamp_ms");
                    if (timestamp is < 0)
                        throw new InvalidDataException("Invalid note timestamp.");
                    Add(material, StudyGuideSourceKind.Note, new StudyGuideNoteLocator(source.Id) { TimestampMs = timestamp },
                        Text(payload, "body") ?? Text(payload, "text"), "Notiță", 'N');
                    break;
                case "bookmark":
                    material = new(StudyGuideMaterialKind.Bookmark, source.Id);
                    if (OptionalLong(payload, "timestamp_ms") is not >= 0)
                        throw new InvalidDataException("Invalid bookmark timestamp.");
                    Add(material, StudyGuideSourceKind.Bookmark, new StudyGuideBookmarkLocator(source.Id, OptionalLong(payload, "timestamp_ms")!.Value),
                        Text(payload, "label"), "Marcaj", 'N');
                    break;
                case "study_material" when IsSha256(hash) && source.Sha256 == hash && Text(payload, "sha256") == hash:
                    var kind = Text(payload, "kind");
                    if (kind is not ("pdf" or "transcript"))
                        throw new InvalidDataException("Unsupported remote study material.");
                    material = new(kind == "pdf" ? StudyGuideMaterialKind.Attachment : StudyGuideMaterialKind.Transcript, source.Id);
                    var part = Path.Combine(directory, $"{Guid.NewGuid():N}.part");
                    try
                    {
                        await download(hash, part, ct);
                        await using var stream = File.OpenRead(part);
                        if (stream.Length is < 1 or > MaximumBlobBytes ||
                            Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)) != hash)
                            throw new InvalidDataException("Remote blob hash or size does not match.");
                        stream.Position = 0;
                        if (kind == "pdf")
                        {
                            var pdf = await extractor.ExtractVerifiedAsync(new AttachmentEntity
                            {
                                Id = source.Id, LectureId = request.LectureId, Kind = "pdf", MimeType = "application/pdf",
                                StoredPath = part, OriginalFilename = "source.pdf", Sha256 = hash,
                            }, ct, requireEveryPdfPage: true);
                            if (pdf.Issue is not null)
                                throw new InvalidDataException("PDF extraction is unavailable.");
                            foreach (var section in pdf.Sections)
                            {
                                if (section.Page is not > 0)
                                    throw new InvalidDataException("PDF page has no verifiable locator.");
                                Add(material, StudyGuideSourceKind.PdfPage, new StudyGuidePageLocator(source.Id, section.Page.Value),
                                    section.Text, "PDF", 'P');
                            }
                        }
                        else
                        {
                            var transcript = await JsonSerializer.DeserializeAsync<Transcript>(stream, TranscriptJson, ct);
                            if (transcript?.Id != source.Id || transcript.Segments is not { Length: > 0 } segments ||
                                segments.Select(segment => segment.Id).Distinct(StringComparer.Ordinal).Count() != segments.Length)
                                throw new InvalidDataException("Remote transcript does not match the source.");
                            foreach (var segment in segments.OrderBy(segment => segment.SegmentIndex))
                            {
                                if (string.IsNullOrWhiteSpace(segment.Id) || segment.TranscriptId != source.Id ||
                                    segment.StartMs < 0 || segment.EndMs < segment.StartMs)
                                    throw new InvalidDataException("Invalid transcript segment locator.");
                                Add(material, StudyGuideSourceKind.Transcript,
                                    new StudyGuideTranscriptLocator(source.Id, segment.Id, segment.StartMs, segment.EndMs),
                                    string.IsNullOrWhiteSpace(segment.TextEdited) ? segment.TextRaw : segment.TextEdited, "Transcriere", 'S');
                            }
                        }
                    }
                    finally
                    {
                        File.Delete(part);
                    }
                    break;
                default:
                    throw new InvalidDataException("The selected source has no supported, pinned text representation.");
            }

            if (fragments.Count == before)
                throw new InvalidDataException("A selected source has no verifiable text.");
            versions.Add(new(material, hash, revision, null));

            void Add(StudyGuideMaterialId materialId, StudyGuideSourceKind kind, StudyGuideSourceLocator locator,
                string? text, string display, char prefix)
            {
                ct.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(text))
                    throw new InvalidDataException("A selected source fragment has no text.");
                foreach (var part in StudyGuideSourceReader.FragmentText(text))
                {
                    var ordinal = counts.GetValueOrDefault(prefix) + 1;
                    if (ordinal > 9999)
                        throw new InvalidDataException("Remote source alias limit exceeded.");
                    counts[prefix] = ordinal;
                    var textHash = StudyGuideSourceFragment.HashText(part);
                    var id = StudyGuideContextStore.Hash(new { materialId, locator, textHash });
                    fragments.Add(new(FormattableString.Invariant($"{prefix}{ordinal}"),
                        new(id, source.Id, kind, display, request.LectureId, request.CourseId, hash, revision, locator), part, textHash));
                }
            }
        }

        return new(new(request.LectureId, false, false, versions.Select(item => item.Material).ToImmutableArray()),
            fragments.ToImmutable(), versions.ToImmutable(), []);
    }

    internal static bool IsSha256(string hash) => hash.Length == 64 && hash.All(char.IsAsciiHexDigitLower);
    private static string? Text(JsonElement json, string key) =>
        json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static long? OptionalLong(JsonElement json, string key) =>
        json.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetInt64() : null;

    private sealed record Transcript(string Id, Segment[] Segments);
    private sealed record Segment(string Id, string TranscriptId, int SegmentIndex, long StartMs, long EndMs,
        string TextRaw, string? TextEdited);
}
