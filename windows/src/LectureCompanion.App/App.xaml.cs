using LectureCompanion.App.ViewModels;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Xaml;
using Windows.Networking.Connectivity;

namespace LectureCompanion.App;

public partial class App : Application
{
    private IHost? _host;

    public static string? StartupError { get; set; }
    public static MainWindow? MainWindowInstance { get; private set; }

    public static T GetService<T>() where T : notnull =>
        ((App)Current)._host!.Services.GetRequiredService<T>();

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            StartupError ??= e.Message;
            e.Handled = true;
        };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var builder = Host.CreateDefaultBuilder();
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IAppPaths>(_ => new WindowsAppPaths(
                Environment.GetEnvironmentVariable("LC_WINDOWS_PROFILE") is { Length: > 0 } profile
                    ? Path.GetFullPath(profile) : null));
            services.AddSingleton<ISettingsService, JsonSettingsService>();
            services.AddSingleton<ISecretStore, DpapiSecretStore>();
            services.AddDbContextFactory<LectureCompanionDbContext>((provider, options) =>
            {
                var paths = provider.GetRequiredService<IAppPaths>();
                options.UseSqlite($"Data Source={paths.DatabasePath}");
            });

            services.AddSingleton<IMediaLibrary>(provider => new MediaLibrary(
                provider.GetRequiredService<IAppPaths>(),
                provider.GetRequiredService<ISettingsService>()));
            services.AddSingleton<ILibraryService>(provider => new LibraryService(
                provider.GetRequiredService<IDbContextFactory<LectureCompanionDbContext>>(),
                provider.GetRequiredService<IMediaLibrary>(),
                clock: null,
                rag: provider.GetRequiredService<IRagService>()));
            services.AddSingleton<IImportService>(provider => new ImportService(
                provider.GetRequiredService<IDbContextFactory<LectureCompanionDbContext>>(),
                provider.GetRequiredService<IMediaLibrary>()));
            services.AddSingleton<ISyncApi, HttpSyncApi>();
            services.AddSingleton<INetworkStatus, WindowsNetworkStatus>();
            services.AddSingleton<ISyncService>(provider => new SyncService(
                provider.GetRequiredService<IDbContextFactory<LectureCompanionDbContext>>(),
                provider.GetRequiredService<IMediaLibrary>(),
                provider.GetRequiredService<ISettingsService>(),
                provider.GetRequiredService<ISecretStore>(),
                provider.GetRequiredService<ISyncApi>(),
                provider.GetRequiredService<INetworkStatus>()));
            services.AddSingleton<ILocalAiEngineHost, LocalAiEngineHost>();
            services.AddSingleton<LocalAiClient>();
            services.AddSingleton<ILocalAiClient>(provider => provider.GetRequiredService<LocalAiClient>());
            services.AddSingleton<ILocalModelClient>(provider => provider.GetRequiredService<LocalAiClient>());
            services.AddSingleton<ITranscriptService, TranscriptService>();
            services.AddSingleton<IStudyService, StudyService>();
            services.AddSingleton<IPdfExportService, PdfExportService>();
            services.AddSingleton<ILocalAiWorkflow, LocalAiWorkflow>();
            services.AddSingleton<DocumentTextExtractor>();
            services.AddSingleton<RagIndexService>();
            services.AddSingleton<IStudyGuideJobClient>(provider => provider.GetRequiredService<LocalAiClient>());
            services.AddSingleton<StudyGuideContextStore>();
            services.AddSingleton<StudyGuideContextBuilder>();
            services.AddSingleton<StudyGuideWorkflow>();
            services.AddSingleton<StudyGuideDraftService>();
            services.AddSingleton<StudioDocumentSync>();
            services.AddSingleton<WindowsAiWorker>();
            services.AddSingleton<StudyGuideSourceCatalog>();
            services.AddSingleton<IRagService>(provider => provider.GetRequiredService<RagIndexService>());
            services.AddSingleton<IChatCompletion, LocalAiChatCompletion>();
            services.AddSingleton<IChatService, ChatService>();
            services.AddSingleton<IAppCommandService, AppCommandService>();
            services.AddSingleton<Audio.PiperSpeechSynthesizer>();
            services.AddSingleton<ISpeechSynthesizer>(provider =>
                provider.GetRequiredService<Audio.PiperSpeechSynthesizer>());
            services.AddSingleton<IMicrophoneCapture, Audio.WaveInMicrophoneCapture>();
            services.AddSingleton<IAudioPlayback, Audio.WaveOutPlayback>();
            services.AddSingleton<IVoiceAssistantService, VoiceAssistantService>();

            services.AddTransient<DashboardViewModel>();
            services.AddTransient<LibraryViewModel>();
            services.AddTransient<CoursesViewModel>();
            services.AddTransient<LectureDetailViewModel>();
            services.AddTransient<SyncViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddTransient<AiPageViewModel>();
            services.AddTransient<StudyViewModel>();
            services.AddTransient<StudyGuideViewModel>();
            services.AddTransient<AssistantViewModel>();
        });

        _host = builder.Build();
        await _host.StartAsync();

        AppSettings? settings = null;
        try
        {
            var paths = GetService<IAppPaths>();
            paths.EnsureDirectories();
            settings = await GetService<ISettingsService>().LoadAsync();
            var factory = GetService<IDbContextFactory<LectureCompanionDbContext>>();
            await using var db = await factory.CreateDbContextAsync();
            await DatabaseInitializer.InitializeAsync(db);
        }
        catch (Exception ex)
        {
            StartupError = $"Inițializarea bazei de date a eșuat: {ex.GetType().Name}: {ex.Message}";
        }

        var window = new MainWindow();
        MainWindowInstance = window;
        window.Activate();
        var workerStop = new CancellationTokenSource();
        var worker = StartupError is null && Environment.GetEnvironmentVariable("LC_ENABLE_AI_HOST_WORKER") == "1"
            ? RunAiWorkerAsync(workerStop.Token) : Task.CompletedTask;
        window.Closed += async (_, _) =>
        {
            try
            {
                await workerStop.CancelAsync();
                await worker;
                await GetService<ILocalAiEngineHost>().StopAsync();
            }
            catch (Exception)
            {
                // Shutdown is best effort.
            }
            finally
            {
                workerStop.Dispose();
            }
        };
        ApplyTheme(settings?.Theme ?? ThemePreference.System);

        var appWindow = window.AppWindow;
        if (appWindow is not null)
        {
            appWindow.Resize(new Windows.Graphics.SizeInt32(1320, 880));
        }
    }

    private static async Task RunAiWorkerAsync(CancellationToken ct)
    {
        try
        {
            await GetService<WindowsAiWorker>().RunAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("AI Host worker stopped: {0}", ex.GetType().Name);
        }
    }

    public static void ApplyTheme(ThemePreference theme)
    {
        if (MainWindowInstance?.Content is not FrameworkElement root)
        {
            return;
        }

        root.RequestedTheme = theme switch
        {
            ThemePreference.Dark => ElementTheme.Dark,
            ThemePreference.Light => ElementTheme.Light,
            _ => ElementTheme.Default,
        };
    }
}

internal sealed class WindowsNetworkStatus : INetworkStatus
{
    public bool IsWifiOrLan()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            return profile is not null &&
                   (profile.IsWlanConnectionProfile ||
                    profile.NetworkAdapter?.IanaInterfaceType == 6);
        }
        catch (Exception)
        {
            // If the network API is unavailable, do not block a manual sync.
            return true;
        }
    }
}
