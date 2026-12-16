using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LectureCompanion.Core.Domain.StudyGuide;

public sealed class ValidatedStudyGuide
{
    internal ValidatedStudyGuide(StudyGuideDocumentV2 document, StudyGuidePersistenceV2 persistence)
    {
        Document = document;
        Persistence = persistence;
    }

    public StudyGuideDocumentV2 Document { get; }
    public ImmutableArray<StudyGuideWindowOutcome> Windows => Persistence.Windows;
    internal StudyGuidePersistenceV2 Persistence { get; }
}

public sealed record StudyGuideValidationResult(
    ValidatedStudyGuide? Value, ImmutableArray<StudyGuideValidationIssue> Issues);

internal sealed record StudyGuidePersistenceV2(
    int SchemaVersion,
    string PromptVersion,
    string SourceSnapshotHash,
    string GenerationPlanHash,
    ImmutableArray<StudyGuideWindowOutcome> Windows,
    JsonElement Wire);

/// <summary>Versioned, model-independent boundary from generated JSON to exportable content.</summary>
public static class StudyGuideContract
{
    public const int SchemaVersion = 2;
    public const string PromptVersion = "study-guide-v2";
    public const int ValidatedContextTokens = 8192;

    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        AllowDuplicateProperties = false,
        MaxDepth = 32
    };

    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web)
    {
        AllowOutOfOrderMetadataProperties = true,
        PropertyNameCaseInsensitive = false,
        Converters = { new WireIntegerConverter() }
    };

    private static readonly JsonSerializerOptions StoreOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter<StudyGuideWindowStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static bool IsSupportedContext(int tokens) => tokens is > 0 and <= ValidatedContextTokens;

    public static StudyGuideValidationResult Validate(string json, StudyGuideSourceSnapshot snapshot,
        StudyGuideGenerationPlan plan, ImmutableArray<StudyGuideWindowOutcome> windows)
    {
        if (ValidateWindows(snapshot, plan, windows) is { } coverageIssue)
            return Failed(coverageIssue);

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(json, ParseOptions);
        }
        catch (JsonException)
        {
            return Failed(new(StudyGuideValidationStage.JsonSyntax, "$", "invalid_json"));
        }

        using (parsed)
        {
            var root = parsed.RootElement;
            if (StudyGuideWireSchema.Validate(root) is { } schemaIssue)
                return Failed(schemaIssue);

            StudyGuideWireV2 wire;
            try
            {
                wire = root.Deserialize<StudyGuideWireV2>(WireOptions)!;
            }
            catch (JsonException)
            {
                return Failed(new(StudyGuideValidationStage.WireSchema, "$", "wire_deserialization"));
            }

            var processedWindows = windows.Where(window => window.Status == StudyGuideWindowStatus.Processed)
                .Select(window => window.WindowId).ToHashSet(StringComparer.Ordinal);
            var processedAliases = plan.Windows.Where(window => processedWindows.Contains(window.Id))
                .SelectMany(window => window.SourceAliases).ToHashSet(StringComparer.Ordinal);
            var normalizer = new StudyGuideNormalizer(snapshot, processedAliases);
            var document = normalizer.Normalize(wire, root);
            if (normalizer.Issues.Count != 0)
                return new(null, normalizer.Issues.ToImmutableArray());

            var persistence = new StudyGuidePersistenceV2(SchemaVersion, PromptVersion, snapshot.Sha256,
                plan.Sha256, windows, root.Clone());
            return new(new ValidatedStudyGuide(document, persistence), []);
        }
    }

    /// <summary>The caller owns inference. A failed content attempt gets at most one repair.</summary>
    public static async Task<StudyGuideValidationResult> ValidateWithRepairAsync(string json,
        StudyGuideSourceSnapshot snapshot, StudyGuideGenerationPlan plan, ImmutableArray<StudyGuideWindowOutcome> windows,
        Func<string, ImmutableArray<StudyGuideValidationIssue>, CancellationToken, Task<string>> repair,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var original = Validate(json, snapshot, plan, windows);
        if (original.Value is not null || original.Issues.Any(issue => issue.Stage == StudyGuideValidationStage.Coverage))
            return original;
        cancellationToken.ThrowIfCancellationRequested();
        var corrected = await repair(json, original.Issues, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return Validate(corrected, snapshot, plan, windows);
    }

    public static string Serialize(ValidatedStudyGuide result) =>
        JsonSerializer.Serialize(result.Persistence, StoreOptions);

    /// <summary>Reads v2 using the original trusted snapshot and plan. Existing v1 records use their legacy reader.</summary>
    public static StudyGuideValidationResult ReadV2(string json, StudyGuideSourceSnapshot snapshot,
        StudyGuideGenerationPlan plan)
    {
        StudyGuidePersistenceV2? envelope;
        try
        {
            using var parsed = JsonDocument.Parse(json, ParseOptions);
            envelope = parsed.RootElement.Deserialize<StudyGuidePersistenceV2>(StoreOptions);
        }
        catch (JsonException)
        {
            return Failed(new(StudyGuideValidationStage.Persistence, "$", "invalid_envelope"));
        }

        if (envelope is null || envelope.SchemaVersion != SchemaVersion || envelope.PromptVersion != PromptVersion)
            return Failed(new(StudyGuideValidationStage.Persistence, "$", "unsupported_version"));
        if (envelope.SourceSnapshotHash != snapshot.Sha256 || envelope.GenerationPlanHash != plan.Sha256)
            return Failed(new(StudyGuideValidationStage.Persistence, "$", "snapshot_or_plan_mismatch"));
        if (envelope.Wire.ValueKind != JsonValueKind.Object)
            return Failed(new(StudyGuideValidationStage.Persistence, "$.wire", "invalid_envelope"));

        return Validate(envelope.Wire.GetRawText(), snapshot, plan, envelope.Windows);
    }

    private static StudyGuideValidationIssue? ValidateWindows(StudyGuideSourceSnapshot snapshot,
        StudyGuideGenerationPlan plan, ImmutableArray<StudyGuideWindowOutcome> windows)
    {
        if (plan.SourceSnapshotHash != snapshot.Sha256)
            return CoverageIssue("plan_snapshot_mismatch");
        if (windows.IsDefaultOrEmpty || windows.Length != plan.Windows.Length)
            return CoverageIssue("missing_or_extra_window_outcome");

        var pending = plan.Windows.Select(window => window.Id).ToHashSet(StringComparer.Ordinal);
        var processed = false;
        foreach (var window in windows)
        {
            if (window is null || !pending.Remove(window.WindowId))
                return CoverageIssue("unknown_or_duplicate_window");
            switch (window.Status)
            {
                case StudyGuideWindowStatus.Processed:
                    processed = true;
                    break;
                case StudyGuideWindowStatus.Skipped when !string.IsNullOrWhiteSpace(window.Reason):
                    break;
                case StudyGuideWindowStatus.Skipped:
                    return CoverageIssue("skipped_window_needs_reason");
                case StudyGuideWindowStatus.Failed:
                    return CoverageIssue("failed_window");
                default:
                    return CoverageIssue("pending_or_invalid_window");
            }
        }

        return processed ? null : CoverageIssue("no_processed_windows");
    }

    private static StudyGuideValidationIssue CoverageIssue(string code) =>
        new(StudyGuideValidationStage.Coverage, "$.windows", code);

    private static StudyGuideValidationResult Failed(StudyGuideValidationIssue issue) => new(null, [issue]);

    // JSON Schema integers include 2.0 and 2e0. The v2 schema bounds every integer before this conversion.
    private sealed class WireIntegerConverter : JsonConverter<int>
    {
        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetDecimal(out var number) &&
                decimal.Truncate(number) == number && number is >= int.MinValue and <= int.MaxValue)
                return (int)number;
            throw new JsonException("Invalid Study Guide integer.");
        }

        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) =>
            writer.WriteNumberValue(value);
    }
}
