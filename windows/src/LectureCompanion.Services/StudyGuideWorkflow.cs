using System.Collections.Immutable;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.Services;

public sealed record StudyGuideStart(string Title, StudyGuideSourceSelection Sources, ImmutableArray<StudyGuideTopic> Topics,
    StudyGuideOptions? Options = null, string? ModelId = null, int ContextTokens = StudyGuideContract.ValidatedContextTokens,
    ImmutableArray<StudyGuideWindowExclusion> Exclusions = default, AiExecutionOptions? Execution = null);

public sealed record StudyGuideStarted(AiJobCreated Job, string SnapshotSha256, ImmutableArray<StudyGuideSourceNotice> Notices);
public sealed record StudyGuidePreview(StudyGuideJobResult Result, ValidatedStudyGuide Document,
    ImmutableArray<StudyGuideSourceNotice> SourceNotices)
{
    internal StudyGuideJobContext? SourceContext { get; init; }
    internal StudyGuideAcademicAssessment AcademicAssessment => StudyGuideAcademicReview.Assess(Document,
        SourceContext!.Snapshot, Result.Options.IncludeTables);
}

/// <summary>Windows workflow. Captures selected materials before sending any job to the existing loopback worker.</summary>
public sealed class StudyGuideWorkflow(StudyGuideContextBuilder builder, StudyGuideContextStore store, IStudyGuideJobClient client)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<StudyGuideStarted> StartAsync(StudyGuideStart start, string? jobId = null, CancellationToken ct = default)
    {
        jobId ??= UuidV7.NewId();
        if (!Guid.TryParseExact(jobId, "D", out _) || string.IsNullOrWhiteSpace(start.Title) || start.Title.Length > 180)
            throw new ArgumentException("ID-ul jobului sau titlul este invalid.", nameof(start));

        var pinned = await builder.StartAsync(jobId, start.Sources, start.Topics.IsDefault ? [] : start.Topics,
            start.ContextTokens, ct);
        return await SubmitAsync(pinned, start, client.StartStudyGuideAsync, ct);
    }

    internal Task<StudyGuideStarted> StartRemoteAsync(StudyGuideJobContext pinned, StudyGuideOptions options,
        LocalAiClient local, CancellationToken ct) =>
        SubmitAsync(pinned, new("Suport de curs", pinned.Selection, [], options), local.StartRemoteStudyGuideAsync, ct);

    private static async Task<StudyGuideStarted> SubmitAsync(StudyGuideJobContext pinned, StudyGuideStart start,
        Func<StudyGuideJobRequest, CancellationToken, Task<AiJobCreated>> submit, CancellationToken ct)
    {
        var jobId = pinned.JobId;
        var frozen = new StudyGuideFrozenContext(pinned.Snapshot.LectureId, pinned.Snapshot.Sha256, pinned.Plan.Sha256,
            pinned.Plan.ContextTokens, pinned.Snapshot.Fragments, pinned.Plan.Windows,
            pinned.Chapters.Select(chapter => new StudyGuideTopicEvidence(chapter.ChapterId, chapter.Query, chapter.Aliases))
                .ToImmutableArray());
        var request = new StudyGuideJobRequest(jobId, start.Title, start.ModelId ?? StudyGuideJobRequest.DefaultModel,
            frozen, start.Options ?? new(), start.Exclusions.IsDefault ? [] : start.Exclusions, start.Execution);
        request.Verify();
        var job = await submit(request, ct);
        if (job.JobId != jobId)
            throw new InvalidDataException("ID-ul primit de la generator nu corespunde capturii surselor.");
        return new(job, pinned.Snapshot.Sha256, pinned.Notices);
    }

    public Task<AiJobCreated> RegenerateChapterAsync(string parentJobId, string chapterId, CancellationToken ct = default) =>
        client.RegenerateStudyGuideChapterAsync(parentJobId, chapterId, ct);

    public async Task<StudyGuidePreview?> ReadAsync(string jobId, CancellationToken ct = default)
    {
        var json = await client.GetResultJsonAsync(jobId, ct);
        if (json is null)
            return null;
        var result = JsonSerializer.Deserialize<StudyGuideJobResult>(json, Json) ??
            throw new InvalidDataException("Rezultatul v2 este invalid.");
        return await ValidateResultAsync(result, ct);
    }

    internal async Task<StudyGuidePreview> ValidateResultAsync(StudyGuideJobResult result, CancellationToken ct)
    {
        var pinned = await store.ReadAsync(result.SnapshotJobId, ct);
        var document = StudyGuideContract.ReadV2(result.DocumentEnvelope, pinned.Snapshot, pinned.Plan).Value ??
            throw new InvalidDataException("Documentul v2 nu corespunde snapshot-ului fixat.");
        return new(result, document, pinned.Notices) { SourceContext = pinned };
    }
}
