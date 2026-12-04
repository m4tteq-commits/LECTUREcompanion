using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace LectureCompanion.LocalAI.Asr;

public sealed record DecodedAudio(float[] Samples, int SampleRate, long DurationMs);

/// <summary>
/// Decodes any Windows Media Foundation format (WAV, M4A/AAC, MP3, FLAC) to
/// 16 kHz mono float samples. The original file is opened read-only.
/// </summary>
public sealed class AudioDecoder
{
    private static int _started;

    public async Task<DecodedAudio> DecodeAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Fișierul audio nu există.", path);
        }

        if (Interlocked.Exchange(ref _started, 1) == 0)
        {
            MediaFoundationApi.Startup();
        }

        return await Task.Run(() =>
        {
            using var reader = new MediaFoundationReader(path);
            ISampleProvider provider = reader.ToSampleProvider();
            if (provider.WaveFormat.Channels == 2)
            {
                provider = new StereoToMonoSampleProvider(provider)
                {
                    LeftVolume = 0.5f,
                    RightVolume = 0.5f,
                };
            }
            else if (provider.WaveFormat.Channels > 2)
            {
                throw new InvalidOperationException(
                    $"Fișierul audio are {provider.WaveFormat.Channels} canale; sunt acceptate mono sau stereo.");
            }

            if (provider.WaveFormat.SampleRate != 16000)
            {
                provider = new WdlResamplingSampleProvider(provider, 16000);
            }

            const int sampleRate = 16000;
            var samples = new List<float>((int)Math.Min(int.MaxValue - 1, reader.TotalTime.TotalSeconds * sampleRate));
            var buffer = new float[sampleRate * 4];
            var total = 0;
            int read;
            while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                samples.AddRange(buffer.AsSpan(0, read).ToArray());
                total += read;
                if (total > sampleRate * 60L * 60 * 6)
                {
                    throw new InvalidOperationException("Fișierul audio depășește limita de 6 ore pentru un singur job.");
                }
            }

            var array = samples.ToArray();
            return new DecodedAudio(array, sampleRate, array.Length * 1000L / sampleRate);
        }, ct);
    }
}

public sealed record AudioChunk(int Index, int StartSample, int EndSample)
{
    public long StartMs => StartSample * 1000L / AudioSegmenter.SampleRate;
    public long EndMs => EndSample * 1000L / AudioSegmenter.SampleRate;
    public int Length => EndSample - StartSample;
}

/// <summary>
/// Splits long audio at the quietest 200 ms window near the target length,
/// preserving the original timeline. No timestamp is invented: offsets are
/// sample indices converted to milliseconds.
/// </summary>
public static class AudioSegmenter
{
    public const int SampleRate = 16000;
    private const int FrameSamples = 320; // 20 ms

    public static IReadOnlyList<AudioChunk> Plan(
        float[] samples,
        TimeSpan? target = null,
        TimeSpan? max = null,
        TimeSpan? min = null)
    {
        var targetSamples = (int)((target ?? TimeSpan.FromSeconds(45)).TotalSeconds * SampleRate);
        var maxSamples = (int)((max ?? TimeSpan.FromSeconds(60)).TotalSeconds * SampleRate);
        var minSamples = (int)((min ?? TimeSpan.FromSeconds(20)).TotalSeconds * SampleRate);
        if (samples.Length <= maxSamples)
        {
            return [new AudioChunk(0, 0, samples.Length)];
        }

        var chunks = new List<AudioChunk>();
        var start = 0;
        var index = 0;
        while (samples.Length - start > maxSamples)
        {
            var planned = start + targetSamples;
            var low = Math.Max(start + minSamples, planned - (int)(12 * SampleRate));
            var high = Math.Min(start + maxSamples, planned + (int)(12 * SampleRate));
            if (high - low < FrameSamples)
            {
                low = start + Math.Min(minSamples, maxSamples - FrameSamples);
                high = Math.Min(samples.Length, start + maxSamples);
            }

            var split = FindQuietest(samples, low, Math.Max(low + FrameSamples, high));
            split = Math.Clamp(split, start + minSamples, start + maxSamples);
            split = Math.Min(split, samples.Length);
            if (split <= start)
            {
                break;
            }

            chunks.Add(new AudioChunk(index++, start, split));
            start = split;
        }

        if (start < samples.Length)
        {
            chunks.Add(new AudioChunk(index, start, samples.Length));
        }

        return chunks;
    }

    private static int FindQuietest(float[] samples, int low, int high)
    {
        high = Math.Min(high, samples.Length - 1);
        low = Math.Clamp(low, 0, high - FrameSamples);
        var bestStart = low;
        var bestEnergy = double.MaxValue;

        // Score a 200 ms window so a single quiet frame between words is not
        // mistaken for a real pause.
        const int windowFrames = 10;
        for (var frame = low; frame + FrameSamples * windowFrames <= high; frame += FrameSamples)
        {
            double energy = 0;
            for (var offset = 0; offset < FrameSamples * windowFrames; offset += 8)
            {
                var sample = samples[frame + offset];
                energy += sample * sample;
            }

            if (energy < bestEnergy)
            {
                bestEnergy = energy;
                bestStart = frame + (FrameSamples * windowFrames) / 2;
            }
        }

        return bestStart;
    }
}
