using System.Diagnostics;
using System.Text;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Hardware;

namespace LectureCompanion.LocalAI.Llm;

public sealed record LlamaLoadResult(
    long LoadMs,
    int GpuLayersRequested,
    int GpuLayersUsed,
    int ContextSize,
    bool CpuFallback,
    string? Note);

public sealed record LlamaGenerationResult(
    string Text,
    long GenerationMs,
    long? FirstTokenMs,
    int TokensApprox);

/// <summary>
/// One LLM loaded at a time. If the CUDA backend cannot load (missing runtime,
/// OOM, unsupported driver), loading retries on CPU and reports the fallback.
/// No prompt, transcript or generated text is written to logs.
/// </summary>
public sealed class LlamaRunner(ILogger<LlamaRunner> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LLamaWeights? _weights;
    private ModelParams? _parameters;
    private string? _loadedModelId;
    private LlamaLoadResult? _lastLoad;
    private AiComputeMode _loadedMode;

    static LlamaRunner()
    {
        // LLamaSharp defaults to the CPU native library. Select the CUDA build
        // explicitly when the CUDA 12 runtime is present; auto-fallback keeps
        // the engine usable if the GPU cannot be initialised.
        if (HardwareDetector.CudaRuntimePresent())
        {
            try
            {
                NativeLibraryConfig.All.WithCuda(true).WithAutoFallback(true);
            }
            catch (Exception)
            {
                // Keep the default CPU selection.
            }
        }
    }

    public string? LoadedModelId => _loadedModelId;

    public string FormatChatPrompt(string system, string user)
    {
        _gate.Wait();
        try
        {
            if (_weights is null)
            {
                throw new InvalidOperationException("Modelul LLM nu este încărcat.");
            }

            if (_loadedModelId?.StartsWith("local-", StringComparison.Ordinal) != true)
            {
                return $"<|im_start|>system\n{system}<|im_end|>\n<|im_start|>user\n{user}<|im_end|>\n<|im_start|>assistant\n";
            }

            try
            {
                var template = new LLamaTemplate(_weights, strict: true) { AddAssistant = true };
                template.Add("system", system);
                template.Add("user", user);
                var formatted = Encoding.UTF8.GetString(template.Apply());
                if (!string.IsNullOrWhiteSpace(formatted) && formatted.Contains(user, StringComparison.Ordinal))
                {
                    if (formatted.Contains(system, StringComparison.Ordinal))
                    {
                        return formatted;
                    }

                    template.Clear();
                    template.Add("user", $"{system}\n\n{user}");
                    formatted = Encoding.UTF8.GetString(template.Apply());
                    if (formatted.Contains(user, StringComparison.Ordinal))
                    {
                        return formatted;
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                logger.LogInformation("Șablonul modelului nu este disponibil: {Type}", ex.GetType().Name);
            }

            return $"{system}\n\nUser:\n{user}\n\nAssistant:\n";
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<LlamaLoadResult> LoadAsync(
        string modelId,
        string modelPath,
        int gpuLayers,
        int contextSize,
        int threads,
        CancellationToken ct,
        AiExecutionOptions? execution = null)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var mode = execution?.Mode ?? AiComputeMode.Automatic;
            if (_weights is not null && _loadedModelId == modelId && _loadedMode == mode &&
                _lastLoad is { } cached && cached.GpuLayersRequested == gpuLayers && cached.ContextSize == contextSize)
            {
                return cached with { LoadMs = 0 };
            }

            UnloadCore();
            var watch = Stopwatch.StartNew();
            try
            {
                if (gpuLayers > 0 && !NativeApi.llama_supports_gpu_offload())
                {
                    throw new InvalidOperationException("Backend-ul llama.cpp activ nu poate folosi GPU.");
                }

                _weights = await Task.Run(
                    () => LLamaWeights.LoadFromFile(CreateParams(modelPath, contextSize, threads, gpuLayers)),
                    ct);
                var layerCount = checked((int)_weights.NativeHandle.LayerCount);
                var usedLayers = Math.Min(gpuLayers, layerCount);
                if (mode == AiComputeMode.Hybrid && gpuLayers >= layerCount)
                {
                    UnloadCore();
                    if (layerCount < 2)
                    {
                        throw new InvalidOperationException("Modelul are prea puține straturi pentru modul GPU + CPU.");
                    }

                    usedLayers = layerCount - 1;
                    _weights = await Task.Run(
                        () => LLamaWeights.LoadFromFile(CreateParams(modelPath, contextSize, threads, usedLayers)), ct);
                }

                var parameterLayers = mode == AiComputeMode.Hybrid ? usedLayers : gpuLayers;
                _parameters = CreateParams(modelPath, contextSize, threads, parameterLayers);
                _loadedModelId = modelId;
                _loadedMode = mode;
                watch.Stop();
                logger.LogInformation("GGUF loaded: {Model} gpu_layers={Layers}/{Total} mode={Mode} ctx={Context}",
                    modelId, usedLayers, layerCount, mode, contextSize);
                return _lastLoad = new LlamaLoadResult(watch.ElapsedMilliseconds, gpuLayers, usedLayers, contextSize, false, null);
            }
            catch (Exception ex) when (gpuLayers > 0 && mode == AiComputeMode.Automatic && ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    "LLM GPU load failed ({Type}: {Message}); retrying on CPU",
                    ex.GetType().Name,
                    ex.Message);
                UnloadCore();
                _weights = await Task.Run(
                    () => LLamaWeights.LoadFromFile(CreateParams(modelPath, contextSize, threads, 0)),
                    ct);
                _parameters = CreateParams(modelPath, contextSize, threads, 0);
                _loadedModelId = modelId;
                _loadedMode = mode;
                watch.Stop();
                return _lastLoad = new LlamaLoadResult(
                    watch.ElapsedMilliseconds,
                    gpuLayers,
                    0,
                    contextSize,
                    true,
                    "GPU indisponibil sau memorie insuficientă; modelul rulează pe CPU.");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_weights is null || _parameters is null)
            {
                throw new InvalidOperationException("Modelul de embeddings nu este încărcat.");
            }

            var contextSize = (uint)Math.Clamp(_weights.ContextSize, 32, 2048);
            using var embedder = new LLamaEmbedder(_weights, _parameters with
            {
                ContextSize = contextSize,
                BatchSize = contextSize,
                UBatchSize = contextSize,
            });
            var vectors = new List<float[]>(texts.Count);
            foreach (var text in texts)
            {
                var input = text;
                var tokenCount = _weights.Tokenize(input, true, false, Encoding.UTF8).Length;
                while (tokenCount > contextSize)
                {
                    var length = Math.Max(1, (int)((long)input.Length * (contextSize - 2) / tokenCount));
                    if (char.IsHighSurrogate(input[length - 1]))
                    {
                        length--;
                    }
                    input = input[..length];
                    tokenCount = _weights.Tokenize(input, true, false, Encoding.UTF8).Length;
                }

                var values = await embedder.GetEmbeddings(input, ct);
                if (values.Count != 1 || values[0].Length == 0 ||
                    !values[0].All(float.IsFinite) || !values[0].Any(value => value != 0))
                {
                    throw new InvalidOperationException("Modelul trebuie să emită un singur vector valid pentru fiecare text.");
                }
                vectors.Add(values[0]);
            }
            return vectors;
        }
        finally
        {
            _gate.Release();
        }
    }

    internal async Task<int> CountPromptTokensAsync(string prompt, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var weights = _weights ?? throw new InvalidOperationException("Modelul LLM nu este incarcat.");
            return weights.Tokenize(prompt, true, true, Encoding.UTF8).Length;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<LlamaGenerationResult> GenerateAsync(
        string prompt,
        int maxTokens,
        CancellationToken ct,
        string? grammarGbnf = null,
        string grammarRoot = JsonGrammar.Root) =>
        GenerateCoreAsync(prompt, maxTokens, ct, grammarGbnf, grammarRoot, allowPayloadDebug: true);

    internal Task<LlamaGenerationResult> GenerateStudyGuideAsync(string prompt, int maxTokens,
        CancellationToken ct, string grammar) =>
        GenerateCoreAsync(prompt, maxTokens, ct, grammar, JsonGrammar.Root, allowPayloadDebug: false);

    private async Task<LlamaGenerationResult> GenerateCoreAsync(string prompt, int maxTokens, CancellationToken ct,
        string? grammarGbnf, string grammarRoot, bool allowPayloadDebug)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_weights is null || _parameters is null)
            {
                throw new InvalidOperationException("Modelul LLM nu este încărcat.");
            }

            var executor = new StatelessExecutor(_weights, _parameters);
            var grammar = string.IsNullOrWhiteSpace(grammarGbnf) ? null : new Grammar(grammarGbnf, grammarRoot);
            var pipeline = grammar is null
                ? new DefaultSamplingPipeline
                {
                    Temperature = 0.2f,
                    TopK = 40,
                    TopP = 0.9f,
                    RepeatPenalty = 1.1f,
                    Seed = 42,
                }
                : new DefaultSamplingPipeline
                {
                    Temperature = 0.2f,
                    TopK = 40,
                    TopP = 0.9f,
                    RepeatPenalty = 1.1f,
                    Seed = 42,
                    Grammar = grammar,
                };
            var inference = new InferenceParams
            {
                MaxTokens = maxTokens,
                AntiPrompts = ["<|im_end|>", "<|endoftext|>"],
                SamplingPipeline = pipeline,
            };

            var text = new StringBuilder();
            var watch = Stopwatch.StartNew();
            long? firstToken = null;
            var pieces = 0;
            await foreach (var piece in executor.InferAsync(prompt, inference, ct))
            {
                if (piece.Length == 0)
                {
                    continue;
                }

                firstToken ??= watch.ElapsedMilliseconds;
                text.Append(piece);
                pieces++;
                if (pieces >= maxTokens)
                {
                    break;
                }
            }

            watch.Stop();
            var output = text.ToString();
            if (allowPayloadDebug)
                DumpDebug(prompt, output, maxTokens, pieces);
            return new LlamaGenerationResult(output, watch.ElapsedMilliseconds, firstToken, pieces);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void DumpDebug(string prompt, string output, int maxTokens, int pieces)
    {
        var dir = Environment.GetEnvironmentVariable("LC_LLM_DEBUG_DIR");
        if (string.IsNullOrWhiteSpace(dir))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"llm-{DateTime.Now:HHmmss-fff}.txt");
            File.WriteAllText(path, $"maxTokens={maxTokens} pieces={pieces}\n=== PROMPT ===\n{prompt}\n=== OUTPUT ===\n{output}\n=== END ===\n");
        }
        catch
        {
            // Diagnostics must never break generation.
        }
    }

    public void Unload()
    {
        _gate.Wait();
        try
        {
            UnloadCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void UnloadCore()
    {
        _weights?.Dispose();
        _weights = null;
        _parameters = null;
        _loadedModelId = null;
        _lastLoad = null;
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
    }

    public static int SelectGpuLayers(
        string modelId, AiHardwareInfo hardware, AiExecutionOptions? execution, bool embeddings = false)
    {
        var mode = execution?.Mode ?? AiComputeMode.Automatic;
        if (mode is AiComputeMode.Gpu or AiComputeMode.Hybrid && !hardware.CudaRuntimePresent)
        {
            throw new InvalidOperationException("CUDA nu este disponibil. Pentru acest model poți selecta CPU.");
        }

        return mode switch
        {
            AiComputeMode.Cpu => 0,
            AiComputeMode.Gpu => 999,
            AiComputeMode.Hybrid => Math.Clamp(execution!.GpuLayers, 1, 200),
            AiComputeMode.Automatic when hardware.CudaRuntimePresent =>
                embeddings ? 999 : SuggestedGpuLayers(modelId, hardware.VramFreeBytes),
            AiComputeMode.Automatic => 0,
            _ => throw new ArgumentException("Modul de calcul nu este valid."),
        };
    }

    public static int SuggestedGpuLayers(string modelId, long? vramFreeBytes)
    {
        var freeMb = (vramFreeBytes ?? 0) / 1024 / 1024;
        if (freeMb < 2400)
        {
            return 0;
        }

        if (modelId.Contains("3b", StringComparison.OrdinalIgnoreCase))
        {
            return freeMb > 3500 ? 99 : 24;
        }

        if (modelId.Contains("7b", StringComparison.OrdinalIgnoreCase))
        {
            return freeMb switch
            {
                > 5200 => 24,
                > 4400 => 16,
                > 3600 => 8,
                _ => 0,
            };
        }

        // 14B q4 does not fit in 6 GB; a few layers would make it slower and
        // unstable, so it always runs on CPU on this target.
        return 0;
    }

    public static int SuggestedContextSize(string modelId) =>
        modelId.Contains("14b", StringComparison.OrdinalIgnoreCase) ? 4096 : 8192;

    private static ModelParams CreateParams(string path, int contextSize, int threads, int gpuLayers) =>
        new(path)
        {
            ContextSize = (uint)contextSize,
            GpuLayerCount = gpuLayers,
            NoKqvOffload = gpuLayers == 0,
            Threads = Math.Max(2, threads),
            BatchSize = 128,
        };

    public void Dispose()
    {
        _gate.Wait();
        try
        {
            UnloadCore();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }
}
