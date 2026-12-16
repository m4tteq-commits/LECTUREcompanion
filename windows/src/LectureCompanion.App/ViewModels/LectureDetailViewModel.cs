using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public partial class LectureDetailViewModel(
    ILibraryService library,
    IImportService import,
    ITranscriptService transcriptService,
    ILocalAiWorkflow aiWorkflow,
    ILocalAiClient aiClient,
    ILocalAiEngineHost aiHost,
    IStudyService study,
    IPdfExportService pdf,
    ISettingsService settings) : ObservableObject
{
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string _lectureId = string.Empty;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string? _courseId;
    [ObservableProperty] private string _courseName = "Fără materie";
    [ObservableProperty] private string _dateText = string.Empty;
    [ObservableProperty] private string _durationText = "—";
    [ObservableProperty] private long _recordedAt;
    [ObservableProperty] private long _durationMs;
    [ObservableProperty] private string _tagsText = string.Empty;
    [ObservableProperty] private string _syncLabel = string.Empty;
    [ObservableProperty] private string? _syncDetail;
    [ObservableProperty] private bool _hasAudio;
    [ObservableProperty] private bool _pendingAudio;
    [ObservableProperty] private bool _archived;
    [ObservableProperty] private bool _isDuplicate;
    [ObservableProperty] private string? _audioPath;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isTranscribing;
    [ObservableProperty] private bool _isGeneratingLesson;
    [ObservableProperty] private string _transcriptStatus = "Fără transcriere";
    [ObservableProperty] private string? _transcriptError;
    [ObservableProperty] private string _transcriptMeta = string.Empty;
    [ObservableProperty] private string _lessonStatus = "Fără lecție AI";
    [ObservableProperty] private string? _lessonError;
    [ObservableProperty] private string _lessonMeta = string.Empty;
    [ObservableProperty] private double _transcriptionProgress;
    [ObservableProperty] private double _lessonProgress;
    [ObservableProperty] private double _sectionProgress;
    [ObservableProperty] private TranscriptInfo? _transcript;
    [ObservableProperty] private LessonInfo? _lesson;
    [ObservableProperty] private int _flashcardCount;
    [ObservableProperty] private int _quizCount;
    [ObservableProperty] private string _studySummary = "Fără materiale de studiu";
    [ObservableProperty] private string? _pdfStatus;

    public string? ActiveTranscriptionEntityId { get; private set; }
    public string? ActiveTranscriptionJobId { get; private set; }
    public string? ActiveLessonEntityId { get; private set; }
    public string? ActiveLessonJobId { get; private set; }
    public string? ActiveSectionJobId { get; private set; }
    public string? ActiveSectionGenerationId { get; private set; }

    public ObservableCollection<TranscriptSegmentRow> TranscriptSegments { get; } = new();
    public ObservableCollection<AiModelOption> AsrModels { get; } = new();
    public ObservableCollection<AiModelOption> LlmModels { get; } = new();

    public ObservableCollection<NoteRow> Notes { get; } = new();
    public ObservableCollection<BookmarkRow> Bookmarks { get; } = new();
    public ObservableCollection<AttachmentRow> Attachments { get; } = new();
    public ObservableCollection<SyncEventRow> SyncEvents { get; } = new();
    public ObservableCollection<CourseOption> Courses { get; } = new();
    public ObservableCollection<StudyPdfExportRow> PdfExports { get; } = new();

    public bool HasNotes => Notes.Count > 0;
    public bool HasBookmarks => Bookmarks.Count > 0;
    public bool HasAttachments => Attachments.Count > 0;
    public bool HasSyncEvents => SyncEvents.Count > 0;
    public bool HasTags => !string.IsNullOrWhiteSpace(TagsText);
    public bool HasTranscript => Transcript is not null && TranscriptSegments.Count > 0;
    public bool HasLesson => Lesson?.Document is not null;
    public bool CanExportPdf => HasLesson && !IsGeneratingLesson;
    public bool HasTranscriptError => !string.IsNullOrWhiteSpace(TranscriptError);
    public bool HasLessonError => !string.IsNullOrWhiteSpace(LessonError);

    partial void OnTranscriptChanged(TranscriptInfo? value)
    {
        OnPropertyChanged(nameof(HasTranscript));
    }

    partial void OnLessonChanged(LessonInfo? value)
    {
        OnPropertyChanged(nameof(HasLesson));
        OnPropertyChanged(nameof(CanExportPdf));
    }

    partial void OnIsGeneratingLessonChanged(bool value) => OnPropertyChanged(nameof(CanExportPdf));

    partial void OnTranscriptErrorChanged(string? value) => OnPropertyChanged(nameof(HasTranscriptError));

    partial void OnLessonErrorChanged(string? value) => OnPropertyChanged(nameof(HasLessonError));

    partial void OnFlashcardCountChanged(int value) => OnPropertyChanged(nameof(HasStudyMaterials));

    partial void OnQuizCountChanged(int value) => OnPropertyChanged(nameof(HasStudyMaterials));

    public async Task LoadAsync(string lectureId, CancellationToken ct = default)
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            LectureId = lectureId;
            var detail = await library.GetLectureDetailAsync(lectureId, ct);
            if (detail is null)
            {
                ErrorMessage = "Lecția nu există sau a fost ștearsă.";
                return;
            }

            Title = detail.Lecture.Title;
            CourseId = detail.Lecture.CourseId;
            CourseName = detail.Course?.Title ?? "Fără materie";

            var courses = await library.GetCoursesAsync(includeArchived: true, ct);
            Courses.Clear();
            Courses.Add(new CourseOption(null, "Fără materie"));
            foreach (var course in courses)
            {
                Courses.Add(new CourseOption(course.Id, course.Title));
            }
            DateText = AppFormats.Date(detail.Lecture.RecordedAt);
            DurationText = AppFormats.Duration(detail.Lecture.DurationMs);
            RecordedAt = detail.Lecture.RecordedAt;
            DurationMs = detail.Lecture.DurationMs;
            TagsText = detail.Lecture.Tags;
            SyncLabel = detail.Lecture.SyncLabel;
            SyncDetail = detail.Lecture.SyncDetail;
            HasAudio = detail.Lecture.HasLocalAudio;
            PendingAudio = detail.Lecture.PendingAudioDownload;
            Archived = detail.Lecture.Archived;
            IsDuplicate = detail.Lecture.IsDuplicate;
            AudioPath = detail.AudioPath is { } path && File.Exists(path) ? path : null;
            HasAudio = AudioPath is not null;

            Notes.Clear();
            foreach (var note in detail.Notes)
            {
                Notes.Add(new NoteRow(note.Id, note.Body, note.TimestampMs, note.Kind, note.Pending));
            }

            Bookmarks.Clear();
            foreach (var bookmark in detail.Bookmarks)
            {
                Bookmarks.Add(new BookmarkRow(
                    bookmark.Id,
                    bookmark.Label,
                    bookmark.TimestampMs,
                    bookmark.Type,
                    bookmark.Pending));
            }

            Attachments.Clear();
            foreach (var attachment in detail.Attachments)
            {
                Attachments.Add(new AttachmentRow(
                    attachment.Id,
                    attachment.OriginalFilename,
                    attachment.StoredPath,
                    attachment.MimeType,
                    attachment.SizeBytes,
                    attachment.Sha256,
                    attachment.Kind));
            }

            SyncEvents.Clear();
            foreach (var item in detail.SyncEvents)
            {
                SyncEvents.Add(SyncEventRow.From(item));
            }

            await LoadAiStateAsync(ct);
            await LoadStudyStateAsync(ct);

            OnPropertyChanged(nameof(HasNotes));
            OnPropertyChanged(nameof(HasBookmarks));
            OnPropertyChanged(nameof(HasAttachments));
            OnPropertyChanged(nameof(HasSyncEvents));
            OnPropertyChanged(nameof(HasTags));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Nu am putut încărca lecția: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task AddNoteAsync(
        string body,
        long? timestampMs,
        string kind,
        CancellationToken ct = default)
    {
        await library.CreateNoteAsync(LectureId, body, timestampMs, kind, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = "Notița a fost salvată local.";
    }

    public async Task UpdateNoteAsync(
        NoteRow note,
        string body,
        long? timestampMs,
        string kind,
        CancellationToken ct = default)
    {
        await library.UpdateNoteAsync(note.Id, body, timestampMs, kind, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = "Notița a fost actualizată.";
    }

    public async Task DeleteNoteAsync(NoteRow note, CancellationToken ct = default)
    {
        await library.DeleteNoteAsync(note.Id, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = "Notița a fost ștearsă.";
    }

    public async Task AddBookmarkAsync(
        string label,
        long timestampMs,
        string type,
        CancellationToken ct = default)
    {
        await library.CreateBookmarkAsync(LectureId, label, timestampMs, type, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = "Marcajul a fost salvat local.";
    }

    public async Task DeleteBookmarkAsync(BookmarkRow bookmark, CancellationToken ct = default)
    {
        await library.DeleteBookmarkAsync(bookmark.Id, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = "Marcajul a fost șters.";
    }

    public async Task ImportAttachmentAsync(string path, CancellationToken ct = default)
    {
        var result = await import.ImportAttachmentAsync(path, LectureId, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = result.Created
            ? "Atașamentul a fost copiat în bibliotecă (local)."
            : "Atașamentul există deja pentru această lecție.";
    }

    public async Task DeleteAttachmentAsync(AttachmentRow attachment, CancellationToken ct = default)
    {
        await library.DeleteAttachmentAsync(attachment.Id, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = "Referința atașamentului a fost ștearsă; fișierul original rămâne pe disc.";
    }

    public async Task UpdateLectureAsync(
        string? courseId,
        string title,
        long recordedAt,
        CancellationToken ct = default)
    {
        await library.UpdateLectureAsync(LectureId, courseId, title, recordedAt, null, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = "Lecția a fost actualizată.";
    }

    public async Task ToggleArchivedAsync(CancellationToken ct = default)
    {
        await library.SetLectureArchivedAsync(LectureId, !Archived, ct);
        await LoadAsync(LectureId, ct);
        StatusMessage = Archived ? "Lecția a fost arhivată." : "Lecția a fost restaurată.";
    }

    public async Task DeleteLectureAsync(CancellationToken ct = default)
    {
        await library.DeleteLectureAsync(LectureId, ct);
    }

    public async Task LoadAiStateAsync(CancellationToken ct = default)
    {
        var transcript = await transcriptService.GetLatestTranscriptAsync(LectureId, ct);
        Transcript = transcript;
        TranscriptSegments.Clear();
        if (transcript is null)
        {
            TranscriptStatus = "Fără transcriere";
            TranscriptMeta = string.Empty;
            TranscriptError = null;
            IsTranscribing = false;
            ActiveTranscriptionEntityId = null;
            ActiveTranscriptionJobId = null;
        }
        else
        {
            foreach (var segment in transcript.Segments)
            {
                TranscriptSegments.Add(new TranscriptSegmentRow(
                    segment.Id,
                    segment.SegmentIndex,
                    segment.StartMs,
                    segment.EndMs,
                    string.IsNullOrWhiteSpace(segment.TextEdited) ? segment.TextRaw : segment.TextEdited!,
                    segment.TextRaw,
                    segment.Confidence,
                    segment.Uncertain));
            }

            var entity = transcript.Transcript;
            TranscriptStatus = entity.Status switch
            {
                "processing" => "Transcriere în curs…",
                "failed" => "Transcrierea a eșuat",
                _ => entity.SegmentCount == 0 ? "Transcriere goală" : "Transcriere finalizată",
            };
            TranscriptMeta = entity.Status == "completed"
                ? $"{entity.ModelId} · {entity.Language} · RTF {entity.RealTimeFactor:0.00} · {entity.SegmentCount} segmente"
                : $"{entity.ModelId} · {entity.LanguageMode} · {entity.Language}";
            TranscriptError = entity.Error;
            IsTranscribing = entity.Status == "processing";
            if (IsTranscribing)
            {
                ActiveTranscriptionEntityId = entity.Id;
                ActiveTranscriptionJobId = entity.JobId;
            }
            else
            {
                ActiveTranscriptionEntityId = null;
                ActiveTranscriptionJobId = null;
            }
        }

        var lesson = await transcriptService.GetLatestLessonAsync(LectureId, ct);
        Lesson = lesson;
        if (lesson is null)
        {
            LessonStatus = "Fără lecție AI";
            LessonMeta = string.Empty;
            LessonError = null;
            IsGeneratingLesson = false;
            ActiveLessonEntityId = null;
            ActiveLessonJobId = null;
        }
        else
        {
            var generation = lesson.Generation;
            LessonStatus = generation.Status switch
            {
                "processing" => "Se generează…",
                "failed" => "Generarea a eșuat",
                _ => lesson.Document is null ? "Generare incompletă" : "Lecție generată",
            };
            LessonMeta = generation.Status == "completed"
                ? $"{generation.ModelId} · nivel {generation.Level} · {generation.TokensPerSecond:0.0} tok/s · {generation.Passes} treceri"
                : generation.ModelId;
            LessonError = generation.Error;
            IsGeneratingLesson = generation.Status == "processing";
            if (IsGeneratingLesson)
            {
                ActiveLessonEntityId = generation.Id;
                ActiveLessonJobId = generation.JobId;
            }
            else
            {
                ActiveLessonEntityId = null;
                ActiveLessonJobId = null;
            }
        }

        OnPropertyChanged(nameof(HasTranscript));
        OnPropertyChanged(nameof(HasLesson));
    }

    public async Task<bool> LoadAiOptionsAsync(CancellationToken ct = default)
    {
        await aiHost.EnsureRunningAsync(ct);
        var models = await aiClient.GetModelsAsync(ct);
        var preferences = await settings.LoadAsync(ct);
        var preferredAsr = preferences.AsrModelId;
        if (string.IsNullOrWhiteSpace(preferredAsr))
        {
            preferredAsr = preferences.AiProfile switch
            {
                AiProfile.Efficient => "whisper-small-q5_1",
                AiProfile.Quality => "whisper-large-v3-q5_0",
                _ => "whisper-large-v3-turbo-q5_0",
            };
        }

        AsrModels.Clear();
        LlmModels.Clear();
        foreach (var model in models.Where(m => m.Installed)
                     .OrderByDescending(m => m.Id == preferredAsr || m.Id == preferences.GenerationModelId)
                     .ThenBy(m => m.TotalSizeBytes))
        {
            if (model.Role == AiRoleAsr)
            {
                AsrModels.Add(new AiModelOption(model.Id, model.DisplayName, model.Role));
            }
            else if (model.Role == AiRoleLlm)
            {
                LlmModels.Add(new AiModelOption(model.Id, model.DisplayName, model.Role));
            }
        }

        return AsrModels.Count > 0 || LlmModels.Count > 0;
    }

    public async Task StartTranscriptionAsync(
        string languageMode,
        string? language,
        string modelId,
        string? vocabulary,
        bool highAccuracy,
        bool reduceRoomReverb,
        CancellationToken ct = default)
    {
        var started = await aiWorkflow.StartTranscriptionAsync(LectureId, languageMode, language, modelId,
            ct, vocabulary, highAccuracy, reduceRoomReverb);
        ActiveTranscriptionEntityId = started.EntityId;
        ActiveTranscriptionJobId = started.JobId;
        IsTranscribing = true;
        TranscriptError = null;
        TranscriptStatus = "Transcriere în coadă…";
        TranscriptionProgress = 0;
        StatusMessage = "Transcrierea a fost pornită în engine-ul local.";
        await RefreshTranscriptionAsync(ct);
    }

    public async Task RefreshTranscriptionAsync(CancellationToken ct = default)
    {
        var entityId = ActiveTranscriptionEntityId ?? Transcript?.Transcript.Id;
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return;
        }

        var result = await aiWorkflow.RefreshTranscriptionAsync(entityId, ct);
        Transcript = result.Transcript;
        if (result.Transcript is not null)
        {
            TranscriptSegments.Clear();
            foreach (var segment in result.Transcript.Segments)
            {
                TranscriptSegments.Add(new TranscriptSegmentRow(
                    segment.Id,
                    segment.SegmentIndex,
                    segment.StartMs,
                    segment.EndMs,
                    string.IsNullOrWhiteSpace(segment.TextEdited) ? segment.TextRaw : segment.TextEdited!,
                    segment.TextRaw,
                    segment.Confidence,
                    segment.Uncertain));
            }

            TranscriptStatus = result.State switch
            {
                "completed" => "Transcriere finalizată",
                "failed" => "Transcrierea a eșuat",
                "cancelled" => "Transcriere anulată",
                "queued" => "Transcriere în coadă…",
                "paused" => "Transcriere pe pauză",
                _ => "Transcriere în curs…",
            };
            TranscriptError = result.Error;
            IsTranscribing = result.State is "running" or "queued" or "paused";
            if (result.State == "completed")
            {
                TranscriptMeta = $"{result.Transcript.Transcript.ModelId} · {result.Transcript.Transcript.Language} · RTF {result.Transcript.Transcript.RealTimeFactor:0.00} · {result.Transcript.Segments.Count} segmente";
                ActiveTranscriptionEntityId = null;
                ActiveTranscriptionJobId = null;
                TranscriptionProgress = 100;
            }
        }

        if (!string.IsNullOrWhiteSpace(ActiveTranscriptionJobId))
        {
            var job = await aiClient.GetJobAsync(ActiveTranscriptionJobId, ct);
            if (job is not null)
            {
                TranscriptionProgress = job.Progress * 100;
            }
        }

        OnPropertyChanged(nameof(HasTranscript));
    }

    public async Task StartLessonAsync(
        string level,
        string style,
        string modelId,
        CancellationToken ct = default)
    {
        if (Transcript is null)
        {
            throw new InvalidOperationException("Nu există transcriere.");
        }

        var started = await aiWorkflow.StartLessonAsync(
            LectureId,
            Transcript.Transcript.Id,
            level,
            style,
            modelId,
            ct);
        ActiveLessonEntityId = started.EntityId;
        ActiveLessonJobId = started.JobId;
        IsGeneratingLesson = true;
        LessonError = null;
        LessonStatus = "Se generează…";
        LessonProgress = 0;
        StatusMessage = "Generarea lecției a fost pornită.";
        await RefreshLessonAsync(ct);
    }

    public async Task RefreshLessonAsync(CancellationToken ct = default)
    {
        var entityId = ActiveLessonEntityId ?? Lesson?.Generation.Id;
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return;
        }

        var result = await aiWorkflow.RefreshLessonAsync(entityId, ct);
        Lesson = result.Lesson;
        if (result.Lesson is not null)
        {
            LessonStatus = result.State switch
            {
                "completed" => "Lecție generată",
                "failed" => "Generarea a eșuat",
                "cancelled" => "Generare anulată",
                "queued" => "În coadă…",
                "paused" => "Pe pauză",
                _ => "Se generează…",
            };
            LessonError = result.Error;
            IsGeneratingLesson = result.State is "running" or "queued" or "paused";
            if (result.State == "completed")
            {
                var generation = result.Lesson.Generation;
                LessonMeta = $"{generation.ModelId} · nivel {generation.Level} · {generation.TokensPerSecond:0.0} tok/s · {generation.Passes} treceri";
                ActiveLessonEntityId = null;
                ActiveLessonJobId = null;
                LessonProgress = 100;
            }
        }

        if (!string.IsNullOrWhiteSpace(ActiveLessonJobId))
        {
            var job = await aiClient.GetJobAsync(ActiveLessonJobId, ct);
            if (job is not null)
            {
                LessonProgress = job.Progress * 100;
            }
        }

        OnPropertyChanged(nameof(HasLesson));
    }

    public async Task RegenerateSectionAsync(string sectionKey, CancellationToken ct = default)
    {
        if (Lesson is null || Transcript is null)
        {
            throw new InvalidOperationException("Lecția sau transcrierea lipsesc.");
        }

        var current = await settings.LoadAsync(ct);
        var modelId = string.IsNullOrEmpty(current.GenerationModelId) ? Lesson.Generation.ModelId : current.GenerationModelId;
        var started = await aiWorkflow.RegenerateSectionAsync(
            Lesson.Generation.Id,
            LectureId,
            Transcript.Transcript.Id,
            sectionKey,
            Lesson.Generation.Level,
            Lesson.Generation.Style,
            modelId,
            ct);
        ActiveSectionGenerationId = started.EntityId;
        ActiveSectionJobId = started.JobId;
        SectionProgress = 0;
        StatusMessage = $"Se regenerează secțiunea {sectionKey}…";
    }

    public async Task RefreshSectionAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ActiveSectionGenerationId) || string.IsNullOrWhiteSpace(ActiveSectionJobId))
        {
            return;
        }

        var result = await aiWorkflow.RefreshSectionAsync(ActiveSectionGenerationId, ActiveSectionJobId, ct);
        if (result.State == "completed")
        {
            Lesson = result.Lesson;
            ActiveSectionJobId = null;
            ActiveSectionGenerationId = null;
            SectionProgress = 100;
            StatusMessage = "Secțiunea a fost regenerată.";
            OnPropertyChanged(nameof(HasLesson));
        }
        else if (result.State is "failed" or "cancelled")
        {
            LessonError = result.Error;
            ActiveSectionJobId = null;
            ActiveSectionGenerationId = null;
            StatusMessage = result.Error ?? "Regenerarea secțiunii a eșuat.";
        }
        else
        {
            SectionProgress = (await aiClient.GetJobAsync(ActiveSectionJobId, ct))?.Progress * 100 ?? 0;
        }
    }

    public async Task UpdateSegmentTextAsync(TranscriptSegmentRow segment, string text, CancellationToken ct = default)
    {
        await transcriptService.UpdateSegmentTextAsync(segment.Id, text, ct);
        await LoadAiStateAsync(ct);
        StatusMessage = "Corectura a fost salvată; textul ASR brut rămâne intact.";
    }

    public async Task LoadStudyStateAsync(CancellationToken ct = default)
    {
        try
        {
            var materials = await study.GetMaterialsAsync(LectureId, ct);
            FlashcardCount = materials.Flashcards.Count;
            QuizCount = materials.Quizzes.Count;
            StudySummary = FlashcardCount == 0 && QuizCount == 0
                ? "Fără materiale de studiu"
                : $"{FlashcardCount} carduri · {QuizCount} quiz-uri · {materials.Progress.DueCount} de recapitulat";

            PdfExports.Clear();
            foreach (var export in await pdf.GetHistoryAsync(LectureId, ct))
            {
                PdfExports.Add(new StudyPdfExportRow(export));
            }

            OnPropertyChanged(nameof(HasStudyMaterials));
        }
        catch (Exception)
        {
            // Study material loading must not block the lecture workspace.
        }
    }

    public bool HasStudyMaterials => FlashcardCount > 0 || QuizCount > 0;

    private const string AiRoleAsr = AiModelRoles.Asr;
    private const string AiRoleLlm = AiModelRoles.Llm;
}
