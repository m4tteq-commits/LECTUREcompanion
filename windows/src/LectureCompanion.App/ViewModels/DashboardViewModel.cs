using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public partial class DashboardViewModel(
    ILibraryService library,
    ISyncService sync,
    ISettingsService settings) : ObservableObject
{
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private int _activeCourses;
    [ObservableProperty] private int _lectureCount;
    [ObservableProperty] private int _noteCount;
    [ObservableProperty] private int _pendingDownloads;
    [ObservableProperty] private int _pendingUploads;
    [ObservableProperty] private int _conflicts;
    [ObservableProperty] private int _newRecordings;
    [ObservableProperty] private int _duplicateGroups;
    [ObservableProperty] private string _storageText = "—";
    [ObservableProperty] private string _freeSpaceText = "—";
    [ObservableProperty] private string _syncStatusText = "Niciodată";
    [ObservableProperty] private string _lastSyncText = "Nu s-a sincronizat încă";
    [ObservableProperty] private string _syncDetails = "Dispozitiv neasociat";
    [ObservableProperty] private bool _isPaired;
    [ObservableProperty] private bool _hasConflicts;
    [ObservableProperty] private bool _serverOffline;
    [ObservableProperty] private string _serverUrl = string.Empty;
    [ObservableProperty] private string _mediaRoot = string.Empty;
    [ObservableProperty] private bool _hasRecentLectures;
    [ObservableProperty] private bool _hasCourses;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public ObservableCollection<LectureCard> RecentLectures { get; } = new();
    public ObservableCollection<CourseRow> Courses { get; } = new();

    public string AiStatusText => "Motorul AI local este disponibil; starea modelelor și a joburilor este în pagina „AI local”.";
    public string PrivacyText => "Procesare locală. Nicio înregistrare nu părăsește rețeaua ta.";

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var dashboard = await library.GetDashboardAsync(ct);
            var overview = await sync.GetOverviewAsync(ct);
            ActiveCourses = dashboard.ActiveCourses;
            LectureCount = dashboard.Lectures;
            NoteCount = dashboard.Notes;
            PendingDownloads = dashboard.PendingDownloads;
            PendingUploads = dashboard.PendingUploads;
            Conflicts = dashboard.Conflicts;
            NewRecordings = dashboard.NewRecordingsLast7Days;
            DuplicateGroups = dashboard.DuplicateGroups;
            StorageText = dashboard.Storage.UsedBytes > 0
                ? AppFormats.Bytes(dashboard.Storage.UsedBytes)
                : "0 B";
            FreeSpaceText = AppFormats.Bytes(dashboard.Storage.FreeBytes);
            MediaRoot = dashboard.Storage.MediaRoot;
            SyncStatusText = AppFormats.SyncStatus(overview.LastStatus);
            LastSyncText = overview.LastSyncAt is { } last
                ? $"Ultima sincronizare: {AppFormats.Date(last)}"
                : "Nu s-a sincronizat încă";
            IsPaired = overview.Paired;
            HasConflicts = overview.Conflicts > 0;
            ServerOffline = overview.LastStatus is "offline" or "error";
            SyncDetails = overview.Paired
                ? $"{overview.DeviceName ?? "Windows"} · {overview.PendingOps} operații în coadă · {overview.PendingDownloads} audio în așteptare"
                : "Dispozitiv neasociat. Deschide Sincronizare pentru asociere.";
            ServerUrl = sync.BaseUrlForDisplay(await settings.LoadAsync(ct)) ?? "Neconfigurat";

            RecentLectures.Clear();
            foreach (var lecture in dashboard.RecentLectures)
            {
                RecentLectures.Add(LectureCard.From(lecture));
            }

            HasRecentLectures = RecentLectures.Count > 0;
            Courses.Clear();
            foreach (var course in dashboard.ActiveCoursesList)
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

            HasCourses = Courses.Count > 0;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Nu am putut încărca panoul: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
