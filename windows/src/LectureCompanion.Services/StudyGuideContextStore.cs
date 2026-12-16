using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.Services;

public sealed record StudyGuideChapterContext(string ChapterId, string SnapshotSha256,
    ImmutableArray<StudyGuideModelFragment> Fragments)
{
    public bool RequiresVerification => Fragments.IsEmpty;
}

public sealed record StudyGuideCoverage(int PlannedWindows, int ProcessedWindows, int SkippedWindows,
    int FailedWindows, int PendingWindows, int CoveredFragments, int SelectedFragments);

public sealed class StudyGuideJobContext
{
    internal StudyGuideJobContext(string jobId, string requestSha256, DateTimeOffset createdUtc,
        StudyGuideSourceSelection selection, StudyGuideSourceSnapshot snapshot, StudyGuideGenerationPlan plan,
        ImmutableArray<StudyGuideMaterialVersion> materials, ImmutableArray<StudyGuideSourceNotice> notices,
        ImmutableArray<StudyGuideChapterEvidence> chapters)
    {
        JobId = jobId;
        RequestSha256 = requestSha256;
        CreatedUtc = createdUtc;
        Selection = selection;
        Snapshot = snapshot;
        Plan = plan;
        Materials = materials;
        Notices = notices;
        Chapters = chapters;
    }

    public string JobId { get; }
    public string RequestSha256 { get; }
    public DateTimeOffset CreatedUtc { get; }
    public StudyGuideSourceSelection Selection { get; }
    public StudyGuideSourceSnapshot Snapshot { get; }
    public StudyGuideGenerationPlan Plan { get; }
    public ImmutableArray<StudyGuideMaterialVersion> Materials { get; }
    public ImmutableArray<StudyGuideSourceNotice> Notices { get; }
    public ImmutableArray<StudyGuideChapterEvidence> Chapters { get; }

    public StudyGuideModelWindow ForWindow(string windowId) => Plan.ForModel(Snapshot, windowId);

    public StudyGuideChapterContext ForChapter(string chapterId)
    {
        var aliases = Chapter(chapterId).Aliases;
        var fragments = Snapshot.Fragments.ToDictionary(fragment => fragment.Alias, StringComparer.Ordinal);
        return new(chapterId, Snapshot.Sha256, aliases.Select(alias => new StudyGuideModelFragment(alias, fragments[alias].Text))
            .ToImmutableArray());
    }

    public ImmutableArray<StudyGuideSourceFragment> ResolveChapterCitations(string chapterId, IEnumerable<string> aliases)
    {
        var allowed = Chapter(chapterId).Aliases.ToHashSet(StringComparer.Ordinal);
        var requested = aliases.Distinct(StringComparer.Ordinal).ToArray();
        if (requested.Any(alias => !allowed.Contains(alias)))
            throw new InvalidDataException("A chapter citation does not belong to its frozen evidence set.");
        var fragments = Snapshot.Fragments.ToDictionary(fragment => fragment.Alias, StringComparer.Ordinal);
        return requested.Select(alias => fragments[alias]).ToImmutableArray();
    }

    public StudyGuideCoverage MeasureCoverage(IEnumerable<StudyGuideWindowOutcome> outcomes)
    {
        var ids = Plan.Windows.Select(window => window.Id).ToHashSet(StringComparer.Ordinal);
        var ledger = new Dictionary<string, StudyGuideWindowStatus>(StringComparer.Ordinal);
        foreach (var outcome in outcomes)
        {
            if (!ids.Contains(outcome.WindowId) || !Enum.IsDefined(outcome.Status) ||
                (outcome.Status == StudyGuideWindowStatus.Skipped && string.IsNullOrWhiteSpace(outcome.Reason)) ||
                !ledger.TryAdd(outcome.WindowId, outcome.Status))
                throw new InvalidDataException("Invalid window outcome or missing skip reason.");
        }

        int Count(StudyGuideWindowStatus status) => ledger.Values.Count(value => value == status);
        var covered = Plan.Windows.Where(window => ledger.GetValueOrDefault(window.Id) == StudyGuideWindowStatus.Processed)
            .SelectMany(window => window.SourceAliases).Distinct(StringComparer.Ordinal).Count();
        return new(Plan.Windows.Length, Count(StudyGuideWindowStatus.Processed), Count(StudyGuideWindowStatus.Skipped),
            Count(StudyGuideWindowStatus.Failed), Plan.Windows.Length - ledger.Count + Count(StudyGuideWindowStatus.Pending),
            covered, Snapshot.Fragments.Length);
    }

    private StudyGuideChapterEvidence Chapter(string chapterId) =>
        Chapters.SingleOrDefault(chapter => chapter.ChapterId == chapterId)
        ?? throw new ArgumentException("The chapter is not part of this job.", nameof(chapterId));
}

public sealed record StudyGuideSourceOperation(string OperationId, string Kind, string ChapterId, string SnapshotSha256,
    DateTimeOffset CreatedUtc, ImmutableArray<string> ReferenceIds);

/// <summary>Local, write-once context and chapter provenance under the existing application profile.</summary>
public sealed class StudyGuideContextStore(IAppPaths paths)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private sealed record Payload(string JobId, string RequestSha256, DateTimeOffset CreatedUtc,
        StudyGuideSourceSelection Selection, string SnapshotSha256, string PlanSha256, int ContextTokens,
        ImmutableArray<StudyGuideSourceFragment> Fragments, ImmutableArray<StudyGuideWindow> Windows,
        ImmutableArray<StudyGuideMaterialVersion> Materials, ImmutableArray<StudyGuideSourceNotice> Notices,
        ImmutableArray<StudyGuideChapterEvidence> Chapters);

    private sealed record Envelope(int Version, string PayloadSha256, Payload Context);

    internal static string Hash<T>(T value) => StudyGuideSourceFragment.HashText(JsonSerializer.Serialize(value, JsonOptions));

    internal async Task<StudyGuideJobContext> PublishAsync(StudyGuideJobContext context, CancellationToken ct)
    {
        var payload = new Payload(context.JobId, context.RequestSha256, context.CreatedUtc, context.Selection,
            context.Snapshot.Sha256, context.Plan.Sha256,
            context.Plan.ContextTokens, context.Snapshot.Fragments, context.Plan.Windows,
            context.Materials, context.Notices, context.Chapters);

        var envelope = new Envelope(1, Hash(payload), payload);
        return await WriteOnceAsync(CheckpointPath(context.JobId), envelope, ct) ? context : await ReadAsync(context.JobId, ct);
    }

    public async Task<StudyGuideJobContext> ReadAsync(string jobId, CancellationToken ct = default) =>
        await TryReadAsync(jobId, ct) ?? throw new FileNotFoundException("No source snapshot is pinned for this job.");

    internal async Task<StudyGuideJobContext?> TryReadAsync(string jobId, CancellationToken ct)
    {
        Envelope? envelope;
        try
        {
            envelope = await ReadFileAsync<Envelope>(CheckpointPath(jobId), ct);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        try
        {
            if (envelope is not { Version: 1, Context: { } payload } || payload.JobId != jobId ||
                envelope.PayloadSha256 != Hash(payload))
                throw new InvalidDataException("The job context version, identity or checksum is invalid.");

            var snapshot = StudyGuideSourceSnapshot.Create(payload.Selection.LectureId, payload.Fragments);
            var plan = StudyGuideGenerationPlan.Create(snapshot, payload.ContextTokens, payload.Windows);
            var aliases = snapshot.Fragments.Select(fragment => fragment.Alias).ToHashSet(StringComparer.Ordinal);
            if (snapshot.Sha256 != payload.SnapshotSha256 || plan.Sha256 != payload.PlanSha256 ||
                payload.Chapters.Any(chapter => chapter.Aliases.IsDefault || chapter.Aliases.Any(alias => !aliases.Contains(alias))))
                throw new InvalidDataException("The saved plan, chapter evidence or snapshot is invalid.");

            return new(jobId, payload.RequestSha256, payload.CreatedUtc, payload.Selection, snapshot, plan,
                payload.Materials, payload.Notices, payload.Chapters);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NullReferenceException)
        {
            throw new InvalidDataException("The saved source snapshot or plan is invalid.", ex);
        }
    }

    public async Task<StudyGuideChapterContext> PrepareRegenerationAsync(string jobId, string chapterId,
        string operationId, CancellationToken ct = default)
    {
        var context = await ReadAsync(jobId, ct);
        var chapter = context.ForChapter(chapterId);
        await AppendOperationAsync(context, operationId, "regeneration_requested", chapterId,
            chapter.Fragments.Select(fragment => fragment.Alias), ct);
        return chapter;
    }

    public async Task RecordChapterCitationsAsync(string jobId, string chapterId, string operationId,
        ValidatedStudyGuide result, CancellationToken ct = default)
    {
        var context = await ReadAsync(jobId, ct);
        if (result.Document.SourceSnapshotHash != context.Snapshot.Sha256)
            throw new InvalidDataException("The generated document does not use this job's snapshot.");
        var chapter = result.Document.Chapters.SingleOrDefault(item => item.Id == chapterId)
            ?? throw new ArgumentException("The validated result does not contain this chapter.", nameof(chapterId));
        var aliasesByReference = context.Snapshot.Fragments.ToDictionary(fragment => fragment.Reference.Id,
            fragment => fragment.Alias, StringComparer.Ordinal);
        var aliases = chapter.ReferenceIds.Select(id => aliasesByReference[id]);
        await AppendOperationAsync(context, operationId, "citations_recorded", chapterId, aliases, ct);
    }

    public async Task<ImmutableArray<StudyGuideSourceOperation>> ReadHistoryAsync(string jobId, CancellationToken ct = default)
    {
        var context = await ReadAsync(jobId, ct);
        var directory = HistoryDirectory(jobId);
        if (!Directory.Exists(directory))
            return [];

        var operations = new List<StudyGuideSourceOperation>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            var operation = await ReadFileAsync<StudyGuideSourceOperation>(file, ct);
            if (operation is null || operation.SnapshotSha256 != context.Snapshot.Sha256 ||
                Path.GetFileNameWithoutExtension(file) != StudyGuideSourceFragment.HashText(operation.OperationId))
                throw new InvalidDataException("Invalid study guide source history.");
            operations.Add(operation);
        }

        return operations.OrderBy(operation => operation.CreatedUtc)
            .ThenBy(operation => operation.OperationId, StringComparer.Ordinal).ToImmutableArray();
    }

    private async Task AppendOperationAsync(StudyGuideJobContext context, string operationId, string kind, string chapterId,
        IEnumerable<string> aliases, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        var references = context.ResolveChapterCitations(chapterId, aliases).Select(fragment => fragment.Reference.Id)
            .ToImmutableArray();
        var operation = new StudyGuideSourceOperation(operationId, kind, chapterId, context.Snapshot.Sha256,
            DateTimeOffset.UtcNow, references);
        var target = Path.Combine(HistoryDirectory(context.JobId), StudyGuideSourceFragment.HashText(operationId) + ".json");
        if (await WriteOnceAsync(target, operation, ct))
            return;

        var existing = await ReadFileAsync<StudyGuideSourceOperation>(target, ct);
        if (existing is null || existing.OperationId != operation.OperationId || existing.Kind != operation.Kind ||
            existing.ChapterId != operation.ChapterId || existing.SnapshotSha256 != operation.SnapshotSha256 ||
            !existing.ReferenceIds.SequenceEqual(operation.ReferenceIds))
            throw new InvalidOperationException("The operation ID has already been used with different provenance.");
    }

    private static async Task<T?> ReadFileAsync<T>(string target, CancellationToken ct)
    {
        try
        {
            await using var stream = File.OpenRead(target);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, ct);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid study guide context data.", ex);
        }
    }

    private static async Task<bool> WriteOnceAsync<T>(string target, T value, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, value, JsonOptions, ct);
                await stream.FlushAsync(ct);
                stream.Flush(flushToDisk: true);
            }

            ct.ThrowIfCancellationRequested();
            File.Move(temp, target);
            return true;
        }
        catch (IOException) when (File.Exists(target))
        {
            return false;
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private string CheckpointPath(string jobId) => Path.Combine(JobDirectory(jobId), "context.json");
    private string HistoryDirectory(string jobId) => Path.Combine(JobDirectory(jobId), "history");

    private string JobDirectory(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        return Path.Combine(paths.RootDirectory, "ai-studio", "source-context", StudyGuideSourceFragment.HashText(jobId));
    }
}
