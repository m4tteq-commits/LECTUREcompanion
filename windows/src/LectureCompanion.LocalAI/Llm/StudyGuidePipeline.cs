using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.LocalAI.Llm;

/// <summary>Staged profile of LessonGenerator. Uses no library, live retrieval or model-specific prompt adapter.</summary>
public sealed class StudyGuidePipeline(IStudyGuideModel model)
{
    internal sealed record Revision(string ParentJobId, string ChapterId, StudyGuideCheckpoint ParentCheckpoint);

    public Task<StudyGuideJobResult> RunAsync(StudyGuideJobRequest request, StudyGuideCheckpoint? checkpoint,
        Func<StudyGuideCheckpoint, CancellationToken, Task> save,
        Func<double, string, CancellationToken, Task> progress, CancellationToken ct = default) =>
        RunAsync(request, checkpoint, null, save, progress, ct);

    public Task<StudyGuideJobResult> RegenerateAsync(StudyGuideJobRequest request, string parentJobId, string chapterId,
        StudyGuideCheckpoint parentCheckpoint, StudyGuideCheckpoint? checkpoint,
        Func<StudyGuideCheckpoint, CancellationToken, Task> save,
        Func<double, string, CancellationToken, Task> progress, CancellationToken ct = default) =>
        RunAsync(request, checkpoint, new(parentJobId, chapterId, parentCheckpoint), save, progress, ct);

    private async Task<StudyGuideJobResult> RunAsync(StudyGuideJobRequest request, StudyGuideCheckpoint? checkpoint,
        Revision? revision, Func<StudyGuideCheckpoint, CancellationToken, Task> save,
        Func<double, string, CancellationToken, Task> progress, CancellationToken ct)
    {
        var time = Stopwatch.StartNew();
        var telemetry = new Telemetry();
        ct.ThrowIfCancellationRequested();
        await progress(0.01, "validating_sources", ct);
        var (snapshot, plan) = request.Verify();
        var binding = StudyGuideSourceFragment.HashText(JsonSerializer.Serialize(
            new { request, ParentJobId = revision?.ParentJobId, ChapterId = revision?.ChapterId }, StudyGuideParts.Json));
        if (checkpoint is not null && (checkpoint.Version != 1 || checkpoint.BindingSha256 != binding))
            throw new InvalidDataException("Checkpoint-ul de generare nu corespunde jobului și snapshot-ului.");
        var seed = checkpoint ?? revision?.ParentCheckpoint;
        if (seed is not null && (seed.Version != 1 || seed.Map.IsDefault || seed.Parts.IsDefault))
            throw new InvalidDataException("Versiunea sau structura checkpoint-ului este invalidă.");
        var mapped = (seed?.Map ?? []).ToDictionary(item => item.Outcome.WindowId, StringComparer.Ordinal);
        var parts = (seed?.Parts ?? []).Where(part => checkpoint is not null || revision is null || part.ChapterId != revision.ChapterId)
            .ToDictionary(item => (item.WindowId, item.Part));
        var windowIds = plan.Windows.Select(window => window.Id).ToHashSet(StringComparer.Ordinal);
        if (mapped.Keys.Any(id => !windowIds.Contains(id)) || parts.Values.Any(item =>
            !windowIds.Contains(item.WindowId) || item.Part == StudyGuidePart.Map || !Enum.IsDefined(item.Part)))
            throw new InvalidDataException("Checkpoint-ul conține unități din afara planului.");
        var exclusions = request.Exclusions.ToDictionary(item => item.WindowId, item => item.Reason, StringComparer.Ordinal);
        await progress(0.05, "building_evidence", ct);
        for (var index = 0; index < plan.Windows.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            var id = plan.Windows[index].Id;
            var fragments = plan.ForModel(snapshot, id).Fragments;
            await progress(0.10 + 0.30 * index / plan.Windows.Length, "extracting_evidence", ct);

            if (exclusions.TryGetValue(id, out var reason))
            {
                mapped[id] = new(new(id, StudyGuideWindowStatus.Skipped, reason), []);
            }
            else if (mapped.TryGetValue(id, out var existing) && existing.Outcome.Status == StudyGuideWindowStatus.Processed)
            {
                var raw = JsonSerializer.Serialize(new { items = existing.Items }, StudyGuideParts.Json);
                StudyGuideParts.ReadMap(raw, fragments);
                continue;
            }
            else if (revision is not null)
            {
                throw new InvalidDataException("Revizuirea cere toate ferestrele transferate din generarea originală.");
            }
            else
            {
                try
                {
                    var items = await MapAsync(fragments, ct);
                    mapped[id] = new(new(id, StudyGuideWindowStatus.Processed), items);
                }
                catch (Exception ex) when (ex is StudyGuideOutputException or StudyGuideBudgetException)
                {
                    mapped[id] = new(new(id, StudyGuideWindowStatus.Failed, ex.Message), []);
                }
            }

            await SaveAsync();
        }

        var ledger = plan.Windows.Select(window => mapped[window.Id]).ToArray();
        var outcomes = ledger.Select(window => window.Outcome).ToImmutableArray();
        var failed = outcomes.Where(window => window.Status == StudyGuideWindowStatus.Failed).ToArray();
        if (failed.Length != 0)
            throw new InvalidDataException($"Ferestre eșuate ({failed.Length}): " +
                string.Join(", ", failed.Take(12).Select(window => $"{window.WindowId} ({window.Reason})")) +
                ". Rezultatul este blocat. Reîncearcă jobul pentru a reutiliza ferestrele verificate.");
        await progress(0.41, "planning_outline", ct);
        var outline = StudyGuideComposition.Outline(request, ledger);
        if (revision is not null && outline.All(chapter => chapter.Id != revision.ChapterId))
            throw new InvalidDataException("Capitolul nu există în snapshot-ul generării părinte.");
        var chaptersByWindow = outline.SelectMany(chapter => chapter.Windows.Select(id => (id, chapter.Id)))
            .ToDictionary(item => item.id, item => item.Id, StringComparer.Ordinal);
        if (parts.Values.Any(item => !chaptersByWindow.TryGetValue(item.WindowId, out var owner) || owner != item.ChapterId ||
            (item.Part != StudyGuidePart.Chapter &&
             outline.Single(chapter => chapter.Id == item.ChapterId).Windows[0] != item.WindowId)))
            throw new InvalidDataException("Unitățile din checkpoint nu corespund capitolelor derivate din surse.");

        for (var index = 0; index < outline.Length; index++)
        {
            var chapter = outline[index];
            await progress(0.43 + 0.32 * index / outline.Length, "generating_chapters", ct);
            foreach (var id in chapter.Windows)
                await WritePartAsync(chapter.Id, id, StudyGuidePart.Chapter, required: true);
        }

        await EnrichAsync(StudyGuidePart.Examples, request.Options.IncludePracticalExamples, 0.76, "generating_examples");
        await EnrichAsync(StudyGuidePart.Tables, request.Options.IncludeTables, 0.82, "generating_tables");
        await EnrichAsync(StudyGuidePart.Diagrams, request.Options.IncludeDiagrams, 0.88, "generating_diagrams");

        ct.ThrowIfCancellationRequested();
        await progress(0.94, "validating_document", ct);
        var (wire, trace, duplicates) = StudyGuideComposition.Compose(request, snapshot, plan, outcomes, outline, mapped, parts);
        var validated = StudyGuideParts.AssertValid(wire, snapshot, plan, outcomes);
        var requiredRefs = ledger.SelectMany(item => item.Items).Select(item => item.Alias).ToHashSet(StringComparer.Ordinal);
        var actualRefs = wire["chapters"]!.AsArray().SelectMany(chapter =>
            StudyGuideComposition.CourseParagraphAliases(chapter!["blocks"]!.AsArray())).ToHashSet(StringComparer.Ordinal);
        if (!actualRefs.SetEquals(requiredRefs))
            throw new InvalidDataException("Documentul nu păstrează acoperirea verificată a tuturor fragmentelor procesate.");

        var warnings = outcomes.Where(window => window.Status == StudyGuideWindowStatus.Skipped)
            .Select(window => $"{window.WindowId}: omis explicit ({window.Reason})")
            .Concat(parts.Values.Where(part => part.Warning is not null)
                .Select(part => $"{part.ChapterId}: propunere {part.Part} respinsă ({part.Warning})"))
            .Concat(request.Options.IncludeDiagrams && outline.Length > 20
                ? ["Diagramele pentru capitolele 21–30 sunt omise din cauza limitei schemei."] : [])
            .ToImmutableArray();
        var academic = StudyGuideAcademicReview.Assess(validated, snapshot, request.Options.IncludeTables);
        if (!academic.CanApprove)
            warnings = warnings.Add("De verificat: evaluarea academică a detectat probleme blocante. Corectează-le înainte de exportul final.");
        var course = CountCourse(wire);
        var metrics = new StudyGuideRunMetrics(time.ElapsedMilliseconds, 0, telemetry.ModelMs,
            telemetry.FirstTokenMs, telemetry.Pieces, telemetry.ModelMs > 0 ? telemetry.Pieces * 1000d / telemetry.ModelMs : null,
            null, null, telemetry.Calls, telemetry.ValidationFailures, telemetry.Repairs,
            outcomes.Count(window => window.Status == StudyGuideWindowStatus.Processed), exclusions.Count,
            snapshot.Fragments.Length, actualRefs.Count, course.Total, course.Uncited, duplicates,
            validated.Document.Formulas.Length + validated.Document.Chapters.SelectMany(chapter => chapter.Blocks)
                .Count(block => block is StudyGuideEquation),
            validated.Document.Tables.Length, validated.Document.Diagrams.Length);
        await progress(0.98, "saving_document", ct);
        ct.ThrowIfCancellationRequested();
        return new(request.JobId, revision?.ParentJobId, revision?.ChapterId, request.ModelId, "", "", request.Options,
            StudyGuideContract.Serialize(validated), trace, warnings, metrics);

        async Task<ImmutableArray<StudyGuideMapItem>> MapAsync(
            ImmutableArray<StudyGuideModelFragment> fragments, CancellationToken token)
        {
            try
            {
                return await CallAsync(StudyGuidePart.Map, fragments, [], raw => StudyGuideParts.ReadMapChoices(raw, fragments), token);
            }
            catch (StudyGuideBudgetException) when (fragments.Length > 1)
            {
                var middle = fragments.Length / 2;
                var first = await MapAsync(fragments[..middle], token);
                return first.AddRange(await MapAsync(fragments[middle..], token));
            }
        }

        async Task EnrichAsync(StudyGuidePart part, bool enabled, double fraction, string stage)
        {
            ct.ThrowIfCancellationRequested();
            await progress(fraction, enabled ? stage : stage + "_skipped", ct);
            if (!enabled)
                return;
            foreach (var chapter in outline.Take(part == StudyGuidePart.Diagrams ? 20 : 30))
                await WritePartAsync(chapter.Id, chapter.Windows[0], part, required: false);
        }

        async Task WritePartAsync(string chapter, string id, StudyGuidePart part, bool required)
        {
            ct.ThrowIfCancellationRequested();
            var fragments = plan.ForModel(snapshot, id).Fragments;
            var evidence = mapped[id].Items;
            string Validate(string raw) => StudyGuideParts.ReadPart(part, raw, fragments, evidence, snapshot, plan, outcomes);

            var key = (id, part);
            if (parts.TryGetValue(key, out var saved))
            {
                if (saved.Json is { } raw)
                {
                    try
                    {
                        Validate(raw);
                    }
                    catch (StudyGuideOutputException ex) when (part == StudyGuidePart.Examples)
                    {
                        parts[key] = saved with { Json = null, Warning = ex.Message };
                        await SaveAsync();
                    }
                }
                else if (required || string.IsNullOrWhiteSpace(saved.Warning))
                    throw new InvalidDataException("Lipsește rezultatul validat al unei unități din checkpoint.");
                return;
            }

            if (revision is not null && chapter != revision.ChapterId)
                throw new InvalidDataException("Revizuirea nu poate regenera unitățile celorlalte capitole.");

            try
            {
                var raw = await CallAsync(part, fragments, evidence, Validate, ct);
                parts[key] = new(id, chapter, part, raw, null);
            }
            catch (Exception ex) when (ex is StudyGuideOutputException or StudyGuideBudgetException)
            {
                if (required)
                    throw new InvalidDataException($"{chapter}/{id}: {ex.Message}. Rezultatul este blocat.", ex);
                parts[key] = new(id, chapter, part, null, ex.Message);
            }
            await SaveAsync();
        }

        async Task<T> CallAsync<T>(StudyGuidePart part, ImmutableArray<StudyGuideModelFragment> fragments,
            ImmutableArray<StudyGuideMapItem> evidence, Func<string, T> validate, CancellationToken token)
        {
            string? feedback = null;
            for (var attempt = 0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                var prompt = StudyGuideParts.Prompt(part, fragments, evidence, revision?.ChapterId, feedback, request.Options.Detailed);
                var response = await model.CompleteAsync(prompt, token);
                telemetry.Record(response);
                token.ThrowIfCancellationRequested();
                try
                {
                    return validate(response.Text);
                }
                catch (StudyGuideOutputException ex)
                {
                    telemetry.ValidationFailures++;
                    if (attempt != 0)
                        throw;
                    feedback = ex.Message;
                    telemetry.Repairs++;
                }
            }
        }

        async Task SaveAsync()
        {
            ct.ThrowIfCancellationRequested();
            await save(new(1, binding, plan.Windows.Where(window => mapped.ContainsKey(window.Id))
                .Select(window => mapped[window.Id]).ToImmutableArray(), parts.Values.ToImmutableArray()), ct);
        }
    }

    private static (int Total, int Uncited) CountCourse(JsonNode node)
    {
        if (node is JsonValue)
            return (0, 0);
        var total = 0;
        var uncited = 0;
        if (node is JsonObject entry && entry["origin"]?.GetValue<string>() == "course")
        {
            total++;
            if (!StudyGuideParts.Aliases(entry["sourceAliases"]).Any())
                uncited++;
        }

        IEnumerable<JsonNode?> children = node is JsonArray list ? list : node.AsObject().Select(pair => pair.Value);
        foreach (var child in children.OfType<JsonNode>())
        {
            var counts = CountCourse(child);
            total += counts.Total;
            uncited += counts.Uncited;
        }
        return (total, uncited);
    }

    private sealed class Telemetry
    {
        public long ModelMs { get; private set; }
        public long? FirstTokenMs { get; private set; }
        public int Pieces { get; private set; }
        public int Calls { get; private set; }
        public int ValidationFailures { get; set; }
        public int Repairs { get; set; }

        public void Record(StudyGuideModelReply reply)
        {
            Calls++;
            ModelMs += reply.ElapsedMs;
            FirstTokenMs ??= reply.FirstTokenMs;
            Pieces += reply.Pieces;
        }
    }
}
