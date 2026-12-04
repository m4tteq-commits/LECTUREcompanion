using LectureCompanion.App.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed partial class AssistantPage : Page
{
    private readonly AssistantViewModel _viewModel;
    private bool _pressing;

    public AssistantPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<AssistantViewModel>();
        _viewModel.ConfirmAsync = ConfirmAsync;
        _viewModel.NavigateToLecture = (lectureId, positionMs) =>
            App.MainWindowInstance?.OpenLecture(lectureId, positionMs);
        DataContext = _viewModel;

        // WinUI's Button marks the pointer press handled inside the control, so
        // XAML instance handlers never see it. Push-to-talk needs the raw press
        // and release, so subscribe with handledEventsToo: true.
        PushToTalkButton.AddHandler(
            UIElement.PointerPressedEvent,
            new PointerEventHandler(PushToTalk_PointerPressed),
            handledEventsToo: true);
        PushToTalkButton.AddHandler(
            UIElement.PointerReleasedEvent,
            new PointerEventHandler(PushToTalk_PointerReleased),
            handledEventsToo: true);
        PushToTalkButton.AddHandler(
            UIElement.PointerCanceledEvent,
            new PointerEventHandler(PushToTalk_PointerCanceled),
            handledEventsToo: true);
        PushToTalkButton.AddHandler(
            UIElement.PointerCaptureLostEvent,
            new PointerEventHandler(PushToTalk_PointerCanceled),
            handledEventsToo: true);
    }

    private AssistantViewModel ViewModel => (AssistantViewModel)DataContext;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();
    }

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Confirmă",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async void Send_Click(object sender, RoutedEventArgs e) => await ViewModel.SendAsync();

    private async void Question_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter)
        {
            return;
        }

        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift);
        if (shift.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
        {
            return;
        }

        e.Handled = true;
        await ViewModel.SendAsync();
    }

    private static void TracePtt(string message)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(Path.GetTempPath(), "lc-ptt-handlers.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics only.
        }
    }

    private async void PushToTalk_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        TracePtt($"pressed pressing={_pressing} handled={e.Handled}");
        if (_pressing)
        {
            return;
        }

        _pressing = true;
        try
        {
            await ViewModel.BeginPushToTalkAsync();
            TracePtt("begin-ok");
        }
        catch (Exception ex)
        {
            TracePtt($"begin-error {ex.GetType().Name} {ex.Message}");
        }
    }

    private async void PushToTalk_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        TracePtt($"released pressing={_pressing}");
        if (!_pressing)
        {
            return;
        }

        _pressing = false;
        try
        {
            await ViewModel.EndPushToTalkAsync();
            TracePtt("end-ok");
        }
        catch (Exception ex)
        {
            TracePtt($"end-error {ex.GetType().Name} {ex.Message}");
        }
    }

    private async void PushToTalk_PointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        TracePtt($"canceled pressing={_pressing}");
        if (!_pressing)
        {
            return;
        }

        _pressing = false;
        try
        {
            await ViewModel.EndPushToTalkAsync();
            TracePtt("cancel-end-ok");
        }
        catch (Exception ex)
        {
            TracePtt($"cancel-end-error {ex.GetType().Name} {ex.Message}");
        }
    }

    private async void StopSpeaking_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.StopSpeakingAsync();

    private async void NewConversation_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.NewConversationAsync();

    private async void ArchiveConversation_Click(object sender, RoutedEventArgs e)
    {
        var archived = ViewModel.SelectedConversation?.IsArchived ?? false;
        await ViewModel.ArchiveConversationAsync(!archived);
    }

    private async void DeleteConversation_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.DeleteConversationAsync();

    private async void Rebuild_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.RebuildIndexAsync();

    private async void Citation_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is AssistantCitationRow row)
        {
            await ViewModel.OpenCitationAsync(row);
        }
    }
}
