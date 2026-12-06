using LectureCompanion.Services;
using NAudio.Wave;

namespace LectureCompanion.App.Audio;

/// <summary>
/// Playback of a locally synthesized WAV. Only natural completion succeeds.
/// </summary>
public sealed class WaveOutPlayback : IAudioPlayback
{
    private readonly object _sync = new();
    private WaveOutEvent? _output;
    private Action? _stop;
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
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(wavPath) || !File.Exists(wavPath))
        {
            throw new FileNotFoundException("Fișierul audio sintetizat nu există.", wavPath);
        }

        using var reader = new AudioFileReader(wavPath);
        using var output = new WaveOutEvent { Volume = _volume };
        output.Init(reader);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<StoppedEventArgs> handler = (_, args) =>
        {
            if (args.Exception is { } error)
            {
                stopped.TrySetException(error);
            }
            else
            {
                stopped.TrySetResult();
            }
        };

        void Interrupt()
        {
            lock (_sync)
            {
                if (ReferenceEquals(_output, output) && stopped.TrySetCanceled(ct))
                {
                    try
                    {
                        output.Stop();
                    }
                    catch (Exception)
                    {
                        // The device may already have stopped.
                    }
                }
            }
        }

        output.PlaybackStopped += handler;
        try
        {
            using var registration = ct.Register(Interrupt);
            lock (_sync)
            {
                ct.ThrowIfCancellationRequested();
                _output = output;
                _stop = Interrupt;
                output.Play();
            }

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
                    _stop = null;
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

            PlaybackStopped?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Stop()
    {
        Action? stop;
        lock (_sync)
        {
            stop = _stop;
        }

        stop?.Invoke();
    }
}
