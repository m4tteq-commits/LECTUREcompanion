using LectureCompanion.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed partial class SyncPage : Page
{
    private readonly SyncViewModel _viewModel;

    public SyncPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<SyncViewModel>();
        DataContext = _viewModel;
    }

    private SyncViewModel ViewModel => (SyncViewModel)DataContext;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();
    }

    public Task BeginSyncAsync() => ViewModel.SyncNowAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ReloadAsync();

    private async void SaveServer_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SaveServerAsync();

    private async void TestConnection_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.TestConnectionAsync();

    private async void SyncNow_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SyncNowAsync();

    private async void Pair_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.PairAsync();

    private async void CheckPairing_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.CheckPairingAsync();

    private async void Unpair_Click(object sender, RoutedEventArgs e)
    {
        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Deconectezi dispozitivul?",
            "Tokenul local este șters. Biblioteca și fișierele audio rămân pe disc; vei putea reasocia cu un cod nou.",
            "Deconectează");
        if (confirmed)
        {
            await ViewModel.UnpairAsync();
        }
    }

    private async void Rotate_Click(object sender, RoutedEventArgs e)
    {
        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Rotești tokenul dispozitivului?",
            "Serverul emite un token nou, iar cel vechi este revocat. Dacă operația eșuează, vei putea reasocia dispozitivul cu un cod nou.",
            "Rotește");
        if (confirmed)
        {
            await ViewModel.RotateTokenAsync();
        }
    }

    private async void KeepLocal_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ConflictRow conflict)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Păstrezi versiunea locală?",
            $"„{conflict.Title}” va fi trimisă la server și va înlocui versiunea de acolo (rev {conflict.ServerRev}).",
            "Păstrează local");
        if (confirmed)
        {
            await ViewModel.ResolveAsync(conflict, keepLocal: true);
        }
    }

    private async void UseServer_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ConflictRow conflict)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Folosești versiunea serverului?",
            conflict.ServerDeleted
                ? $"„{conflict.Title}” este ștearsă pe server. Versiunea locală va fi marcată ca ștearsă; fișierul audio rămâne pe disc."
                : $"„{conflict.Title}” va prelua versiunea serverului (rev {conflict.ServerRev}).",
            "Folosește serverul");
        if (confirmed)
        {
            await ViewModel.ResolveAsync(conflict, keepLocal: false);
        }
    }
}
