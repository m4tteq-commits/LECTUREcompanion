using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.App.Audio;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Microsoft.UI.Dispatching;

namespace LectureCompanion.App.ViewModels;

public sealed record AssistantScopeOption(string Label, string Mode);

public sealed record AssistantLectureOption(string Id, string Title, string? CourseId);

public sealed class AssistantCitationRow(ChatCitation citation)
{
    public ChatCitation Citation { get; } = citation;
    public string Label => Citation.StartMs is { } start
        ? $"{Citation.Title} · {AppFormats.Time(start)}"
        : Citation.Title;
    public string Detail => string.Join(
        " · ",
        new[]
        {
            Citation.Section,
            Citation.Page is { } page ? $"pag. {page}" : null,
            Citation.Origin switch
            {
                AiChatOrigins.Course => "din curs",
                AiChatOrigins.Ai => "explicație AI",
                AiChatOrigins.General => "cunoștințe generale",
                _ => "de verificat",
            },
        }.Where(value => !string.IsNullOrWhiteSpace(value)));
    public bool CanOpen => Citation.LectureId is not null;
    public string Snippet => Citation.Snippet;
}

public sealed class AssistantMessageRow(ChatMessageView view)
{
    public ChatMessageView View { get; } = view;
    public bool IsUser => view.Message.Role == "user";
    public string RoleLabel => IsUser ? "Tu" : "Asistent";
    public string Content => view.Message.Content;
    public string MarkerText
    {
        get
        {
            if (view.Message.InsufficientEvidence)
            {
                return "Fără sursă suficientă — nu inventez un răspuns.";
            }

            var origins = view.Segments.Select(s => s.Origin).Distinct(StringComparer.Ordinal).ToList();
            if (origins.Count == 0)
            {
                return string.Empty;
            }

            return string.Join(
                " · ",
                origins.Select(origin => origin switch
                {
                    AiChatOrigins.Course => "Din curs",
                    AiChatOrigins.Ai => "Explicație AI",
                    AiChatOrigins.General => "Cunoștințe generale",
                    AiChatOrigins.Verify => "Necesită verificare",
                    _ => origin,
                }));
        }
    }
    public string TimeText => AppFormats.Clock(view.Message.CreatedAt);
    public IReadOnlyList<AssistantCitationRow> Citations { get; } =
        view.Citations.Select(c => new AssistantCitationRow(c)).ToList();
    public bool HasCitations => Citations.Count > 0;
}

public sealed class AssistantConversationRow(ChatConversationView view)
{
    public ChatConversationView View { get; } = view;
    public string Id => view.Conversation.Id;
    public string Title => view.Conversation.Title;
    public string Subtitle => $"{view.MessageCount} mesaje · {AppFormats.Date(view.Conversation.UpdatedAt)}";
    public bool IsArchived => view.Conversation.IsArchived;
}

public partial class AssistantViewModel : ObservableObject
{
    private readonly IChatService _chat;
    private readonly IVoiceAssistantService _voice;
    private readonly IAppCommandService _commands;
    private readonly ILibraryService _library;
    private readonly ISettingsService _settings;
    private readonly PiperSpeechSynthesizer _synthesizer;
    private readonly DispatcherQueue _dispatcher;
    private AppSettings _currentSettings = new();
    private bool _loadingScope;
    private bool _voiceSettingsReady;

    public AssistantViewModel(
        IChatService chat,
        IVoiceAssistantService voice,
        IAppCommandService commands,
        ILibraryService library,
        ISettingsService settings,
        PiperSpeechSynthesizer synthesizer)
    {
        _chat = chat;
        _voice = voice;
        _commands = commands;
        _library = library;
        _settings = settings;
        _synthesizer = synthesizer;
        _dispatcher = DispatcherQueue.GetForCurrentThread()!;
        voice.StateChanged += (_, state) => Dispatch(() => ApplyVoiceState(state));
        voice.TurnCompleted += (_, turn) => Dispatch(() => _ = OnVoiceTurnAsync(turn));
        Scopes =
        [
            new AssistantScopeOption("Toate materiile", AiChatModes.All),
            new AssistantScopeOption("O materie", AiChatModes.Course),
            new AssistantScopeOption("O lecție", AiChatModes.Lecture),
        ];
    }

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _question = string.Empty;
    [ObservableProperty] private AssistantConversationRow? _selectedConversation;
    [ObservableProperty] private int _scopeIndex;
    [ObservableProperty] private CourseOption? _selectedCourse;
    [ObservableProperty] private AssistantLectureOption? _selectedLecture;
    [ObservableProperty] private bool _courseOnly = true;
    [ObservableProperty] private bool _includeArchived;
    [ObservableProperty] private string _indexStatsText = "Index negenerat";
    [ObservableProperty] private string _voiceStateText = "Inactiv";
    [ObservableProperty] private bool _isListening;
    [ObservableProperty] private bool _isSpeaking;
    [ObservableProperty] private bool _microphoneAvailable;
    [ObservableProperty] private bool _ttsAvailable;
    [ObservableProperty] private bool _handsFree;
    [ObservableProperty] private double _volume = 0.8;
    [ObservableProperty] private string _ttsStatus = "Piper nu este instalat; răspunsurile rămân în text.";
    [ObservableProperty] private bool _isIndexing;
    [ObservableProperty] private string _sourceSummary = string.Empty;

    public IReadOnlyList<AssistantScopeOption> Scopes { get; }
    public ObservableCollection<AssistantConversationRow> Conversations { get; } = new();
    public ObservableCollection<AssistantMessageRow> Messages { get; } = new();
    public ObservableCollection<CourseOption> Courses { get; } = new();
    public ObservableCollection<AssistantLectureOption> Lectures { get; } = new();

    public Func<string, string, Task<bool>>? ConfirmAsync { get; set; }
    public Action<string, long?>? NavigateToLecture { get; set; }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool IsIdle => !IsBusy;
    public bool HasConversation => SelectedConversation is not null;
    public bool HasMessages => Messages.Count > 0;
    public bool ShowCoursePicker => ScopeIndex == 1;
    public bool ShowLecturePicker => ScopeIndex == 2;
    public bool CanStopSpeaking => IsSpeaking;
    public string VoiceButtonText => IsListening ? "Oprește ascultarea" : "Ține apăsat pentru a vorbi";

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatus));
    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(VoiceButtonText));
    }
    partial void OnIsListeningChanged(bool value)
    {
        OnPropertyChanged(nameof(VoiceButtonText));
    }
    partial void OnIsSpeakingChanged(bool value) => OnPropertyChanged(nameof(CanStopSpeaking));
    partial void OnSelectedConversationChanged(AssistantConversationRow? value)
    {
        OnPropertyChanged(nameof(HasConversation));
        if (value is not null)
        {
            _voice.SetConversation(value.Id);
            _ = LoadMessagesAsync(value.Id);
        }
        else
        {
            Messages.Clear();
            OnPropertyChanged(nameof(HasMessages));
        }
    }
    partial void OnScopeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(ShowCoursePicker));
        OnPropertyChanged(nameof(ShowLecturePicker));
        if (!_loadingScope)
        {
            ApplyVoiceSettings();
        }
    }
    partial void OnSelectedCourseChanged(CourseOption? value)
    {
        if (!_loadingScope)
        {
            _ = LoadLecturesAsync(value?.Id);
            ApplyVoiceSettings();
        }
    }
    partial void OnSelectedLectureChanged(AssistantLectureOption? value)
    {
        if (!_loadingScope)
        {
            ApplyVoiceSettings();
        }
    }
    partial void OnHandsFreeChanged(bool value) => _ = SaveVoiceSettingAsync(settings => settings with { VoiceHandsFree = value });
    partial void OnVolumeChanged(double value) => _ = SaveVoiceSettingAsync(settings => settings with { VoiceVolume = value });

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            _currentSettings = await _settings.LoadAsync(ct);
            _synthesizer.Configure(_currentSettings);
            HandsFree = _currentSettings.VoiceHandsFree;
            Volume = Math.Clamp(_currentSettings.VoiceVolume, 0, 1);
            _voiceSettingsReady = true;
            MicrophoneAvailable = _voice.MicrophoneAvailable;
            TtsAvailable = _voice.TtsAvailable;
            UpdateTtsStatus();

            _loadingScope = true;
            var courses = await _library.GetCoursesAsync(includeArchived: false, ct);
            Courses.Clear();
            Courses.Add(new CourseOption(null, "Toate materiile"));
            foreach (var course in courses)
            {
                Courses.Add(new CourseOption(course.Id, course.Title));
            }

            SelectedCourse = Courses.FirstOrDefault();
            await LoadLecturesAsync(null, ct);
            _loadingScope = false;

            await LoadConversationsAsync(ct);
            var stats = await _chat.GetIndexStatsAsync(ct);
            IndexStatsText = stats.Documents == 0
                ? "Index gol — rulează reconstrucția."
                : $"{stats.Documents} documente · {stats.Chunks} fragmente · {AppFormats.Bytes(stats.IndexBytes)}";
            ApplyVoiceSettings();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Asistentul nu a putut fi inițializat: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task LoadConversationsAsync(CancellationToken ct = default)
    {
        var conversations = await _chat.GetConversationsAsync(IncludeArchived, ct);
        var currentId = SelectedConversation?.Id;
        Conversations.Clear();
        foreach (var conversation in conversations)
        {
            Conversations.Add(new AssistantConversationRow(conversation));
        }

        SelectedConversation = Conversations.FirstOrDefault(c => c.Id == currentId) ?? Conversations.FirstOrDefault();
        OnPropertyChanged(nameof(HasConversation));
    }

    public async Task NewConversationAsync(CancellationToken ct = default)
    {
        ErrorMessage = null;
        try
        {
            var id = await _chat.CreateConversationAsync(scope: CurrentScope(), ct: ct);
            await LoadConversationsAsync(ct);
            SelectedConversation = Conversations.FirstOrDefault(c => c.Id == id);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public async Task ArchiveConversationAsync(bool archived, CancellationToken ct = default)
    {
        if (SelectedConversation is null)
        {
            return;
        }

        try
        {
            await _chat.SetArchivedAsync(SelectedConversation.Id, archived, ct);
            StatusMessage = archived ? "Conversația a fost arhivată." : "Conversația a fost reactivată.";
            await LoadConversationsAsync(ct);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public async Task DeleteConversationAsync(CancellationToken ct = default)
    {
        if (SelectedConversation is null)
        {
            return;
        }

        if (ConfirmAsync is not null &&
            !await ConfirmAsync("Ștergi conversația?", "Istoricul acestei conversații va fi șters definitiv."))
        {
            return;
        }

        try
        {
            var id = SelectedConversation.Id;
            await _chat.DeleteConversationAsync(id, ct);
            SelectedConversation = null;
            await LoadConversationsAsync(ct);
            StatusMessage = "Conversația a fost ștearsă.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public async Task SendAsync(CancellationToken ct = default)
    {
        var text = (Question ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return;
        }

        await SendTextAsync(text, fromVoice: false, speak: false, ct);
    }

    public async Task SendTextAsync(string text, bool fromVoice, bool speak, CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            if (await TryExecuteCommandAsync(text, fromVoice, ct))
            {
                return;
            }

            await AskAsync(text, fromVoice, ct);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task BeginPushToTalkAsync()
    {
        ErrorMessage = null;
        try
        {
            await _voice.BeginPushToTalkAsync();
        }
        catch (Exception ex) when (ex is VoiceBusyException or VoiceUnavailableException)
        {
            ErrorMessage = ex.Message;
        }
    }

    public async Task EndPushToTalkAsync()
    {
        try
        {
            IsBusy = true;
            var turn = await _voice.EndPushToTalkAsync();
            if (turn.NeedsReformulation)
            {
                StatusMessage = turn.Error ?? "Reformulează, te rog.";
            }
            else if (turn.RecognizedText is not null)
            {
                StatusMessage = $"Am înțeles: „{turn.RecognizedText}”";
            }

            await LoadMessagesAsync(SelectedConversation?.Id);
        }
        catch (Exception ex) when (ex is VoiceBusyException or VoiceUnavailableException or VoiceNoSpeechException)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task StopSpeakingAsync()
    {
        await _voice.StopSpeakingAsync();
    }

    public async Task RebuildIndexAsync(CancellationToken ct = default)
    {
        if (ConfirmAsync is not null &&
            !await ConfirmAsync(
                "Reconstruiești indexul?",
                "Indexul local este rescris din transcrieri, lecții, notițe și fișiere. Materialele originale nu sunt modificate."))
        {
            return;
        }

        IsIndexing = true;
        ErrorMessage = null;
        try
        {
            var result = await _chat.RebuildIndexAsync(ct);
            var stats = await _chat.GetIndexStatsAsync(ct);
            IndexStatsText = $"{stats.Documents} documente · {stats.Chunks} fragmente · {AppFormats.Bytes(stats.IndexBytes)}";
            StatusMessage = result.Warnings.Count == 0
                ? $"Index reconstruit în {result.ElapsedMs} ms."
                : $"Index reconstruit cu {result.Warnings.Count} " +
                  $"{(result.Warnings.Count == 1 ? "avertisment" : "avertismente")}.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsIndexing = false;
        }
    }

    public async Task OpenCitationAsync(AssistantCitationRow row)
    {
        if (row.Citation.LectureId is not null)
        {
            NavigateToLecture?.Invoke(row.Citation.LectureId, row.Citation.StartMs);
        }
    }

    private async Task<bool> TryExecuteCommandAsync(string text, bool fromVoice, CancellationToken ct)
    {
        var context = BuildCommandContext();
        var parsed = _commands.Parse(text, context, fromVoice);
        if (!parsed.Recognized)
        {
            return false;
        }

        if (parsed.Command is null)
        {
            StatusMessage = parsed.Message;
            return true;
        }

        if (parsed.Command.RequiresConfirmation)
        {
            var confirmed = ConfirmAsync is not null &&
                            await ConfirmAsync(
                                "Confirmă acțiunea",
                                parsed.Command.ConfirmationText ?? parsed.Message);
            if (!confirmed)
            {
                StatusMessage = "Acțiunea a fost anulată.";
                return true;
            }
        }

        var execution = await _commands.ExecuteAsync(parsed.Command, confirmed: true, context, ct);
        StatusMessage = execution.Message;
        if (execution.ChatPrompt is not null)
        {
            await AskAsync(execution.ChatPrompt, fromVoice, ct, execution.Scope);
        }

        if (execution.NavigateLectureId is not null)
        {
            NavigateToLecture?.Invoke(execution.NavigateLectureId, execution.PositionMs);
        }

        return true;
    }

    private async Task AskAsync(
        string question,
        bool fromVoice,
        CancellationToken ct,
        ChatScope? scopeOverride = null)
    {
        var conversationId = await EnsureConversationAsync(ct);
        var result = await _chat.AskAsync(
            new ChatAskRequest(
                conversationId,
                question,
                scopeOverride ?? CurrentScope(),
                string.IsNullOrWhiteSpace(_currentSettings.ChatModelId) ? null : _currentSettings.ChatModelId,
                fromVoice),
            ct);
        Question = string.Empty;
        await LoadMessagesAsync(conversationId);
        SourceSummary = result.UsedGeneralKnowledge
            ? "Răspunsul include cunoștințe generale, marcate separat."
            : result.AssistantMessage.Message.InsufficientEvidence
                ? "Nu există suficiente surse în materiale."
                : "Răspuns fundamentat în materialele indexate.";
        await LoadConversationsAsync(ct);
    }

    private async Task LoadMessagesAsync(string? conversationId)
    {
        if (conversationId is null)
        {
            Messages.Clear();
            OnPropertyChanged(nameof(HasMessages));
            return;
        }

        var messages = await _chat.GetMessagesAsync(conversationId);
        Messages.Clear();
        foreach (var message in messages)
        {
            Messages.Add(new AssistantMessageRow(message));
        }

        OnPropertyChanged(nameof(HasMessages));
    }

    private async Task<string> EnsureConversationAsync(CancellationToken ct)
    {
        if (SelectedConversation is not null)
        {
            return SelectedConversation.Id;
        }

        var id = await _chat.CreateConversationAsync(scope: CurrentScope(), ct: ct);
        await LoadConversationsAsync(ct);
        SelectedConversation = Conversations.FirstOrDefault(c => c.Id == id);
        return id;
    }

    private ChatScope CurrentScope()
    {
        var mode = Scopes[Math.Clamp(ScopeIndex, 0, Scopes.Count - 1)].Mode;
        return mode switch
        {
            AiChatModes.Lecture => new ChatScope(
                AiChatModes.Lecture,
                LectureId: SelectedLecture?.Id,
                CourseId: SelectedLecture?.CourseId ?? SelectedCourse?.Id,
                CourseOnly: CourseOnly),
            AiChatModes.Course => new ChatScope(
                AiChatModes.Course,
                CourseId: SelectedCourse?.Id,
                CourseOnly: CourseOnly),
            _ => new ChatScope(AiChatModes.All, CourseOnly: CourseOnly),
        };
    }

    private AppCommandContext BuildCommandContext()
    {
        var lectures = Lectures
            .Select(l => new LectureOption(l.Id, l.Title, l.CourseId, null, 0))
            .ToList();
        var courses = Courses
            .Where(c => c.Id is not null)
            .Select(c => new LectureCompanion.Services.CourseOption(c.Id!, c.Title))
            .ToList();
        return new AppCommandContext(
            lectures,
            courses,
            CurrentLectureId: SelectedLecture?.Id,
            SelectedCourseId: SelectedCourse?.Id);
    }

    private async Task LoadLecturesAsync(string? courseId, CancellationToken ct = default)
    {
        var lectures = await _library.GetLecturesAsync(
            new LectureQuery(CourseId: courseId, IncludeArchived: false, Sort: "recent"),
            ct);
        _loadingScope = true;
        Lectures.Clear();
        foreach (var lecture in lectures)
        {
            Lectures.Add(new AssistantLectureOption(lecture.Id, lecture.Title, lecture.CourseId));
        }

        SelectedLecture = null;
        _loadingScope = false;
    }

    private void ApplyVoiceState(VoiceStateChanged state)
    {
        VoiceStateText = state.State switch
        {
            VoiceState.Listening => "Ascult…",
            VoiceState.Recognizing => "Recunosc vocea…",
            VoiceState.Thinking => "Gândesc…",
            VoiceState.Speaking => state.Detail ?? "Vorbesc…",
            VoiceState.Error => state.Detail ?? "Eroare",
            _ => "Inactiv",
        };
        IsListening = state.State == VoiceState.Listening;
        IsSpeaking = state.State == VoiceState.Speaking;
        MicrophoneAvailable = _voice.MicrophoneAvailable;
        TtsAvailable = _voice.TtsAvailable;
        UpdateTtsStatus();
    }

    private async Task OnVoiceTurnAsync(VoiceTurn turn)
    {
        if (!string.IsNullOrWhiteSpace(turn.RecognizedText))
        {
            StatusMessage = $"Am înțeles: „{turn.RecognizedText}”";
        }

        if (turn.Error is not null)
        {
            StatusMessage = turn.Error;
        }

        await LoadMessagesAsync(SelectedConversation?.Id);
        await LoadConversationsAsync();
    }

    private void UpdateTtsStatus()
    {
        TtsStatus = TtsAvailable
            ? "Piper este disponibil local."
            : "Piper nu este instalat; răspunsurile rămân în text.";
    }

    private void ApplyVoiceSettings()
    {
        if (!_voiceSettingsReady)
        {
            return;
        }

        var mode = Scopes[Math.Clamp(ScopeIndex, 0, Scopes.Count - 1)].Mode;
        _voice.Configure(new VoiceSettings(
            ModelId: string.IsNullOrWhiteSpace(_currentSettings.ChatModelId) ? null : _currentSettings.ChatModelId,
            AsrModelId: string.IsNullOrWhiteSpace(_currentSettings.AsrModelId) ? null : _currentSettings.AsrModelId,
            Language: "ro",
            Mode: mode,
            LectureId: SelectedLecture?.Id,
            CourseId: SelectedCourse?.Id,
            CourseOnly: CourseOnly,
            Volume: Volume,
            HandsFree: HandsFree,
            BargeIn: _currentSettings.VoiceBargeIn));
    }

    private async Task SaveVoiceSettingAsync(Func<AppSettings, AppSettings> update)
    {
        if (!_voiceSettingsReady)
        {
            return;
        }

        try
        {
            _currentSettings = await _settings.LoadAsync();
            _currentSettings = update(_currentSettings);
            await _settings.SaveAsync(_currentSettings);
            _synthesizer.Configure(_currentSettings);
            ApplyVoiceSettings();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private void Dispatch(Action action)
    {
        if (_dispatcher.HasThreadAccess)
        {
            action();
        }
        else
        {
            _dispatcher.TryEnqueue(() => action());
        }
    }
}
