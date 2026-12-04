using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace LectureCompanion.Services;

/// <summary>
/// Optional Silero VAD v5 inference over 16 kHz mono frames. The model is a
/// local ONNX file; when it is absent the microphone capture falls back to the
/// energy gate, so the application still works without the extra asset.
///
/// The v5 ONNX export does not keep audio context inside the recurrent state.
/// Every call must receive the previous 64 samples prepended to the new
/// 512-sample frame (a 576-sample tensor). Calling it with only 512 samples
/// produces near-zero probabilities even on clean speech, which was observed
/// during Phase 7 acceptance.
/// </summary>
public sealed class SileroVadDetector : IDisposable
{
    public const int SampleRate = 16_000;
    public const int FrameSize = 512;
    public const int ContextSize = 64;

    private readonly InferenceSession _session;
    private readonly float[] _context = new float[ContextSize];
    private DenseTensor<float> _state = NewState();

    private SileroVadDetector(InferenceSession session)
    {
        _session = session;
    }

    public static SileroVadDetector? TryCreate(string modelPath)
    {
        if (!File.Exists(modelPath))
        {
            return null;
        }

        try
        {
            var options = new SessionOptions
            {
                IntraOpNumThreads = 1,
                InterOpNumThreads = 1,
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            };
            return new SileroVadDetector(new InferenceSession(modelPath, options));
        }
        catch (Exception)
        {
            // A missing/corrupt/optional model must not break microphone access.
            return null;
        }
    }

    /// <summary>Speech probability for one 512-sample frame (0..1).</summary>
    public float Process(ReadOnlySpan<float> samples)
    {
        if (samples.Length != FrameSize)
        {
            throw new ArgumentException($"Silero VAD needs exactly {FrameSize} samples.", nameof(samples));
        }

        var input = new DenseTensor<float>(new[] { 1, ContextSize + FrameSize });
        for (var i = 0; i < ContextSize; i++)
        {
            input[0, i] = _context[i];
        }

        for (var i = 0; i < FrameSize; i++)
        {
            input[0, ContextSize + i] = samples[i];
        }

        var sampleRate = new DenseTensor<long>(new[] { (long)SampleRate }, new[] { 1 });
        var inputs = new[]
        {
            NamedOnnxValue.CreateFromTensor("input", input),
            NamedOnnxValue.CreateFromTensor("state", _state),
            NamedOnnxValue.CreateFromTensor("sr", sampleRate),
        };

        using var results = _session.Run(inputs);
        var probability = results.First(result => result.Name == "output").AsTensor<float>()[0, 0];

        // Copy the recurrent state into a tensor we own. The tensor returned by
        // the session is backed by the native result buffer, which is released
        // when `results` is disposed; reusing it on the next call would read
        // freed memory and produce erratic speech probabilities.
        var nextState = results.First(result => result.Name == "stateN").AsTensor<float>();
        _state = new DenseTensor<float>(nextState.ToArray(), new[] { 2, 1, 128 });

        // The next call reuses the tail of this frame as its context.
        for (var i = 0; i < ContextSize; i++)
        {
            _context[i] = samples[FrameSize - ContextSize + i];
        }

        return probability;
    }

    public void Reset()
    {
        _state = NewState();
        Array.Clear(_context);
    }

    public void Dispose() => _session.Dispose();

    private static DenseTensor<float> NewState() => new(new[] { 2, 1, 128 });
}
