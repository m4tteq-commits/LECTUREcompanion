using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Hardware;
using LectureCompanion.LocalAI.Models;

namespace LectureCompanion.LocalAI.Llm;

/// <summary>
/// Grounded flashcards/quiz generation. The LLM output is treated as a draft:
/// source aliases are mapped to real segment ids, invalid references are
/// removed, quiz options are checked, and deterministic lesson-derived items
/// fill the gap when the model returns nothing usable.
/// </summary>
public sealed class StudyGenerator(
    ModelManager models,
    LlamaRunner runner,
    ILogger<StudyGenerator> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly string[] Categories =
        ["definition", "concept", "formula", "example", "application", "other"];

    public async Task<AiStudyResult> RunAsync(
        AiStudyRequest request,
        Func<double, string, CancellationToken, Task> progress,
        CancellationToken ct)
    {
        ValidateRequest(request);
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
        var monitor = new ResourceMonitor();
        monitor.Start();
        var metrics = new Metrics();
        try
        {
            await progress(0.02, "llm_loading", ct);
            var load = await runner.LoadAsync(
                request.ModelId,
                modelPath,
                gpuLayers,
                contextSize,
                HardwareDetector.RecommendedCpuThreads(),
                ct);

            var maxOutput = MaxOutput(request.Kind, request.Count);
            var prompt = request.Kind == AiStudyKinds.Flashcards
                ? StudyPrompt.BuildFlashcardsPrompt(request, maxOutput)
                : StudyPrompt.BuildQuizPrompt(request, maxOutput);
            await progress(0.15, request.Kind == AiStudyKinds.Flashcards ? "llm_flashcards" : "llm_quiz", ct);
            var raw = await CallJsonAsync(prompt, maxOutput, metrics, ct);
            await progress(0.9, "llm_validating", ct);

            var aliases = BuildAliases(request.Segments);
            var wire = ParseWire(raw);
            var removed = 0;
            List<AiStudyFlashcard> flashcards = [];
            List<AiStudyQuizQuestion> questions = [];
            if (wire is not null)
            {
                if (request.Kind == AiStudyKinds.Flashcards)
                {
                    flashcards = NormalizeFlashcards(wire, request, aliases, warnings, ref removed);
                }
                else
                {
                    questions = NormalizeQuestions(wire, request, aliases, warnings, ref removed);
                }
            }

            if (request.Kind == AiStudyKinds.Flashcards && flashcards.Count < Math.Min(4, request.Count))
            {
                logger.LogInformation(
                    "Study flashcards: model produced {Count} grounded cards, topping up deterministically.",
                    flashcards.Count);
                warnings.Add("Modelul a produs prea puține carduri valide; s-au adăugat carduri deterministe din lecție.");
                flashcards = flashcards
                    .Concat(FallbackFlashcards(request, flashcards.Count, request.Count))
                    .Take(Math.Max(4, request.Count))
                    .ToList();
            }
            else if (request.Kind == AiStudyKinds.Quiz && questions.Count < Math.Min(3, request.Count))
            {
                logger.LogInformation(
                    "Study quiz: model produced {Count} grounded questions, topping up deterministically.",
                    questions.Count);
                warnings.Add("Modelul a produs prea puține întrebări valide; s-au adăugat întrebări deterministe din lecție.");
                questions = questions
                    .Concat(FallbackQuestions(request, questions.Count, request.Count))
                    .Take(Math.Max(3, request.Count))
                    .ToList();
            }

            if (request.Kind == AiStudyKinds.Flashcards && flashcards.Count == 0)
            {
                throw new InvalidOperationException(
                    "Lecția nu are suficiente elemente cu sursă pentru flashcards. Regenerează lecția sau adaugă carduri manual.");
            }

            if (request.Kind == AiStudyKinds.Quiz && questions.Count == 0)
            {
                throw new InvalidOperationException(
                    "Lecția nu are suficiente elemente cu sursă pentru quiz. Regenerează lecția sau adaugă întrebări manual.");
            }

            if (removed > 0)
            {
                warnings.Add($"{removed} referințe de segment inexistente au fost eliminate.");
            }

            await progress(0.98, "study_ready", ct);
            var usage = monitor.Stop();
            var runtime = usage.PeakVramBytes is > 0 ? "CUDA" : "CPU";
            if (gpuLayers > 0 && usage.PeakVramBytes is null)
            {
                warnings.Add("Backend-ul CUDA nu a fost folosit; modelul a rulat pe CPU.");
            }

            return new AiStudyResult(
                request.ModelId,
                request.Kind,
                StudyPrompt.Version,
                runtime,
                load.LoadMs,
                metrics.GenerationMs,
                metrics.GenerationMs,
                metrics.Tokens,
                metrics.TokensPerSecond,
                usage.PeakRamBytes,
                usage.PeakVramBytes,
                flashcards,
                questions,
                warnings);
        }
        finally
        {
            monitor.Dispose();
            runner.Unload();
        }
    }

    private async Task<string> CallJsonAsync(string user, int maxTokens, Metrics metrics, CancellationToken ct)
    {
        var prompt = $"<|im_start|>system\n{StudyPrompt.System()}<|im_end|>\n<|im_start|>user\n{user}<|im_end|>\n<|im_start|>assistant\n";
        var result = await runner.GenerateAsync(prompt, maxTokens, ct, JsonGrammar.Gbnf, JsonGrammar.Root);
        metrics.Add(result);
        if (ParseWire(result.Text) is not null)
        {
            return result.Text;
        }

        var repair = StudyPrompt.BuildRepairPrompt(result.Text);
        var repaired = await runner.GenerateAsync(
            $"<|im_start|>system\n{StudyPrompt.System()}<|im_end|>\n<|im_start|>user\n{repair}<|im_end|>\n<|im_start|>assistant\n",
            Math.Min(1200, maxTokens),
            ct,
            JsonGrammar.Gbnf,
            JsonGrammar.Root);
        metrics.Add(repaired);
        return repaired.Text;
    }

    private static List<AiStudyFlashcard> NormalizeFlashcards(
        StudyWire wire,
        AiStudyRequest request,
        IReadOnlyList<string> aliases,
        List<string> warnings,
        ref int removed)
    {
        var aliasMap = BuildAliasMap(aliases, request.Segments);
        var valid = request.Segments.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var result = new List<AiStudyFlashcard>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in wire.Flashcards ?? [])
        {
            if (string.IsNullOrWhiteSpace(card.Question) || string.IsNullOrWhiteSpace(card.Answer))
            {
                continue;
            }

            var question = Clean(card.Question);
            var answer = Clean(card.Answer);
            if (!seen.Add(question + "|" + answer))
            {
                continue;
            }

            var refs = MapRefs(card.SourceSegmentIds, aliasMap, valid, ref removed);
            var origin = string.Equals(card.Origin, AiStudyOrigins.Ai, StringComparison.OrdinalIgnoreCase)
                ? AiStudyOrigins.Ai
                : refs.Count == 0
                    ? AiStudyOrigins.Verify
                    : AiStudyOrigins.Course;
            result.Add(new AiStudyFlashcard(
                question,
                answer,
                NormalizeCategory(card.Category),
                ClampDifficulty(card.Difficulty),
                refs,
                origin));
            if (result.Count >= 30)
            {
                break;
            }
        }

        return result;
    }

    private static List<AiStudyQuizQuestion> NormalizeQuestions(
        StudyWire wire,
        AiStudyRequest request,
        IReadOnlyList<string> aliases,
        List<string> warnings,
        ref int removed)
    {
        var aliasMap = BuildAliasMap(aliases, request.Segments);
        var valid = request.Segments.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var result = new List<AiStudyQuizQuestion>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var question in wire.Questions ?? [])
        {
            if (string.IsNullOrWhiteSpace(question.Prompt) || string.IsNullOrWhiteSpace(question.CorrectAnswer))
            {
                continue;
            }

            var prompt = Clean(question.Prompt);
            if (!seen.Add(prompt))
            {
                continue;
            }

            var refs = MapRefs(question.SourceSegmentIds, aliasMap, valid, ref removed);
            if (refs.Count == 0)
            {
                // A quiz question without a groundable source would ask the
                // student to learn something the course does not support.
                warnings.Add($"Întrebarea „{Truncate(prompt, 70)}” a fost eliminată: nu are sursă în transcriere.");
                continue;
            }

            var kind = NormalizeKind(question.Kind);
            var options = CleanOptions(question.Options);
            var answer = Clean(question.CorrectAnswer);
            var accepted = (question.AcceptedAnswers ?? [])
                .Select(Clean)
                .Where(a => a.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (kind == "multiple_choice")
            {
                if (options.Count < 2)
                {
                    continue;
                }

                var exact = options.FirstOrDefault(o => string.Equals(o, answer, StringComparison.OrdinalIgnoreCase))
                            ?? options.FirstOrDefault(o => o.Contains(answer, StringComparison.OrdinalIgnoreCase));
                if (exact is null)
                {
                    continue;
                }

                answer = exact;
            }
            else if (kind == "true_false")
            {
                options = ["Adevărat", "Fals"];
                if (answer.StartsWith('a') || answer.Contains("adev", StringComparison.OrdinalIgnoreCase) || answer is "true" or "1")
                {
                    answer = "Adevărat";
                }
                else if (answer.StartsWith('f') || answer.Contains("fals", StringComparison.OrdinalIgnoreCase) || answer is "false" or "0")
                {
                    answer = "Fals";
                }
                else
                {
                    continue;
                }
            }
            else
            {
                kind = "free_text";
                options = [];
                if (accepted.Count == 0)
                {
                    accepted.Add(answer);
                }
            }

            var explanation = Clean(question.Explanation ?? string.Empty);
            if (explanation.Length == 0)
            {
                explanation = "Răspunsul este susținut de segmentul sursă indicat.";
            }

            result.Add(new AiStudyQuizQuestion(
                kind,
                prompt,
                options,
                answer,
                accepted,
                explanation,
                refs,
                ClampDifficulty(question.Difficulty),
                AiStudyOrigins.Course));
            if (result.Count >= 20)
            {
                break;
            }
        }

        return result;
    }

    private static List<AiStudyFlashcard> FallbackFlashcards(
        AiStudyRequest request,
        int existing,
        int requested)
    {
        var result = new List<AiStudyFlashcard>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var target = Math.Max(4, requested);
        foreach (var definition in (request.Lesson.Definitions ?? []).Where(d => (d.SourceSegmentIds?.Count ?? 0) > 0))
        {
            Add(new AiStudyFlashcard(
                $"Ce înseamnă „{definition.Term}”?",
                definition.Definition,
                "definition",
                2,
                definition.SourceSegmentIds,
                AiStudyOrigins.Course));
        }

        foreach (var formula in (request.Lesson.Formulas ?? []).Where(f => (f.SourceSegmentIds?.Count ?? 0) > 0))
        {
            var variables = formula.Variables.Count == 0
                ? "Formula este prezentată în curs."
                : $"Variabile: {string.Join(", ", formula.Variables)}";
            Add(new AiStudyFlashcard(
                $"Ce relație exprimă formula „{Truncate(formula.Expression, 80)}”?",
                variables,
                "formula",
                3,
                formula.SourceSegmentIds,
                AiStudyOrigins.Course));
        }

        foreach (var point in (request.Lesson.KeyPoints ?? []).Where(p => (p.SourceSegmentIds?.Count ?? 0) > 0))
        {
            Add(new AiStudyFlashcard(
                $"Explică ideea: {Truncate(point.Text, 90)}",
                point.Text,
                "concept",
                3,
                point.SourceSegmentIds,
                AiStudyOrigins.Course));
        }

        foreach (var example in (request.Lesson.Examples ?? []).Where(e => (e.SourceSegmentIds?.Count ?? 0) > 0))
        {
            Add(new AiStudyFlashcard(
                $"Care este exemplul din curs pentru: {Truncate(example.Text, 80)}",
                example.Text,
                "example",
                2,
                example.SourceSegmentIds,
                AiStudyOrigins.Course));
        }

        return result;

        void Add(AiStudyFlashcard card)
        {
            if (result.Count + existing >= target)
            {
                return;
            }

            if (seen.Add(card.Question + "|" + card.Answer))
            {
                result.Add(card);
            }
        }
    }

    private static List<AiStudyQuizQuestion> FallbackQuestions(
        AiStudyRequest request,
        int existing,
        int requested)
    {
        var result = new List<AiStudyQuizQuestion>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var target = Math.Max(3, requested);
        var definitions = (request.Lesson.Definitions ?? [])
            .Where(d => (d.SourceSegmentIds?.Count ?? 0) > 0)
            .ToList();

        foreach (var definition in definitions)
        {
            var distractors = definitions
                .Where(d => !string.Equals(d.Term, definition.Term, StringComparison.OrdinalIgnoreCase))
                .Select(d => d.Definition)
                .Where(d => !string.Equals(d, definition.Definition, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => StableHash(d, definition.Term))
                .Take(3)
                .ToList();
            if (distractors.Count < 2)
            {
                continue;
            }

            var options = new[] { definition.Definition }
                .Concat(distractors)
                .OrderBy(o => StableHash(o, definition.Term + o))
                .ToList();
            Add(new AiStudyQuizQuestion(
                "multiple_choice",
                $"Care este definiția corectă pentru „{definition.Term}”?",
                options,
                definition.Definition,
                [],
                $"Definiția „{definition.Term}” este preluată din curs; celelalte variante aparțin altor termeni.",
                definition.SourceSegmentIds,
                2,
                AiStudyOrigins.Course));
        }

        foreach (var formula in (request.Lesson.Formulas ?? []).Where(f => (f.SourceSegmentIds?.Count ?? 0) > 0))
        {
            Add(new AiStudyQuizQuestion(
                "free_text",
                $"Scrie formula care apare în curs pentru: {Truncate(formula.Expression, 90)}",
                [],
                formula.Expression,
                [formula.Expression],
                formula.Variables.Count == 0
                    ? "Formula este preluată din curs."
                    : $"Formula folosește variabilele: {string.Join(", ", formula.Variables)}.",
                formula.SourceSegmentIds,
                3,
                AiStudyOrigins.Course));
        }

        foreach (var point in (request.Lesson.KeyPoints ?? []).Where(p => (p.SourceSegmentIds?.Count ?? 0) > 0))
        {
            Add(new AiStudyQuizQuestion(
                "true_false",
                $"Următoarea afirmație este susținută de curs: „{Truncate(point.Text, 140)}”.",
                ["Adevărat", "Fals"],
                "Adevărat",
                [],
                "Afirmația apare în ideile-cheie extrase din transcriere.",
                point.SourceSegmentIds,
                2,
                AiStudyOrigins.Course));
        }

        for (var i = 0; i < definitions.Count && result.Count < target; i++)
        {
            var a = definitions[i];
            var b = definitions[(i + 1) % definitions.Count];
            if (a == b || string.Equals(a.Term, b.Term, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Add(new AiStudyQuizQuestion(
                "true_false",
                $"Definiția pentru „{a.Term}” este: „{b.Definition}”.",
                ["Adevărat", "Fals"],
                "Fals",
                [],
                $"Definiția corectă pentru „{a.Term}” este: {a.Definition}",
                a.SourceSegmentIds.Concat(b.SourceSegmentIds).Distinct(StringComparer.Ordinal).ToList(),
                3,
                AiStudyOrigins.Course));
        }

        return result;

        void Add(AiStudyQuizQuestion question)
        {
            if (result.Count + existing >= target)
            {
                return;
            }

            if (seen.Add(question.Prompt))
            {
                result.Add(question);
            }
        }
    }

    private static StudyWire? ParseWire(string raw)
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
            return JsonSerializer.Deserialize<StudyWire>(json, JsonOptions);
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

        var startIndex = text.IndexOf('{');
        var last = text.LastIndexOf('}');
        return startIndex >= 0 && last > startIndex ? text[startIndex..(last + 1)] : null;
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
        .Replace("\"source_segment_ids\"", "\"sourceSegmentIds\"", StringComparison.Ordinal)
        .Replace("\"correct_answer\"", "\"correctAnswer\"", StringComparison.Ordinal)
        .Replace("\"accepted_answers\"", "\"acceptedAnswers\"", StringComparison.Ordinal)
        .Replace("\"difficulty\"", "\"difficulty\"", StringComparison.Ordinal);

    private static List<string> MapRefs(
        IReadOnlyList<string>? refs,
        IReadOnlyDictionary<string, string> aliasMap,
        IReadOnlySet<string> valid,
        ref int removed)
    {
        var result = new List<string>();
        foreach (var reference in refs ?? [])
        {
            var trimmed = reference?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                removed++;
                continue;
            }

            if (aliasMap.TryGetValue(trimmed, out var actual) && valid.Contains(actual))
            {
                if (!result.Contains(actual, StringComparer.Ordinal))
                {
                    result.Add(actual);
                }
            }
            else if (valid.Contains(trimmed) && !result.Contains(trimmed, StringComparer.Ordinal))
            {
                result.Add(trimmed);
            }
            else
            {
                removed++;
            }
        }

        return result;
    }

    private static List<string> CleanOptions(IReadOnlyList<string>? options) =>
        (options ?? [])
        .Select(o => Clean(o ?? string.Empty))
        .Where(o => o.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(6)
        .ToList();

    private static string NormalizeKind(string? kind) => (kind ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "multiple_choice" or "multiplechoice" or "mcq" or "grila" or "grilă" => "multiple_choice",
        "true_false" or "truefalse" or "adevarat_fals" or "adevărat_fals" => "true_false",
        _ => "free_text",
    };

    private static string NormalizeCategory(string? category)
    {
        var value = (category ?? string.Empty).Trim().ToLowerInvariant();
        return value switch
        {
            "definition" or "definiție" or "definitie" => "definition",
            "concept" or "concepte" => "concept",
            "formula" or "formulă" => "formula",
            "example" or "exemplu" => "example",
            "application" or "aplicație" or "aplicatie" => "application",
            _ => Categories.Contains(value) ? value : "other",
        };
    }

    private static int ClampDifficulty(int value) => Math.Clamp(value, 1, 5);

    private static int MaxOutput(string kind, int count) => kind == AiStudyKinds.Flashcards
        ? Math.Clamp(count * 110, 700, 2600)
        : Math.Clamp(count * 170, 900, 3200);

    private static string Clean(string text) => text.Trim().Replace("  ", " ", StringComparison.Ordinal);

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max].TrimEnd() + "…";

    private static int StableHash(string value, string salt)
    {
        unchecked
        {
            var hash = 17;
            foreach (var c in salt + "|" + value)
            {
                hash = hash * 31 + c;
            }

            return hash;
        }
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

    private static void ValidateRequest(AiStudyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ModelId))
        {
            throw new InvalidOperationException("Lipsește modelul LLM.");
        }

        if (request.Segments.Count == 0)
        {
            throw new InvalidOperationException("Transcrierea nu are segmente.");
        }

        if (request.Kind is not (AiStudyKinds.Flashcards or AiStudyKinds.Quiz))
        {
            throw new InvalidOperationException("Tipul materialului trebuie să fie flashcards sau quiz.");
        }

        if (request.Count is < 1 or > 30)
        {
            throw new InvalidOperationException("Numărul de elemente trebuie să fie între 1 și 30.");
        }

        if (request.Lesson is null)
        {
            throw new InvalidOperationException("Lipsește lecția AI din care se generează materialul.");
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
        public int Tokens { get; private set; }

        public double TokensPerSecond =>
            GenerationMs <= 0 ? 0 : Math.Round(Tokens / (GenerationMs / 1000.0), 2);

        public void Add(LlamaGenerationResult result)
        {
            GenerationMs += result.GenerationMs;
            Tokens += result.TokensApprox;
        }
    }

    private sealed class StudyWire
    {
        public List<FlashcardWire>? Flashcards { get; set; }
        public List<QuestionWire>? Questions { get; set; }
    }

    private sealed class FlashcardWire
    {
        public string? Question { get; set; }
        public string? Answer { get; set; }
        public string? Category { get; set; }
        public int Difficulty { get; set; } = 3;
        public List<string>? SourceSegmentIds { get; set; }
        public string? Origin { get; set; }
    }

    private sealed class QuestionWire
    {
        public string? Kind { get; set; }
        public string? Prompt { get; set; }
        public List<string>? Options { get; set; }
        public string? CorrectAnswer { get; set; }
        public List<string>? AcceptedAnswers { get; set; }
        public string? Explanation { get; set; }
        public List<string>? SourceSegmentIds { get; set; }
        public int Difficulty { get; set; } = 3;
        public string? Origin { get; set; }
    }
}
