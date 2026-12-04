using LectureCompanion.Services;
using NAudio.Wave;

namespace LectureCompanion.App.Audio;

/// <summary>
/// Playback of a locally synthesized WAV. PlayAsync completes when the clip
/// finishes or when Stop/cancellation interrupts it, so the voice service can
/// return the turn to Idle immediately after an interruption.
/// </summary>
public sealed class WaveOutPlayback : IAudioPlayback
{
    private readonly object _sync = new();
    private WaveOutEvent? _output;
    private AudioFileReader? _reader;
    private float _volume = 0.8f;

    public bool IsPlaying
    {
        get
        {
            lock (_sync)
            {
                return _output?.PlaybackState == PlaybackState.Playing;
            }
        }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = (float)Math.Clamp(value, 0, 1);
            lock (_sync)
            {
                if (_output is not null)
                {
                    _output.Volume = _volume;
                }
            }
        }
    }

    public event EventHandler? PlaybackStopped;

    public async Task PlayAsync(string wavPath, CancellationToken ct = default)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(wavPath) || !File.Exists(wavPath))
        {
            throw new FileNotFoundException("Fișierul audio sintetizat nu există.", wavPath);
        }

        var reader = new AudioFileReader(wavPath);
        var output = new WaveOutEvent { Volume = _volume };
        output.Init(reader);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<StoppedEventArgs> handler = (_, _) => stopped.TrySetResult();
        output.PlaybackStopped += handler;
        lock (_sync)
        {
            _output = output;
            _reader = reader;
        }

        using var registration = ct.Register(() =>
        {
            try
            {
                output.Stop();
            }
            catch (Exception)
            {
                // Device teardown races are harmless here.
            }

            stopped.TrySetResult();
        });

        try
        {
            output.Play();
            await stopped.Task;
        }
        finally
        {
            output.PlaybackStopped -= handler;
            lock (_sync)
            {
                if (ReferenceEquals(_output, output))
                {
                    _output = null;
                    _reader = null;
                }
            }

            try
            {
                output.Stop();
            }
            catch (Exception)
            {
                // Already stopped.
            }

            output.Dispose();
            reader.Dispose();
            PlaybackStopped?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Stop()
    {
        WaveOutEvent? output;
        lock (_sync)
        {
            output = _output;
        }

        try
        {
            output?.Stop();
        }
        catch (Exception)
        {
            // Already stopped.
        }
    }
}
