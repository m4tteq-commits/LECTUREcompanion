using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public sealed partial class StudioMaterialRow(StudioMaterial material, bool selected) : ObservableObject
{
    public StudioMaterial Material { get; } = material;
    public string Title => Material.Title;
    public string Detail => Material.Detail;
    [ObservableProperty] public partial bool Selected { get; set; } = selected;
}

public sealed partial class StudioFieldRow(StudioEditField field) : ObservableObject
{
    public StudioEditField Field { get; } = field;
    public string Label => Field.Label;
    public string Origin => Field.Origin;
    [ObservableProperty] public partial string Value { get; set; } = field.Value;
}

public sealed record StudioOption(string Id, string Title);
public sealed record StudioCitation(StudyGuideSourceReference Reference, string Title, string Detail);
public sealed record StudioRun(string Id, string Title);

public sealed partial class StudyGuideViewModel(ILibraryService library, StudyGuideSourceCatalog catalog,
    StudyGuideWorkflow workflow, StudyGuideDraftService drafts, LocalAiClient engine, IPdfExportService pdf,
    StudioDocumentSync documentSync, ISyncService sync) : ObservableObject
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<StudioFieldRow> _allFields = [];
    private StudioDocument? _document;
    private AiJobInfo? _job;
    private string? _revisionJobId;
    private string? _baseJobId;
    private string? _revisionChapter;
    private string? _lectureId;

    public ObservableCollection<StudioOption> Courses { get; } = [];
    public ObservableCollection<StudioOption> Lectures { get; } = [];
    public ObservableCollection<StudioOption> Models { get; } = [];
    public ObservableCollection<StudioMaterialRow> Sources { get; } = [];
    public ObservableCollection<StudioRun> Runs { get; } = [];
    public ObservableCollection<StudioOption> Sections { get; } = [];
    public ObservableCollection<StudioFieldRow> Fields { get; } = [];
    public ObservableCollection<StudioCitation> Citations { get; } = [];
    public ObservableCollection<string> WindowRows { get; } = [];
    public ObservableCollection<StudioRun> History { get; } = [];

    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial bool SameCourse { get; set; }
    [ObservableProperty] public partial bool Detailed { get; set; } = true;
    [ObservableProperty] public partial bool Examples { get; set; } = true;
    [ObservableProperty] public partial bool Diagrams { get; set; } = true;
    [ObservableProperty] public partial bool Tables { get; set; } = true;
    [ObservableProperty] public partial string Status { get; set; } = "Alege o lecție și materialele pentru suport.";
    [ObservableProperty] public partial string Warning { get; set; } = "";
    [ObservableProperty] public partial string Error { get; set; } = "";
    [ObservableProperty] public partial string JobStage { get; set; } = "Nicio generare selectată";
    [ObservableProperty] public partial string Coverage { get; set; } = "";
    [ObservableProperty] public partial string ModelStatus { get; set; } = "Qwen2.5-3B · LLM local";
    [ObservableProperty] public partial string RecordingStatus { get; set; } = "";
    [ObservableProperty] public partial string SelectionStatus { get; set; } = "";
    [ObservableProperty] public partial string DocumentStatus { get; set; } = "";
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial bool Busy { get; set; }
    [ObservableProperty] public partial bool CanPause { get; set; }
    [ObservableProperty] public partial bool CanResume { get; set; }
    [ObservableProperty] public partial bool CanCancel { get; set; }
    [ObservableProperty] public partial bool CanRetry { get; set; }
    [ObservableProperty] public partial bool HasDocument { get; set; }
    [ObservableProperty] public partial bool CanExport { get; set; }
    [ObservableProperty] public partial bool CanPreviewPdf { get; set; }
    [ObservableProperty] public partial bool CanApproveAcademic { get; set; }
    [ObservableProperty] public partial string AcademicStatus { get; set; } = "";
    public ObservableCollection<string> AcademicFindings { get; } = [];
    [ObservableProperty] public partial bool CanApplyRevision { get; set; }

    public string? LectureId => _lectureId;
    public StudioOption? ModelSelection { get; set; }
    public StudioOption? CurrentSection { get; private set; }
    public bool HasUnsaved => _allFields.Any(item => item.Value != item.Field.Value);
    public IReadOnlyList<StudyGuideDiagram> PreviewDiagrams => _document?.Document.Diagrams.ToArray() ?? [];
    public string SuggestedName => pdf.SuggestFileName(_document?.Document.Title ?? Title, PdfTemplates.StudyGuideV2);

    public async Task InitializeAsync(string? lectureId, CancellationToken ct)
    {
        Replace(Courses, new[] { new StudioOption("", "Toate materiile") }.Concat(
            (await library.GetCoursesAsync(ct: ct)).Select(course => new StudioOption(course.Id, course.Title))));
        if (lectureId is not null && await library.GetLectureDetailAsync(lectureId, ct) is { } detail)
        {
            await LoadLecturesAsync(detail.Lecture.CourseId, ct);
            await SelectLectureAsync(lectureId, ct);
        }
        else
            await LoadLecturesAsync(null, ct);
    }

    public async Task LoadLecturesAsync(string? course, CancellationToken ct)
    {
        Replace(Lectures, (await library.GetLecturesAsync(new(CourseId: string.IsNullOrEmpty(course) ? null : course), ct))
            .Select(lecture => new StudioOption(lecture.Id, lecture.Title)));
    }

    public async Task SelectLectureAsync(string lectureId, CancellationToken ct)
    {
        if (lectureId == _lectureId)
            return;
        if (HasUnsaved)
            throw new InvalidOperationException("Salvează editările înainte să schimbi lecția.");
        var detail = await library.GetLectureDetailAsync(lectureId, ct) ??
            throw new InvalidOperationException("Lecția nu mai este disponibilă.");
        _lectureId = lectureId;
        Title = detail.Lecture.Title;
        RecordingStatus = detail.Lecture.HasLocalAudio
            ? "Înregistrare locală disponibilă. Selectează transcrierea pentru conținutul ei."
            : "Nicio înregistrare locală. Poți folosi materialele text disponibile.";
        _baseJobId = null;
        _revisionJobId = null;
        SetDocument(null);
        WindowRows.Clear();
        ShowState(null, []);
        await ReloadSourcesAsync(ct, retain: false);
        await LoadHistoryAsync(ct);
        await LoadEngineAsync(ct);
    }

    public async Task ReloadSourcesAsync(CancellationToken ct, bool retain = true)
    {
        if (_lectureId is null)
            return;
        var selected = Sources.Where(item => item.Selected).Select(item => item.Material.Id).ToHashSet();
        var rows = await catalog.ListAsync(_lectureId, SameCourse, ct);
        Replace(Sources, rows.Select(material =>
        {
            var row = new StudioMaterialRow(material, retain ? selected.Contains(material.Id) : material.DefaultSelected);
            row.PropertyChanged += (_, _) => UpdateSelection();
            return row;
        }));
        UpdateSelection();
    }

    public async Task LoadEngineAsync(CancellationToken ct)
    {
        try
        {
            var models = await engine.GetModelsAsync(ct);
            var baseline = models.FirstOrDefault(model => model.Id == StudyGuideJobRequest.DefaultModel);
            ModelStatus = baseline is null ? "Qwen2.5-3B · stare necunoscută"
                : $"{baseline.DisplayName} · LLM · {baseline.Quantization} · {(baseline.Installed ? "instalat" : "neinstalat")}";
            Replace(Models, models.Where(model => model.Role == AiModelRoles.Llm && model.Installed &&
                    !model.Id.StartsWith("local-", StringComparison.OrdinalIgnoreCase))
                .Select(model => new StudioOption(model.Id, $"{model.DisplayName} · {model.Quantization}")));
            ModelSelection = Models.FirstOrDefault(model => model.Id == StudyGuideJobRequest.DefaultModel);
            await LoadRunsAsync(ct);
        }
        catch (Exception ex) when (ex is LocalAiException or IOException or HttpRequestException or InvalidOperationException)
        {
            Warning = "Motorul AI local nu poate fi contactat. Verifică AI local, apoi reîncarcă.";
        }
    }

    public Task StartAsync(CancellationToken ct) => RunAsync(async () =>
    {
        if (_lectureId is null || !Sources.Any(source => source.Selected))
            throw new InvalidOperationException("Alege o lecție și cel puțin un material.");
        if (_job is { State: AiJobStates.Queued or AiJobStates.Running or AiJobStates.Paused })
            throw new InvalidOperationException("Există deja o generare urmărită. Încheie-o înainte să pornești alta.");
        if (HasUnsaved)
            throw new InvalidOperationException("Salvează mai întâi editările.");
        JobStage = "Pregătește snapshot-ul local";
        Progress = 0;
        var selected = StudyGuideSourceCatalog.Select(_lectureId, SameCourse,
            Sources.Where(source => source.Selected).Select(source => source.Material));
        var started = await workflow.StartAsync(new(Title.Trim(), selected, [],
            new(Examples, Diagrams, Tables, Detailed ? null : false), ModelSelection?.Id), ct: ct);
        _baseJobId = started.Job.JobId;
        _revisionJobId = null;
        CanApplyRevision = false;
        SetDocument(null);
        Warning = string.Join(" · ", started.Notices.Select(notice => notice.Code));
        await PollCoreAsync(ct);
        await LoadRunsAsync(ct);
    }, ct);

    public Task OpenAsync(string jobId, CancellationToken ct) => RunAsync(async () =>
    {
        if (HasUnsaved)
            throw new InvalidOperationException("Salvează mai întâi editările.");
        var target = await engine.GetJobAsync(jobId, ct);
        if (target is null || target.LectureId != _lectureId || target.Kind != AiJobKinds.StudyGuide)
            throw new InvalidOperationException("Jobul nu aparține lecției selectate.");
        _baseJobId = jobId;
        _revisionJobId = null;
        CanApplyRevision = false;
        SetDocument(null);
        if (target.State == AiJobStates.Completed && await workflow.ReadAsync(jobId, ct) is { } preview &&
            preview.Result.ParentJobId is { } parent && preview.Result.RevisedChapterId is { } chapter)
        {
            _baseJobId = parent;
            _revisionJobId = jobId;
            _revisionChapter = chapter;
            SetDocument(await drafts.OpenAsync(parent, ct));
        }
        await PollCoreAsync(ct);
    }, ct);

    public async Task PollAsync(CancellationToken ct)
    {
        if ((_revisionJobId ?? _baseJobId) is null || !await _gate.WaitAsync(0, ct))
            return;
        try { await PollCoreAsync(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Error = ex.Message; }
        finally { _gate.Release(); }
    }

    private async Task PollCoreAsync(CancellationToken ct)
    {
        if ((_revisionJobId ?? _baseJobId) is not { } id)
            return;
        var job = await engine.GetJobAsync(id, ct);
        if (job is null)
            return;
        var measured = await engine.GetStudyGuideProgressAsync(id, ct);
        ShowState(job, measured.Windows);
        UpdateRun(job);
        if (job.State == AiJobStates.Completed && job.Stage == "ready_for_preview")
        {
            if (_revisionJobId == id)
                CanApplyRevision = true;
            else if (_document?.JobId != id)
                SetDocument(await drafts.OpenAsync(id, ct));
        }
    }

    private void ShowState(AiJobInfo? job, System.Collections.Immutable.ImmutableArray<StudyGuideWindowOutcome> windows)
    {
        _job = job;
        var state = job is null ? null : new StudioJobState(job, windows);
        JobStage = state?.Stage ?? "Nicio generare selectată";
        Progress = state?.Percent ?? 0;
        Coverage = state?.Coverage ?? "";
        var rows = windows.Select(window => $"{window.WindowId} · {window.Status switch
        {
            StudyGuideWindowStatus.Processed => "procesată", StudyGuideWindowStatus.Failed => "eșuată",
            StudyGuideWindowStatus.Skipped => "omisă", _ => "în așteptare"
        }}{(string.IsNullOrWhiteSpace(window.Reason) ? "" : $" · {window.Reason}")}").ToArray();
        if (!WindowRows.SequenceEqual(rows))
            Replace(WindowRows, rows);
        CanPause = job?.CanPause == true;
        CanResume = job?.CanResume == true;
        CanCancel = job?.CanCancel == true && job.Stage != "cancel_requested";
        CanRetry = job?.CanRetry == true;
        if (job?.Error is { Length: > 0 } error)
            Error = error;
    }

    public Task JobActionAsync(string action, CancellationToken ct) => RunAsync(async () =>
    {
        if (_job is not { } job)
            return;
        _ = action switch
        {
            "pause" when CanPause => await engine.PauseJobAsync(job.Id, ct),
            "resume" when CanResume => await engine.ResumeJobAsync(job.Id, ct),
            "cancel" when CanCancel => await engine.CancelJobAsync(job.Id, ct),
            "retry" when CanRetry => await engine.RetryJobAsync(job.Id, ct),
            _ => job
        };
        await PollCoreAsync(ct);
    }, ct);

    public Task RegenerateAsync(CancellationToken ct) => RunAsync(async () =>
    {
        if (_document is null || CurrentSection?.Id is not { } id || !id.StartsWith("chapter-", StringComparison.Ordinal))
            throw new InvalidOperationException("Alege un capitol pentru regenerare.");
        if (_revisionJobId is not null && _job?.State is AiJobStates.Queued or AiJobStates.Running or AiJobStates.Paused)
            throw new InvalidOperationException("Există o revizuire în desfășurare.");
        await SaveCoreAsync(ct);
        var revision = await workflow.RegenerateChapterAsync(_document.JobId, id, ct);
        _revisionChapter = id;
        _revisionJobId = revision.JobId;
        CanApplyRevision = false;
        Status = "Propunerea va fi disponibilă separat. Versiunea editată rămâne salvată.";
        await PollCoreAsync(ct);
    }, ct);

    public async Task<string?> ReadRevisionTextAsync(CancellationToken ct)
    {
        if (!CanApplyRevision || _revisionJobId is not { } revisionId || _revisionChapter is not { } chapterId)
            return null;
        var proposal = await drafts.OpenAsync(revisionId, ct);
        var index = proposal.Document.Chapters.Select((chapter, i) => (chapter, i))
            .Single(item => item.chapter.Id == chapterId).i;
        return string.Join(Environment.NewLine + Environment.NewLine, drafts.Fields(proposal)
            .Where(item => item.Key.StartsWith($"chapters/{index}/", StringComparison.Ordinal))
            .Select(item => item.Value));
    }

    public Task ApplyRevisionAsync(CancellationToken ct) => RunAsync(async () =>
    {
        if (!CanApplyRevision || _document is null || _revisionJobId is null || _revisionChapter is null)
            return;
        await SaveCoreAsync(ct);
        SetDocument(await drafts.ApplyChapterAsync(_document, _revisionJobId, _revisionChapter, ct));
        _revisionJobId = null;
        CanApplyRevision = false;
        Status = "Capitolul propus a fost aplicat. Celelalte capitole au fost păstrate.";
        await PollCoreAsync(ct);
    }, ct);

    public Task SaveAsync(CancellationToken ct) => RunAsync(() => SaveCoreAsync(ct), ct);

    public async Task<StudioShareOptions?> GetShareOptionsAsync(CancellationToken ct)
    {
        StudioShareOptions? options = null;
        await RunAsync(async () =>
        {
            if (_document is not { } document || _lectureId is not { } lecture ||
                await library.GetLectureDetailAsync(lecture, ct) is not { Lecture.CourseId: { } course })
                throw new InvalidOperationException("Documentul trebuie să aparțină unei lecții dintr-un curs sincronizat.");
            options = await documentSync.GetShareOptionsAsync(document, course, sync, ct);
        }, ct);
        return options;
    }

    public Task ShareAsync(string recipient, CancellationToken ct) => RunAsync(async () =>
    {
        await SaveCoreAsync(ct);
        if (_document is not { } document || _lectureId is not { } lecture ||
            await library.GetLectureDetailAsync(lecture, ct) is not { Lecture.CourseId: { } course })
            throw new InvalidOperationException("Documentul trebuie să aparțină unei lecții dintr-un curs sincronizat.");
        await documentSync.ShareAsync(document, recipient, course, sync, ct);
        Status = "Versiunile disponibile sunt pregătite pentru sincronizare.";
    }, ct);

    public Task ImportAndroidEditsAsync(CancellationToken ct) => RunAsync(async () =>
    {
        if (HasUnsaved || _document is null)
            throw new InvalidOperationException("Salvează documentul înainte de a importa editările.");
        SetDocument(await documentSync.ImportAndroidEditsAsync(_document, ct));
        Status = "Editările Android au fost preluate pentru verificare.";
    }, ct);

    private async Task SaveCoreAsync(CancellationToken ct)
    {
        if (_document is null || !HasUnsaved)
            return;
        SetDocument(await drafts.SaveAsync(_document, _allFields.Where(field => field.Value != field.Field.Value)
            .Select(field => new StudioEdit(field.Field.Key, field.Value)), ct));
        await documentSync.StageAsync(_document!, null, ct);
        Status = "Versiunea editată a fost salvată local.";
    }

    public Task ApproveAcademicAsync(CancellationToken ct) => RunAsync(async () =>
    {
        if (HasUnsaved)
            throw new InvalidOperationException("Salvează editările și verifică lista actualizată înainte de confirmare.");
        if (_document is { } current)
        {
            SetDocument(await drafts.ApproveAcademicReviewAsync(current, ct));
            await documentSync.StageAsync(_document!, null, ct);
        }
    }, ct);

    public async Task<PdfExportResult?> ExportAsync(string path, bool preview, CancellationToken ct)
    {
        PdfExportResult? result = null;
        await RunAsync(async () =>
        {
            await SaveCoreAsync(ct);
            if (_document is not { CanPreview: true } document)
                throw new InvalidOperationException("PDF-ul cere citări și acoperire complete.");
            if (!preview && !document.CanPrint)
                throw new InvalidOperationException("Confirmă revizia academică a versiunii salvate înainte de export.");
            result = await pdf.ExportEditedStudyGuideAsync(document, new(ConfirmOverwrite: !preview), path, preview, ct);
            Warning = string.Join(Environment.NewLine, result.Warnings);
            Status = preview ? $"Previzualizare · {result.PageCount} pagini" : $"PDF salvat · {result.PageCount} pagini";
            if (!preview)
            {
                await documentSync.StageAsync(document, result, ct);
                await LoadHistoryAsync(ct);
            }
        }, ct);
        return result;
    }

    public void ShowSection(StudioOption? section)
    {
        CurrentSection = section;
        var id = section?.Id;
        var prefix = id == "title" ? "title" : id ?? "";
        if (_document is { } doc && id?.StartsWith("chapter-", StringComparison.Ordinal) == true)
            prefix = $"chapters/{Array.FindIndex(doc.Document.Chapters.ToArray(), chapter => chapter.Id == id)}/";
        Replace(Fields, _allFields.Where(field => field.Field.Key.StartsWith(prefix, StringComparison.Ordinal)));
    }

    private void SetDocument(StudioDocument? document)
    {
        var section = CurrentSection?.Id;
        _document = document;
        HasDocument = document is not null;
        CanExport = document?.CanPrint == true;
        CanPreviewPdf = document?.CanPreview == true;
        CanApproveAcademic = document is { CanPreview: true, IsAcademicallyApproved: false } && document.AcademicReview.CanApprove;
        AcademicStatus = document is null ? "" : document.IsAcademicallyApproved
            ? "Revizie academică confirmată pentru această versiune."
            : "De verificat · Exportul final cere revizie academică.";
        Replace(AcademicFindings, document?.AcademicReview.Findings.Select(finding =>
            $"{(finding.BlocksApproval ? "Blocant" : "De verificat")} · {finding.Path} · {finding.Reason}") ?? []);
        _allFields = document is null ? [] : drafts.Fields(document).Select(field => new StudioFieldRow(field)).ToArray();
        DocumentStatus = document is null ? "" : $"Versiunea {document.Version + 1} · " +
            $"{document.Document.Chapters.Length} capitole · {document.Document.References.Length} referințe";
        var extras = _allFields.Where(field => field.Field.Key != "title" && !field.Field.Key.StartsWith("chapters/", StringComparison.Ordinal))
            .GroupBy(field => field.Field.Key.Split('/')[0]).Select(group => new StudioOption(group.Key + "/", group.First().Field.Section));
        Replace(Sections, document is null ? [] : new[] { new StudioOption("title", "Document") }
            .Concat(document.Document.Chapters.Select(chapter => new StudioOption(chapter.Id, $"{chapter.Order}. {chapter.Title}"))).Concat(extras));
        ShowSection(Sections.FirstOrDefault(candidate => candidate.Id == section) ?? Sections.FirstOrDefault());
        Replace(Citations, document?.Document.References.Select((reference, index) =>
            new StudioCitation(reference, $"[{index + 1}] {reference.DisplayName}", Location(reference.Locator))) ?? []);
        Warning = document is null ? "" : string.Join(Environment.NewLine, document.GenerationWarnings.Concat(document.Warnings)
            .Concat(document.CanPreview ? [] : ["Export blocat. Documentul trebuie să citeze toate fragmentele atribuite cursului."]));
    }

    private async Task LoadRunsAsync(CancellationToken ct)
    {
        var jobs = await engine.GetJobsAsync(500, ct);
        Replace(Runs, jobs.Where(job => job.Kind == AiJobKinds.StudyGuide && job.LectureId == _lectureId)
            .Select(RunRow));
    }

    private void UpdateRun(AiJobInfo job)
    {
        var entry = RunRow(job);
        var previous = Runs.FirstOrDefault(run => run.Id == job.Id);
        if (previous is null)
            Runs.Insert(0, entry);
        else if (previous != entry)
            Runs[Runs.IndexOf(previous)] = entry;
    }

    private static StudioRun RunRow(AiJobInfo job) =>
        new(job.Id, $"{DateTimeOffset.FromUnixTimeMilliseconds(job.CreatedAt).LocalDateTime:g} · {new StudioJobState(job, []).Stage}");

    private async Task LoadHistoryAsync(CancellationToken ct)
    {
        if (_lectureId is { } lecture)
            Replace(History, (await pdf.GetHistoryAsync(lecture, ct)).Where(item => item.Template == PdfTemplates.StudyGuideV2)
                .Select(item => new StudioRun(item.FilePath, $"{item.FileName} · {item.PageCount} pagini · SHA-256 {item.Sha256}")));
    }

    private void UpdateSelection() =>
        SelectionStatus = $"{Sources.Count(item => item.Selected)} materiale selectate din {Sources.Count}";

    private async Task RunAsync(Func<Task> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            Busy = true;
            Error = "";
            await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Error = ex.Message; }
        finally { Busy = false; _gate.Release(); }
    }

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        collection.Clear();
        foreach (var item in items)
            collection.Add(item);
    }

    private static string Timestamp(long milliseconds) => milliseconds < 1000
        ? "0:00" : AppFormats.Duration(milliseconds);

    private static string Location(StudyGuideSourceLocator locator) => locator switch
    {
        StudyGuideTranscriptLocator transcript => $"Transcriere · {Timestamp(transcript.StartMs)} – {Timestamp(transcript.EndMs)}",
        StudyGuidePageLocator page => $"PDF · pagina {page.Page}",
        StudyGuideSlideLocator slide => $"Prezentare · diapozitivul {slide.Slide}",
        StudyGuideAttachmentLocator attachment => $"Atașament · {attachment.SectionId}",
        StudyGuideNoteLocator note => note.TimestampMs is { } t ? $"Notiță · {Timestamp(t)}" : "Notiță",
        StudyGuideBookmarkLocator bookmark => $"Marcaj · {Timestamp(bookmark.TimestampMs)}",
        _ => ""
    };
}
