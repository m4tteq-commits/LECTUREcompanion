using LectureCompanion.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed partial class DashboardPage : Page
{
    private readonly DashboardViewModel _viewModel;

    public DashboardPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<DashboardViewModel>();
        DataContext = _viewModel;
        Loaded += DashboardPage_Loaded;
    }

    private DashboardViewModel ViewModel => (DashboardViewModel)DataContext;

    private async void DashboardPage_Loaded(object sender, RoutedEventArgs e)
    {
        if (App.StartupError is { } error)
        {
            StartupErrorBar.Message = error;
            StartupErrorBar.IsOpen = true;
        }

        await ViewModel.LoadAsync();
    }

    private void RecentList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is LectureCard card)
        {
            App.MainWindowInstance?.OpenLecture(card.Id);
        }
    }

    private void OpenSync_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.OpenSync();

    private void OpenLibrary_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.OpenLibrary();

    private void OpenCourses_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.OpenCourses();

    private void ImportAudio_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.OpenLibraryAndImport();
}
