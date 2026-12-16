using LectureCompanion.Core.Domain;

namespace LectureCompanion.Services;

public enum VoiceState
{
    Idle,
    Listening,
    Recognizing,
    Thinking,
    Speaking,
    Error,
}

public enum TtsPlaybackState
{
    Pending,
    Playing,
    Completed,
    Interrupted,
    Failed,
}

public sealed record VoiceSettings(
    string? ModelId = null,
    string? AsrModelId = null,
    string? Language = "ro",
    string Mode = AiChatModes.All,
    string? LectureId = null,
    string? CourseId = null,
    bool CourseOnly = true,
    double Volume = 0.8,
    bool HandsFree = false,
    bool BargeIn = false);

public sealed record VoiceTurn(
    string? RecognizedText,
    string? AnswerText,
    bool NeedsReformulation,
    bool TtsAvailable,
    TtsPlaybackState? PlaybackState,
    string? Error,
    IReadOnlyList<ChatCitation> Citations,
    IReadOnlyList<ChatSegment> Segments,
    bool InsufficientEvidence)
{
    public bool TtsPlayed => PlaybackState == TtsPlaybackState.Completed;
}

public sealed record VoiceStateChanged(
    VoiceState State,
    string? Detail,
    bool MicrophoneActive,
    TtsPlaybackState? PlaybackState = null);

public sealed class VoiceUnavailableException(string message) : Exception(message);
public sealed class VoiceBusyException(string message) : Exception(message);
public sealed class VoiceNoSpeechException(string message) : Exception(message);

public interface IMicrophoneCapture : IAsyncDisposable
{
    bool IsAvailable { get; }
    bool IsRecording { get; }
    bool IsBusy { get; }

    /// <summary>Normalized 0..1 input level for the listening indicator.</summary>
    event EventHandler<float>? LevelChanged;

    /// <summary>Raised when hands-free silence detection stops the recorder.</summary>
    event EventHandler<string>? AutoStopped;

    Task<string> StartAsync(bool autoStopOnSilence, CancellationToken ct = default);
    Task<string?> StopAsync(CancellationToken ct = default);
    void Cancel();
}

public interface ISpeechSynthesizer
{
    bool IsAvailable { get; }
    string? VoiceName { get; }
    Task<string> SynthesizeAsync(string text, CancellationToken ct = default);
}

public interface IAudioPlayback
{
    bool IsPlaying { get; }
    double Volume { get; set; }
    Task PlayAsync(string wavPath, CancellationToken ct = default);
    void Stop();
    event EventHandler? PlaybackStopped;
}

public interface IVoiceAssistantService : IAsyncDisposable
{
    VoiceState State { get; }
    bool MicrophoneActive { get; }
    bool IsSpeaking { get; }
    bool MicrophoneAvailable { get; }
    bool TtsAvailable { get; }
    VoiceSettings Settings { get; }
    void Configure(VoiceSettings settings);
    void SetConversation(string? conversationId);

    event EventHandler<VoiceStateChanged>? StateChanged;
    event EventHandler<VoiceTurn>? TurnCompleted;

    Task BeginPushToTalkAsync(CancellationToken ct = default);
    Task<VoiceTurn> EndPushToTalkAsync(CancellationToken ct = default);
    Task StopSpeakingAsync();
    Task<VoiceTurn> AskTextAsync(string text, bool speak = true, CancellationToken ct = default);
}

/// <summary>
/// Push-to-talk voice loop. The microphone starts only on an explicit call and
/// is released as soon as the clip ends. The recognized text and the answer stay
/// in the transcript even when TTS is missing. TTS playback can always be
/// interrupted, which cancels the playback token and stops the device.
/// </summary>
public sealed class VoiceAssistantService(
    IMicrophoneCapture capture,
    ISpeechSynthesizer synthesizer,
    IAudioPlayback playback,
    IChatService chat,
    ILocalAiClient client,
    Func<long>? clock = null) : IVoiceAssistantService
{
    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _speakCts;
    private VoiceSettings _settings = new();
    private string? _conversationId;
    private bool _disposed;
    private bool _autoStopWired;

    public VoiceState State { get; private set; } = VoiceState.Idle;
    public bool MicrophoneActive => capture.IsRecording;
    public bool IsSpeaking => State == VoiceState.Speaking && playback.IsPlaying;
    public bool MicrophoneAvailable => capture.IsAvailable;
    public bool TtsAvailable => synthesizer.IsAvailable;
    public VoiceSettings Settings => _settings;

    public event EventHandler<VoiceStateChanged>? StateChanged;
    public event EventHandler<VoiceTurn>? TurnCompleted;

    public void Configure(VoiceSettings settings)
    {
        _settings = settings;
        playback.Volume = Math.Clamp(settings.Volume, 0, 1);
    }

    public void SetConversation(string? conversationId) => _conversationId = conversationId;

    public async Task BeginPushToTalkAsync(CancellationToken ct = default)
    {
        ThrowIfDisposed();
        await _gate.WaitAsync(ct);
        try
        {
            if (State == VoiceState.Speaking)
            {
                await StopSpeakingCoreAsync();
            }

            if (State is not (VoiceState.Idle or VoiceState.Error))
            {
                throw new VoiceBusyException("Asistentul este ocupat. Așteaptă să termine răspunsul curent.");
            }

            if (!capture.IsAvailable)
            {
                SetState(VoiceState.Error, "Microfonul nu este disponibil.");
                throw new VoiceUnavailableException("Microfonul nu este disponibil.");
            }

            if (capture.IsBusy)
            {
                SetState(VoiceState.Error, "Microfonul este folosit de altă aplicație.");
                throw new VoiceBusyException("Microfonul este folosit de altă aplicație. Închide aplicația care îl ocupă.");
            }

            WireAutoStop();
            try
            {
                await capture.StartAsync(_settings.HandsFree, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                SetState(VoiceState.Error, ex.Message);
                throw;
            }
            SetState(VoiceState.Listening, "Ascult…");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<VoiceTurn> EndPushToTalkAsync(CancellationToken ct = default)
    {
        ThrowIfDisposed();
        string? path;
        await _gate.WaitAsync();
        try
        {
            if (State != VoiceState.Listening)
            {
                throw new VoiceNoSpeechException("Nu există o înregistrare activă.");
            }

            try
            {
                ct.ThrowIfCancellationRequested();
                path = await capture.StopAsync(ct);
            }
            catch (OperationCanceledException)
            {
                capture.Cancel();
                SetState(VoiceState.Idle, null);
                throw;
            }
            catch (Exception ex)
            {
                capture.Cancel();
                SetState(VoiceState.Error, ex.Message);
                throw;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                SetState(VoiceState.Idle, null);
                return new VoiceTurn(null, null, true, TtsAvailable, null, "Nu am înregistrat nimic.", [], [], false);
            }

            SetState(VoiceState.Recognizing, "Recunosc vocea…");
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            return await ProcessWavAsync(path, ct);
        }
        catch (OperationCanceledException)
        {
            SetState(VoiceState.Idle, null);
            throw;
        }
    }

    public async Task StopSpeakingAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await StopSpeakingCoreAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task StopSpeakingCoreAsync()
    {
        try
        {
            _speakCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already finished.
        }

        playback.Stop();
        if (State == VoiceState.Speaking)
        {
            SetState(VoiceState.Idle, "Redarea a fost oprită.", TtsPlaybackState.Interrupted);
        }

        await Task.CompletedTask;
    }

    public async Task<VoiceTurn> AskTextAsync(string text, bool speak = true, CancellationToken ct = default)
    {
        ThrowIfDisposed();
        var question = (text ?? string.Empty).Trim();
        if (question.Length == 0)
        {
            return new VoiceTurn(null, null, true, TtsAvailable, null, "Textul este gol.", [], [], false);
        }

        try
        {
            var answer = await AskChatAsync(question, isVoice: true, ct);
            var turn = new VoiceTurn(
                question,
                answer.AssistantMessage.Message.Content,
                false,
                TtsAvailable,
                null,
                null,
                answer.AssistantMessage.Citations,
                answer.AssistantMessage.Segments,
                answer.AssistantMessage.Message.InsufficientEvidence);
            if (speak && !string.IsNullOrWhiteSpace(turn.AnswerText))
            {
                return await SpeakAsync(turn, ct);
            }

            SetState(VoiceState.Idle, null);
            TurnCompleted?.Invoke(this, turn);
            return turn;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetState(VoiceState.Error, ex.Message);
            return new VoiceTurn(question, null, false, TtsAvailable, null, ex.Message, [], [], false);
        }
    }

    private async Task<VoiceTurn> ProcessWavAsync(string path, CancellationToken ct)
    {
        AiVoiceTranscribeResult recognized;
        try
        {
            recognized = await client.TranscribeVoiceAsync(
                new AiVoiceTranscribeRequest(
                    path,
                    _settings.AsrModelId ?? "whisper-small-q5_1",
                    _settings.Language,
                    true),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetState(VoiceState.Error, ex.Message);
            return new VoiceTurn(null, null, false, TtsAvailable, null, ex.Message, [], [], false);
        }

        var text = (recognized.Text ?? string.Empty).Trim();
        if (text.Length == 0 || recognized.Uncertain)
        {
            SetState(VoiceState.Idle, "Nu am înțeles clar.");
            var message = text.Length == 0
                ? "Nu am înțeles nicio vorbire. Ține apăsat butonul și încearcă din nou."
                : "Transcrierea este nesigură. Reformulează, te rog.";
            return new VoiceTurn(text.Length == 0 ? null : text, null, true, TtsAvailable, null, message, [], [], false);
        }

        SetState(VoiceState.Thinking, "Gândesc…");
        ChatAskResult answer;
        try
        {
            answer = await AskChatAsync(text, isVoice: true, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetState(VoiceState.Error, ex.Message);
            return new VoiceTurn(text, null, false, TtsAvailable, null, ex.Message, [], [], false);
        }

        var turn = new VoiceTurn(
            text,
            answer.AssistantMessage.Message.Content,
            false,
            TtsAvailable,
            null,
            null,
            answer.AssistantMessage.Citations,
            answer.AssistantMessage.Segments,
            answer.AssistantMessage.Message.InsufficientEvidence);
        return await SpeakAsync(turn, ct);
    }

    private async Task<ChatAskResult> AskChatAsync(string question, bool isVoice, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_conversationId))
        {
            _conversationId = await chat.CreateConversationAsync(
                "Conversație vocală",
                new ChatScope(_settings.Mode, _settings.LectureId, _settings.CourseId, _settings.CourseOnly),
                ct);
        }

        return await chat.AskAsync(
            new ChatAskRequest(
                _conversationId!,
                question,
                new ChatScope(_settings.Mode, _settings.LectureId, _settings.CourseId, _settings.CourseOnly),
                _settings.ModelId,
                isVoice),
            ct);
    }

    private async Task<VoiceTurn> SpeakAsync(VoiceTurn turn, CancellationToken ct)
    {
        if (!TtsAvailable)
        {
            SetState(VoiceState.Idle, null);
            var unavailable = turn with
            {
                Error = "Sinteza vocală (Piper) nu este instalată; răspunsul rămâne în text.",
            };
            TurnCompleted?.Invoke(this, unavailable);
            return unavailable;
        }

        using var speech = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (Interlocked.CompareExchange(ref _speakCts, speech, null) is not null)
        {
            return turn with { PlaybackState = TtsPlaybackState.Failed, Error = "Redarea vocală este ocupată." };
        }

        var token = speech.Token;
        SetState(VoiceState.Speaking, "Pregătesc redarea…", TtsPlaybackState.Pending);
        try
        {
            var wav = await synthesizer.SynthesizeAsync(turn.AnswerText!, token);
            token.ThrowIfCancellationRequested();
            SetState(VoiceState.Speaking, "Vorbesc…", TtsPlaybackState.Playing);
            await playback.PlayAsync(wav, token);
            token.ThrowIfCancellationRequested();
            SetState(VoiceState.Idle, null, TtsPlaybackState.Completed);
            var spoken = turn with { PlaybackState = TtsPlaybackState.Completed };
            TurnCompleted?.Invoke(this, spoken);
            return spoken;
        }
        catch (OperationCanceledException)
        {
            if (State == VoiceState.Speaking)
            {
                SetState(VoiceState.Idle, "Redarea a fost întreruptă.", TtsPlaybackState.Interrupted);
            }
            var interrupted = turn with { PlaybackState = TtsPlaybackState.Interrupted, Error = "Redarea a fost întreruptă." };
            TurnCompleted?.Invoke(this, interrupted);
            return interrupted;
        }
        catch (Exception ex)
        {
            SetState(VoiceState.Idle, null, TtsPlaybackState.Failed);
            var failed = turn with
            {
                PlaybackState = TtsPlaybackState.Failed,
                Error = $"Redarea vocală a eșuat: {ex.Message}. Răspunsul rămâne în text.",
            };
            TurnCompleted?.Invoke(this, failed);
            return failed;
        }
        finally
        {
            Interlocked.CompareExchange(ref _speakCts, null, speech);
        }
    }

    private void SetState(VoiceState state, string? detail, TtsPlaybackState? playbackState = null)
    {
        State = state;
        StateChanged?.Invoke(this, new VoiceStateChanged(state, detail, capture.IsRecording, playbackState));
    }

    private void WireAutoStop()
    {
        if (_autoStopWired)
        {
            return;
        }

        _autoStopWired = true;
        capture.AutoStopped += OnCaptureAutoStopped;
    }

    private async void OnCaptureAutoStopped(object? sender, string reason)
    {
        try
        {
            await EndPushToTalkAsync();
        }
        catch (VoiceNoSpeechException)
        {
            // The manual stop won the race.
        }
        catch (Exception ex)
        {
            if (!_disposed && State != VoiceState.Error)
            {
                SetState(VoiceState.Error, ex.Message);
            }
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(VoiceAssistantService));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        capture.AutoStopped -= OnCaptureAutoStopped;
        try
        {
            _speakCts?.Cancel();
            playback.Stop();
        }
        catch (ObjectDisposedException)
        {
            // Best effort.
        }

        await capture.DisposeAsync();
        _gate.Dispose();
    }
}
