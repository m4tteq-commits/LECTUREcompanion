using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public sealed record AiProfileOption(string Key, string Label, string Description);

public sealed class AiModelRow(AiModelInfo model)
{
    public AiModelInfo Model { get; } = model;
    public string Id => Model.Id;
    public string DisplayName => Model.DisplayName;
    public string Description => Model.Description;
    public string RoleText => Model.Role == AiModelRoles.Asr ? "ASR" : "LLM";
    public string SizeText => AppFormats.Bytes(Model.TotalSizeBytes);
    public string SizeLabel => $"Dimensiune: {SizeText}";
    public string License => Model.License;
    public string LicenseLabel => $"Licență: {License}";
    public string Language => Model.Language;
    public string LanguageLabel => $"Limbă: {Language}";
    public string Source => Model.Repository;
    public string SourceLabel => $"Sursă: {Source}";
    public string StatusText => Model.Status switch
    {
        "installed" => "Instalat",
        "downloading" => $"Se descarcă {Math.Round((Model.DownloadProgress ?? 0) * 100)}%",
        "queued" => "În coadă",
        "partial" => "Descărcare parțială",
        _ => "Neinstalat",
    };
    public bool IsInstalled => Model.Installed;
    public bool CanInstall => !Model.Installed && Model.Status is "not_installed" or "partial";
    public bool CanDelete => Model.Installed;
    public bool IsDownloading => Model.Status is "downloading" or "queued";
    public double Progress => Math.Clamp((Model.DownloadProgress ?? 0) * 100, 0, 100);
    public string? Error => Model.Error;
}

public sealed class AiJobRow(AiJobInfo job, string? lectureTitle)
{
    public AiJobInfo Job { get; } = job;
    public string Id => Job.Id;
    public string KindText => Job.Kind switch
    {
        AiJobKinds.Transcribe => "Transcriere",
        AiJobKinds.Lesson => "Lecție AI",
        AiJobKinds.ModelInstall => "Instalare model",
        _ => Job.Kind,
    };
    public string StateText => Job.State switch
    {
        AiJobStates.Queued => "În coadă",
        AiJobStates.Running => "Rulează",
        AiJobStates.Paused => "Pauză",
        AiJobStates.Completed => "Finalizat",
        AiJobStates.Cancelled => "Anulat",
        _ => "Eșuat",
    };
    public string StageText => string.IsNullOrWhiteSpace(Job.Stage) ? string.Empty : Job.Stage.Replace('_', ' ');
    public double Progress => Math.Clamp(Job.Progress * 100, 0, 100);
    public string ProgressText => $"{Math.Round(Job.Progress * 100)}%";
    public string? LectureTitle { get; } = lectureTitle;
    public string? Error => Job.Error;
    public string DateText => AppFormats.Date(Job.UpdatedAt);
    public bool CanPause => Job.CanPause;
    public bool CanResume => Job.CanResume;
    public bool CanCancel => Job.CanCancel;
    public bool CanRetry => Job.CanRetry;
    public bool HasError => !string.IsNullOrWhiteSpace(Job.Error);
}

public partial class AiPageViewModel(
    ILocalAiClient client,
    ILocalAiEngineHost host,
    ISettingsService settings,
    ILibraryService library) : ObservableObject
{
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _engineStatus = "Se verifică…";
    [ObservableProperty] private string _engineDetail = string.Empty;
    [ObservableProperty] private string _cpuText = "—";
    [ObservableProperty] private string _ramText = "—";
    [ObservableProperty] private string _gpuText = "—";
    [ObservableProperty] private string _vramText = "—";
    [ObservableProperty] private string _cudaText = "—";
    [ObservableProperty] private string _osText = "—";
    [ObservableProperty] private int _selectedProfileIndex = 1;
    [ObservableProperty] private string _profileNote = string.Empty;
    [ObservableProperty] private string _storageText = "—";
    [ObservableProperty] private string _installedSummary = "Niciun model instalat";
    private bool _suppressProfileSave;

    public ObservableCollection<AiModelRow> Models { get; } = new();
    public ObservableCollection<AiJobRow> Jobs { get; } = new();
    public IReadOnlyList<AiProfileOption> Profiles { get; } =
    [
        new("efficient", "Eficient", "Whisper small + Qwen 3B. Rapid, consum redus."),
        new("balanced", "Echilibrat", "Whisper turbo + Qwen 7B. Recomandat pe RTX 2060 6 GB."),
        new("quality", "Calitate", "Whisper large-v3 + Qwen 14B. 14B rulează pe CPU/hibrid."),
    ];

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool IsIdle => !IsBusy;
    public bool HasJobs => Jobs.Count > 0;
    public string CurrentProfile => Profiles[Math.Clamp(SelectedProfileIndex, 0, Profiles.Count - 1)].Label;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatus));
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsIdle));
    partial void OnSelectedProfileIndexChanged(int value)
    {
        if (value >= 0 && value < Profiles.Count)
        {
            ProfileNote = Profiles[value].Description;
            if (!_suppressProfileSave)
            {
                _ = SaveProfileAsync();
            }
        }
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await host.EnsureRunningAsync(ct);
            EngineStatus = "Engine pornit";
            var hardwareTask = client.GetHardwareAsync(ct);
            var modelsTask = client.GetModelsAsync(ct);
            var jobsTask = client.GetJobsAsync(100, ct);
            await Task.WhenAll(hardwareTask, modelsTask, jobsTask);
            var hardware = await hardwareTask;
            var models = await modelsTask;
            var jobs = await jobsTask;

            CpuText = $"{hardware.CpuName} · {hardware.PhysicalCores}C/{hardware.LogicalProcessors}T";
            RamText = $"{AppFormats.Bytes(hardware.TotalRamBytes)} total · {AppFormats.Bytes(hardware.AvailableRamBytes)} liberi";
            GpuText = hardware.GpuName is null ? "NVIDIA indisponibil" : $"{hardware.GpuName} · driver {hardware.GpuDriver}";
            VramText = hardware.VramTotalBytes is { } total
                ? $"{AppFormats.Bytes(total)} total · {AppFormats.Bytes(hardware.VramFreeBytes ?? 0)} liberi"
                : "VRAM indisponibilă";
            CudaText = hardware.CudaRuntimePresent
                ? "Runtime CUDA detectat"
                : "Runtime CUDA absent — se folosește CPU (sau instalează runtime-ul CUDA 12)";
            OsText = hardware.OsVersion;
            var current = await settings.LoadAsync(ct);
            _suppressProfileSave = true;
            SelectedProfileIndex = current.AiProfile switch
            {
                AiProfile.Efficient => 0,
                AiProfile.Quality => 2,
                _ => 1,
            };
            _suppressProfileSave = false;
            ProfileNote = Profiles[SelectedProfileIndex].Description;
            EngineDetail = $"Contract v{AiContract.Version} · {hardware.EngineVersion}";

            Models.Clear();
            foreach (var model in models.OrderBy(m => m.Role).ThenBy(m => m.TotalSizeBytes))
            {
                Models.Add(new AiModelRow(model));
            }

            var installed = models.Where(m => m.Installed).ToList();
            InstalledSummary = installed.Count == 0
                ? "Niciun model instalat"
                : $"{installed.Count} modele instalate · {AppFormats.Bytes(installed.Sum(m => m.TotalSizeBytes))}";
            StorageText = $"Modele: {AppFormats.Bytes(models.Where(m => m.Installed).Sum(m => m.TotalSizeBytes))}";

            var titles = await LoadLectureTitlesAsync(ct);
            Jobs.Clear();
            foreach (var job in jobs)
            {
                titles.TryGetValue(job.LectureId ?? string.Empty, out var title);
                Jobs.Add(new AiJobRow(job, title));
            }
            OnPropertyChanged(nameof(HasJobs));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"AI local nu este disponibil: {ex.Message}";
            EngineStatus = "Engine indisponibil";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task RefreshJobsAsync(CancellationToken ct = default)
    {
        try
        {
            var jobs = await client.GetJobsAsync(100, ct);
            var titles = await LoadLectureTitlesAsync(ct);
            Jobs.Clear();
            foreach (var job in jobs)
            {
                titles.TryGetValue(job.LectureId ?? string.Empty, out var title);
                Jobs.Add(new AiJobRow(job, title));
            }
            OnPropertyChanged(nameof(HasJobs));
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public async Task RefreshLiveAsync(CancellationToken ct = default)
    {
        try
        {
            var models = await client.GetModelsAsync(ct);
            Models.Clear();
            foreach (var model in models.OrderBy(m => m.Role).ThenBy(m => m.TotalSizeBytes))
            {
                Models.Add(new AiModelRow(model));
            }

            var installed = models.Where(m => m.Installed).ToList();
            InstalledSummary = installed.Count == 0
                ? "Niciun model instalat"
                : $"{installed.Count} modele instalate · {AppFormats.Bytes(installed.Sum(m => m.TotalSizeBytes))}";
            StorageText = $"Modele: {AppFormats.Bytes(installed.Sum(m => m.TotalSizeBytes))}";
            await RefreshJobsAsync(ct);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public async Task InstallAsync(AiModelRow row, CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            StatusMessage = $"Descărcarea „{row.DisplayName}” a fost confirmată și pusă în coadă.";
            await client.InstallModelAsync(row.Id, ct);
            await LoadAsync(ct);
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

    public async Task DeleteAsync(AiModelRow row, CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await client.DeleteModelAsync(row.Id, ct);
            StatusMessage = $"Modelul „{row.DisplayName}” a fost șters.";
            await LoadAsync(ct);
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

    public async Task JobActionAsync(AiJobRow row, string action, CancellationToken ct = default)
    {
        ErrorMessage = null;
        try
        {
            switch (action)
            {
                case "pause":
                    await client.PauseJobAsync(row.Id, ct);
                    break;
                case "resume":
                    await client.ResumeJobAsync(row.Id, ct);
                    break;
                case "cancel":
                    await client.CancelJobAsync(row.Id, ct);
                    break;
                case "retry":
                    await client.RetryJobAsync(row.Id, ct);
                    break;
            }

            await RefreshJobsAsync(ct);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public async Task StartEngineAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await host.EnsureRunningAsync(ct);
            await LoadAsync(ct);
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

    private async Task SaveProfileAsync()
    {
        try
        {
            var current = await settings.LoadAsync();
            var profile = SelectedProfileIndex switch
            {
                0 => AiProfile.Efficient,
                2 => AiProfile.Quality,
                _ => AiProfile.Balanced,
            };
            if (current.AiProfile != profile)
            {
                await settings.SaveAsync(current with { AiProfile = profile });
                StatusMessage = $"Profilul AI a fost setat la {Profiles[SelectedProfileIndex].Label}.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private async Task<Dictionary<string, string>> LoadLectureTitlesAsync(CancellationToken ct)
    {
        var lectures = await library.GetLecturesAsync(
            new LectureQuery(IncludeArchived: true, Sort: "recent"),
            ct);
        return lectures.ToDictionary(l => l.Id, l => l.Title, StringComparer.Ordinal);
    }
}
