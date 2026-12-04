using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public partial class LibraryViewModel(
    ILibraryService library,
    IImportService import) : ObservableObject
{
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private CourseOption? _selectedCourse;
    [ObservableProperty] private int _sortIndex;
    [ObservableProperty] private bool _includeArchived;
    [ObservableProperty] private bool _onlyPendingAudio;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _resultSummary = string.Empty;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public ObservableCollection<LectureCard> Lectures { get; } = new();
    public ObservableCollection<CourseOption> Courses { get; } = new();

    public string? SelectedCourseId => SelectedCourse?.Id;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var courses = await library.GetCoursesAsync(includeArchived: true, ct);
            var previousCourseId = SelectedCourse?.Id;
            var desired = new List<CourseOption> { new(null, "Toate materiile") };
            desired.AddRange(courses.Select(course => new CourseOption(course.Id, course.Title)));
            var sameCourses = Courses.Count == desired.Count &&
                              Courses.Zip(desired).All(pair =>
                                  pair.First.Id == pair.Second.Id &&
                                  pair.First.Title == pair.Second.Title);
            if (!sameCourses)
            {
                Courses.Clear();
                foreach (var option in desired)
                {
                    Courses.Add(option);
                }
            }

            var match = Courses.FirstOrDefault(c => c.Id == previousCourseId);
            if (match is not null && !ReferenceEquals(match, SelectedCourse))
            {
                SelectedCourse = match;
            }
            else if (SelectedCourse is null || !Courses.Contains(SelectedCourse))
            {
                SelectedCourse = Courses.Count > 0 ? Courses[0] : null;
            }

            var query = new LectureQuery(
                CourseId: SelectedCourseId,
                IncludeArchived: IncludeArchived,
                OnlyPendingAudio: OnlyPendingAudio,
                Sort: SortIndex switch
                {
                    1 => "oldest",
                    2 => "title",
                    3 => "duration",
                    _ => "recent",
                });
            var items = await library.GetLecturesAsync(query, ct);

            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                var hits = await library.SearchAsync(SearchText, IncludeArchived, ct);
                var lectureIds = hits
                    .Where(h => h.LectureId is not null)
                    .Select(h => h.LectureId!)
                    .ToHashSet(StringComparer.Ordinal);
                var courseIds = hits
                    .Where(h => h.EntityType == "Materie")
                    .Select(h => h.EntityId)
                    .ToHashSet(StringComparer.Ordinal);
                items = items
                    .Where(item => lectureIds.Contains(item.Id) ||
                                   (item.CourseId is not null && courseIds.Contains(item.CourseId)))
                    .ToArray();
            }

            Lectures.Clear();
            foreach (var item in items)
            {
                Lectures.Add(LectureCard.From(item));
            }

            IsEmpty = Lectures.Count == 0;
            ResultSummary = Lectures.Count == 1
                ? "1 lecție"
                : $"{Lectures.Count} lecții";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Nu am putut încărca biblioteca: {ex.Message}";
            IsEmpty = true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task<AudioImportResult> ImportAudioAsync(
        string sourcePath,
        string? title,
        bool allowDuplicate = false,
        string? courseId = null,
        CancellationToken ct = default)
    {
        var result = await import.ImportAudioAsync(
            sourcePath,
            courseId ?? SelectedCourseId,
            title,
            null,
            allowDuplicate,
            ct);
        await LoadAsync(ct);
        return result;
    }

    public async Task<string> CreateLectureAsync(
        string? courseId,
        string title,
        long recordedAt,
        CancellationToken ct = default)
    {
        var id = await library.CreateLectureAsync(courseId, title, recordedAt, null, ct);
        await LoadAsync(ct);
        return id;
    }

    public async Task SetArchivedAsync(string id, bool archived, CancellationToken ct = default)
    {
        await library.SetLectureArchivedAsync(id, archived, ct);
        await LoadAsync(ct);
    }

    public async Task DeleteAsync(string id, CancellationToken ct = default)
    {
        await library.DeleteLectureAsync(id, ct);
        await LoadAsync(ct);
    }
}
