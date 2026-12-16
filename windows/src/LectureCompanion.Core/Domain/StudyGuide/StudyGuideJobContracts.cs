using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace LectureCompanion.Core.Domain.StudyGuide;

public sealed record StudyGuideOptions(bool IncludePracticalExamples = true, bool IncludeDiagrams = true,
    bool IncludeTables = true,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FullDetail = null)
{
    [JsonIgnore] public bool Detailed => FullDetail ?? true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IncludeExercises => false;
}

public sealed record StudyGuideProgress(ImmutableArray<StudyGuideWindowOutcome> Windows);

public sealed record StudyGuideWindowExclusion(string WindowId, string Reason);

/// <summary>Portable, hash-checked projection of the AS-04 checkpoint for the loopback worker.</summary>
public sealed record StudyGuideFrozenContext(string LectureId, string SnapshotSha256, string PlanSha256, int ContextTokens,
    ImmutableArray<StudyGuideSourceFragment> Fragments, ImmutableArray<StudyGuideWindow> Windows,
    ImmutableArray<StudyGuideTopicEvidence> Evidence)
{
    public (StudyGuideSourceSnapshot Snapshot, StudyGuideGenerationPlan Plan) Verify()
    {
        if (Fragments.IsDefaultOrEmpty || Windows.IsDefaultOrEmpty || Evidence.IsDefault ||
            Fragments.Any(item => item is null || item.Reference is null || item.Text is null || item.Alias is null ||
                item.Reference.SourceSha256 is null) || Windows.Any(item => item is null))
            throw new InvalidDataException("Contextul surselor este incomplet.");
        var snapshot = StudyGuideSourceSnapshot.Create(LectureId, Fragments);
        var plan = StudyGuideGenerationPlan.Create(snapshot, ContextTokens, Windows);
        var aliases = snapshot.Fragments.Select(fragment => fragment.Alias).ToHashSet(StringComparer.Ordinal);
        if (snapshot.Sha256 != SnapshotSha256 || plan.Sha256 != PlanSha256 ||
            Evidence.Any(item => item is null || string.IsNullOrWhiteSpace(item.ChapterId) ||
                string.IsNullOrWhiteSpace(item.Query) || item.Aliases.IsDefault ||
                item.Aliases.Any(alias => !aliases.Contains(alias))) ||
            Evidence.Select(item => item.ChapterId).Distinct(StringComparer.Ordinal).Count() != Evidence.Length)
            throw new InvalidDataException("Contextul surselor sau planul nu corespunde capturii originale.");
        return (snapshot, plan);
    }
}

public sealed record StudyGuideTopicEvidence(string ChapterId, string Query, ImmutableArray<string> Aliases);
public sealed record StudyGuideJobRequest(string JobId, string Title, string ModelId, StudyGuideFrozenContext Context,
    StudyGuideOptions Options, ImmutableArray<StudyGuideWindowExclusion> Exclusions, AiExecutionOptions? Execution = null)
{
    public const string DefaultModel = "qwen2.5-3b-instruct-q4_k_m";

    public (StudyGuideSourceSnapshot Snapshot, StudyGuideGenerationPlan Plan) Verify()
    {
        if (!Guid.TryParseExact(JobId, "D", out _) || string.IsNullOrWhiteSpace(Title) || Title.Length > 180 ||
            string.IsNullOrWhiteSpace(ModelId) || Context is null || Options is null || Exclusions.IsDefault ||
            Execution is { } execution && (!Enum.IsDefined(execution.Mode) || execution.GpuLayers is < 0 or > 999))
            throw new InvalidDataException("Cererea de generare v2 este invalidă.");
        var frozen = Context.Verify();
        var ids = frozen.Plan.Windows.Select(window => window.Id).ToHashSet(StringComparer.Ordinal);
        if (Exclusions.Any(item => item is null || !ids.Contains(item.WindowId) ||
            string.IsNullOrWhiteSpace(item.Reason) || item.Reason.Length > 280 ||
            item.Reason.Any(char.IsControl) || item.Reason.Contains("://", StringComparison.Ordinal)) ||
            Exclusions.Select(item => item.WindowId).Distinct(StringComparer.Ordinal).Count() != Exclusions.Length ||
            Exclusions.Length == ids.Count)
            throw new InvalidDataException("Omiterea ferestrelor necesită ID valid, motiv explicit și surse rămase pentru generare.");
        return frozen;
    }
}

public sealed record StudyGuideRevisionRequest(string ChapterId);
public sealed record StudyGuideChapterTrace(string ChapterId, ImmutableArray<string> WindowIds,
    ImmutableArray<string> SourceAliases);
public sealed record StudyGuideRunMetrics(long WallMs, long LoadMs, long ModelMs, long? FirstTokenMs, int OutputPieces,
    double? PiecesPerSecond, long? PeakRamBytes, long? PeakVramBytes, int ModelCalls, int ValidationFailures,
    int Repairs, int MappedWindows, int SkippedWindows, int SelectedFragments, int CoveredFragments,
    int CourseElements, int UncitedCourseElements, int DuplicateBlocksRemoved, int Formulas, int Tables, int Diagrams);

public sealed record StudyGuideJobResult(string SnapshotJobId, string? ParentJobId, string? RevisedChapterId,
    string ModelId, string Quantization, string Runtime, StudyGuideOptions Options, string DocumentEnvelope,
    ImmutableArray<StudyGuideChapterTrace> Chapters, ImmutableArray<string> Warnings, StudyGuideRunMetrics Metrics);
