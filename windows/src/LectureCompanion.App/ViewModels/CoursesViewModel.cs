using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public partial class CoursesViewModel(ILibraryService library) : ObservableObject
{
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _includeArchived;
    [ObservableProperty] private CourseRow? _selectedCourse;
    [ObservableProperty] private SemesterRow? _selectedSemester;
    [ObservableProperty] private string _editorTitle = string.Empty;
    [ObservableProperty] private string _editorCode = string.Empty;
    [ObservableProperty] private string _editorProfessor = string.Empty;
    [ObservableProperty] private string _editorSemester = string.Empty;
    [ObservableProperty] private string _editorTags = string.Empty;
    [ObservableProperty] private string _editorMessage = "Selectează o materie din listă sau creează una nouă.";
    [ObservableProperty] private bool _isNewCourse;
    [ObservableProperty] private string _semesterName = string.Empty;
    [ObservableProperty] private DateTimeOffset? _semesterStart;
    [ObservableProperty] private DateTimeOffset? _semesterEnd;

    partial void OnIsNewCourseChanged(bool value) => OnPropertyChanged(nameof(EditorHeading));

    public string EditorHeading => IsNewCourse
        ? "Materie nouă"
        : SelectedCourse is not null
            ? "Editează materia"
            : "Adaugă o materie";

    public bool HasCourses => Courses.Count > 0;
    public bool HasSemesters => Semesters.Count > 0;
    public bool HasSelectedCourse => SelectedCourse is not null;
    public bool HasSelectedSemester => SelectedSemester is not null;

    private string? _editingCourseId;

    public ObservableCollection<CourseRow> Courses { get; } = new();
    public ObservableCollection<SemesterRow> Semesters { get; } = new();

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsLoading = true;
        ErrorMessage = null;
        var selectedSemesterId = SelectedSemester?.Id;
        try
        {
            var semesters = await library.GetSemestersAsync(includeArchived: true, ct);
            var courses = await library.GetCoursesAsync(IncludeArchived, ct);
            Semesters.Clear();
            foreach (var semester in semesters)
            {
                Semesters.Add(new SemesterRow(
                    semester.Id,
                    semester.Name,
                    semester.StartsOn,
                    semester.EndsOn,
                    semester.Archived,
                    semester.CourseCount));
            }

            Courses.Clear();
            foreach (var course in courses)
            {
                Courses.Add(new CourseRow(
                    course.Id,
                    course.Title,
                    course.Code,
                    course.Professor,
                    course.Semester,
                    course.Tags,
                    course.Archived,
                    course.LectureCount,
                    course.NoteCount));
            }

            if (SelectedCourse is not null)
            {
                SelectedCourse = Courses.FirstOrDefault(c => c.Id == SelectedCourse.Id);
            }

            if (selectedSemesterId is not null)
            {
                SelectedSemester = Semesters.FirstOrDefault(s => s.Id == selectedSemesterId);
            }

            OnPropertyChanged(nameof(HasCourses));
            OnPropertyChanged(nameof(HasSemesters));
            OnPropertyChanged(nameof(HasSelectedCourse));
            OnPropertyChanged(nameof(HasSelectedSemester));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Nu am putut încărca materiile: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSelectedCourseChanged(CourseRow? value)
    {
        OnPropertyChanged(nameof(HasSelectedCourse));
        OnPropertyChanged(nameof(EditorHeading));
        if (value is null)
        {
            return;
        }

        _editingCourseId = value.Id;
        IsNewCourse = false;
        EditorTitle = value.Title;
        EditorCode = value.Code ?? string.Empty;
        EditorProfessor = value.Professor ?? string.Empty;
        EditorSemester = value.Semester ?? string.Empty;
        EditorTags = value.Tags;
        EditorMessage = string.Empty;
    }

    partial void OnSelectedSemesterChanged(SemesterRow? value)
    {
        OnPropertyChanged(nameof(HasSelectedSemester));
        if (value is null)
        {
            return;
        }

        SemesterName = value.Name;
        SemesterStart = value.StartsOn is { } start
            ? DateTimeOffset.FromUnixTimeMilliseconds(start).ToLocalTime()
            : null;
        SemesterEnd = value.EndsOn is { } end
            ? DateTimeOffset.FromUnixTimeMilliseconds(end).ToLocalTime()
            : null;
        if (IsNewCourse)
        {
            EditorSemester = value.Name;
        }
    }

    public void NewCourse()
    {
        _editingCourseId = null;
        IsNewCourse = true;
        EditorTitle = string.Empty;
        EditorCode = string.Empty;
        EditorProfessor = string.Empty;
        EditorSemester = SelectedSemester?.Name ?? string.Empty;
        EditorTags = string.Empty;
        EditorMessage = "Materie nouă — completează titlul.";
        SelectedCourse = null;
    }

    public async Task<bool> SaveCourseAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(EditorTitle))
        {
            EditorMessage = "Titlul materiei este obligatoriu.";
            return false;
        }

        try
        {
            if (_editingCourseId is null)
            {
                _editingCourseId = await library.CreateCourseAsync(
                    EditorTitle,
                    EditorCode,
                    EditorProfessor,
                    EditorSemester,
                    EditorTags,
                    null,
                    ct);
            }
            else
            {
                await library.UpdateCourseAsync(
                    _editingCourseId,
                    EditorTitle,
                    EditorCode,
                    EditorProfessor,
                    EditorSemester,
                    EditorTags,
                    null,
                    ct);
            }

            var editedId = _editingCourseId;
            await LoadAsync(ct);
            SelectedCourse = Courses.FirstOrDefault(c => c.Id == editedId);
            EditorMessage = "Materia a fost salvată local.";
            return true;
        }
        catch (Exception ex)
        {
            EditorMessage = ex.Message;
            return false;
        }
    }

    public async Task DeleteCourseAsync(CancellationToken ct = default)
    {
        if (_editingCourseId is null)
        {
            return;
        }

        await library.DeleteCourseAsync(_editingCourseId, ct);
        _editingCourseId = null;
        IsNewCourse = true;
        EditorTitle = string.Empty;
        EditorCode = string.Empty;
        EditorProfessor = string.Empty;
        EditorSemester = string.Empty;
        EditorTags = string.Empty;
        EditorMessage = "Materia a fost ștearsă.";
        await LoadAsync(ct);
    }

    public async Task SetArchivedAsync(bool archived, CancellationToken ct = default)
    {
        if (_editingCourseId is null)
        {
            return;
        }

        await library.SetCourseArchivedAsync(_editingCourseId, archived, ct);
        await LoadAsync(ct);
        SelectedCourse = Courses.FirstOrDefault(c => c.Id == _editingCourseId);
        EditorMessage = archived ? "Materia a fost arhivată." : "Materia a fost restaurată.";
    }

    public void NewSemester()
    {
        SelectedSemester = null;
        SemesterName = string.Empty;
        SemesterStart = null;
        SemesterEnd = null;
    }

    public async Task<bool> SaveSemesterAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(SemesterName))
        {
            EditorMessage = "Numele semestrului este obligatoriu.";
            return false;
        }

        try
        {
            if (SelectedSemester is null)
            {
                await library.CreateSemesterAsync(
                    SemesterName,
                    SemesterStart?.ToUnixTimeMilliseconds(),
                    SemesterEnd?.ToUnixTimeMilliseconds(),
                    ct);
            }
            else
            {
                await library.UpdateSemesterAsync(
                    SelectedSemester.Id,
                    SemesterName,
                    SemesterStart?.ToUnixTimeMilliseconds(),
                    SemesterEnd?.ToUnixTimeMilliseconds(),
                    ct);
            }

            await LoadAsync(ct);
            SelectedSemester = Semesters.FirstOrDefault(s => s.Name == SemesterName.Trim());
            EditorMessage = "Semestrul a fost salvat.";
            return true;
        }
        catch (Exception ex)
        {
            EditorMessage = ex.Message;
            return false;
        }
    }

    public async Task DeleteSemesterAsync(CancellationToken ct = default)
    {
        if (SelectedSemester is null)
        {
            return;
        }

        await library.DeleteSemesterAsync(SelectedSemester.Id, ct);
        NewSemester();
        await LoadAsync(ct);
        EditorMessage = "Semestrul a fost șters (materiile rămân).";
    }

    public async Task SetSemesterArchivedAsync(bool archived, CancellationToken ct = default)
    {
        if (SelectedSemester is null)
        {
            return;
        }

        await library.SetSemesterArchivedAsync(SelectedSemester.Id, archived, ct);
        await LoadAsync(ct);
        SelectedSemester = Semesters.FirstOrDefault(s => s.Id == SelectedSemester?.Id);
        EditorMessage = archived ? "Semestrul a fost arhivat." : "Semestrul a fost restaurat.";
    }

    private static string PeriodText(long? start, long? end)
    {
        if (start is null && end is null)
        {
            return "Fără perioadă";
        }

        return $"{AppFormats.DateShort(start ?? 0)} – {AppFormats.DateShort(end ?? 0)}";
    }
}
