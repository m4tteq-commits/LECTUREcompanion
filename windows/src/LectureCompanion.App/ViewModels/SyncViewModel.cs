using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public partial class SyncViewModel(
    ISyncService sync,
    ISettingsService settings) : ObservableObject
{
    [ObservableProperty] private string _serverUrl = string.Empty;
    [ObservableProperty] private string _serverPortText = "18443";
    [ObservableProperty] private string _pin = string.Empty;
    [ObservableProperty] private string _code = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isPaired;
    [ObservableProperty] private bool _pairingPending;
    [ObservableProperty] private string _deviceText = "Dispozitiv neasociat";
    [ObservableProperty] private string _scopesText = string.Empty;
    [ObservableProperty] private string _statusText = "Niciodată";
    [ObservableProperty] private string _lastSyncText = "Nu s-a sincronizat încă";
    [ObservableProperty] private int _pendingOps;
    [ObservableProperty] private int _rejectedOps;
    [ObservableProperty] private int _pendingUploads;
    [ObservableProperty] private int _pendingDownloads;
    [ObservableProperty] private int _conflictCount;
    [ObservableProperty] private long _cursor;
    [ObservableProperty] private bool _hasConflicts;
    [ObservableProperty] private bool _hasEvents;

    public ObservableCollection<ConflictRow> Conflicts { get; } = new();
    public ObservableCollection<SyncEventRow> Events { get; } = new();

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);
    public bool IsIdle => !IsBusy;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsIdle));

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var current = await settings.LoadAsync(ct);
        ServerUrl = current.ServerUrl;
        ServerPortText = current.ServerPort.ToString();
        Pin = current.TlsCaPin;
        await ReloadAsync(ct);
    }

    public async Task ReloadAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        try
        {
            var overview = await sync.GetOverviewAsync(ct);
            IsPaired = overview.Paired;
            PairingPending = overview.PairingPending;
            DeviceText = overview.Paired
                ? $"{overview.DeviceName ?? "Windows"} · {overview.DeviceId}"
                : overview.PairingPending
                    ? "Asociere în așteptarea aprobării"
                    : "Dispozitiv neasociat";
            ScopesText = string.Join(", ", overview.Scopes);
            StatusText = AppFormats.SyncStatus(overview.LastStatus);
            LastSyncText = overview.LastSyncAt is { } last
                ? AppFormats.Date(last)
                : "Nu s-a sincronizat încă";
            PendingOps = overview.PendingOps;
            RejectedOps = overview.RejectedOps;
            PendingUploads = overview.PendingBlobs;
            PendingDownloads = overview.PendingDownloads;
            ConflictCount = overview.Conflicts;
            HasConflicts = overview.Conflicts > 0;
            Cursor = overview.Cursor;

            Conflicts.Clear();
            foreach (var conflict in await sync.GetConflictsAsync(ct))
            {
                Conflicts.Add(ConflictRow.From(conflict));
            }

            HasConflicts = Conflicts.Count > 0;

            Events.Clear();
            foreach (var item in await sync.GetRecentEventsAsync(25, ct))
            {
                Events.Add(SyncEventRow.From(item));
            }

            HasEvents = Events.Count > 0;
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

    public async Task<bool> SaveServerAsync(CancellationToken ct = default)
    {
        ErrorMessage = null;
        var raw = ServerUrl.Trim();
        if (raw.Length == 0)
        {
            ErrorMessage = "Adresa serverului este obligatorie pentru sincronizare.";
            return false;
        }

        var parsed = ServerAddressParser.Parse(raw);
        if (parsed is ServerAddressResult.Invalid invalid)
        {
            ErrorMessage = invalid.Reason;
            return false;
        }

        var valid = (ServerAddressResult.Valid)parsed;
        if (!int.TryParse(ServerPortText.Trim(), out var port) || port is < 1 or > 65535)
        {
            ErrorMessage = "Portul trebuie să fie între 1 și 65535.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(Pin) && !TlsPinning.IsValidPin(Pin))
        {
            ErrorMessage = "Pin-ul TLS trebuie să fie SHA-256 în hex (64 de caractere).";
            return false;
        }

        var current = await settings.LoadAsync(ct);
        await settings.SaveAsync(current with
        {
            ServerUrl = valid.BaseUrl,
            ServerPort = port,
            TlsCaPin = Pin.Trim(),
        }, ct);
        Message = "Setările serverului au fost salvate.";
        return true;
    }

    public async Task PairAsync(CancellationToken ct = default)
    {
        if (!await SaveServerAsync(ct))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Code))
        {
            ErrorMessage = "Introdu codul de asociere generat de server.";
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var current = await settings.LoadAsync(ct);
            var baseUrl = BaseUrl(current);
            if (baseUrl is null)
            {
                ErrorMessage = "Adresa serverului nu este validă.";
                return;
            }

            var report = await sync.PairAsync(baseUrl, current.TlsCaPin, Code, ct);
            switch (report)
            {
                case PairingReport.Pending pending:
                    PairingPending = true;
                    Message = $"Cerere trimisă. Aprobă dispozitivul din API-ul admin al serverului. ID: {pending.PairingId}";
                    break;
                case PairingReport.Paired paired:
                    IsPaired = true;
                    PairingPending = false;
                    Message = $"Dispozitiv asociat: {paired.DeviceId}";
                    Code = string.Empty;
                    break;
                case PairingReport.Failed failed:
                    ErrorMessage = failed.Message;
                    break;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            await ReloadAsync(ct);
        }
    }

    public async Task CheckPairingAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var report = await sync.CheckPairingAsync(ct);
            switch (report)
            {
                case PairingReport.Pending:
                    PairingPending = true;
                    Message = "Aprobarea nu a sosit încă. Reîncearcă după ce aprobi dispozitivul.";
                    break;
                case PairingReport.Paired paired:
                    IsPaired = true;
                    PairingPending = false;
                    Message = $"Dispozitiv asociat: {paired.DeviceId}";
                    break;
                case PairingReport.Failed failed:
                    ErrorMessage = failed.Message;
                    break;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            await ReloadAsync(ct);
        }
    }

    public async Task TestConnectionAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            if (!await SaveServerAsync(ct))
            {
                return;
            }

            var result = await sync.TestConnectionAsync(ct);
            if (result.Ok)
            {
                Message = "Serverul răspunde. TLS și pin-ul sunt valide.";
            }
            else
            {
                ErrorMessage = result.Message;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SyncNowAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var report = await sync.SyncNowAsync(manual: true, ct);
            if (report.Ok)
            {
                Message = $"Sincronizare completă. Trimise: {report.Pushed}, primite: {report.Pulled}, " +
                          $"audio urcate: {report.Uploaded}, audio descărcate: {report.Downloaded}.";
                if (report.Message is not null)
                {
                    Message += " " + report.Message;
                }
            }
            else
            {
                ErrorMessage = report.Message ?? $"Stare: {report.Status}";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            await ReloadAsync(ct);
        }
    }

    public async Task UnpairAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        try
        {
            await sync.UnpairAsync(ct);
            Message = "Dispozitivul a fost deconectat. Tokenul local a fost șters.";
            IsPaired = false;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            await ReloadAsync(ct);
        }
    }

    public async Task RotateTokenAsync(CancellationToken ct = default)
    {
        IsBusy = true;
        try
        {
            var result = await sync.RotateTokenAsync(ct);
            if (result.Ok)
            {
                Message = "Tokenul a fost rotit; noul token este în DPAPI.";
            }
            else
            {
                ErrorMessage = result.Message;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ResolveAsync(ConflictRow row, bool keepLocal, CancellationToken ct = default)
    {
        IsBusy = true;
        try
        {
            var ok = await sync.ResolveConflictAsync(row.EntityType, row.EntityId, keepLocal, ct);
            Message = ok
                ? keepLocal
                    ? "Conflict: versiunea locală va fi trimisă la următoarea sincronizare."
                    : "Conflict: versiunea serverului a fost aplicată."
                : "Conflictul nu mai există.";
            if (keepLocal && ok)
            {
                await sync.SyncNowAsync(manual: true, ct);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            await ReloadAsync(ct);
        }
    }

    public async Task SavePinOnlyAsync(CancellationToken ct = default)
    {
        await SaveServerAsync(ct);
    }

    private static string? BaseUrl(AppSettings current)
    {
        if (string.IsNullOrWhiteSpace(current.ServerUrl))
        {
            return null;
        }

        return ServerAddressParser.Parse(current.ServerUrl) switch
        {
            ServerAddressResult.Valid valid =>
                ServerAddressParser.WithPort(valid.BaseUrl, current.ServerPort),
            _ => null,
        };
    }
}
