using System.Collections.Immutable;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Data;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public sealed record StudyGuideTopic(string ChapterId, string Query);
public sealed record StudyGuideChapterEvidence(string ChapterId, string Query, ImmutableArray<string> Aliases)
{
    public bool RequiresVerification => Aliases.IsEmpty;
}

public enum StudyGuideSourceState { Unchanged, Changed, Missing, Unavailable }
public sealed record StudyGuideSourceComparison(StudyGuideMaterialVersion AtStart, StudyGuideMaterialVersion Current,
    StudyGuideSourceState State);

/// <summary>Creates the immutable context before a v2 job can call the generator.</summary>
public sealed class StudyGuideContextBuilder(
    IDbContextFactory<LectureCompanionDbContext> factory,
    DocumentTextExtractor extractor,
    RagIndexService rag,
    StudyGuideContextStore store)
{
    private readonly StudyGuideSourceReader _sources = new(factory, extractor);

    public async Task<StudyGuideJobContext> StartAsync(string jobId, StudyGuideSourceSelection selection,
        IEnumerable<StudyGuideTopic> topics, int contextTokens, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        if (!StudyGuideContract.IsSupportedContext(contextTokens))
            throw new ArgumentOutOfRangeException(nameof(contextTokens));

        ArgumentException.ThrowIfNullOrWhiteSpace(selection.LectureId);
        var materials = selection.Materials.IsDefault ? [] : selection.Materials;
        if (materials.Any(material => material is null || string.IsNullOrWhiteSpace(material.Id) || !Enum.IsDefined(material.Kind)))
            throw new ArgumentException("All selected materials require a recognized kind and ID.", nameof(selection));
        selection = selection with { Materials = materials.Distinct().OrderBy(item => item.Kind)
            .ThenBy(item => item.Id, StringComparer.Ordinal).ToImmutableArray() };

        var chapterTopics = topics.ToImmutableArray();
        if (chapterTopics.Any(topic => topic is null || string.IsNullOrWhiteSpace(topic.ChapterId) ||
                string.IsNullOrWhiteSpace(topic.Query)) ||
            chapterTopics.Select(topic => topic.ChapterId).Distinct(StringComparer.Ordinal).Count() != chapterTopics.Length)
            throw new ArgumentException("Topics require a unique chapter ID and query.", nameof(topics));

        var requestHash = StudyGuideContextStore.Hash(new { selection, chapterTopics, contextTokens });
        if (await store.TryReadAsync(jobId, ct) is { } existing)
            return MatchRequest(existing, requestHash);

        var captured = await _sources.CaptureAsync(selection, ct);
        if (captured.Fragments.IsEmpty)
            throw new StudyGuideNoSourcesException(captured.Notices);

        var snapshot = StudyGuideSourceSnapshot.Create(selection.LectureId, captured.Fragments);
        var plan = StudyGuideGenerationPlan.Create(snapshot, contextTokens, BuildWindows(snapshot));
        var chapters = ImmutableArray.CreateBuilder<StudyGuideChapterEvidence>(chapterTopics.Length);
        foreach (var topic in chapterTopics)
            chapters.Add(await SelectEvidenceAsync(snapshot, topic, ct));

        var candidate = new StudyGuideJobContext(jobId, requestHash, DateTimeOffset.UtcNow, captured.Selection, snapshot, plan,
            captured.Materials, captured.Notices, chapters.MoveToImmutable());

        // On concurrent starts, the atomic publication chooses one snapshot. All callers receive that same snapshot.
        return MatchRequest(await store.PublishAsync(candidate, ct), requestHash);
    }

    public async Task<IReadOnlyList<StudyGuideSourceComparison>> InspectSourcesAsync(string jobId,
        CancellationToken ct = default)
    {
        var original = await store.ReadAsync(jobId, ct);
        var now = await _sources.CaptureAsync(original.Selection, ct);
        var current = now.Materials.ToDictionary(item => item.Material);
        return original.Materials.Select(before =>
        {
            var after = current[before.Material];
            var state = after.Issue == "missing" ? StudyGuideSourceState.Missing :
                after.Sha256 is not null && before.Sha256 is not null && before.Sha256 != after.Sha256
                    ? StudyGuideSourceState.Changed :
                after.Issue is not null ? StudyGuideSourceState.Unavailable :
                after.Sha256 == before.Sha256 && after.Revision == before.Revision ? StudyGuideSourceState.Unchanged :
                StudyGuideSourceState.Changed;
            return new StudyGuideSourceComparison(before, after, state);
        }).ToArray();
    }

    internal async Task<StudyGuideJobContext> PinRemoteAsync(string jobId, string requestHash,
        CapturedStudyGuideSources captured, CancellationToken ct)
    {
        if (captured.Fragments.IsEmpty || !captured.Notices.IsEmpty || captured.Materials.Any(material => material.Issue is not null))
            throw new InvalidDataException("Remote source capture is incomplete.");
        var snapshot = StudyGuideSourceSnapshot.Create(captured.Selection.LectureId, captured.Fragments);
        var plan = StudyGuideGenerationPlan.Create(snapshot, StudyGuideContract.ValidatedContextTokens, BuildWindows(snapshot));
        var candidate = new StudyGuideJobContext(jobId, requestHash, DateTimeOffset.UtcNow, captured.Selection, snapshot, plan,
            captured.Materials, captured.Notices, []);
        return MatchRequest(await store.PublishAsync(candidate, ct), requestHash);
    }

    private async Task<StudyGuideChapterEvidence> SelectEvidenceAsync(StudyGuideSourceSnapshot snapshot,
        StudyGuideTopic topic, CancellationToken ct)
    {
        const int maxEvidence = 8;
        var tokens = RagEvidence.ContentTokens(topic.Query);
        if (tokens.Count == 0)
            return new(topic.ChapterId, topic.Query, []);

        var indexed = snapshot.Fragments.Select(fragment => (Fragment: fragment, Id: IndexDocumentId(fragment.Reference)))
            .Where(item => item.Id is not null)
            .GroupBy(item => item.Id!, StringComparer.Ordinal).ToDictionary(
                group => group.Key, group => group.Select(item => item.Fragment).ToArray(), StringComparer.Ordinal);
        var matching = new Dictionary<string, StudyGuideSourceFragment[]>(StringComparer.Ordinal);
        var hits = await rag.SearchSelectedAsync(new RagQuery(topic.Query, Limit: 40), indexed.Keys.ToArray(), hit =>
        {
            if (hit.Origin != AiChatOrigins.Course || !indexed.TryGetValue(hit.DocumentId, out var fragments))
                return false;
            var verified = MatchIndexedHit(hit, fragments).ToArray();
            if (verified.Length == 0)
                return false;
            matching.Add(hit.ChunkId, verified);
            return true;
        }, ct);

        var aliases = new List<string>(maxEvidence);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var hit in hits)
        {
            foreach (var fragment in matching[hit.ChunkId])
                if (RagEvidence.IsSupported(topic.Query, hit with { Text = fragment.Text, FtsMatch = false }))
                    Add(fragment);
        }

        // If a fragment isn't indexed yet, lexical ranking still operates on the frozen text only.
        if (aliases.Count < maxEvidence)
        {
            var embedder = new HashedTextEmbedder();
            var query = embedder.Embed(topic.Query);
            foreach (var fragment in snapshot.Fragments
                         .Where(item => tokens.Any(token => RagText.Normalize(item.Text).Contains(token, StringComparison.Ordinal)))
                         .Select(item => (Fragment: item, Score: HashedTextEmbedder.Cosine(query, embedder.Embed(item.Text))))
                         .OrderByDescending(item => item.Score).ThenBy(item => item.Fragment.Alias, StringComparer.Ordinal)
                         .Take(maxEvidence).Select(item => item.Fragment))
                Add(fragment);
        }

        return new(topic.ChapterId, topic.Query, aliases.ToImmutableArray());

        void Add(StudyGuideSourceFragment fragment)
        {
            if (aliases.Count < maxEvidence && hashes.Add(fragment.TextSha256))
                aliases.Add(fragment.Alias);
        }
    }

    private static IEnumerable<StudyGuideSourceFragment> MatchIndexedHit(RagHit hit,
        StudyGuideSourceFragment[] fragments)
    {
        var matchingOwner = fragments.Where(fragment =>
            fragment.Reference.SourceId == hit.SourceId && fragment.Reference.LectureId == hit.LectureId &&
            fragment.Reference.CourseId == hit.CourseId).ToArray();
        if (hit.SourceType == RagSourceTypes.Transcript)
        {
            var matched = new List<StudyGuideSourceFragment>();
            foreach (var segment in hit.SourceSegmentIds)
            {
                var parts = matchingOwner.Where(fragment =>
                    fragment.Reference.Locator is StudyGuideTranscriptLocator locator && locator.SegmentId == segment).ToArray();
                if (parts.Length != 1)
                    return [];
                matched.Add(parts[0]);
            }

            return matched.Count > 0 &&
                   ((StudyGuideTranscriptLocator)matched[0].Reference.Locator).StartMs == hit.StartMs &&
                   ((StudyGuideTranscriptLocator)matched[^1].Reference.Locator).EndMs == hit.EndMs &&
                   string.Join(' ', matched.Select(fragment => fragment.Text)) == hit.Text.Trim() ? matched : [];
        }

        return matchingOwner.Where(fragment => fragment.Text == hit.Text.Trim() && (fragment.Reference.Locator switch
        {
            StudyGuidePageLocator page => hit.Page == page.Page,
            StudyGuideSlideLocator slide => hit.Page == slide.Slide,
            StudyGuideNoteLocator note => hit.StartMs == note.TimestampMs,
            StudyGuideAttachmentLocator => hit.Page is null,
            _ => false
        }));
    }

    private static string? IndexDocumentId(StudyGuideSourceReference reference) => reference.Kind switch
    {
        StudyGuideSourceKind.Transcript => RagIndexService.StudyGuideDocumentId(RagSourceTypes.Transcript, reference.SourceId),
        StudyGuideSourceKind.Note => RagIndexService.StudyGuideDocumentId(RagSourceTypes.Note, reference.SourceId),
        StudyGuideSourceKind.Bookmark => null,
        _ => RagIndexService.StudyGuideDocumentId(RagSourceTypes.Attachment, reference.SourceId)
    };

    private static IEnumerable<StudyGuideWindow> BuildWindows(StudyGuideSourceSnapshot snapshot)
    {
        // This is a deterministic fragment partition. AS-05 applies the tokenizer and reserves prompt/output capacity.
        const int windowChars = 2400;
        var aliases = ImmutableArray.CreateBuilder<string>();
        var characters = 0;
        var ordinal = 0;
        foreach (var fragment in snapshot.Fragments.OrderBy(item => item.Reference.Kind)
                     .ThenBy(item => int.Parse(item.Alias.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture)))
        {
            if (characters + fragment.Text.Length > windowChars && aliases.Count > 0)
            {
                yield return new(FormattableString.Invariant($"window-{++ordinal}"), aliases.ToImmutable());
                aliases.Clear();
                characters = 0;
            }
            aliases.Add(fragment.Alias);
            characters += fragment.Text.Length;
        }

        if (aliases.Count > 0)
            yield return new(FormattableString.Invariant($"window-{++ordinal}"), aliases.ToImmutable());
    }

    private static StudyGuideJobContext MatchRequest(StudyGuideJobContext context, string requestHash) =>
        context.RequestSha256 == requestHash ? context :
            throw new InvalidOperationException("The job already owns a snapshot for a different request.");
}

public sealed class StudyGuideNoSourcesException(ImmutableArray<StudyGuideSourceNotice> notices)
    : InvalidOperationException("No selected source could be verified.")
{
    public ImmutableArray<StudyGuideSourceNotice> Notices { get; } = notices;
}
