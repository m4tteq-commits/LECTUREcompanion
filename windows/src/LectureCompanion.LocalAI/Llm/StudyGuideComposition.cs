using System.Collections.Immutable;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.LocalAI.Llm;

internal sealed record StudyGuidePlannedChapter(string Id, int Order, string Title, ImmutableArray<string> Windows);

internal static class StudyGuideComposition
{
    internal static ImmutableArray<StudyGuidePlannedChapter> Outline(StudyGuideJobRequest request,
        IReadOnlyList<StudyGuideMapCheckpoint> mapped)
    {
        var groups = new List<(string Key, string Title, List<string> Windows)>();
        foreach (var window in mapped.Where(entry => entry.Outcome.Status == StudyGuideWindowStatus.Processed))
        {
            var title = window.Items[0].Topic;
            var aliases = window.Items.Select(item => item.Alias).ToHashSet(StringComparer.Ordinal);
            var topic = request.Context.Evidence.OrderByDescending(item => item.Aliases.Count(aliases.Contains))
                .FirstOrDefault(item => item.Aliases.Any(aliases.Contains));
            var key = topic is null ? "literal:" + title.ToUpperInvariant() : "topic:" + topic.ChapterId;
            if (groups.Count > 0 && groups[^1].Key == key)
                groups[^1].Windows.Add(window.Outcome.WindowId);
            else
                groups.Add((key, title, [window.Outcome.WindowId]));
        }

        // Chapter limits belong to the approved wire. Join adjacent groups to stay within the limit and keep every window.
        var titles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var outline = ImmutableArray.CreateBuilder<StudyGuidePlannedChapter>();
        foreach (var section in groups.Select((group, index) => (group, index)).GroupBy(item => item.index * 30 / Math.Max(30, groups.Count)))
        {
            var order = outline.Count + 1;
            var title = section.First().group.Title;
            var repetition = titles.GetValueOrDefault(title) + 1;
            titles[title] = repetition;
            outline.Add(new(FormattableString.Invariant($"chapter-{order:00}"), order,
                repetition == 1 ? title : FormattableString.Invariant($"{title} ({repetition})"),
                section.SelectMany(item => item.group.Windows).ToImmutableArray()));
        }
        return outline.ToImmutable();
    }

    internal static (JsonObject Wire, ImmutableArray<StudyGuideChapterTrace> Traces, int Duplicates) Compose(
        StudyGuideJobRequest request, StudyGuideSourceSnapshot snapshot, StudyGuideGenerationPlan plan,
        ImmutableArray<StudyGuideWindowOutcome> outcomes, ImmutableArray<StudyGuidePlannedChapter> outline,
        IReadOnlyDictionary<string, StudyGuideMapCheckpoint> mapped,
        IReadOnlyDictionary<(string Window, StudyGuidePart Part), StudyGuidePartCheckpoint> parts)
    {
        var root = StudyGuideParts.Empty(request.Title);
        var traces = ImmutableArray.CreateBuilder<StudyGuideChapterTrace>();
        var globalEntries = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var removedBlocks = 0;
        var sourceText = snapshot.Fragments.ToDictionary(fragment => fragment.Alias, fragment => fragment.Text, StringComparer.Ordinal);
        var formulaAlias = mapped.Values.Where(window => window.Outcome.Status == StudyGuideWindowStatus.Processed)
            .SelectMany(window => window.Items).Select(item => item.Alias)
            .FirstOrDefault(alias => StudyGuideElasticity.StatesFormula(sourceText[alias]));
        foreach (var chapter in outline)
        {
            var blocks = new JsonArray();
            var uniqueBlocks = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            var evidence = chapter.Windows.SelectMany(id => mapped[id].Items).ToArray();
            foreach (var windowId in chapter.Windows)
            {
                var raw = parts[(windowId, StudyGuidePart.Chapter)].Json!;
                var section = StudyGuideParts.Parse(raw, StudyGuideParts.ChapterLists);
                foreach (var item in section["blocks"]!.AsArray().OfType<JsonObject>())
                {
                    if (AppendUnique(blocks, item, uniqueBlocks))
                        continue;
                    removedBlocks++;
                }
                foreach (var key in StudyGuideParts.ChapterLists.Skip(1))
                {
                    foreach (var item in section[key]!.AsArray().OfType<JsonObject>())
                        AppendUnique(root[key]!.AsArray(), item, globalEntries, key);
                }
            }

            // Even when a writer summarizes away a citation, the independently verified map quote carries it forward.
            var cited = CourseParagraphAliases(blocks).ToHashSet(StringComparer.Ordinal);
            foreach (var item in evidence)
            {
                if (cited.Add(item.Alias))
                    AppendUnique(blocks, StudyGuideParts.QuoteBlock(item), uniqueBlocks);
            }

            foreach (var item in evidence)
            {
                foreach (var grounded in StudyGuideGrounded.Extract(item.Alias, sourceText[item.Alias]))
                {
                    var existing = root[grounded.Field]!.AsArray();
                    var key = grounded.Field == "formulas" ? "plainText" : "definition";
                    var node = existing.OfType<JsonObject>().FirstOrDefault(value =>
                        value[key]?.GetValue<string>() == grounded.Value[key]!.GetValue<string>());
                    if (node is null)
                    {
                        AppendUnique(existing, grounded.Value, globalEntries, grounded.Field);
                        continue;
                    }
                    var existingAliases = node["sourceAliases"]!.AsArray();
                    if (existingAliases.Count < 12 &&
                        !StudyGuideParts.Aliases(existingAliases).Contains(item.Alias, StringComparer.Ordinal))
                        existingAliases.Add(item.Alias);
                }
            }

            foreach (var part in new[] { StudyGuidePart.Examples, StudyGuidePart.Tables, StudyGuidePart.Diagrams })
            {
                var feature = parts.Values.SingleOrDefault(value => value.ChapterId == chapter.Id && value.Part == part);
                if (feature is null)
                    continue;
                var artifacts = feature.Json is { } rawFeature
                    ? StudyGuideParts.Parse(rawFeature, ["items"])["items"]!.AsArray().OfType<JsonObject>().ToArray() : [];
                if (part == StudyGuidePart.Tables && evidence.Select(item =>
                        StudyGuideGrounded.ExplicitTable(item.Alias, sourceText[item.Alias]))
                    .FirstOrDefault(table => table is not null) is { } sourceTable)
                    artifacts = [sourceTable];
                if (artifacts.Length == 0 && part == StudyGuidePart.Examples &&
                    ExactExample(evidence) is { } exactExample)
                    artifacts = [exactExample];
                if (part == StudyGuidePart.Examples && formulaAlias is not null)
                {
                    var allExamples = artifacts.ToList();
                    foreach (var item in evidence)
                    {
                        if (root["examples"]!.AsArray().Count + allExamples.Count >= 60)
                            break;
                        if (StudyGuideElasticity.ReadObservation(sourceText[item.Alias]) is not { Result: not null } observation)
                            continue;
                        if (allExamples.Any(example => StudyGuideParts.Aliases(example["sourceAliases"]).Contains(item.Alias) &&
                            StudyGuideElasticity.UsesObservation(StudyGuideParts.ExampleText(example), observation) &&
                            StudyGuideElasticity.HasResult(StudyGuideParts.ExampleText(example), observation)))
                            continue;
                        allExamples.Add(StudyGuideGrounded.ElasticityExample(item.Alias, formulaAlias, observation));
                    }
                    artifacts = allExamples.ToArray();
                }
                foreach (var item in artifacts)
                {
                    var artifact = item.DeepClone().AsObject();
                    if (part is StudyGuidePart.Tables or StudyGuidePart.Diagrams)
                    {
                        var isTable = part == StudyGuidePart.Tables;
                        var id = FormattableString.Invariant($"{(isTable ? "table" : "diagram")}-{chapter.Order:00}");
                        artifact["id"] = id;
                        blocks.Add(new JsonObject { ["type"] = isTable ? "tableRef" : "diagramRef",
                            [isTable ? "tableId" : "diagramId"] = id });
                    }
                    root[StudyGuideParts.PartKey(part)]!.AsArray().Add(artifact);
                }
            }

            var aliases = evidence.Select(item => item.Alias).Distinct(StringComparer.Ordinal).ToImmutableArray();
            var chapterNode = StudyGuideParts.Chapter(chapter.Id, chapter.Title, chapter.Order, blocks, aliases);
            root["chapters"]!.AsArray().Add(chapterNode);
            var summaries = root["executiveSummary"]!.AsArray();
            if (!summaries.Any(summary => summary?.GetValue<string>() == evidence[0].Quote))
                summaries.Add(evidence[0].Quote);
            root["learningObjectives"]!.AsArray().Add($"Explică noțiunile din capitolul „{chapter.Title}”.");
            traces.Add(new(chapter.Id, chapter.Windows, aliases));
        }

        var processed = mapped.Values.Where(entry => entry.Outcome.Status == StudyGuideWindowStatus.Processed)
            .SelectMany(entry => entry.Items.Select(item => item.Alias)).ToHashSet(StringComparer.Ordinal);
        var uncertain = root["uncertain"]!.AsArray();
        if (formulaAlias is not null)
            foreach (var alias in processed.Order(StringComparer.Ordinal))
            {
                if (uncertain.Count >= 30)
                    break;
                if (StudyGuideElasticity.ReadObservation(sourceText[alias]) is not { Result: null } observation)
                    continue;
                uncertain.Add(new JsonObject
                {
                    ["text"] = "Elasticitatea cererii pentru observația citată rămâne nedeterminată.",
                    ["reason"] = observation.Quantity is null ? "Variația cantității cerute lipsește din sursă."
                        : "Variația prețului este zero și raportul nu este definit.",
                    ["sourceAliases"] = new JsonArray(JsonValue.Create(alias))
                });
            }

        foreach (var conflict in StudyGuideAcademicReview.FindSourceDisagreements(snapshot.Fragments.Where(fragment =>
                     processed.Contains(fragment.Alias))))
        {
            var values = string.Join(" / ", conflict.Values.Select(value => $"{value} {conflict.Unit}"));
            var text = $"Proba {conflict.Label}: sursele raportează {values}.";
            if (uncertain.Count >= 30 || text.Length > 500)
                break;
            uncertain.Add(new JsonObject
            {
                ["text"] = text,
                ["reason"] = "Dovezile nu stabilesc dacă măsurătorile sunt comparabile sau care valoare este corectă.",
                ["sourceAliases"] = new JsonArray(conflict.Aliases.Select(alias => (JsonNode?)JsonValue.Create(alias)).ToArray())
            });
        }

        return (root, traces.ToImmutable(), removedBlocks);

        JsonObject? ExactExample(IEnumerable<StudyGuideMapItem> evidence)
        {
            foreach (var item in evidence)
            {
                var text = sourceText[item.Alias];
                if (StudyGuideGrounded.ExplicitExample(item.Alias, text) is not { } example)
                    continue;
                try
                {
                    var payload = new JsonObject { ["items"] = new JsonArray(example.DeepClone()) };
                    StudyGuideParts.ReadPart(StudyGuidePart.Examples, payload.ToJsonString(StudyGuideParts.Json),
                        [new(item.Alias, text)], [item], snapshot, plan, outcomes);
                    return example;
                }
                catch (StudyGuideOutputException)
                {
                    // This optional excerpt has failed validation. Try another verifiable source example.
                }
            }

            return null;
        }
    }

    internal static ImmutableArray<string> CourseParagraphAliases(JsonArray blocks) =>
        blocks.OfType<JsonObject>().Where(item => item["type"]?.GetValue<string>() == "paragraph" &&
            item["origin"]?.GetValue<string>() == "course")
            .SelectMany(item => StudyGuideParts.Aliases(item["sourceAliases"])).ToImmutableArray();

    private static bool AppendUnique(JsonArray destination, JsonObject item, Dictionary<string, JsonObject> seen,
        string prefix = "")
    {
        var clone = item.DeepClone().AsObject();
        var dedup = clone.DeepClone().AsObject();
        // Only top-level provenance may be merged; nested alias assignments are part of the signature.
        dedup.Remove("sourceAliases");
        var signature = prefix + dedup.ToJsonString(StudyGuideParts.Json);
        if (!seen.TryGetValue(signature, out var previous))
        {
            destination.Add(clone);
            seen.Add(signature, clone);
            return true;
        }

        // Scope-sensitive subtrees (e.g. lists with different evidence per item) retain their original attribution.
        if (clone["sourceAliases"] is not JsonArray || previous["sourceAliases"] is not JsonArray)
        {
            if (JsonNode.DeepEquals(previous, clone))
                return false;
            destination.Add(clone);
            return true;
        }

        var aliases = StudyGuideParts.Aliases(previous["sourceAliases"])
            .Concat(StudyGuideParts.Aliases(clone["sourceAliases"])).Distinct(StringComparer.Ordinal).ToArray();
        if (aliases.Length > 12)
        {
            destination.Add(clone);
            return true;
        }
        previous["sourceAliases"] = new JsonArray(aliases.Select(alias => (JsonNode?)JsonValue.Create(alias)).ToArray());
        return false;
    }
}
