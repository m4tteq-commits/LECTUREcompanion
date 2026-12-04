using LectureCompanion.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed partial class SettingsPage : Page
{
    private readonly SettingsViewModel _viewModel;

    public SettingsPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<SettingsViewModel>();
        DataContext = _viewModel;
    }

    private SettingsViewModel ViewModel => (SettingsViewModel)DataContext;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();
    }

    private async void Save_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SaveAsync();

    private async void BrowseMedia_Click(object sender, RoutedEventArgs e)
    {
        var folder = await FilePickerHelper.PickFolderAsync(App.MainWindowInstance);
        if (folder is not null)
        {
            ViewModel.MediaDirectory = folder;
        }
    }
}
