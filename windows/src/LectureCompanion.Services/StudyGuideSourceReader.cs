using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public enum StudyGuideMaterialKind { Transcript, Attachment, Note, Bookmark }
public sealed record StudyGuideMaterialId(StudyGuideMaterialKind Kind, string Id);
public sealed record StudyGuideSourceSelection(string LectureId, bool IncludeCurrentTranscript = true,
    bool AllowSameCourse = false, ImmutableArray<StudyGuideMaterialId> Materials = default);

public sealed record StudyGuideSourceNotice(StudyGuideMaterialId Material, string Code, string? FragmentId = null);
public sealed record StudyGuideMaterialVersion(StudyGuideMaterialId Material, string? Sha256, string? Revision,
    string? Issue);

internal sealed record CapturedStudyGuideSources(
    StudyGuideSourceSelection Selection,
    ImmutableArray<StudyGuideSourceFragment> Fragments,
    ImmutableArray<StudyGuideMaterialVersion> Materials,
    ImmutableArray<StudyGuideSourceNotice> Notices);

internal sealed class StudyGuideSourceReader(
    IDbContextFactory<LectureCompanionDbContext> factory, DocumentTextExtractor extractor)
{
    public async Task<CapturedStudyGuideSources> CaptureAsync(StudyGuideSourceSelection selection, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selection.LectureId);
        var selected = (selection.Materials.IsDefault ? [] : selection.Materials).ToHashSet();
        if (selected.Any(material => material is null || string.IsNullOrWhiteSpace(material.Id) || !Enum.IsDefined(material.Kind)))
            throw new ArgumentException("All selected materials require a recognized kind and ID.", nameof(selection));

        var fragments = ImmutableArray.CreateBuilder<StudyGuideSourceFragment>();
        var versions = ImmutableArray.CreateBuilder<StudyGuideMaterialVersion>();
        var notices = ImmutableArray.CreateBuilder<StudyGuideSourceNotice>();
        var attachments = new List<(StudyGuideMaterialId Material, LectureEntity Lecture, AttachmentEntity Attachment)>();
        var aliasCounts = new Dictionary<char, int>();

        await using var db = await factory.CreateDbContextAsync(ct);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var lecture = await db.Lectures.AsNoTracking().SingleOrDefaultAsync(
                row => row.Id == selection.LectureId && row.DeletedAt == null, ct)
                ?? throw new InvalidOperationException("The selected lecture no longer exists.");

            if (selection.IncludeCurrentTranscript)
            {
                var current = await db.AiTranscripts.AsNoTracking().Where(row => row.LectureId == lecture.Id &&
                        row.Status == AiTranscriptEntity.StateCompleted)
                    .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).FirstOrDefaultAsync(ct);
                if (current is not null)
                    selected.Add(new(StudyGuideMaterialKind.Transcript, current.Id));
                else
                    notices.Add(new(new(StudyGuideMaterialKind.Transcript, lecture.Id), "no_completed_transcript"));
            }

            foreach (var material in selected.OrderBy(item => item.Kind).ThenBy(item => item.Id, StringComparer.Ordinal))
            {
                switch (material.Kind)
                {
                    case StudyGuideMaterialKind.Transcript:
                        var transcript = await db.AiTranscripts.AsNoTracking().SingleOrDefaultAsync(row =>
                            row.Id == material.Id && row.Status == AiTranscriptEntity.StateCompleted, ct);
                        if (await ApprovedLectureAsync(material, transcript?.LectureId) is { } transcriptLecture)
                        {
                            var segments = await db.AiTranscriptSegments.AsNoTracking().Where(row => row.TranscriptId == material.Id)
                                .OrderBy(row => row.SegmentIndex).ThenBy(row => row.Id).ToListAsync(ct);
                            var inputs = segments.Select(row => new
                            {
                                row.Id, row.SegmentIndex, row.StartMs, row.EndMs, row.UpdatedAt,
                                Text = string.IsNullOrWhiteSpace(row.TextEdited) ? row.TextRaw : row.TextEdited
                            }).ToArray();
                            var sha = Hash(inputs.Select(row => new { row.Id, row.SegmentIndex, row.StartMs, row.EndMs, row.Text }));
                            var revision = Revision(inputs.Select(row => row.UpdatedAt).Append(transcript!.UpdatedAt).Max());
                            CaptureText(material, transcriptLecture, sha, revision, transcriptLecture.Title, () =>
                            {
                                foreach (var row in inputs)
                                {
                                    if (string.IsNullOrWhiteSpace(row.Id) || row.StartMs < 0 || row.EndMs < row.StartMs)
                                    {
                                        notices.Add(new(material, "invalid_segment_locator", row.Id));
                                        continue;
                                    }
                                    Add(material, transcriptLecture, StudyGuideSourceKind.Transcript, transcriptLecture.Title,
                                        sha, revision, new StudyGuideTranscriptLocator(material.Id, row.Id, row.StartMs, row.EndMs),
                                        row.Text, 'S');
                                }
                            });
                        }
                        break;
                    case StudyGuideMaterialKind.Attachment:
                        var attachment = await db.Attachments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == material.Id, ct);
                        if (await ApprovedLectureAsync(material, attachment?.LectureId) is { } attachmentLecture)
                            attachments.Add((material, attachmentLecture, attachment!));
                        break;
                    case StudyGuideMaterialKind.Note:
                        var note = await db.Notes.AsNoTracking().SingleOrDefaultAsync(row =>
                            row.Id == material.Id && row.DeletedAt == null, ct);
                        if (await ApprovedLectureAsync(material, note?.LectureId) is { } noteLecture)
                        {
                            var sha = Hash(new { note!.Body, note.TimestampMs, note.Kind });
                            var revision = Revision(note.Rev);
                            CaptureText(material, noteLecture, sha, revision, noteLecture.Title, () =>
                            {
                                if (note.TimestampMs is < 0)
                                    notices.Add(new(material, "invalid_note_locator"));
                                else
                                    Add(material, noteLecture, StudyGuideSourceKind.Note, noteLecture.Title, sha, revision,
                                        new StudyGuideNoteLocator(note.Id) { TimestampMs = note.TimestampMs }, note.Body, 'N');
                            });
                        }
                        break;
                    case StudyGuideMaterialKind.Bookmark:
                        var bookmark = await db.Bookmarks.AsNoTracking().SingleOrDefaultAsync(row =>
                            row.Id == material.Id && row.DeletedAt == null, ct);
                        if (await ApprovedLectureAsync(material, bookmark?.LectureId) is { } bookmarkLecture)
                        {
                            var sha = Hash(new { bookmark!.Label, bookmark.TimestampMs, bookmark.Type });
                            var revision = Revision(bookmark.Rev);
                            CaptureText(material, bookmarkLecture, sha, revision, bookmarkLecture.Title, () =>
                            {
                                if (bookmark.TimestampMs < 0)
                                    notices.Add(new(material, "invalid_bookmark_locator"));
                                else
                                    Add(material, bookmarkLecture, StudyGuideSourceKind.Bookmark, bookmarkLecture.Title, sha, revision,
                                        new StudyGuideBookmarkLocator(bookmark.Id, bookmark.TimestampMs), bookmark.Label, 'N');
                            });
                        }
                        break;
                }
            }

            await transaction.CommitAsync(ct);

            async Task<LectureEntity?> ApprovedLectureAsync(StudyGuideMaterialId material, string? ownerId)
            {
                if (ownerId == lecture.Id)
                    return lecture;
                var owner = ownerId is null ? null : await db.Lectures.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == ownerId && row.DeletedAt == null, ct);
                if (owner is not null && selection.AllowSameCourse && lecture.CourseId is not null &&
                    owner.CourseId == lecture.CourseId)
                    return owner;
                Exclude(material, owner is null ? "missing" : "outside_approved_scope");
                return null;
            }
        }

        foreach (var (material, lecture, attachment) in attachments)
        {
            var captured = await extractor.ExtractVerifiedAsync(attachment, ct);
            var revision = Revision(attachment.UpdatedAt);
            if (captured.Issue is { } issue)
            {
                Exclude(material, issue, captured.Sha256, revision);
                continue;
            }

            var name = attachment.OriginalFilename;
            var extension = Path.GetExtension(name).ToLowerInvariant();
            CaptureText(material, lecture, captured.Sha256!, revision, name, () =>
            {
                foreach (var section in captured.Sections)
                {
                    (StudyGuideSourceKind Kind, StudyGuideSourceLocator? Locator) position = (extension, section.Page) switch
                    {
                        (".pdf", > 0) => (StudyGuideSourceKind.PdfPage, new StudyGuidePageLocator(material.Id, section.Page.Value)),
                        (".pptx", > 0) => (StudyGuideSourceKind.Slide, new StudyGuideSlideLocator(material.Id, section.Page.Value)),
                        (".docx" or ".txt" or ".md", _) when !string.IsNullOrWhiteSpace(section.Section) =>
                            (StudyGuideSourceKind.AttachmentSection, new StudyGuideAttachmentLocator(material.Id, section.Section)),
                        _ => (default, null)
                    };
                    if (position.Locator is null)
                    {
                        notices.Add(new(material, "unverified_attachment_locator"));
                        continue;
                    }
                    Add(material, lecture, position.Kind, name, captured.Sha256!, revision, position.Locator, section.Text, 'P');
                }
            });
        }

        var pinned = selection with
        {
            IncludeCurrentTranscript = false,
            Materials = selected.OrderBy(item => item.Kind).ThenBy(item => item.Id, StringComparer.Ordinal).ToImmutableArray()
        };
        return new(pinned, fragments.ToImmutable(), versions.OrderBy(item => item.Material.Kind)
            .ThenBy(item => item.Material.Id, StringComparer.Ordinal).ToImmutableArray(), notices.ToImmutable());

        void Exclude(StudyGuideMaterialId material, string code, string? sha = null, string? revision = null)
        {
            notices.Add(new(material, code));
            versions.Add(new(material, sha, revision, code));
        }

        void CaptureText(StudyGuideMaterialId material, LectureEntity lecture, string sha, string revision,
            string display, Action capture)
        {
            var before = fragments.Count;
            if (!string.IsNullOrWhiteSpace(display) && !string.IsNullOrWhiteSpace(lecture.Id))
                capture();
            if (before == fragments.Count)
                Exclude(material, "no_verifiable_text", sha, revision);
            else
                versions.Add(new(material, sha, revision, null));
        }

        void Add(StudyGuideMaterialId material, LectureEntity lecture, StudyGuideSourceKind kind, string display,
            string sha, string revision, StudyGuideSourceLocator locator, string text, char prefix)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var part in FragmentText(text))
            {
                var ordinal = aliasCounts.GetValueOrDefault(prefix) + 1;
                if (ordinal > 9999)
                    throw new InvalidOperationException($"The selected materials exceed the schema limit for alias family {prefix}.");
                aliasCounts[prefix] = ordinal;
                var textHash = StudyGuideSourceFragment.HashText(part);
                var id = Hash(new { material, locator, textHash });
                fragments.Add(new(FormattableString.Invariant($"{prefix}{ordinal}"),
                    new(id, material.Id, kind, display, lecture.Id, lecture.CourseId, sha, revision, locator), part, textHash));
            }
        }
    }

    internal static IEnumerable<string> FragmentText(string text)
    {
        var parts = RagText.Chunk(text).SelectMany(BoundLongChunk).Distinct(StringComparer.Ordinal).ToArray();
        return parts.Where(part => !parts.Any(other => other.Length > part.Length && other.Contains(part, StringComparison.Ordinal)));
    }

    private static IEnumerable<string> BoundLongChunk(string text)
    {
        const int maxLength = 900;
        for (var start = 0; start < text.Length;)
        {
            var length = Math.Min(text.Length - start, maxLength);
            if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]))
                length--;
            var part = text.Substring(start, length).Trim();
            if (part.Length > 0)
                yield return part;
            start += length;
        }
    }

    private static string Revision(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Hash<T>(T value) => StudyGuideSourceFragment.HashText(JsonSerializer.Serialize(value));
}
