using LectureCompanion.App.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;

namespace LectureCompanion.App;

public sealed partial class MainWindow : Window
{
    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new();

    private NavigationTransitionInfo Transition(bool drillIn = false) =>
        !_uiSettings.AnimationsEnabled ? new SuppressNavigationTransitionInfo() :
        drillIn ? new DrillInNavigationTransitionInfo() : new EntranceNavigationTransitionInfo();

    public MainWindow()
    {
        InitializeComponent();
        var settingsAccelerator = new KeyboardAccelerator
        {
            // VK_OEM_COMMA; Windows.System.VirtualKey does not expose a named value.
            Key = (Windows.System.VirtualKey)188,
            Modifiers = Windows.System.VirtualKeyModifiers.Control,
        };
        settingsAccelerator.Invoked += Settings_Invoked;
        NavView.KeyboardAccelerators.Add(settingsAccelerator);

        NavView.SelectedItem = NavView.MenuItems[0];
        NavigateToTag("dashboard");
    }

    public void OpenLecture(string lectureId)
    {
        ContentFrame.Navigate(typeof(LectureDetailPage), lectureId, Transition(drillIn: true));
        NavView.IsBackEnabled = true;
    }

    public void OpenLecture(string lectureId, long? positionMs)
    {
        ContentFrame.Navigate(
            typeof(LectureDetailPage),
            new LectureNavigation(lectureId, positionMs),
            Transition(drillIn: true));
        NavView.IsBackEnabled = true;
    }

    public void OpenStudyGuide(string lectureId)
    {
        ContentFrame.Navigate(typeof(StudyGuidePage), lectureId, Transition(drillIn: true));
        NavView.IsBackEnabled = true;
    }

    public void OpenLibrary() => Select("library", 1, footer: false);

    public void OpenCourses() => Select("courses", 2, footer: false);

    public void OpenStudy(string? lectureId = null, string? generateKind = null)
    {
        NavView.SelectedItem = NavView.MenuItems[3];
        ContentFrame.Navigate(
            typeof(StudyPage),
            lectureId is null ? null : new StudyNavigation(lectureId, generateKind),
            Transition(drillIn: true));
        NavView.IsBackEnabled = true;
    }

    public void OpenSync() => Select("sync", 4, footer: false);

    public void OpenAssistant() => Select("assistant", 5, footer: false);

    public void OpenSettings() => Select("settings", 1, footer: true);

    public void OpenLibraryAndImport()
    {
        OpenLibrary();
        if (ContentFrame.Content is LibraryPage page)
        {
            _ = page.BeginImportAudioAsync();
        }
    }

    private void Select(string tag, int index, bool footer)
    {
        NavView.SelectedItem = footer ? NavView.FooterMenuItems[index] : NavView.MenuItems[index];
        NavigateToTag(tag);
    }

    private void NavigateToTag(string tag, object? parameter = null)
    {
        var pageType = tag switch
        {
            "dashboard" => typeof(DashboardPage),
            "library" => typeof(LibraryPage),
            "courses" => typeof(CoursesPage),
            "study" => typeof(StudyPage),
            "sync" => typeof(SyncPage),
            "assistant" => typeof(AssistantPage),
            "ai" => typeof(AiPage),
            "ai-studio" => typeof(StudyGuidePage),
            "settings" => typeof(SettingsPage),
            _ => typeof(DashboardPage),
        };

        if (ContentFrame.CurrentSourcePageType != pageType)
        {
            ContentFrame.Navigate(pageType, parameter, Transition());
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag)
        {
            return;
        }

        NavigateToTag(tag);
    }

    private void ContentFrame_Navigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        NavView.IsBackEnabled = ContentFrame.CanGoBack;
        RouteTitle.Text = e.SourcePageType.Name switch
        {
            nameof(LibraryPage) => "Bibliotec─â",
            nameof(CoursesPage) => "Materii",
            nameof(StudyPage) => "Studiu",
            nameof(SyncPage) => "Sincronizare",
            nameof(AssistantPage) => "Asistent",
            nameof(AiPage) => "AI local",
            nameof(StudyGuidePage) => "AI Studio",
            nameof(SettingsPage) => "Set─âri",
            nameof(LectureDetailPage) => "Detalii lec╚Ťie",
            _ => "Panou",
        };
    }

    private void NavView_BackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
    {
        GoBack();
    }

    private void GoBack()
    {
        if (ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
            return;
        }

        if (ContentFrame.CurrentSourcePageType != typeof(DashboardPage))
        {
            NavView.SelectedItem = NavView.MenuItems[0];
        }
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        var light = ThemeRoot.RequestedTheme != ElementTheme.Light;
        ThemeRoot.RequestedTheme = light ? ElementTheme.Light : ElementTheme.Dark;
        var label = light ? "Tem─â ├«ntunecat─â" : "Tem─â luminoas─â";
        ThemeButton.Content = label;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ThemeButton, label);
    }

    private void Search_Click(object sender, RoutedEventArgs e) => FocusLibrarySearch();

    private void FocusSearch_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        FocusLibrarySearch();
    }

    private void FocusLibrarySearch()
    {
        OpenLibrary();
        if (ContentFrame.Content is LibraryPage page)
        {
            page.FocusSearch();
        }
    }

    private void ImportAudio_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        NavigateToTag("library");
        if (ContentFrame.Content is LibraryPage page)
        {
            _ = page.BeginImportAudioAsync();
        }
    }

    private void NewCourse_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        NavigateToTag("courses");
        if (ContentFrame.Content is CoursesPage page)
        {
            page.BeginNewCourse();
        }
    }

    private void Sync_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        NavigateToTag("sync");
        if (ContentFrame.Content is SyncPage page)
        {
            _ = page.BeginSyncAsync();
        }
    }

    private void Settings_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        NavView.SelectedItem = NavView.FooterMenuItems[1];
        NavigateToTag("settings");
    }

    private void Back_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        GoBack();
    }
}
