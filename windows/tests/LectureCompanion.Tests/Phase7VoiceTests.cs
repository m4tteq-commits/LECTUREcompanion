using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data.Entities;
using LectureCompanion.LocalAI;
using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class Phase7VoiceTests
{
    [Fact]
    public async Task Push_to_talk_transcribes_answers_and_speaks()
    {
        var mic = new FakeMicrophone();
        var synth = new FakeSynthesizer();
        var playback = new FakePlayback();
        var client = new FakeLocalAiClient
        {
            Transcript = new AiVoiceTranscribeResult(
                "Câți copii are un arbore binar?",
                "ro",
                "whisper-small-q5_1",
                0.92f,
                false,
                120,
                0.4,
                "CPU",
                null,
                null,
                null),
        };
        var chat = new FakeChatService(Question => Answer("Un nod are cel mult doi copii.", 90_000L));
        await using var voice = new VoiceAssistantService(mic, synth, playback, chat, client);
        var playbackStates = new List<TtsPlaybackState>();
        voice.StateChanged += (_, change) =>
        {
            if (change.PlaybackState is { } state) playbackStates.Add(state);
        };
        voice.Configure(new VoiceSettings(Language: "ro", Mode: AiChatModes.Lecture, LectureId: "lecture-a"));

        await voice.BeginPushToTalkAsync();
        Assert.Equal(VoiceState.Listening, voice.State);
        Assert.True(voice.MicrophoneActive);

        var turn = await voice.EndPushToTalkAsync();

        Assert.Equal("Câți copii are un arbore binar?", turn.RecognizedText);
        Assert.Equal("Un nod are cel mult doi copii.", turn.AnswerText);
        Assert.True(turn.TtsPlayed);
        Assert.Equal(TtsPlaybackState.Completed, turn.PlaybackState);
        Assert.Equal([TtsPlaybackState.Pending, TtsPlaybackState.Playing, TtsPlaybackState.Completed], playbackStates);
        Assert.False(turn.NeedsReformulation);
        Assert.Single(turn.Citations);
        Assert.Equal(90_000L, turn.Citations[0].StartMs);
        Assert.Equal("ro", client.LastRequest!.Language);
        Assert.True(client.LastRequest.DeleteAfter);
        Assert.Equal(VoiceState.Idle, voice.State);
        Assert.False(voice.MicrophoneActive);
        Assert.Equal(1, mic.StartCalls);
        Assert.Equal(1, synth.Calls);
        Assert.Equal(1, playback.Calls);
        Assert.Single(chat.CreatedConversations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Playback_can_be_interrupted_and_text_is_kept(bool swallowCancellation)
    {
        var mic = new FakeMicrophone();
        var synth = new FakeSynthesizer();
        var playback = new FakePlayback { BlockUntilStopped = true, SwallowCancellation = swallowCancellation };
        var client = new FakeLocalAiClient();
        var chat = new FakeChatService(_ => Answer("Răspuns lung pentru test.", null));
        await using var voice = new VoiceAssistantService(mic, synth, playback, chat, client);
        voice.Configure(new VoiceSettings());

        var task = voice.AskTextAsync("Explică pe larg", speak: true);
        await playback.WaitForPlaybackAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(VoiceState.Speaking, voice.State);
        Assert.True(voice.IsSpeaking);

        await voice.StopSpeakingAsync();
        var turn = await task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(turn.TtsPlayed);
        Assert.Equal(TtsPlaybackState.Interrupted, turn.PlaybackState);
        Assert.NotNull(turn.Error);
        Assert.Equal("Răspuns lung pentru test.", turn.AnswerText);
        Assert.Equal(VoiceState.Idle, voice.State);
        Assert.False(playback.IsPlaying);
    }

    [Fact]
    public async Task Playback_device_failure_keeps_the_text_and_reports_failed()
    {
        await using var voice = new VoiceAssistantService(new FakeMicrophone(), new FakeSynthesizer(),
            new FakePlayback { DeviceError = new IOException("audio device lost") },
            new FakeChatService(_ => Answer("Răspuns", null)), new FakeLocalAiClient());

        var turn = await voice.AskTextAsync("Explică", speak: true);

        Assert.Equal(TtsPlaybackState.Failed, turn.PlaybackState);
        Assert.False(turn.TtsPlayed);
        Assert.Equal("Răspuns", turn.AnswerText);
        Assert.Contains("audio device lost", turn.Error);
    }

    [Fact]
    public async Task Busy_microphone_is_reported_without_recording()
    {
        var mic = new FakeMicrophone { IsBusy = true };
        await using var voice = new VoiceAssistantService(
            mic,
            new FakeSynthesizer(),
            new FakePlayback(),
            new FakeChatService(_ => Answer("x", null)),
            new FakeLocalAiClient());
        voice.Configure(new VoiceSettings());

        await Assert.ThrowsAsync<VoiceBusyException>(() => voice.BeginPushToTalkAsync());

        Assert.Equal(VoiceState.Error, voice.State);
        Assert.False(voice.MicrophoneActive);
        Assert.Equal(0, mic.StartCalls);

        mic.IsBusy = false;
        await voice.BeginPushToTalkAsync();
        Assert.Equal(VoiceState.Listening, voice.State);
        Assert.True(voice.MicrophoneActive);
    }

    [Fact]
    public async Task Cancelling_a_recording_releases_the_microphone_for_the_next_turn()
    {
        var mic = new FakeMicrophone();
        await using var voice = new VoiceAssistantService(mic, new FakeSynthesizer(),
            new FakePlayback(), new FakeChatService(_ => Answer("x", null)), new FakeLocalAiClient());
        await voice.BeginPushToTalkAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => voice.EndPushToTalkAsync(new CancellationToken(canceled: true)));
        Assert.False(mic.IsRecording);
        Assert.Equal(VoiceState.Idle, voice.State);

        await voice.BeginPushToTalkAsync();
        Assert.True(mic.IsRecording);
    }

    [Fact]
    public async Task Microphone_never_starts_without_an_explicit_turn()
    {
        var mic = new FakeMicrophone();
        await using var voice = new VoiceAssistantService(
            mic,
            new FakeSynthesizer(),
            new FakePlayback(),
            new FakeChatService(_ => Answer("x", null)),
            new FakeLocalAiClient());
        voice.Configure(new VoiceSettings(HandsFree: false));

        Assert.False(voice.MicrophoneActive);
        Assert.Equal(0, mic.StartCalls);
        await Task.Delay(50);
        Assert.Equal(0, mic.StartCalls);

        await voice.BeginPushToTalkAsync();
        Assert.Equal(1, mic.StartCalls);
        Assert.False(mic.LastAutoStop);
    }

    [Fact]
    public async Task Uncertain_romanian_transcription_asks_for_reformulation()
    {
        var mic = new FakeMicrophone();
        var client = new FakeLocalAiClient
        {
            Transcript = new AiVoiceTranscribeResult(
                "deschide lec",
                "ro",
                "whisper-small-q5_1",
                0.3f,
                true,
                100,
                0.3,
                "CPU",
                null,
                null,
                null),
        };
        var chat = new FakeChatService(_ => Answer("nu ar trebui apelat", null));
        await using var voice = new VoiceAssistantService(
            mic,
            new FakeSynthesizer(),
            new FakePlayback(),
            chat,
            client);
        voice.Configure(new VoiceSettings(Language: "ro"));

        await voice.BeginPushToTalkAsync();
        var turn = await voice.EndPushToTalkAsync();

        Assert.True(turn.NeedsReformulation);
        Assert.Null(turn.AnswerText);
        Assert.Contains("Reformulează", turn.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, chat.AskCalls);
    }

    [Fact]
    public async Task Missing_tts_keeps_the_text_answer_available()
    {
        var mic = new FakeMicrophone();
        var synth = new FakeSynthesizer { IsAvailable = false };
        var client = new FakeLocalAiClient();
        var chat = new FakeChatService(_ => Answer("Răspuns păstrat în text.", null));
        await using var voice = new VoiceAssistantService(
            mic,
            synth,
            new FakePlayback(),
            chat,
            client);
        voice.Configure(new VoiceSettings());

        var turn = await voice.AskTextAsync("Explică", speak: true);

        Assert.False(turn.TtsAvailable);
        Assert.False(turn.TtsPlayed);
        Assert.Equal("Răspuns păstrat în text.", turn.AnswerText);
        Assert.Contains("Piper", turn.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, synth.Calls);
    }

    [Fact]
    public async Task Model_scheduler_serializes_heavy_work()
    {
        var scheduler = new ModelScheduler();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Task.Run(async () =>
        {
            using var lease = await scheduler.AcquireAsync();
            entered.SetResult();
            await release.Task;
        });
        await entered.Task;

        var secondStarted = false;
        var second = Task.Run(async () =>
        {
            using var lease = await scheduler.AcquireAsync();
            secondStarted = true;
        });
        await Task.Delay(100);
        Assert.False(secondStarted);

        release.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(secondStarted);
    }

    [Fact]
    public async Task Engine_process_starts_responds_to_health_and_shuts_down()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "LectureCompanion.LocalAI.exe");
        Assert.True(File.Exists(exe), "The engine executable must be copied into the test output.");
        var root = Path.Combine(Path.GetTempPath(), "lc-phase7-engine-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var port = GetFreePort();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        process.StartInfo.ArgumentList.Add("--root");
        process.StartInfo.ArgumentList.Add(root);
        process.StartInfo.ArgumentList.Add("--port");
        process.StartInfo.ArgumentList.Add(port.ToString());
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var healthUrl = $"http://127.0.0.1:{port}/v1/health";
        try
        {
            var healthy = await WaitForHealthAsync(http, healthUrl, TimeSpan.FromSeconds(45));
            Assert.True(healthy, "The local engine did not become healthy in time.");

            var key = EngineKey.GetOrCreate(new AiPaths(root));
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/v1/shutdown");
            request.Headers.Add(AiContract.HeaderName, key);
            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(process.HasExited);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort cleanup of the temporary engine root.
            }
        }
    }

    private static Task<bool> WaitForHealthAsync(HttpClient http, string url, TimeSpan timeout)
    {
        return Task.Run(async () =>
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    using var response = await http.GetAsync(url);
                    if (response.IsSuccessStatusCode)
                    {
                        return true;
                    }
                }
                catch (Exception)
                {
                    // Engine is still starting.
                }

                await Task.Delay(250);
            }

            return false;
        });
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static ChatAskResult Answer(string text, long? startMs)
    {
        var user = new ChatMessageEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            ConversationId = "conv-1",
            Role = "user",
            Content = "question",
            CreatedAt = 1,
        };
        var citations = startMs is null
            ? Array.Empty<ChatCitation>()
            :
            [
                new ChatCitation(
                    "chunk-1",
                    RagSourceTypes.Transcript,
                    "transcript-1",
                    "Arbori binari",
                    "Transcriere",
                    startMs,
                    startMs + 4000,
                    null,
                    AiChatOrigins.Course,
                    text,
                    "lecture-a",
                    "course-a"),
            ];
        var segments = new[] { new ChatSegment(text, AiChatOrigins.Course, citations.Select(c => c.ChunkId).ToArray()) };
        var assistant = new ChatMessageEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            ConversationId = "conv-1",
            Role = "assistant",
            Content = text,
            CreatedAt = 2,
        };
        return new ChatAskResult(
            new ChatMessageView(user, [], []),
            new ChatMessageView(assistant, citations, segments),
            false);
    }

    private sealed class FakeMicrophone : IMicrophoneCapture
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), "lc-voice-" + Guid.NewGuid().ToString("N") + ".wav");
        public bool IsAvailable { get; set; } = true;
        public bool IsRecording { get; private set; }
        public bool IsBusy { get; set; }
        public int StartCalls { get; private set; }
        public bool LastAutoStop { get; private set; }

        public event EventHandler<float>? LevelChanged;
        public event EventHandler<string>? AutoStopped;

        public Task<string> StartAsync(bool autoStopOnSilence, CancellationToken ct = default)
        {
            StartCalls++;
            LastAutoStop = autoStopOnSilence;
            IsRecording = true;
            LevelChanged?.Invoke(this, 0.5f);
            return Task.FromResult(_path);
        }

        public Task<string?> StopAsync(CancellationToken ct = default)
        {
            IsRecording = false;
            return Task.FromResult<string?>(_path);
        }

        public void Cancel() => IsRecording = false;

        public ValueTask DisposeAsync()
        {
            IsRecording = false;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeSynthesizer : ISpeechSynthesizer
    {
        public bool IsAvailable { get; set; } = true;
        public string? VoiceName => "ro_RO-mihai-medium";
        public int Calls { get; private set; }

        public Task<string> SynthesizeAsync(string text, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult("synth.wav");
        }
    }

    private sealed class FakePlayback : IAudioPlayback
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsPlaying { get; private set; }
        public double Volume { get; set; } = 1;
        public bool BlockUntilStopped { get; set; }
        public bool SwallowCancellation { get; set; }
        public Exception? DeviceError { get; set; }
        public int Calls { get; private set; }

        public event EventHandler? PlaybackStopped;

        public async Task PlayAsync(string wavPath, CancellationToken ct = default)
        {
            Calls++;
            if (DeviceError is not null) throw DeviceError;
            IsPlaying = true;
            _started.TrySetResult();
            if (BlockUntilStopped)
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }
                catch (OperationCanceledException) when (SwallowCancellation)
                {
                    // Some backends return normally when a device stop is requested.
                }
                finally
                {
                    IsPlaying = false;
                }

                return;
            }

            IsPlaying = false;
            PlaybackStopped?.Invoke(this, EventArgs.Empty);
        }

        public void Stop()
        {
            IsPlaying = false;
            PlaybackStopped?.Invoke(this, EventArgs.Empty);
        }

        public Task WaitForPlaybackAsync(TimeSpan timeout) => _started.Task.WaitAsync(timeout);
    }

    private sealed class FakeLocalAiClient : ILocalAiClient
    {
        public AiVoiceTranscribeResult? Transcript { get; set; }
        public AiVoiceTranscribeRequest? LastRequest { get; private set; }

        public Task<AiVoiceTranscribeResult> TranscribeVoiceAsync(
            AiVoiceTranscribeRequest request,
            CancellationToken ct = default)
        {
            LastRequest = request;
            return Task.FromResult(Transcript ?? new AiVoiceTranscribeResult(
                "text",
                "ro",
                request.ModelId,
                null,
                false,
                1,
                1,
                "CPU",
                null,
                null,
                null));
        }

        public Task<bool> HealthAsync(CancellationToken ct = default) => Task.FromResult(true);
        public Task<AiHardwareInfo> GetHardwareAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AiModelInfo>> GetModelsAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobInfo> InstallModelAsync(string modelId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task DeleteModelAsync(string modelId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobCreated> StartTranscriptionAsync(AiTranscribeRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobCreated> StartLessonAsync(AiLessonRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobCreated> StartStudyAsync(AiStudyRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiChatResult> ChatAsync(AiChatRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AiJobInfo>> GetJobsAsync(int limit = 100, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobInfo?> GetJobAsync(string jobId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<string?> GetResultJsonAsync(string jobId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobInfo> CancelJobAsync(string jobId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobInfo> PauseJobAsync(string jobId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobInfo> ResumeJobAsync(string jobId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<AiJobInfo> RetryJobAsync(string jobId, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class FakeChatService(Func<string, ChatAskResult> answer) : IChatService
    {
        public List<string> CreatedConversations { get; } = [];
        public int AskCalls { get; private set; }

        public Task<string> CreateConversationAsync(
            string? title = null,
            ChatScope? scope = null,
            CancellationToken ct = default)
        {
            CreatedConversations.Add(title ?? "Conversație nouă");
            return Task.FromResult("conv-1");
        }

        public Task<ChatAskResult> AskAsync(ChatAskRequest request, CancellationToken ct = default)
        {
            AskCalls++;
            return Task.FromResult(answer(request.Question));
        }

        public Task<IReadOnlyList<ChatConversationView>> GetConversationsAsync(bool includeArchived = false, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ChatConversationView>>([]);
        public Task<ChatConversationView?> GetConversationAsync(string id, CancellationToken ct = default) => Task.FromResult<ChatConversationView?>(null);
        public Task<IReadOnlyList<ChatMessageView>> GetMessagesAsync(string conversationId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ChatMessageView>>([]);
        public Task RenameConversationAsync(string id, string title, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetArchivedAsync(string id, bool archived, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteConversationAsync(string id, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<RagHit>> SearchAsync(RagQuery query, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RagHit>>([]);
        public Task<RagIndexStats> GetIndexStatsAsync(CancellationToken ct = default) => Task.FromResult(new RagIndexStats(0, 0, 0, null));
        public Task<RagRebuildResult> RebuildIndexAsync(CancellationToken ct = default) => Task.FromResult(new RagRebuildResult(0, 0, 0, []));
    }
}
