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
    public string RoleText => Model.Role switch
    {
        AiModelRoles.Asr => "Transcriere",
        AiModelRoles.Tts => "Voce Piper",
        AiModelRoles.Embedding => "Embeddings",
        _ => "Text",
    };
    public string SizeText => AppFormats.Bytes(Model.TotalSizeBytes);
    public string SizeLabel => $"Dimensiune: {SizeText}";
    public string License => Model.License;
    public string LicenseLabel => $"Licență: {License}";
    public string Language => Model.Language;
    public string LanguageLabel => string.IsNullOrWhiteSpace(Language) ? "Limbă declarată de autor" : $"Limbă: {Language}";
    public string Source => Model.Repository;
    public string SourceLabel => IsImported ? "Fișier local" : $"Sursă: {Source}";
    public string StatusText => Model.Status switch
    {
        "installed" => "Instalat",
        "downloading" => $"Se descarcă {Math.Round((Model.DownloadProgress ?? 0) * 100)}%",
        "queued" => "În coadă",
        "partial" => "Descărcare parțială",
        _ => "Neinstalat",
    };
    public bool IsInstalled => Model.Installed;
    public bool IsImported => Model.Profile == "local";
    public bool CanInstall => !IsImported && !Model.Installed && Model.Status is "not_installed" or "partial";
    public bool CanDelete => Model.Installed || IsImported;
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
    ILibraryService library,
    ILocalModelClient localModels,
    RagIndexService rag) : ObservableObject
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
    [ObservableProperty] private string _asrModelId = string.Empty;
    [ObservableProperty] private string _generationModelId = string.Empty;
    [ObservableProperty] private string _chatModelId = string.Empty;
    [ObservableProperty] private string _embeddingModelId = string.Empty;
    [ObservableProperty] private string _ttsModelId = string.Empty;
    [ObservableProperty] private int _computeModeIndex;
    [ObservableProperty] private double _gpuLayers = 12;
    [ObservableProperty] private string _cudaToolkitDirectory = string.Empty;
    [ObservableProperty] private string _whisperCudaDirectory = string.Empty;
    [ObservableProperty] private string _semanticQuery = string.Empty;
    private bool _suppressProfileSave;

    public ObservableCollection<AiModelRow> Models { get; } = new();
    public ObservableCollection<AiJobRow> Jobs { get; } = new();
    public ObservableCollection<AiModelOption> AsrOptions { get; } = new();
    public ObservableCollection<AiModelOption> TextOptions { get; } = new();
    public ObservableCollection<AiModelOption> EmbeddingOptions { get; } = new();
    public ObservableCollection<AiModelOption> TtsOptions { get; } = new();
    public ObservableCollection<RagHit> SemanticHits { get; } = new();
    public IReadOnlyList<string> ComputeModes { get; } = ["Automat", "CPU", "GPU", "GPU + CPU"];
    public bool IsHybrid => ComputeModeIndex == (int)AiComputeMode.Hybrid;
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
    partial void OnComputeModeIndexChanged(int value) => OnPropertyChanged(nameof(IsHybrid));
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
                : "Runtime CUDA indisponibil. Modurile GPU cer un runtime compatibil.";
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
            LoadModelPreferences(current, installed);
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

    private void LoadModelPreferences(AppSettings current, IReadOnlyList<AiModelInfo> installed)
    {
        Populate(AsrOptions, AiModelRoles.Asr, "Implicit");
        Populate(TextOptions, AiModelRoles.Llm, "Implicit");
        Populate(EmbeddingOptions, AiModelRoles.Embedding, "Căutare după cuvinte");
        Populate(TtsOptions, AiModelRoles.Tts, "Vocea Piper implicită");
        AsrModelId = Resolve(AsrOptions, current.AsrModelId);
        GenerationModelId = Resolve(TextOptions, current.GenerationModelId);
        ChatModelId = Resolve(TextOptions, current.ChatModelId);
        EmbeddingModelId = Resolve(EmbeddingOptions, current.EmbeddingModelId);
        TtsModelId = Resolve(TtsOptions, current.TtsModelId);
        ComputeModeIndex = Enum.IsDefined(current.AiComputeMode) ? (int)current.AiComputeMode : 0;
        GpuLayers = Math.Clamp(current.AiGpuLayers, 1, 200);
        CudaToolkitDirectory = current.CudaToolkitDirectory;
        WhisperCudaDirectory = current.WhisperCudaDirectory;

        void Populate(ObservableCollection<AiModelOption> options, string role, string defaultLabel)
        {
            options.Clear();
            options.Add(new AiModelOption("", defaultLabel, role));
            foreach (var model in installed.Where(model => model.Role == role).OrderBy(model => model.DisplayName))
            {
                options.Add(new AiModelOption(model.Id, model.DisplayName, role));
            }
        }

        static string Resolve(IEnumerable<AiModelOption> options, string value) =>
            options.Any(option => option.Id == value) ? value : string.Empty;
    }

    public async Task SaveModelPreferencesAsync()
    {
        try
        {
            ErrorMessage = null;
            var current = await settings.LoadAsync();
            var toolkit = CudaToolkitDirectory?.Trim() ?? "";
            var whisperCuda = WhisperCudaDirectory?.Trim() ?? "";
            if (toolkit.Length > 0 && !File.Exists(Path.Combine(toolkit, "bin", "cudart64_12.dll")))
            {
                throw new InvalidOperationException("Directorul CUDA pentru GGUF trebuie să conțină bin/cudart64_12.dll.");
            }
            if (whisperCuda.Length > 0 && !File.Exists(Path.Combine(whisperCuda, "cudart64_13.dll")))
            {
                throw new InvalidOperationException("Directorul CUDA pentru Whisper trebuie să conțină cudart64_13.dll.");
            }

            await settings.SaveAsync(current with
            {
                AsrModelId = AsrModelId ?? "",
                GenerationModelId = GenerationModelId ?? "",
                ChatModelId = ChatModelId ?? "",
                EmbeddingModelId = EmbeddingModelId ?? "",
                TtsModelId = TtsModelId ?? "",
                AiComputeMode = (AiComputeMode)Math.Clamp(ComputeModeIndex, 0, ComputeModes.Count - 1),
                AiGpuLayers = double.IsFinite(GpuLayers) ? Math.Clamp((int)GpuLayers, 1, 200) : 12,
                CudaToolkitDirectory = toolkit,
                WhisperCudaDirectory = whisperCuda,
            });
            SemanticHits.Clear();
            StatusMessage = toolkit != current.CudaToolkitDirectory || whisperCuda != current.WhisperCudaDirectory
                ? "Preferințe salvate. Repornește engine-ul pentru a aplica directoarele CUDA."
                : "Modelele și modul de calcul au fost salvate.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public Task RestartEngineAsync() =>
        RunModelActionAsync(async () =>
        {
            var jobs = await client.GetJobsAsync();
            if (jobs.Any(job => job.State is AiJobStates.Running or AiJobStates.Queued))
            {
                throw new InvalidOperationException("Așteaptă terminarea joburilor AI sau pune-le pe pauză înainte de repornire.");
            }
            await host.StopAsync();
            await LoadAsync();
        });

    public Task ImportAsync(AiModelImportRequest request) =>
        RunModelActionAsync(async () =>
        {
            await localModels.ImportModelAsync(request);
            await LoadAsync();
            if (!HasError)
            {
                StatusMessage = "Modelul a fost importat și poate fi ales pentru rolul său.";
            }
        });

    public Task IndexSemanticAsync() =>
        RunModelActionAsync(async () =>
        {
            var indexed = await rag.IndexSemanticAsync();
            SemanticHits.Clear();
            StatusMessage = indexed == 0 ? "Nu sunt fragmente noi de indexat." : $"Fragmente indexate semantic: {indexed}.";
        });

    public Task SearchSemanticAsync() =>
        RunModelActionAsync(async () =>
        {
            SemanticHits.Clear();
            if (string.IsNullOrWhiteSpace(SemanticQuery))
            {
                return;
            }
            var hits = await rag.SearchAsync(new RagQuery(SemanticQuery, Limit: 16, RequireSemantic: true));
            foreach (var hit in hits)
            {
                SemanticHits.Add(hit);
            }
            if (hits.Count == 0)
            {
                StatusMessage = "Nu am găsit materiale pentru această căutare.";
            }
        });

    private async Task RunModelActionAsync(Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = string.Empty;
        try
        {
            await action();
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
            var current = await settings.LoadAsync(ct);
            var updated = current with
            {
                AsrModelId = current.AsrModelId == row.Id ? "" : current.AsrModelId,
                GenerationModelId = current.GenerationModelId == row.Id ? "" : current.GenerationModelId,
                ChatModelId = current.ChatModelId == row.Id ? "" : current.ChatModelId,
                EmbeddingModelId = current.EmbeddingModelId == row.Id ? "" : current.EmbeddingModelId,
                TtsModelId = current.TtsModelId == row.Id ? "" : current.TtsModelId,
            };
            if (updated != current)
            {
                await settings.SaveAsync(updated, ct);
            }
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
