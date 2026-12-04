using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Hardware;
using LectureCompanion.LocalAI.Models;

namespace LectureCompanion.LocalAI.Llm;

/// <summary>
/// Stateless grounded chat: load the LLM, answer from the excerpts supplied by
/// the UI, validate every citation index, then unload. A malformed answer never
/// becomes a course claim: it is downgraded to an explicit refusal.
/// </summary>
public sealed class ChatGenerator(
    ModelManager models,
    LlamaRunner runner,
    ModelScheduler scheduler,
    ILogger<ChatGenerator> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    public async Task<AiChatResult> RunAsync(AiChatRequest request, CancellationToken ct)
    {
        Validate(request);
        var model = ModelCatalog.Find(request.ModelId)
                    ?? throw new InvalidOperationException($"Modelul '{request.ModelId}' nu este în catalog.");
        if (model.Role != AiModelRoles.Llm)
        {
            throw new InvalidOperationException("Modelul selectat nu este un LLM.");
        }

        var modelPath = models.ResolvePrimaryPath(request.ModelId);
        var hardware = new HardwareDetector().Detect();
        var warnings = new List<string>();
        var gpuLayers = hardware.CudaRuntimePresent
            ? LlamaRunner.SuggestedGpuLayers(request.ModelId, hardware.VramFreeBytes)
            : 0;
        if (!hardware.CudaRuntimePresent)
        {
            warnings.Add("Runtime CUDA absent; modelul LLM rulează pe CPU.");
        }

        var contextSize = LlamaRunner.SuggestedContextSize(request.ModelId);
        using var lease = await scheduler.AcquireAsync(ct);
        var monitor = new ResourceMonitor();
        monitor.Start();
        try
        {
            var load = await runner.LoadAsync(
                request.ModelId,
                modelPath,
                gpuLayers,
                contextSize,
                HardwareDetector.RecommendedCpuThreads(),
                ct);
            var maxTokens = 900;
            var prompt = BuildPrompt(request);
            var watch = Stopwatch.StartNew();
            var raw = await runner.GenerateAsync(prompt, maxTokens, ct, JsonGrammar.Gbnf, JsonGrammar.Root);
            var wire = ParseWire(raw.Text);
            if (wire is null)
            {
                warnings.Add("Răspunsul LLM nu a fost JSON valid; s-a încercat o singură reparație.");
                var repair = ChatPrompt.BuildRepairPrompt(raw.Text);
                raw = await runner.GenerateAsync(
                    $"<|im_start|>system\n{ChatPrompt.System()}<|im_end|>\n<|im_start|>user\n{repair}<|im_end|>\n<|im_start|>assistant\n",
                    Math.Min(900, maxTokens),
                    ct,
                    JsonGrammar.Gbnf,
                    JsonGrammar.Root);
                wire = ParseWire(raw.Text);
            }

            watch.Stop();
            var usage = monitor.Stop();
            var runtime = usage.PeakVramBytes is > 0 ? "CUDA" : "CPU";
            if (gpuLayers > 0 && usage.PeakVramBytes is null)
            {
                warnings.Add("Backend-ul CUDA nu a fost folosit; modelul a rulat pe CPU.");
            }

            if (wire is null)
            {
                var refusal = "Nu am putut produce un răspuns verificabil din fragmentele primite. " +
                              "Reformulează întrebarea sau selectează alt context.";
                return new AiChatResult(
                    request.ModelId,
                    ChatPrompt.Version,
                    runtime,
                    load.LoadMs,
                    watch.ElapsedMilliseconds,
                    null,
                    raw.TokensApprox,
                    raw.TokensApprox <= 0 || watch.ElapsedMilliseconds <= 0
                        ? 0
                        : Math.Round(raw.TokensApprox / (watch.ElapsedMilliseconds / 1000.0), 2),
                    usage.PeakRamBytes,
                    usage.PeakVramBytes,
                    refusal,
                    [new AiChatAnswerSegment(refusal, AiChatOrigins.Verify, [])],
                    [],
                    true,
                    warnings);
            }

            var segments = Normalize(wire, request, warnings);
            var insufficient = wire.Insufficient || segments.Count == 0;
            if (insufficient && segments.Count == 0)
            {
                var refusal = request.Context.Count == 0
                    ? "Nu am suficiente informații pentru un răspuns general în acest mod."
                    : "Nu găsesc răspunsul în fragmentele din materialele tale.";
                segments = [new AiChatAnswerSegment(refusal, AiChatOrigins.Verify, [])];
            }

            var answer = string.Join(" ", segments.Select(s => s.Text)).Trim();
            var citationIds = segments
                .SelectMany(s => s.CitationIds)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            return new AiChatResult(
                request.ModelId,
                ChatPrompt.Version,
                runtime,
                load.LoadMs,
                watch.ElapsedMilliseconds,
                null,
                raw.TokensApprox,
                raw.TokensApprox <= 0 || watch.ElapsedMilliseconds <= 0
                    ? 0
                    : Math.Round(raw.TokensApprox / (watch.ElapsedMilliseconds / 1000.0), 2),
                usage.PeakRamBytes,
                usage.PeakVramBytes,
                answer,
                segments,
                citationIds,
                insufficient,
                warnings);
        }
        finally
        {
            monitor.Dispose();
            runner.Unload();
        }
    }

    private static string BuildPrompt(AiChatRequest request)
    {
        var user = ChatPrompt.Build(request);
        return $"<|im_start|>system\n{ChatPrompt.System()}<|im_end|>\n<|im_start|>user\n{user}<|im_end|>\n<|im_start|>assistant\n";
    }

    private static List<AiChatAnswerSegment> Normalize(
        ChatWire wire,
        AiChatRequest request,
        List<string> warnings)
    {
        var result = new List<AiChatAnswerSegment>();
        var removed = 0;
        foreach (var segment in wire.Segments ?? [])
        {
            var text = Clean(segment.Text);
            if (text.Length == 0)
            {
                continue;
            }

            var ids = new List<string>();
            foreach (var index in segment.CitationIndexes ?? [])
            {
                if (index >= 1 && index <= request.Context.Count)
                {
                    var id = request.Context[index - 1].Id;
                    if (!ids.Contains(id, StringComparer.Ordinal))
                    {
                        ids.Add(id);
                    }
                }
                else
                {
                    removed++;
                }
            }

            var origin = NormalizeOrigin(segment.Origin, ids.Count);
            result.Add(new AiChatAnswerSegment(text, origin, ids));
            if (result.Count >= 12)
            {
                break;
            }
        }

        if (removed > 0)
        {
            warnings.Add($"{removed} citări inexistente au fost eliminate.");
        }

        return result;
    }

    private static string NormalizeOrigin(string? origin, int citations)
    {
        var value = (origin ?? string.Empty).Trim().ToLowerInvariant();
        return value switch
        {
            AiChatOrigins.Course => citations > 0 ? AiChatOrigins.Course : AiChatOrigins.Ai,
            AiChatOrigins.Ai => AiChatOrigins.Ai,
            AiChatOrigins.General => AiChatOrigins.General,
            AiChatOrigins.Verify => AiChatOrigins.Verify,
            _ => citations > 0 ? AiChatOrigins.Course : AiChatOrigins.Ai,
        };
    }

    private static ChatWire? ParseWire(string raw)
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
            return JsonSerializer.Deserialize<ChatWire>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            _ = ex;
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

        var startIndex = text.IndexOf('{');
        var last = text.LastIndexOf('}');
        return startIndex >= 0 && last > startIndex ? text[startIndex..(last + 1)] : null;
    }

    private static string NormalizeKeys(string json) => json
        .Replace("\"citation_indexes\"", "\"citationIndexes\"", StringComparison.Ordinal)
        .Replace("\"citation_index\"", "\"citationIndexes\"", StringComparison.Ordinal);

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

    private static string Clean(string? text) =>
        string.Join(' ', (text ?? string.Empty).Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static void Validate(AiChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ModelId))
        {
            throw new InvalidOperationException("Lipsește modelul LLM.");
        }

        if (string.IsNullOrWhiteSpace(request.Question))
        {
            throw new InvalidOperationException("Întrebarea este goală.");
        }

        if (request.Question.Length > 4000)
        {
            throw new InvalidOperationException("Întrebarea este prea lungă.");
        }

        if (request.Context.Count > 40)
        {
            throw new InvalidOperationException("Prea multe fragmente de context.");
        }
    }

    private sealed class ChatWire
    {
        public bool Insufficient { get; set; }
        public List<SegmentWire>? Segments { get; set; }
    }

    private sealed class SegmentWire
    {
        public string? Text { get; set; }
        public string? Origin { get; set; }
        public List<int>? CitationIndexes { get; set; }
    }
}
