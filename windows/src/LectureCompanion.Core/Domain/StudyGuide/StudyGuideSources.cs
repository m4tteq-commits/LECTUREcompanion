using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LectureCompanion.Core.Domain.StudyGuide;

public enum StudyGuideSourceKind { Transcript, PdfPage, Slide, AttachmentSection, Note, Bookmark }

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(StudyGuideTranscriptLocator), "transcript")]
[JsonDerivedType(typeof(StudyGuidePageLocator), "pdfPage")]
[JsonDerivedType(typeof(StudyGuideSlideLocator), "slide")]
[JsonDerivedType(typeof(StudyGuideAttachmentLocator), "attachmentSection")]
[JsonDerivedType(typeof(StudyGuideNoteLocator), "note")]
[JsonDerivedType(typeof(StudyGuideBookmarkLocator), "bookmark")]
public abstract record StudyGuideSourceLocator;
public sealed record StudyGuideTranscriptLocator(string TranscriptId, string SegmentId, long StartMs, long EndMs)
    : StudyGuideSourceLocator;
public sealed record StudyGuidePageLocator(string AttachmentId, int Page) : StudyGuideSourceLocator;
public sealed record StudyGuideSlideLocator(string AttachmentId, int Slide) : StudyGuideSourceLocator;
public sealed record StudyGuideAttachmentLocator(string AttachmentId, string SectionId) : StudyGuideSourceLocator;
public sealed record StudyGuideNoteLocator(string NoteId) : StudyGuideSourceLocator
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? TimestampMs { get; init; }
}
public sealed record StudyGuideBookmarkLocator(string BookmarkId, long TimestampMs) : StudyGuideSourceLocator;

public sealed record StudyGuideSourceReference(string Id, string SourceId, StudyGuideSourceKind Kind, string DisplayName,
    string LectureId, string? CourseId, string SourceSha256, string? Revision, StudyGuideSourceLocator Locator);

public sealed record StudyGuideSourceFragment(string Alias, StudyGuideSourceReference Reference, string Text, string TextSha256)
{
    public static string HashText(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

/// <summary>Immutable, selected inputs for one job. The source builder resolves IDs before creating it.</summary>
public sealed class StudyGuideSourceSnapshot
{
    private static readonly Regex AliasPattern = new(@"\A[SPN][1-9][0-9]{0,3}\z", RegexOptions.CultureInvariant);

    private StudyGuideSourceSnapshot(string lectureId, ImmutableArray<StudyGuideSourceFragment> fragments)
    {
        LectureId = lectureId;
        Fragments = fragments;
        Sha256 = Hash(new { version = 1, lectureId, fragments });
    }

    public string LectureId { get; }
    public string Sha256 { get; }
    public ImmutableArray<StudyGuideSourceFragment> Fragments { get; }

    public static StudyGuideSourceSnapshot Create(string lectureId, IEnumerable<StudyGuideSourceFragment> fragments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lectureId);
        var ordered = fragments.OrderBy(fragment => fragment.Alias, StringComparer.Ordinal).ToImmutableArray();
        if (ordered.IsEmpty)
            throw new ArgumentException("Snapshot must contain selected fragments.", nameof(fragments));

        var aliases = new HashSet<string>(StringComparer.Ordinal);
        var referenceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fragment in ordered)
        {
            var reference = fragment.Reference;
            if (!AliasPattern.IsMatch(fragment.Alias) || !aliases.Add(fragment.Alias) ||
                string.IsNullOrWhiteSpace(fragment.Text) || fragment.TextSha256 != StudyGuideSourceFragment.HashText(fragment.Text) ||
                string.IsNullOrWhiteSpace(reference.Id) || !referenceIds.Add(reference.Id) ||
                string.IsNullOrWhiteSpace(reference.SourceId) || string.IsNullOrWhiteSpace(reference.LectureId) ||
                string.IsNullOrWhiteSpace(reference.DisplayName) || !IsSha256(reference.SourceSha256) ||
                !MatchesLocator(fragment.Alias[0], reference))
                throw new ArgumentException("Invalid snapshot fragment, reference, or locator.", nameof(fragments));
        }

        return new StudyGuideSourceSnapshot(lectureId, ordered);
    }

    internal static string Hash<T>(T value) => Convert.ToHexStringLower(
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(character => char.IsAsciiHexDigitLower(character));

    private static bool MatchesLocator(char alias, StudyGuideSourceReference source) =>
        (alias, source.Kind, source.Locator) switch
        {
            ('S', StudyGuideSourceKind.Transcript, StudyGuideTranscriptLocator t) =>
                HasId(t.TranscriptId) && HasId(t.SegmentId) && t.StartMs >= 0 && t.EndMs >= t.StartMs,
            ('P', StudyGuideSourceKind.PdfPage, StudyGuidePageLocator p) => HasId(p.AttachmentId) && p.Page >= 1,
            ('P', StudyGuideSourceKind.Slide, StudyGuideSlideLocator p) => HasId(p.AttachmentId) && p.Slide >= 1,
            ('P', StudyGuideSourceKind.AttachmentSection, StudyGuideAttachmentLocator p) =>
                HasId(p.AttachmentId) && HasId(p.SectionId),
            ('N', StudyGuideSourceKind.Note, StudyGuideNoteLocator n) => HasId(n.NoteId) && n.TimestampMs is null or >= 0,
            ('N', StudyGuideSourceKind.Bookmark, StudyGuideBookmarkLocator b) => HasId(b.BookmarkId) && b.TimestampMs >= 0,
            _ => false
        };

    private static bool HasId(string id) => !string.IsNullOrWhiteSpace(id);
}

public sealed record StudyGuideWindow(string Id, ImmutableArray<string> SourceAliases);
public sealed record StudyGuideModelFragment(string Alias, string Text);
public sealed record StudyGuideModelWindow(string WindowId, int SchemaVersion, string PromptVersion, int ContextTokens,
    ImmutableArray<StudyGuideModelFragment> Fragments);
public enum StudyGuideWindowStatus { Pending, Processed, Skipped, Failed }
public sealed record StudyGuideWindowOutcome(string WindowId, StudyGuideWindowStatus Status, string? Reason = null);

/// <summary>The generator declares the entire plan before reporting window outcomes.</summary>
public sealed class StudyGuideGenerationPlan
{
    private StudyGuideGenerationPlan(string snapshotHash, int contextTokens, ImmutableArray<StudyGuideWindow> windows)
    {
        SourceSnapshotHash = snapshotHash;
        ContextTokens = contextTokens;
        Windows = windows;
        Sha256 = StudyGuideSourceSnapshot.Hash(new { version = 1, snapshotHash, contextTokens, windows });
    }

    public string SourceSnapshotHash { get; }
    public string Sha256 { get; }
    public int ContextTokens { get; }
    public ImmutableArray<StudyGuideWindow> Windows { get; }

    public StudyGuideModelWindow ForModel(StudyGuideSourceSnapshot snapshot, string windowId)
    {
        if (snapshot.Sha256 != SourceSnapshotHash)
            throw new ArgumentException("The selected snapshot does not match the generation plan.", nameof(snapshot));
        var window = Windows.FirstOrDefault(entry => entry.Id == windowId)
            ?? throw new ArgumentException("Window is not part of the generation plan.", nameof(windowId));
        var fragments = snapshot.Fragments.ToDictionary(fragment => fragment.Alias, StringComparer.Ordinal);
        return new StudyGuideModelWindow(window.Id, StudyGuideContract.SchemaVersion, StudyGuideContract.PromptVersion,
            ContextTokens, window.SourceAliases.Select(alias => new StudyGuideModelFragment(alias, fragments[alias].Text))
                .ToImmutableArray());
    }

    public static StudyGuideGenerationPlan Create(StudyGuideSourceSnapshot snapshot, int contextTokens, IEnumerable<StudyGuideWindow> windows)
    {
        if (!StudyGuideContract.IsSupportedContext(contextTokens))
            throw new ArgumentOutOfRangeException(nameof(contextTokens), "Context exceeds the validated Study Guide limit.");

        var plan = windows.ToImmutableArray();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var aliases = snapshot.Fragments.Select(fragment => fragment.Alias).ToHashSet(StringComparer.Ordinal);
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var window in plan)
        {
            if (string.IsNullOrWhiteSpace(window.Id) || !ids.Add(window.Id) || window.SourceAliases.IsDefaultOrEmpty ||
                window.SourceAliases.Distinct(StringComparer.Ordinal).Count() != window.SourceAliases.Length ||
                window.SourceAliases.Any(alias => !aliases.Contains(alias)))
                throw new ArgumentException("Invalid window ID or alias list.", nameof(windows));
            covered.UnionWith(window.SourceAliases);
        }

        if (!covered.SetEquals(aliases))
            throw new ArgumentException("The plan must account for every selected fragment.", nameof(windows));

        return new StudyGuideGenerationPlan(snapshot.Sha256, contextTokens, plan);
    }
}
