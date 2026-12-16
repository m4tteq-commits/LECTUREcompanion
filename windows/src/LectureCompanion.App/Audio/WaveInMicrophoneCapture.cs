using LectureCompanion.Services;
using NAudio.Wave;

namespace LectureCompanion.App.Audio;

/// <summary>
/// Push-to-talk capture with WaveIn. Audio is written to a temporary 16 kHz mono
/// WAV that the engine can hand straight to Whisper. The microphone is opened
/// only for the duration of one turn; in hands-free mode a local energy check
/// stops the clip after a short silence. No audio leaves the machine.
/// </summary>
public sealed class WaveInMicrophoneCapture : IMicrophoneCapture
{
    private const int SampleRate = 16_000;
    private readonly object _sync = new();
    private readonly SileroVadDetector? _vad;
    private readonly float[] _vadFrame = new float[SileroVadDetector.FrameSize];
    private int _vadFrameCount;
    private bool _speechSeen;
    private WaveInEvent? _waveIn;
    private WaveFileWriter? _writer;
    private string? _path;
    private bool _recording;
    private bool _autoStop;
    private long _lastVoiceTick;

    public WaveInMicrophoneCapture(IAppPaths paths)
    {
        _vad = SileroVadDetector.TryCreate(ResolveVadModel(paths));
    }

    public bool IsAvailable
    {
        get
        {
            try
            {
                return WaveInEvent.DeviceCount > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public bool IsRecording
    {
        get
        {
            lock (_sync)
            {
                return _recording;
            }
        }
    }

    // WaveIn reports a device-in-use error when recording starts, so the
    // service handles that path instead of probing the device here.
    public bool IsBusy => false;

    public event EventHandler<float>? LevelChanged;
    public event EventHandler<string>? AutoStopped;

    public Task<string> StartAsync(bool autoStopOnSilence, CancellationToken ct = default)
    {
        lock (_sync)
        {
            ct.ThrowIfCancellationRequested();
            if (_recording && _path is not null)
            {
                return Task.FromResult(_path);
            }

            CleanupLocked(deleteFile: true);
            _path = Path.Combine(Path.GetTempPath(), "lc-mic-" + Guid.NewGuid().ToString("N") + ".wav");
            var format = new WaveFormat(SampleRate, 16, 1);
            _writer = new WaveFileWriter(_path, format);
            _waveIn = new WaveInEvent
            {
                WaveFormat = format,
                BufferMilliseconds = 50,
                NumberOfBuffers = 3,
            };
            _autoStop = autoStopOnSilence;
            _lastVoiceTick = Environment.TickCount64;
            _vadFrameCount = 0;
            _speechSeen = false;
            _vad?.Reset();
            _waveIn.DataAvailable += OnDataAvailable;
            _waveIn.RecordingStopped += OnRecordingStopped;
            try
            {
                _waveIn.StartRecording();
            }
            catch (Exception)
            {
                CleanupLocked(deleteFile: true);
                throw new VoiceBusyException(
                    "Microfonul nu poate fi deschis. Verifică dacă altă aplicație îl folosește.");
            }

            _recording = true;
            return Task.FromResult(_path);
        }
    }

    public Task<string?> StopAsync(CancellationToken ct = default)
    {
        string? path;
        lock (_sync)
        {
            if (!_recording && _path is null)
            {
                return Task.FromResult<string?>(null);
            }

            path = _path;
            _recording = false;
            CleanupLocked(deleteFile: false);
        }

        return Task.FromResult(path);
    }

    public void Cancel()
    {
        lock (_sync)
        {
            _recording = false;
            CleanupLocked(deleteFile: true);
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        bool stop = false;
        lock (_sync)
        {
            if (!ReferenceEquals(sender, _waveIn) || !_recording || _writer is null)
            {
                return;
            }

            _writer.Write(e.Buffer, 0, e.BytesRecorded);
            var level = ComputeLevel(e.Buffer, e.BytesRecorded);
            var now = Environment.TickCount64;
            if (_vad is not null)
            {
                if (_autoStop)
                {
                    stop = ProcessVadLocked(e.Buffer, e.BytesRecorded, now);
                }
            }
            else if (level >= 0.02f)
            {
                _lastVoiceTick = now;
            }
            else if (_autoStop && now - _lastVoiceTick > 1600)
            {
                stop = true;
            }

            LevelChanged?.Invoke(this, level);
        }

        if (stop)
        {
            // Let the service end the turn; stopping the device here would
            // race the explicit StopAsync that closes the WAV file.
            AutoStopped?.Invoke(this, "silence");
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        lock (_sync)
        {
            if (ReferenceEquals(sender, _waveIn))
            {
                _recording = false;
            }
        }
    }

    /// <summary>
    /// Runs Silero on complete 512-sample frames. Silence is only accepted after
    /// real speech was detected, so a quiet start does not abort hands-free.
    /// </summary>
    private bool ProcessVadLocked(byte[] buffer, int bytes, long now)
    {
        for (var i = 0; i + 1 < bytes; i += 2)
        {
            var sample = (short)(buffer[i] | (buffer[i + 1] << 8));
            _vadFrame[_vadFrameCount++] = sample / 32768f;
            if (_vadFrameCount < _vadFrame.Length)
            {
                continue;
            }

            _vadFrameCount = 0;
            var probability = _vad!.Process(_vadFrame);
            if (probability >= 0.5f)
            {
                _speechSeen = true;
                _lastVoiceTick = now;
            }
            else if (_speechSeen && probability < 0.35f && now - _lastVoiceTick > 1600)
            {
                return true;
            }
        }

        return false;
    }

    private static string ResolveVadModel(IAppPaths paths)
    {
        var candidates = new[]
        {
            Path.Combine(paths.RootDirectory, "models", "silero-vad", "silero_vad.onnx"),
            Path.Combine(paths.RootDirectory, "LocalAI", "models", "silero-vad", "silero_vad.onnx"),
        };
        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    private static float ComputeLevel(byte[] buffer, int bytes)
    {
        var peak = 0;
        for (var i = 0; i + 1 < bytes; i += 2)
        {
            var sample = (short)(buffer[i] | (buffer[i + 1] << 8));
            var abs = Math.Abs((int)sample);
            if (abs > peak)
            {
                peak = abs;
            }
        }

        return Math.Clamp(peak / 12000f, 0f, 1f);
    }

    private void CleanupLocked(bool deleteFile)
    {
        var waveIn = _waveIn;
        _waveIn = null;
        var writer = _writer;
        _writer = null;
        try
        {
            if (waveIn is not null)
            {
                waveIn.DataAvailable -= OnDataAvailable;
                waveIn.RecordingStopped -= OnRecordingStopped;
                waveIn.StopRecording();
                waveIn.Dispose();
            }
        }
        catch (Exception)
        {
            // The device may already be gone.
        }

        try
        {
            writer?.Dispose();
        }
        catch (Exception)
        {
            // Flushing can fail if the device disappeared.
        }

        var path = _path;
        _path = null;
        if (deleteFile && path is not null)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // Best effort.
            }

        }
    }

    public ValueTask DisposeAsync()
    {
        Cancel();
        _vad?.Dispose();
        return ValueTask.CompletedTask;
    }
}
