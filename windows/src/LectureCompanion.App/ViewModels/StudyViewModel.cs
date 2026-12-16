using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public sealed record StudyLectureRow(
    string Id,
    string Title,
    string CourseName,
    long RecordedAt,
    long DurationMs)
{
    public string DateText => AppFormats.DateShort(RecordedAt);
    public string DurationText => AppFormats.Duration(DurationMs);
    public string Subtitle => $"{CourseName} · {DateText} · {DurationText}";
}

public sealed class StudyFlashcardRow(StudyFlashcardInfo info)
{
    public StudyFlashcardInfo Info { get; } = info;
    public string Id => Info.Card.Id;
    public string Question => Info.Card.Question;
    public string Answer => Info.Card.Answer;
    public string CategoryText => Info.Card.Category switch
    {
        "definition" => "definiție",
        "concept" => "concept",
        "formula" => "formulă",
        "example" => "exemplu",
        "application" => "aplicație",
        _ => "altele",
    };
    public string DifficultyText => $"dificultate {Info.Card.Difficulty}/5";
    public string OriginBadge => Info.Card.Origin switch
    {
        AiStudyOrigins.Ai => "Explicație AI",
        AiStudyOrigins.Verify => "De verificat",
        _ => "Din curs",
    };
    public string SourceText => Info.SourceTimestamps.Count == 0
        ? "fără timestamp sursă"
        : $"Surse: {string.Join(", ", Info.SourceTimestamps.Select(AppFormats.Time))}";
    public string ReviewText => Info.Card.ReviewCount == 0
        ? "nou"
        : $"{Info.Card.ReviewCount} recapitulări · {Info.Card.IntervalDays:0.#} zile";
    public bool IsDifficult => Info.Card.IsDifficult;
    public string DifficultText => IsDifficult ? "marcat dificil" : "marchează dificil";
    public string DueText => Info.Card.ReviewCount == 0 || Info.Card.DueAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        ? "de recapitulat"
        : $"scadent {AppFormats.DateShort(Info.Card.DueAt)}";
}

public sealed class StudyQuizRow(StudyQuizInfo info)
{
    public StudyQuizInfo Info { get; } = info;
    public string Id => Info.Quiz.Id;
    public string Title => Info.Quiz.Title;
    public string CountText => $"{Info.Questions.Count} întrebări";
    public string LastScoreText => Info.LastAttempt is { MaxScore: > 0 } attempt
        ? $"ultimul scor {attempt.Score:0.#}/{attempt.MaxScore:0.#} ({attempt.Score / attempt.MaxScore:P0})"
        : "niciun test susținut";
    public string CategoryText => Info.Quiz.Category;
}

public sealed class StudyAttemptRow(StudyQuizAttemptInfo info)
{
    public StudyQuizAttemptInfo Info { get; } = info;
    public string ScoreText => $"{Info.Attempt.Score:0.#}/{Info.Attempt.MaxScore:0.#}";
    public string PercentText => Info.Attempt.MaxScore <= 0
        ? "—"
        : $"{Info.Attempt.Score / Info.Attempt.MaxScore:P0}";
    public string DateText => AppFormats.Date(Info.Attempt.StartedAt);
    public string CorrectText => $"{Info.Attempt.CorrectCount}/{Info.Attempt.QuestionCount} corecte";
}

public sealed class StudyPdfExportRow(PdfExportEntity entity)
{
    public PdfExportEntity Entity { get; } = entity;
    public string FileName => Entity.FileName;
    public string TemplateText => PdfTemplates.Label(Entity.Template);
    public string SizeText => AppFormats.Bytes(Entity.SizeBytes);
    public string PagesText => $"{Entity.PageCount} pagini";
    public string DateText => AppFormats.Date(Entity.CreatedAt);
    public string Path => Entity.FilePath;
}

public partial class StudyViewModel(
    ILibraryService library,
    IStudyService study,
    ITranscriptService transcripts,
    ILocalAiWorkflow aiWorkflow,
    ILocalAiClient aiClient,
    ILocalAiEngineHost aiHost,
    ISettingsService settings) : ObservableObject
{
    private List<StudyFlashcardRow> _reviewQueue = [];
    private int _reviewIndex;
    private string? _attemptId;
    private string? _activeJobId;
    private string? _activeKind;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private CourseOption? _selectedCourse;
    [ObservableProperty] private StudyLectureRow? _selectedLecture;
    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private double _generationProgress;
    [ObservableProperty] private string _generationStatus = string.Empty;
    [ObservableProperty] private string _studySummary = "Alege o lecție pentru a vedea materialele.";
    [ObservableProperty] private int _flashcardCount;
    [ObservableProperty] private int _quizCount;
    [ObservableProperty] private int _dueCount;
    [ObservableProperty] private int _newCount;
    [ObservableProperty] private int _masteredCount;
    [ObservableProperty] private int _difficultCount;
    [ObservableProperty] private double _flashcardAccuracy;
    [ObservableProperty] private double _quizAverage;
    [ObservableProperty] private bool _hasLecture;
    [ObservableProperty] private bool _hasFlashcards;
    [ObservableProperty] private bool _hasQuizzes;
    [ObservableProperty] private bool _isReviewing;
    [ObservableProperty] private bool _isAnswerVisible;
    [ObservableProperty] private StudyFlashcardRow? _currentReviewCard;
    [ObservableProperty] private string _reviewProgress = string.Empty;
    [ObservableProperty] private bool _reviewComplete;
    [ObservableProperty] private bool _isQuizSession;
    [ObservableProperty] private bool _quizSubmitted;
    [ObservableProperty] private string _quizResultText = string.Empty;
    [ObservableProperty] private StudyQuizInfo? _currentQuiz;
    [ObservableProperty] private StudyQuizAttemptInfo? _lastAttempt;
    [ObservableProperty] private bool _isPdfBusy;
    [ObservableProperty] private string? _pdfError;

    public ObservableCollection<CourseOption> Courses { get; } = new();
    public ObservableCollection<StudyLectureRow> Lectures { get; } = new();
    public ObservableCollection<StudyFlashcardRow> Flashcards { get; } = new();
    public ObservableCollection<StudyQuizRow> Quizzes { get; } = new();
    public ObservableCollection<StudyAttemptRow> Attempts { get; } = new();
    public ObservableCollection<StudyPdfExportRow> PdfExports { get; } = new();
    public ObservableCollection<AiModelOption> LlmModels { get; } = new();

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool CanGenerate => HasLecture && !IsGenerating;
    public bool HasActiveGeneration => !string.IsNullOrWhiteSpace(_activeJobId);
    public bool HasReviewCard => CurrentReviewCard is not null;
    public bool HasPdfError => !string.IsNullOrWhiteSpace(PdfError);
    public string ReviewButtonText => IsAnswerVisible ? "Ascunde răspunsul" : "Arată răspunsul";
    public string ReviewDueText => $"{DueCount} de recapitulat · {NewCount} noi · {MasteredCount} stăpânite";
    public string FlashcardAccuracyText => $"{FlashcardAccuracy:0.#}%";
    public string QuizAverageText => $"{QuizAverage:0.#}%";

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatus));
    partial void OnIsGeneratingChanged(bool value) => OnPropertyChanged(nameof(CanGenerate));
    partial void OnHasLectureChanged(bool value) => OnPropertyChanged(nameof(CanGenerate));
    partial void OnCurrentReviewCardChanged(StudyFlashcardRow? value) => OnPropertyChanged(nameof(HasReviewCard));
    partial void OnIsAnswerVisibleChanged(bool value) => OnPropertyChanged(nameof(ReviewButtonText));
    partial void OnDueCountChanged(int value) => OnPropertyChanged(nameof(ReviewDueText));
    partial void OnNewCountChanged(int value) => OnPropertyChanged(nameof(ReviewDueText));
    partial void OnMasteredCountChanged(int value) => OnPropertyChanged(nameof(ReviewDueText));
    partial void OnFlashcardAccuracyChanged(double value) => OnPropertyChanged(nameof(FlashcardAccuracyText));
    partial void OnQuizAverageChanged(double value) => OnPropertyChanged(nameof(QuizAverageText));
    partial void OnPdfErrorChanged(string? value) => OnPropertyChanged(nameof(HasPdfError));

    public async Task LoadAsync(string? lectureId = null, CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            // Study materials, review and PDF export must work even when the AI
            // engine is not running; model enumeration is best-effort.
            await LoadModelOptionsAsync(ct);

            var courses = await library.GetCoursesAsync(includeArchived: false, ct);
            Courses.Clear();
            Courses.Add(new CourseOption(null, "Toate materiile"));
            foreach (var course in courses)
            {
                Courses.Add(new CourseOption(course.Id, course.Title));
            }

            SelectedCourse = Courses.FirstOrDefault(c => c.Id is null) ?? Courses.FirstOrDefault();
            await LoadLecturesAsync(ct, lectureId);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Studiu nu a putut fi încărcat: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SelectCourseAsync(CancellationToken ct = default)
    {
        await LoadLecturesAsync(ct, null);
    }

    private async Task LoadModelOptionsAsync(CancellationToken ct)
    {
        try
        {
            await aiHost.EnsureRunningAsync(ct);
            var models = await aiClient.GetModelsAsync(ct);
            var preferences = await settings.LoadAsync(ct);
            LlmModels.Clear();
            foreach (var model in models.Where(m => m.Installed && m.Role == AiModelRoles.Llm)
                         .OrderByDescending(m => m.Id == preferences.GenerationModelId)
                         .ThenBy(m => m.TotalSizeBytes))
            {
                LlmModels.Add(new AiModelOption(model.Id, model.DisplayName, model.Role));
            }
        }
        catch (Exception)
        {
            // The engine may be stopped. Generation buttons remain disabled
            // until it is available, but existing study data stays usable.
            LlmModels.Clear();
        }
    }

    private async Task LoadLecturesAsync(CancellationToken ct, string? preferredLectureId)
    {
        var lectures = await library.GetLecturesAsync(
            new LectureQuery(CourseId: SelectedCourse?.Id, IncludeArchived: false, Sort: "recent"),
            ct);
        Lectures.Clear();
        foreach (var lecture in lectures)
        {
            Lectures.Add(new StudyLectureRow(
                lecture.Id,
                lecture.Title,
                lecture.CourseName ?? SelectedCourse?.Title ?? "Fără materie",
                lecture.RecordedAt,
                lecture.DurationMs));
        }

        var selected = preferredLectureId is not null
            ? Lectures.FirstOrDefault(l => l.Id == preferredLectureId)
            : Lectures.FirstOrDefault();
        SelectedLecture = selected;
        await SelectLectureAsync(selected, ct);
    }

    public async Task SelectLectureAsync(StudyLectureRow? lecture, CancellationToken ct = default)
    {
        SelectedLecture = lecture;
        HasLecture = lecture is not null;
        if (lecture is null)
        {
            ClearMaterials();
            return;
        }

        await RefreshMaterialsAsync(ct);
    }

    public async Task RefreshMaterialsAsync(CancellationToken ct = default)
    {
        if (SelectedLecture is null)
        {
            return;
        }

        try
        {
            var materials = await study.GetMaterialsAsync(SelectedLecture.Id, ct);
            ApplyMaterials(materials);
            if (materials.LatestFlashcardGeneration is { Status: AiStudyGenerationEntity.StateProcessing } flashJob)
            {
                BeginPolling(flashJob.JobId, AiStudyKinds.Flashcards);
            }
            else if (materials.LatestQuizGeneration is { Status: AiStudyGenerationEntity.StateProcessing } quizJob)
            {
                BeginPolling(quizJob.JobId, AiStudyKinds.Quiz);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private void ApplyMaterials(StudyMaterialsInfo materials)
    {
        Flashcards.Clear();
        foreach (var card in materials.Flashcards)
        {
            Flashcards.Add(new StudyFlashcardRow(card));
        }

        Quizzes.Clear();
        foreach (var quiz in materials.Quizzes)
        {
            Quizzes.Add(new StudyQuizRow(quiz));
        }

        FlashcardCount = materials.Progress.FlashcardTotal;
        QuizCount = materials.Progress.QuizCount;
        DueCount = materials.Progress.DueCount;
        NewCount = materials.Progress.NewCount;
        MasteredCount = materials.Progress.MasteredCount;
        DifficultCount = materials.Progress.DifficultCount;
        FlashcardAccuracy = materials.Progress.FlashcardAccuracyPercent;
        QuizAverage = materials.Progress.AverageScorePercent;
        HasFlashcards = Flashcards.Count > 0;
        HasQuizzes = Quizzes.Count > 0;
        StudySummary = $"{FlashcardCount} carduri · {QuizCount} quiz-uri · {DueCount} de recapitulat";
        _ = LoadAttemptsAsync(ct: default);
    }

    private void ClearMaterials()
    {
        Flashcards.Clear();
        Quizzes.Clear();
        Attempts.Clear();
        FlashcardCount = 0;
        QuizCount = 0;
        DueCount = 0;
        NewCount = 0;
        MasteredCount = 0;
        DifficultCount = 0;
        FlashcardAccuracy = 0;
        QuizAverage = 0;
        HasFlashcards = false;
        HasQuizzes = false;
        StudySummary = "Alege o lecție pentru a vedea materialele.";
    }

    public async Task<AiStudyStartedJob> StartGenerationAsync(
        string kind,
        string modelId,
        int count,
        string focus,
        string difficulty,
        CancellationToken ct = default)
    {
        if (SelectedLecture is null)
        {
            throw new InvalidOperationException("Alege o lecție.");
        }

        var lesson = await transcripts.GetLatestLessonAsync(SelectedLecture.Id, ct);
        if (lesson?.Document is null)
        {
            throw new InvalidOperationException(
                "Lecția AI nu este generată. Deschide lecția și generează întâi lecția AI din transcriere.");
        }

        var started = await aiWorkflow.StartStudyAsync(
            SelectedLecture.Id,
            lesson.Generation.Id,
            kind,
            modelId,
            count,
            focus,
            difficulty,
            ct);
        BeginPolling(started.JobId, kind);
        StatusMessage = kind == AiStudyKinds.Flashcards
            ? "Se generează flashcards local…"
            : "Se generează quiz-ul local…";
        return started;
    }

    private void BeginPolling(string jobId, string kind)
    {
        _activeJobId = jobId;
        _activeKind = kind;
        IsGenerating = true;
        GenerationProgress = 0;
        GenerationStatus = kind == AiStudyKinds.Flashcards ? "Se generează flashcards…" : "Se generează quiz…";
    }

    public async Task RefreshGenerationAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_activeJobId))
        {
            return;
        }

        try
        {
            var result = await aiWorkflow.RefreshStudyAsync(_activeJobId, ct);
            var job = await aiClient.GetJobAsync(_activeJobId, ct);
            GenerationProgress = (job?.Progress ?? 0) * 100;
            if (result.State is AiJobStates.Completed or AiJobStates.Failed or AiJobStates.Cancelled)
            {
                _activeJobId = null;
                _activeKind = null;
                IsGenerating = false;
                GenerationStatus = string.Empty;
                GenerationProgress = result.State == AiJobStates.Completed ? 100 : 0;
                if (result.State == AiJobStates.Completed)
                {
                    var warning = result.Generation?.Error;
                    StatusMessage = string.IsNullOrWhiteSpace(warning)
                        ? "Materialele au fost generate local și salvate."
                        : $"Materialele au fost generate local și salvate. {warning}";
                }
                else
                {
                    ErrorMessage = result.Error ?? "Generarea materialelor a eșuat.";
                }

                await RefreshMaterialsAsync(ct);
            }
            else
            {
                GenerationStatus = job?.Stage?.Replace('_', ' ') ?? "Se generează…";
            }
        }
        catch (Exception ex)
        {
            _activeJobId = null;
            IsGenerating = false;
            ErrorMessage = $"Generarea materialelor: {ex.Message}";
        }
    }

    public async Task StartReviewAsync(CancellationToken ct = default)
    {
        if (SelectedLecture is null)
        {
            return;
        }

        var due = await study.GetDueFlashcardsAsync(SelectedLecture.Id, 80, ct);
        if (due.Count == 0)
        {
            due = await study.GetFlashcardsAsync(SelectedLecture.Id, includeArchived: false, ct);
        }

        _reviewQueue = due.Select(c => new StudyFlashcardRow(c)).ToList();
        _reviewIndex = 0;
        ReviewComplete = false;
        IsReviewing = _reviewQueue.Count > 0;
        IsAnswerVisible = false;
        if (!IsReviewing)
        {
            StatusMessage = "Nu există carduri pentru recapitulare.";
            return;
        }

        CurrentReviewCard = _reviewQueue[0];
        ReviewProgress = $"1 / {_reviewQueue.Count}";
        StatusMessage = "Repetare pornită.";
    }

    public void ShowAnswer()
    {
        IsAnswerVisible = !IsAnswerVisible;
    }

    public async Task RateCurrentAsync(string rating, CancellationToken ct = default)
    {
        if (CurrentReviewCard is null)
        {
            return;
        }

        await study.ReviewFlashcardAsync(CurrentReviewCard.Id, rating, ct);
        _reviewIndex++;
        IsAnswerVisible = false;
        if (_reviewIndex >= _reviewQueue.Count)
        {
            IsReviewing = false;
            ReviewComplete = true;
            CurrentReviewCard = null;
            StatusMessage = "Repetarea s-a încheiat.";
            await RefreshMaterialsAsync(ct);
            return;
        }

        CurrentReviewCard = _reviewQueue[_reviewIndex];
        ReviewProgress = $"{_reviewIndex + 1} / {_reviewQueue.Count}";
    }

    public void StopReview()
    {
        IsReviewing = false;
        IsAnswerVisible = false;
        CurrentReviewCard = null;
    }

    public async Task<StudyQuizAttemptInfo> StartQuizAsync(string quizId, CancellationToken ct = default)
    {
        var quiz = await study.GetQuizAsync(quizId, ct)
                   ?? throw new InvalidOperationException("Quizul nu există.");
        CurrentQuiz = quiz;
        var started = await study.StartAttemptAsync(quizId, ct);
        _attemptId = started.Attempt.Id;
        LastAttempt = started;
        IsQuizSession = true;
        QuizSubmitted = false;
        QuizResultText = string.Empty;
        return started;
    }

    public async Task<StudyQuizAttemptInfo> SubmitQuizAsync(
        IReadOnlyDictionary<string, string> answers,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_attemptId))
        {
            throw new InvalidOperationException("Nu există o încercare de quiz activă.");
        }

        var result = await study.SubmitAttemptAsync(_attemptId, answers, ct);
        LastAttempt = result;
        QuizSubmitted = true;
        QuizResultText = result.Attempt.MaxScore <= 0
            ? "Scor indisponibil."
            : $"{result.Attempt.Score:0.#}/{result.Attempt.MaxScore:0.#} · " +
              $"{result.Attempt.Score / result.Attempt.MaxScore:P0} · " +
              $"{result.Attempt.CorrectCount}/{result.Attempt.QuestionCount} corecte";
        await LoadAttemptsAsync(ct);
        await RefreshMaterialsAsync(ct);
        return result;
    }

    public void CloseQuiz()
    {
        IsQuizSession = false;
        QuizSubmitted = false;
        CurrentQuiz = null;
        _attemptId = null;
    }

    public async Task LoadAttemptsAsync(CancellationToken ct = default)
    {
        Attempts.Clear();
        if (SelectedLecture is null)
        {
            return;
        }

        try
        {
            foreach (var quiz in Quizzes)
            {
                foreach (var attempt in await study.GetAttemptsAsync(quiz.Id, ct))
                {
                    Attempts.Add(new StudyAttemptRow(attempt));
                }
            }
        }
        catch (Exception)
        {
            // History is optional; the study flow must remain usable.
        }
    }

    public async Task EditFlashcardAsync(
        StudyFlashcardRow row,
        string question,
        string answer,
        string category,
        int difficulty,
        CancellationToken ct = default)
    {
        await study.UpdateFlashcardAsync(
            row.Id,
            question,
            answer,
            category,
            difficulty,
            row.Info.SourceSegmentIds,
            ct);
        await RefreshMaterialsAsync(ct);
        StatusMessage = "Cardul a fost actualizat.";
    }

    public async Task DeleteFlashcardAsync(StudyFlashcardRow row, CancellationToken ct = default)
    {
        await study.DeleteFlashcardAsync(row.Id, ct);
        await RefreshMaterialsAsync(ct);
        StatusMessage = "Cardul a fost șters.";
    }

    public async Task ToggleDifficultAsync(StudyFlashcardRow row, CancellationToken ct = default)
    {
        await study.SetFlashcardDifficultAsync(row.Id, !row.IsDifficult, ct);
        await RefreshMaterialsAsync(ct);
        StatusMessage = row.IsDifficult ? "Cardul nu mai este marcat dificil." : "Cardul a fost marcat dificil.";
    }

    public async Task DeleteQuizAsync(StudyQuizRow row, CancellationToken ct = default)
    {
        await study.DeleteQuizAsync(row.Id, ct);
        await RefreshMaterialsAsync(ct);
        StatusMessage = "Quizul a fost șters.";
    }
}
