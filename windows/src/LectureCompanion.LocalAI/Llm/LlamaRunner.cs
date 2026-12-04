using System.Diagnostics;
using System.Text;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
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

    public async Task<LlamaLoadResult> LoadAsync(
        string modelId,
        string modelPath,
        int gpuLayers,
        int contextSize,
        int threads,
        CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_weights is not null && _loadedModelId == modelId)
            {
                return new LlamaLoadResult(0, gpuLayers, gpuLayers, contextSize, gpuLayers == 0, "Modelul era deja încărcat.");
            }

            UnloadCore();
            var watch = Stopwatch.StartNew();
            try
            {
                _weights = await Task.Run(
                    () => LLamaWeights.LoadFromFile(CreateParams(modelPath, contextSize, threads, gpuLayers)),
                    ct);
                _parameters = CreateParams(modelPath, contextSize, threads, gpuLayers);
                _loadedModelId = modelId;
                watch.Stop();
                logger.LogInformation("LLM loaded: {Model} gpu_layers={Layers} ctx={Context}", modelId, gpuLayers, contextSize);
                return new LlamaLoadResult(watch.ElapsedMilliseconds, gpuLayers, gpuLayers, contextSize, gpuLayers == 0, null);
            }
            catch (Exception ex) when (gpuLayers > 0)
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
                watch.Stop();
                return new LlamaLoadResult(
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

    public async Task<LlamaGenerationResult> GenerateAsync(
        string prompt,
        int maxTokens,
        CancellationToken ct,
        string? grammarGbnf = null,
        string grammarRoot = JsonGrammar.Root)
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
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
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
