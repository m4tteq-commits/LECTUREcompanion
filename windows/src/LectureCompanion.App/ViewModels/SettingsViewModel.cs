using CommunityToolkit.Mvvm.ComponentModel;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;

namespace LectureCompanion.App.ViewModels;

public partial class SettingsViewModel(
    ISettingsService settings,
    IMediaLibrary media) : ObservableObject
{
    [ObservableProperty] private string _serverUrl = string.Empty;
    [ObservableProperty] private string _serverPortText = "18443";
    [ObservableProperty] private string _pin = string.Empty;
    [ObservableProperty] private string _mediaDirectory = string.Empty;
    [ObservableProperty] private int _themeIndex;
    [ObservableProperty] private int _languageIndex;
    [ObservableProperty] private bool _automaticSync;
    [ObservableProperty] private bool _offlineOnly;
    [ObservableProperty] private bool _syncOnWifiOnly;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string _storageText = "—";
    [ObservableProperty] private string _mediaRoot = string.Empty;
    [ObservableProperty] private bool _isBusy;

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
        MediaDirectory = current.MediaDirectory;
        ThemeIndex = current.Theme switch
        {
            ThemePreference.Dark => 1,
            ThemePreference.Light => 2,
            _ => 0,
        };
        LanguageIndex = current.Language == AppLanguage.English ? 1 : 0;
        AutomaticSync = current.AutomaticSync;
        OfflineOnly = current.OfflineOnly;
        SyncOnWifiOnly = current.SyncOnWifiOnly;
        MediaRoot = await media.ResolveRootAsync(ct);
        var free = await media.FreeBytesAsync(ct);
        var used = await media.UsedBytesAsync(ct);
        StorageText = $"Bibliotecă: {AppFormats.Bytes(used)} · liber pe disc: {AppFormats.Bytes(free)}";
    }

    public async Task<bool> SaveAsync(CancellationToken ct = default)
    {
        ErrorMessage = null;
        Message = string.Empty;
        var current = await settings.LoadAsync(ct);
        var url = current.ServerUrl;
        var port = current.ServerPort;

        if (!string.IsNullOrWhiteSpace(ServerUrl))
        {
            switch (ServerAddressParser.Parse(ServerUrl))
            {
                case ServerAddressResult.Invalid invalid:
                    ErrorMessage = invalid.Reason;
                    return false;
                case ServerAddressResult.Valid valid:
                    url = valid.BaseUrl;
                    port = valid.Port;
                    break;
            }
        }
        else
        {
            url = string.Empty;
        }

        if (!int.TryParse(ServerPortText.Trim(), out var manualPort) || manualPort is < 1 or > 65535)
        {
            ErrorMessage = "Portul trebuie să fie între 1 și 65535.";
            return false;
        }

        port = manualPort;
        if (!string.IsNullOrWhiteSpace(Pin) && !TlsPinning.IsValidPin(Pin))
        {
            ErrorMessage = "Pin-ul TLS trebuie să fie SHA-256 în hex (64 de caractere).";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(MediaDirectory))
        {
            try
            {
                Directory.CreateDirectory(MediaDirectory);
                var probe = Path.Combine(MediaDirectory, ".lc-write-test");
                await File.WriteAllTextAsync(probe, "probe", ct);
                File.Delete(probe);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                ErrorMessage = $"Directorul media nu este utilizabil: {ex.Message}";
                return false;
            }
        }

        var updated = current with
        {
            ServerUrl = url,
            ServerPort = port,
            TlsCaPin = Pin.Trim(),
            MediaDirectory = MediaDirectory.Trim(),
            Theme = ThemeIndex switch
            {
                1 => ThemePreference.Dark,
                2 => ThemePreference.Light,
                _ => ThemePreference.System,
            },
            Language = LanguageIndex == 1 ? AppLanguage.English : AppLanguage.Romanian,
            AutomaticSync = AutomaticSync,
            OfflineOnly = OfflineOnly,
            SyncOnWifiOnly = SyncOnWifiOnly,
        };
        await settings.SaveAsync(updated, ct);
        App.ApplyTheme(updated.Theme);
        MediaRoot = await media.ResolveRootAsync(ct);
        var free = await media.FreeBytesAsync(ct);
        var used = await media.UsedBytesAsync(ct);
        StorageText = $"Bibliotecă: {AppFormats.Bytes(used)} · liber pe disc: {AppFormats.Bytes(free)}";
        Message = LanguageIndex == 1
            ? "Preferințele au fost salvate. Interfața în engleză este în pregătire; ecranele rămân în română."
            : "Preferințele au fost salvate.";
        return true;
    }
}
