using NAudio.Dsp;

namespace LectureCompanion.LocalAI.Asr;

/// <summary>Attenuates late reflections in mono speech without changing the sample timeline.</summary>
public static class RoomAudioEnhancer
{
    private const int FrameSize = 512;
    private const int HopSize = 128;
    private const int DelayFrames = 7; // Ignore early reflections (<56 ms).
    private const int Bins = FrameSize / 2 + 1;
    private static readonly float[] Window = Enumerable.Range(0, FrameSize)
        .Select(index => MathF.Sin(MathF.PI * (index + 0.5f) / FrameSize)).ToArray();

    public static void ReduceLateReverb(Span<float> samples, CancellationToken ct = default)
    {
        if (samples.Length < FrameSize)
        {
            return;
        }

        var highPass = BiQuadFilter.HighPassFilter(AudioSegmenter.SampleRate, 75, 0.707f);
        for (var i = 0; i < samples.Length; i++)
        {
            if (i % 8192 == 0)
            {
                ct.ThrowIfCancellationRequested();
            }
            samples[i] = highPass.Transform(samples[i]);
        }

        var frame = new Complex[FrameSize];
        var output = new float[samples.Length];
        var history = new float[DelayFrames * Bins];
        var latePower = new float[Bins];
        var frameNumber = 0;
        for (var start = HopSize - FrameSize; start < samples.Length; start += HopSize, frameNumber++)
        {
            ct.ThrowIfCancellationRequested();
            for (var i = 0; i < FrameSize; i++)
            {
                var sampleIndex = start + i;
                frame[i].X = (uint)sampleIndex < (uint)samples.Length ? samples[sampleIndex] * Window[i] : 0;
                frame[i].Y = 0;
            }

            FastFourierTransform.FFT(true, 9, frame);
            var historyOffset = frameNumber % DelayFrames * Bins;
            for (var bin = 0; bin < Bins; bin++)
            {
                var power = frame[bin].X * frame[bin].X + frame[bin].Y * frame[bin].Y;
                var delayed = history[historyOffset + bin];
                history[historyOffset + bin] = power;
                // Exponential power envelope of preceding speech. Limit attenuation
                // so overlapping syllables do not vanish with the reverberant tail.
                latePower[bin] = 0.94f * latePower[bin] + 0.06f * delayed;
                var gain = MathF.Sqrt(Math.Clamp(1 - 1.15f * latePower[bin] / (power + 1e-12f), 0.16f, 1));
                frame[bin].X *= gain;
                frame[bin].Y *= gain;
                if (bin is > 0 and < Bins - 1)
                {
                    frame[FrameSize - bin].X *= gain;
                    frame[FrameSize - bin].Y *= gain;
                }
            }

            FastFourierTransform.FFT(false, 9, frame);
            for (var i = 0; i < FrameSize; i++)
            {
                var sampleIndex = start + i;
                if ((uint)sampleIndex < (uint)output.Length)
                {
                    // Four overlapping sine windows sum to two in power.
                    output[sampleIndex] += frame[i].X * Window[i] * 0.5f;
                }
            }
        }

        output.CopyTo(samples);
    }
}
