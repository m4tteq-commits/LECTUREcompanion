using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.LocalAI.Hardware;
using LectureCompanion.LocalAI.Models;

namespace LectureCompanion.LocalAI.Llm;

public sealed record LessonCheckpoint(
    int NextWindow,
    IReadOnlyList<string> Partials,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Grounded lesson generation. Short transcripts use one pass; long transcripts
/// extract windows first and merge deterministically, then ask the LLM only for
/// synthesis fields that fit the context. Source references are validated
/// against the exact transcript segment ids before being returned.
/// </summary>
public sealed class LessonGenerator(
    ModelManager models,
    LlamaRunner runner,
    ILogger<LessonGenerator> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly HashSet<string> SectionKeys = new(StringComparer.Ordinal)
    {
        "executiveSummary",
        "learningObjectives",
        "openQuestions",
        "conclusions",
        "examNotes",
        "chapters",
        "keyPoints",
        "definitions",
        "formulas",
        "examples",
        "aiExamples",
        "glossary",
        "uncertain",
    };

    public async Task<AiLessonResult> RunAsync(
        AiLessonRequest request,
        LessonCheckpoint? checkpoint,
        Func<LessonCheckpoint, CancellationToken, Task> saveCheckpoint,
        Func<double, string, CancellationToken, Task> progress,
        CancellationToken ct)
    {
        if (request.Segments.Count == 0)
        {
            throw new InvalidOperationException("Transcrierea nu are segmente; nu pot genera lecția.");
        }

        ValidateRequest(request);
        var model = models.Find(request.ModelId)
                    ?? throw new InvalidOperationException($"Modelul '{request.ModelId}' nu este în catalog.");
        if (model.Role != AiModelRoles.Llm)
        {
            throw new InvalidOperationException("Modelul selectat nu este un LLM.");
        }

        var modelPath = models.ResolvePrimaryPath(request.ModelId);
        var hardware = new HardwareDetector().Detect();
        var warnings = new List<string>();
        var gpuLayers = LlamaRunner.SelectGpuLayers(request.ModelId, hardware, request.Execution);
        if (!hardware.CudaRuntimePresent)
        {
            warnings.Add("Runtime CUDA absent; modelul LLM rulează pe CPU.");
        }

        var contextSize = LlamaRunner.SuggestedContextSize(request.ModelId);
        var maxOutput = MaxOutput(request.Level);
        var budget = Math.Max(900, contextSize - maxOutput - 600);
        var monitor = new ResourceMonitor();
        monitor.Start();
        var metrics = new Metrics();

        try
        {
            await progress(0.02, "llm_loading", ct);
            var loadTimer = Stopwatch.StartNew();
            var load = await runner.LoadAsync(
                request.ModelId,
                modelPath,
                gpuLayers,
                contextSize,
                HardwareDetector.RecommendedCpuThreads(),
                ct, request.Execution);
            loadTimer.Stop();
            var runtime = load.GpuLayersUsed > 0 ? $"CUDA ({load.GpuLayersUsed} straturi GPU)" : "CPU";
            if (load.CpuFallback && gpuLayers > 0 && hardware.CudaRuntimePresent)
            {
                warnings.Add("GPU indisponibil sau VRAM insuficientă; LLM-ul a rulat pe CPU.");
            }

            if (!string.IsNullOrWhiteSpace(request.RegenerateSection))
            {
                var section = await RunSectionAsync(request, budget, maxOutput, metrics, progress, ct);
                var sectionUsage = monitor.Stop();
                return new AiLessonResult(
                    request.ModelId,
                    LessonPrompt.Version,
                    request.Level,
                    request.Style,
                    runtime,
                    load.LoadMs,
                    metrics.GenerationMs,
                    metrics.GenerationMs,
                    metrics.FirstTokenMs,
                    metrics.Tokens,
                    metrics.TokensPerSecond,
                    sectionUsage.PeakRamBytes,
                    sectionUsage.PeakVramBytes,
                    1,
                    0,
                    AiLessonDocument.Empty(request.LectureTitle),
                    warnings,
                    section.Key,
                    section.Json);
            }

            var aliases = BuildAliases(request.Segments);
            var allSegments = request.Segments
                .Select((s, i) => new PromptSegment(aliases[i], s.StartMs, s.EndMs, s.Text.Trim(), s.Uncertain))
                .ToList();
            var documentPrompt = LessonPrompt.BuildDocumentPrompt(request, allSegments, maxOutput);
            var passes = 1;
            LessonWire wire;
            if (EstimateTokens(documentPrompt) <= budget)
            {
                await progress(0.1, "llm_generating", ct);
                wire = await CallJsonAsync(LessonPrompt.System(), documentPrompt, maxOutput, metrics, ct);
            }
            else
            {
                var merged = await RunMapReduceAsync(
                    request,
                    aliases,
                    budget,
                    maxOutput,
                    checkpoint,
                    saveCheckpoint,
                    metrics,
                    warnings,
                    progress,
                    ct);
                wire = merged;
                passes = Math.Max(2, checkpoint?.Partials.Count + 1 ?? 2);
            }

            var document = Normalize(wire, request, aliases, warnings, out var removed);
            await progress(0.98, "llm_validating", ct);
            var usage = monitor.Stop();
            return new AiLessonResult(
                request.ModelId,
                LessonPrompt.Version,
                request.Level,
                request.Style,
                runtime,
                load.LoadMs,
                metrics.GenerationMs,
                metrics.GenerationMs,
                metrics.FirstTokenMs,
                metrics.Tokens,
                metrics.TokensPerSecond,
                usage.PeakRamBytes,
                usage.PeakVramBytes,
                passes,
                removed,
                document,
                warnings);
        }
        finally
        {
            monitor.Dispose();
            runner.Unload();
        }
    }

    internal async Task<StudyGuideJobResult> RunStudyGuideAsync(StudyGuideJobRequest request, StudyGuideCheckpoint? checkpoint,
        StudyGuidePipeline.Revision? revision, Func<StudyGuideCheckpoint, CancellationToken, Task> save,
        Func<double, string, CancellationToken, Task> progress, CancellationToken ct)
    {
        var (_, plan) = request.Verify();
        var model = RequireStudyGuideModel(request.ModelId, models);
        var path = models.ResolvePrimaryPath(request.ModelId);
        using var monitor = new ResourceMonitor();
        var timer = Stopwatch.StartNew();
        monitor.Start();
        try
        {
            await progress(0.01, "validating_sources", ct);
            var hardware = new HardwareDetector().Detect();
            var layers = LlamaRunner.SelectGpuLayers(model.Id, hardware, request.Execution);
            var context = Math.Min(plan.ContextTokens, LlamaRunner.SuggestedContextSize(model.Id));
            var load = await runner.LoadAsync(model.Id, path, layers, context,
                HardwareDetector.RecommendedCpuThreads(), ct, request.Execution);
            var pipeline = new StudyGuidePipeline(new NativeStudyGuideSession(runner, load.ContextSize));
            var result = revision is null
                ? await pipeline.RunAsync(request, checkpoint, save, progress, ct)
                : await pipeline.RegenerateAsync(request, revision.ParentJobId, revision.ChapterId,
                    revision.ParentCheckpoint, checkpoint, save, progress, ct);
            var usage = monitor.Stop();
            return result with
            {
                Quantization = model.Quantization,
                Runtime = load.GpuLayersUsed > 0 ? $"CUDA ({load.GpuLayersUsed} GPU layers)" : "CPU",
                Warnings = load.Note is { } note ? result.Warnings.Add(note) : result.Warnings,
                Metrics = result.Metrics with
                {
                    WallMs = timer.ElapsedMilliseconds, LoadMs = load.LoadMs,
                    PeakRamBytes = usage.PeakRamBytes, PeakVramBytes = usage.PeakVramBytes
                }
            };
        }
        finally
        {
            runner.Unload();
        }
    }

    internal static CatalogModel RequireStudyGuideModel(string modelId, ModelManager models)
    {
        var model = ModelCatalog.Find(modelId);
        if (model is null || model.Role != AiModelRoles.Llm || !models.IsInstalled(model.Id))
            throw new InvalidDataException("Alege un model LLM din catalogul stabil, instalat local.");
        return model;
    }

    private sealed class NativeStudyGuideSession(LlamaRunner runner, int contextTokens) : IStudyGuideModel
    {
        public async Task<StudyGuideModelReply> CompleteAsync(StudyGuideModelRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var prompt = runner.FormatChatPrompt(request.System, request.User);
            var tokens = await runner.CountPromptTokensAsync(prompt, ct);
            if (tokens + request.MaxOutputTokens + 64 > contextTokens)
                throw new StudyGuideBudgetException();
            var result = await runner.GenerateStudyGuideAsync(prompt, request.MaxOutputTokens, ct, request.Grammar);
            return new(result.Text, result.GenerationMs, result.FirstTokenMs, result.TokensApprox);
        }
    }

    private async Task<LessonWire> RunMapReduceAsync(
        AiLessonRequest request,
        IReadOnlyList<string> aliases,
        int budget,
        int maxOutput,
        LessonCheckpoint? checkpoint,
        Func<LessonCheckpoint, CancellationToken, Task> saveCheckpoint,
        Metrics metrics,
        List<string> warnings,
        Func<double, string, CancellationToken, Task> progress,
        CancellationToken ct)
    {
        var windows = SplitWindows(request.Segments, aliases, 5200);
        var partials = checkpoint?.Partials.ToList() ?? [];
        if (checkpoint is not null)
        {
            warnings.AddRange(checkpoint.Warnings);
        }

        for (var i = partials.Count; i < windows.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            await progress(
                0.05 + 0.75 * (i / (double)windows.Count),
                $"llm_window_{i + 1}_of_{windows.Count}",
                ct);
            try
            {
                var prompt = LessonPrompt.BuildExtractionPrompt(request, windows[i]);
                var raw = await CallJsonRawAsync(LessonPrompt.System(), prompt, 900, metrics, ct);
                if (ParseWire(raw) is null)
                {
                    warnings.Add($"Fereastra {i + 1} nu a produs JSON valid și a fost omisă.");
                    partials.Add("{}");
                }
                else
                {
                    partials.Add(raw);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Lesson window {Index} failed: {Type}: {Message}", i + 1, ex.GetType().Name, ex.Message);
                warnings.Add($"Fereastra {i + 1} a eșuat: {ex.Message}");
                partials.Add("{}");
            }

            await saveCheckpoint(new LessonCheckpoint(partials.Count, partials.ToList(), warnings.ToList()), ct);
        }

        var mergedWire = MergeExtractions(partials, warnings);
        var evidence = Normalize(mergedWire, request, aliases, [], out _);
        await progress(0.86, "llm_synthesis", ct);
        var compact = JsonSerializer.Serialize(new
        {
            evidence.Chapters, evidence.KeyPoints, evidence.Definitions, evidence.Formulas, evidence.Examples,
        }, JsonOptions);
        if (EstimateTokens(compact) > Math.Max(1200, budget - 1200))
        {
            compact = CompactForSynthesis(evidence);
        }

        var synthesisPrompt = LessonPrompt.BuildSynthesisPrompt(request, compact, maxOutput);
        if (EstimateTokens(synthesisPrompt) <= budget)
        {
            try
            {
                var synthesis = await CallJsonAsync(LessonPrompt.System(), synthesisPrompt, maxOutput, metrics, ct);
                mergedWire.Title = synthesis.Title ?? mergedWire.Title;
                mergedWire.ExecutiveSummary = synthesis.ExecutiveSummary ?? mergedWire.ExecutiveSummary;
                mergedWire.LearningObjectives = synthesis.LearningObjectives ?? mergedWire.LearningObjectives;
                mergedWire.OpenQuestions = synthesis.OpenQuestions ?? mergedWire.OpenQuestions;
                mergedWire.Conclusions = synthesis.Conclusions ?? mergedWire.Conclusions;
                mergedWire.ExamNotes = synthesis.ExamNotes ?? mergedWire.ExamNotes;
                mergedWire.Glossary = synthesis.Glossary ?? mergedWire.Glossary;
                mergedWire.Uncertain = (mergedWire.Uncertain ?? []).Concat(synthesis.Uncertain ?? []).ToList();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                warnings.Add($"Sinteza finală a eșuat; s-au folosit datele extrase. {ex.Message}");
                DeriveSynthesis(mergedWire, evidence);
            }
        }
        else
        {
            warnings.Add("Transcrierea este prea lungă pentru o sinteză finală în context; sinteza a fost derivată din extras.");
            DeriveSynthesis(mergedWire, evidence);
        }

        return mergedWire;
    }

    private async Task<(string Key, string Json)> RunSectionAsync(
        AiLessonRequest request,
        int budget,
        int maxOutput,
        Metrics metrics,
        Func<double, string, CancellationToken, Task> progress,
        CancellationToken ct)
    {
        var key = request.RegenerateSection!;
        if (!IsValidSectionKey(key))
        {
            throw new InvalidOperationException($"Secțiunea '{key}' nu poate fi regenerată.");
        }

        var aliases = BuildAliases(request.Segments);
        var allSegments = request.Segments
            .Select((s, i) => new PromptSegment(aliases[i], s.StartMs, s.EndMs, s.Text.Trim(), s.Uncertain))
            .ToList();
        var prompt = LessonPrompt.BuildSectionPrompt(request, key, allSegments, maxOutput);
        if (EstimateTokens(prompt) > budget)
        {
            throw new InvalidOperationException(
                "Transcrierea depășește contextul pentru regenerarea secțiunii. Folosește un model cu context mai mare.");
        }

        await progress(0.2, "llm_section", ct);
        var raw = await CallJsonRawAsync(LessonPrompt.System(), prompt, maxOutput, metrics, ct);
        var json = ExtractJson(raw);
        if (json is null)
        {
            throw new InvalidOperationException("Modelul nu a returnat JSON valid pentru secțiune.");
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Modelul nu a returnat JSON valid pentru secțiune.");
        }

        if (node is not JsonObject obj || !obj.TryGetPropertyValue("content", out var content) || content is null)
        {
            throw new InvalidOperationException("Răspunsul nu conține câmpul 'content'.");
        }

        var removed = MapSourceRefs(content, aliases, request);
        await progress(0.95, "llm_validating_section", ct);
        return (key, content.ToJsonString(JsonOptions));
    }

    private async Task<LessonWire> CallJsonAsync(
        string system,
        string user,
        int maxTokens,
        Metrics metrics,
        CancellationToken ct)
    {
        var raw = await CallJsonRawAsync(system, user, maxTokens, metrics, ct);
        var wire = ParseWire(raw);
        if (wire is not null)
        {
            return wire;
        }

        var repair = LessonPrompt.BuildRepairPrompt(raw);
        var repaired = await CallJsonRawAsync(system, repair, Math.Min(1000, maxTokens), metrics, ct);
        wire = ParseWire(repaired);
        if (wire is null)
        {
            throw new InvalidOperationException("Modelul nu a returnat JSON valid după o încercare de reparare.");
        }

        return wire;
    }

    private async Task<string> CallJsonRawAsync(
        string system,
        string user,
        int maxTokens,
        Metrics metrics,
        CancellationToken ct)
    {
        var prompt = runner.FormatChatPrompt(system, user);
        var result = await runner.GenerateAsync(prompt, maxTokens, ct, JsonGrammar.Gbnf, JsonGrammar.Root);
        metrics.Add(result);
        return result.Text;
    }

    private static LessonWire? ParseWire(string raw)
    {
        var json = ExtractJson(raw);
        if (json is null)
        {
            return null;
        }

        try
        {
            json = NormalizeKeys(json);
            json = RemoveTrailingCommas(json);
            return JsonSerializer.Deserialize<LessonWire>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ExtractJson(string raw)
    {
        var text = raw.Trim();
        var fence = text.IndexOf("```", StringComparison.Ordinal);
        if (fence >= 0)
        {
            var start = text.IndexOf('\n', fence);
            var end = text.LastIndexOf("```", StringComparison.Ordinal);
            if (start >= 0 && end > start)
            {
                text = text[(start + 1)..end].Trim();
            }
        }

        var objectStart = text.IndexOf('{');
        var arrayStart = text.IndexOf('[');

        // Some models wrap the object members in a top-level array. If the
        // earliest container is an array whose body starts with a key string,
        // reinterpret it as the object it was meant to be.
        if (arrayStart >= 0 && (objectStart < 0 || arrayStart < objectStart))
        {
            var arrayEnd = text.LastIndexOf(']');
            if (arrayEnd > arrayStart)
            {
                var body = text[(arrayStart + 1)..arrayEnd].Trim();
                if (body.StartsWith('"'))
                {
                    return "{" + body + "}";
                }
            }
        }

        var last = text.LastIndexOf('}');
        return objectStart >= 0 && last > objectStart ? text[objectStart..(last + 1)] : null;
    }

    private static string RemoveTrailingCommas(string json)
    {
        var builder = new StringBuilder(json.Length);
        var inString = false;
        var escaped = false;
        for (var i = 0; i < json.Length; i++)
        {
            var c = json[i];
            if (inString)
            {
                builder.Append(c);
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (c == '"')
            {
                inString = true;
                builder.Append(c);
                continue;
            }

            if (c == ',')
            {
                var next = i + 1;
                while (next < json.Length && char.IsWhiteSpace(json[next]))
                {
                    next++;
                }

                if (next < json.Length && (json[next] == '}' || json[next] == ']'))
                {
                    continue;
                }
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    private static string NormalizeKeys(string json) => json
        .Replace("\"executive_summary\"", "\"executiveSummary\"", StringComparison.Ordinal)
        .Replace("\"learning_objectives\"", "\"learningObjectives\"", StringComparison.Ordinal)
        .Replace("\"key_points\"", "\"keyPoints\"", StringComparison.Ordinal)
        .Replace("\"ai_examples\"", "\"aiExamples\"", StringComparison.Ordinal)
        .Replace("\"open_questions\"", "\"openQuestions\"", StringComparison.Ordinal)
        .Replace("\"exam_notes\"", "\"examNotes\"", StringComparison.Ordinal)
        .Replace("\"source_segment_ids\"", "\"sourceSegmentIds\"", StringComparison.Ordinal)
        .Replace("\"start_ms\"", "\"startMs\"", StringComparison.Ordinal)
        .Replace("\"end_ms\"", "\"endMs\"", StringComparison.Ordinal)
        .Replace("\"content_md\"", "\"contentMd\"", StringComparison.Ordinal);

    private static AiLessonDocument Normalize(
        LessonWire wire,
        AiLessonRequest request,
        IReadOnlyList<string> aliases,
        List<string> warnings,
        out int removedRefs)
    {
        var aliasMap = BuildAliasMap(aliases, request.Segments);
        var segmentsById = request.Segments.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var removed = 0;

        List<string> MapRefs(IReadOnlyList<string>? refs)
        {
            var result = new List<string>();
            foreach (var reference in refs ?? [])
            {
                if (string.IsNullOrWhiteSpace(reference))
                {
                    removed++;
                    continue;
                }

                if (aliasMap.TryGetValue(reference.Trim(), out var actual))
                {
                    if (segmentsById.ContainsKey(actual) && !result.Contains(actual, StringComparer.Ordinal))
                    {
                        result.Add(actual);
                    }
                }
                else if (segmentsById.ContainsKey(reference) && !result.Contains(reference, StringComparer.Ordinal))
                {
                    result.Add(reference);
                }
                else
                {
                    removed++;
                }
            }

            return result;
        }

        var uncertain = (wire.Uncertain ?? [])
            .Where(u => !string.IsNullOrWhiteSpace(u.Text))
            .Select(u => new AiUncertainItem(
                Clean(u.Text!),
                string.IsNullOrWhiteSpace(u.Reason) ? "Nespecificat" : Clean(u.Reason!)))
            .ToList();
        foreach (var segment in request.Segments.Where(s => s.Uncertain).Take(20))
        {
            uncertain.Add(new AiUncertainItem(
                segment.Text,
                "Transcriere ASR cu încredere redusă; verifică textul înainte de a-l folosi."));
        }

        bool HasEvidence(IReadOnlyList<string> refs, string proposedText)
        {
            if (refs.Any(id => !segmentsById[id].Uncertain))
            {
                return true;
            }

            uncertain.Add(new AiUncertainItem(Truncate(Clean(proposedText), 800),
                refs.Count == 0 ? "Nu s-a identificat o sursă în transcriere." : "Sursele provin din pasaje ASR cu încredere redusă."));
            return false;
        }

        var chapters = new List<AiLessonChapter>();
        foreach (var chapter in wire.Chapters ?? [])
        {
            var refs = MapRefs(chapter.SourceSegmentIds);
            if (string.IsNullOrWhiteSpace(chapter.Title) && string.IsNullOrWhiteSpace(chapter.ContentMd))
            {
                continue;
            }

            // Timestamps are never taken from the model: they are derived from
            // the referenced transcript segments so the player seek is exact.
            if (!HasEvidence(refs, $"{chapter.Title} {chapter.ContentMd}"))
            {
                continue;
            }

            chapters.Add(new AiLessonChapter(
                Clean(chapter.Title ?? "Capitol"),
                refs.Min(id => segmentsById[id].StartMs),
                refs.Max(id => segmentsById[id].EndMs),
                chapter.ContentMd?.Trim() ?? string.Empty,
                refs));
        }

        var keyPoints = new List<AiSourcedText>();
        foreach (var point in wire.KeyPoints ?? [])
        {
            if (string.IsNullOrWhiteSpace(point.Text))
            {
                continue;
            }

            var refs = MapRefs(point.SourceSegmentIds);
            if (HasEvidence(refs, point.Text))
            {
                keyPoints.Add(new AiSourcedText(Clean(point.Text), refs, "course"));
            }
        }

        var definitions = (wire.Definitions ?? [])
            .Where(d => !string.IsNullOrWhiteSpace(d.Term) && !string.IsNullOrWhiteSpace(d.Definition))
            .Select(d => new AiDefinition(
                Clean(d.Term!),
                Clean(d.Definition!),
                MapRefs(d.SourceSegmentIds)))
            .Where(item => HasEvidence(item.SourceSegmentIds, $"{item.Term} – {item.Definition}"))
            .ToList();
        var formulas = (wire.Formulas ?? [])
            .Where(f => !string.IsNullOrWhiteSpace(f.Expression))
            .Select(f => new AiFormula(
                Clean(f.Expression!),
                (f.Variables ?? []).Select(Clean).Where(v => v.Length > 0).ToList(),
                MapRefs(f.SourceSegmentIds)))
            .Where(item => HasEvidence(item.SourceSegmentIds, item.Expression))
            .ToList();
        var examples = new List<AiSourcedText>();
        var aiExamples = new List<AiSourcedText>();
        foreach (var example in wire.Examples ?? [])
        {
            if (string.IsNullOrWhiteSpace(example.Text))
            {
                continue;
            }

            if (string.Equals(example.Origin, "ai", StringComparison.OrdinalIgnoreCase))
            {
                aiExamples.Add(new AiSourcedText(Clean(example.Text), [], "ai"));
            }
            else
            {
                var refs = MapRefs(example.SourceSegmentIds);
                if (HasEvidence(refs, example.Text))
                {
                    examples.Add(new AiSourcedText(Clean(example.Text), refs, "course"));
                }
            }
        }

        foreach (var example in wire.AiExamples ?? [])
        {
            if (!string.IsNullOrWhiteSpace(example.Text))
            {
                aiExamples.Add(new AiSourcedText(Clean(example.Text), [], "ai"));
            }
        }

        var glossary = (wire.Glossary ?? [])
            .Where(g => !string.IsNullOrWhiteSpace(g.Term) && !string.IsNullOrWhiteSpace(g.Definition))
            .Select(g => new AiGlossaryEntry(Clean(g.Term!), Clean(g.Definition!)))
            .ToList();

        var document = new AiLessonDocument(
            string.IsNullOrWhiteSpace(wire.Title) ? request.LectureTitle : Clean(wire.Title!),
            CleanList(wire.ExecutiveSummary, 7),
            CleanList(wire.LearningObjectives, 10),
            chapters
                .OrderBy(c => c.StartMs)
                .GroupBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .Take(12)
                .ToList(),
            keyPoints
                .GroupBy(p => p.Text, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .Take(15)
                .ToList(),
            definitions.Take(15).ToList(),
            formulas.Take(10).ToList(),
            examples.Take(10).ToList(),
            aiExamples.Take(8).ToList(),
            CleanList(wire.OpenQuestions, 10),
            CleanList(wire.Conclusions, 8),
            CleanList(wire.ExamNotes, 8),
            glossary.Take(20).ToList(),
            uncertain
                .GroupBy(u => u.Text, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .Take(20)
                .ToList());

        if (removed > 0)
        {
            warnings.Add($"{removed} referințe de segment inexistente au fost eliminate.");
        }

        removedRefs = removed;
        return document;
    }

    private static int MapSourceRefs(JsonNode node, IReadOnlyList<string> aliases, AiLessonRequest request)
    {
        var aliasMap = BuildAliasMap(aliases, request.Segments);
        var validIds = request.Segments.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var removed = 0;
        Walk(node);
        return removed;

        void Walk(JsonNode? current)
        {
            switch (current)
            {
                case JsonObject obj:
                    foreach (var property in obj.ToList())
                    {
                        if (string.Equals(property.Key, "sourceSegmentIds", StringComparison.OrdinalIgnoreCase)
                            && property.Value is JsonArray array)
                        {
                            var mapped = new JsonArray();
                            foreach (var item in array)
                            {
                                var reference = item?.GetValue<string>();
                                if (reference is null)
                                {
                                    removed++;
                                    continue;
                                }

                                if (aliasMap.TryGetValue(reference.Trim(), out var actual)
                                    || validIds.Contains(reference))
                                {
                                    mapped.Add(actual ?? reference);
                                }
                                else
                                {
                                    removed++;
                                }
                            }

                            obj[property.Key] = mapped;
                        }
                        else if (property.Value is not null)
                        {
                            Walk(property.Value);
                        }
                    }

                    break;
                case JsonArray array:
                    foreach (var item in array.ToArray())
                    {
                        Walk(item);
                    }

                    break;
            }
        }
    }

    private static LessonWire MergeExtractions(IReadOnlyList<string> partials, List<string> warnings)
    {
        var merged = new LessonWire();
        foreach (var raw in partials)
        {
            var wire = ParseWire(raw);
            if (wire is null)
            {
                continue;
            }

            merged.Chapters = (merged.Chapters ?? []).Concat(wire.Chapters ?? []).ToList();
            merged.KeyPoints = (merged.KeyPoints ?? []).Concat(wire.KeyPoints ?? []).ToList();
            merged.Definitions = (merged.Definitions ?? []).Concat(wire.Definitions ?? []).ToList();
            merged.Formulas = (merged.Formulas ?? []).Concat(wire.Formulas ?? []).ToList();
            merged.Examples = (merged.Examples ?? []).Concat(wire.Examples ?? []).ToList();
            merged.AiExamples = (merged.AiExamples ?? []).Concat(wire.AiExamples ?? []).ToList();
            merged.Uncertain = (merged.Uncertain ?? []).Concat(wire.Uncertain ?? []).ToList();
        }

        merged.Chapters = Dedupe(merged.Chapters, c => c.Title, c => c.ContentMd);
        merged.KeyPoints = Dedupe(merged.KeyPoints, p => p.Text);
        merged.Definitions = Dedupe(merged.Definitions, d => d.Term);
        merged.Formulas = Dedupe(merged.Formulas, f => f.Expression);
        merged.Examples = Dedupe(merged.Examples, e => e.Text);
        merged.AiExamples = Dedupe(merged.AiExamples, e => e.Text);
        return merged;
    }

    private static List<T> Dedupe<T>(List<T>? items, params Func<T, string?>[] keys)
    {
        if (items is null)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<T>();
        foreach (var item in items)
        {
            var key = string.Join("|", keys.Select(k => k(item)?.Trim() ?? string.Empty));
            if (key.Length == 0 || seen.Add(key))
            {
                result.Add(item);
            }
        }

        return result;
    }

    private static string CompactForSynthesis(AiLessonDocument evidence)
    {
        var compact = new
        {
            Chapters = evidence.Chapters.Select(c => new
            {
                c.Title,
                ContentMd = Truncate(c.ContentMd, 350),
            }).ToList(),
            KeyPoints = evidence.KeyPoints.Select(p => p.Text),
            Definitions = evidence.Definitions.Select(d => new { d.Term, d.Definition }),
            Formulas = evidence.Formulas.Select(f => new { f.Expression, f.Variables }),
        };
        return JsonSerializer.Serialize(compact, JsonOptions);
    }

    private static void DeriveSynthesis(LessonWire wire, AiLessonDocument evidence)
    {
        wire.Title ??= evidence.Title;
        var chapters = evidence.Chapters;
        wire.ExecutiveSummary = chapters
            .Take(3)
            .Select(c => Truncate(Clean(c.ContentMd), 280))
            .Where(s => s.Length > 0)
            .ToList();
        wire.LearningObjectives = chapters
            .Take(6)
            .Select(c => $"Să înțelegi: {Clean(c.Title)}")
            .Where(s => s.Length > 12)
            .ToList();
        wire.Conclusions = chapters
            .TakeLast(2)
            .Select(c => Truncate(Clean(c.ContentMd), 240))
            .Where(s => s.Length > 0)
            .ToList();
        wire.ExamNotes = evidence.KeyPoints
            .Take(6)
            .Select(p => Truncate(Clean(p.Text), 200))
            .Where(s => s.Length > 0)
            .ToList();
        wire.Glossary = evidence.Definitions
            .Take(10)
            .Select(d => new GlossaryWire { Term = d.Term, Definition = d.Definition })
            .ToList();
        wire.OpenQuestions ??= [];
        wire.Uncertain ??= [];
        wire.Uncertain.Add(new UncertainWire
        {
            Text = "Sinteza finală a fost derivată deterministic din extras, nu generată de LLM.",
            Reason = "Context insuficient pentru o sinteză separată.",
        });
    }

    private static string Clean(string text) => text.Trim().Replace("  ", " ", StringComparison.Ordinal);

    private static List<string> CleanList(List<string>? values, int limit) =>
        (values ?? [])
        .Select(Clean)
        .Where(v => v.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(limit)
        .ToList();

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max].TrimEnd() + "…";

    private static int MaxOutput(string level) => level switch
    {
        "short" => 1100,
        "deep" => 3200,
        _ => 2200,
    };

    private static int EstimateTokens(string text) => (int)(text.Length / 3.2) + 24;

    private static bool IsValidSectionKey(string key) =>
        SectionKeys.Contains(key) || IsChapterKey(key);

    private static bool IsChapterKey(string key)
    {
        if (!key.StartsWith("chapter:", StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(key["chapter:".Length..], out var index) && index >= 0;
    }

    private static List<string> BuildAliases(IReadOnlyList<AiLessonTranscriptSegment> segments) =>
        segments.Select((_, i) => $"S{i + 1}").ToList();

    private static Dictionary<string, string> BuildAliasMap(
        IReadOnlyList<string> aliases,
        IReadOnlyList<AiLessonTranscriptSegment> segments)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < Math.Min(aliases.Count, segments.Count); i++)
        {
            map[aliases[i]] = segments[i].Id;
        }

        return map;
    }

    private static List<List<PromptSegment>> SplitWindows(
        IReadOnlyList<AiLessonTranscriptSegment> segments,
        IReadOnlyList<string> aliases,
        int maxChars)
    {
        var windows = new List<List<PromptSegment>>();
        var current = new List<PromptSegment>();
        var size = 0;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            var text = segment.Text.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (current.Count > 0 && size + text.Length > maxChars)
            {
                windows.Add(current);
                var last = current[^1];
                current = [last];
                size = last.Text.Length;
            }

            current.Add(new PromptSegment(aliases[i], segment.StartMs, segment.EndMs, text, segment.Uncertain));
            size += text.Length;
        }

        if (current.Count > 0)
        {
            windows.Add(current);
        }

        return windows;
    }

    private static void ValidateRequest(AiLessonRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ModelId))
        {
            throw new InvalidOperationException("Lipsește modelul LLM.");
        }

        if (string.IsNullOrWhiteSpace(request.Language))
        {
            throw new InvalidOperationException("Lipsește limba transcrierii.");
        }

        if (request.Level is not ("short" or "balanced" or "deep"))
        {
            throw new InvalidOperationException("Nivelul trebuie să fie short, balanced sau deep.");
        }

        if (request.Style is not ("lecture_notes" or "study_guide" or "exam_sheet"))
        {
            throw new InvalidOperationException("Stilul nu este valid.");
        }

        if (request.Segments.Any(s => string.IsNullOrWhiteSpace(s.Id) || string.IsNullOrWhiteSpace(s.Text)))
        {
            throw new InvalidOperationException("Transcrierea conține segmente fără id sau text.");
        }

        if (request.Segments.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != request.Segments.Count)
        {
            throw new InvalidOperationException("Transcrierea conține id-uri de segment duplicate.");
        }
    }

    private sealed class Metrics
    {
        public long GenerationMs { get; private set; }
        public long? FirstTokenMs { get; private set; }
        public int Tokens { get; private set; }

        public double TokensPerSecond =>
            GenerationMs <= 0 ? 0 : Math.Round(Tokens / (GenerationMs / 1000.0), 2);

        public void Add(LlamaGenerationResult result)
        {
            GenerationMs += result.GenerationMs;
            Tokens += result.TokensApprox;
            if (result.FirstTokenMs is { } first)
            {
                FirstTokenMs = FirstTokenMs is { } current ? Math.Min(current, first) : first;
            }
        }
    }

    private sealed class LessonWire
    {
        public string? Title { get; set; }
        public List<string>? ExecutiveSummary { get; set; }
        public List<string>? LearningObjectives { get; set; }
        public List<ChapterWire>? Chapters { get; set; }
        public List<SourcedWire>? KeyPoints { get; set; }
        public List<DefinitionWire>? Definitions { get; set; }
        public List<FormulaWire>? Formulas { get; set; }
        public List<SourcedWire>? Examples { get; set; }
        public List<SourcedWire>? AiExamples { get; set; }
        public List<string>? OpenQuestions { get; set; }
        public List<string>? Conclusions { get; set; }
        public List<string>? ExamNotes { get; set; }
        public List<GlossaryWire>? Glossary { get; set; }
        public List<UncertainWire>? Uncertain { get; set; }
    }

    private sealed class ChapterWire
    {
        public string? Title { get; set; }
        public long StartMs { get; set; }
        public long EndMs { get; set; }
        public string? ContentMd { get; set; }
        public List<string>? SourceSegmentIds { get; set; }
    }

    private sealed class SourcedWire
    {
        public string? Text { get; set; }
        public List<string>? SourceSegmentIds { get; set; }
        public string? Origin { get; set; }
    }

    private sealed class DefinitionWire
    {
        public string? Term { get; set; }
        public string? Definition { get; set; }
        public List<string>? SourceSegmentIds { get; set; }
    }

    private sealed class FormulaWire
    {
        public string? Expression { get; set; }
        public List<string>? Variables { get; set; }
        public List<string>? SourceSegmentIds { get; set; }
    }

    private sealed class GlossaryWire
    {
        public string? Term { get; set; }
        public string? Definition { get; set; }
    }

    private sealed class UncertainWire
    {
        public string? Text { get; set; }
        public string? Reason { get; set; }
    }
}
