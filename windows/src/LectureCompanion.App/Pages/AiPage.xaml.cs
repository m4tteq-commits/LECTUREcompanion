using LectureCompanion.App.ViewModels;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed partial class AiPage : Page
{
    private readonly AiPageViewModel _viewModel;
    private readonly DispatcherQueueTimer _timer;
    private bool _active;
    private bool _refreshing;

    public AiPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<AiPageViewModel>();
        DataContext = _viewModel;

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(2);
        _timer.IsRepeating = true;
        _timer.Tick += async (_, _) =>
        {
            if (_active && !_refreshing && !_viewModel.IsBusy)
            {
                _refreshing = true;
                try
                {
                    await _viewModel.RefreshLiveAsync();
                }
                finally
                {
                    _refreshing = false;
                }
            }
        };
    }

    private AiPageViewModel ViewModel => (AiPageViewModel)DataContext;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _active = true;
        await ViewModel.LoadAsync();
        _timer.Start();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _active = false;
        _timer.Stop();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.LoadAsync();

    private async void StartEngine_Click(object sender, RoutedEventArgs e) => await ViewModel.StartEngineAsync();

    private async void SaveModelPreferences_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.SaveModelPreferencesAsync();

    private async void RestartEngine_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.RestartEngineAsync();

    private async void ImportModel_Click(object sender, RoutedEventArgs e)
    {
        var role = new ComboBox
        {
            Header = "Rolul modelului",
            ItemsSource = new[]
            {
                "Transcriere Whisper (.bin)",
                "Generare de text (.gguf)",
                "Embeddings pentru căutare (.gguf)",
                "Voce Piper (.onnx și .onnx.json)",
            },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var name = new TextBox { Header = "Nume afișat (opțional)", MaxLength = 160 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(role);
        panel.Children.Add(name);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Importă model local",
            Content = panel,
            PrimaryButtonText = "Alege fișierul",
            CloseButtonText = "Anulează",
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var selectedRole = role.SelectedIndex switch
        {
            0 => AiModelRoles.Asr,
            2 => AiModelRoles.Embedding,
            3 => AiModelRoles.Tts,
            _ => AiModelRoles.Llm,
        };
        var extension = selectedRole switch
        {
            AiModelRoles.Asr => ".bin",
            AiModelRoles.Tts => ".onnx",
            _ => ".gguf",
        };
        var path = await FilePickerHelper.PickFileAsync(App.MainWindowInstance, [extension]);
        if (path is not null)
        {
            await ViewModel.ImportAsync(new AiModelImportRequest(path, selectedRole, name.Text));
        }
    }

    private async void IndexSemantic_Click(object sender, RoutedEventArgs e) => await ViewModel.IndexSemanticAsync();

    private async void SearchSemantic_Click(object sender, RoutedEventArgs e) => await ViewModel.SearchSemanticAsync();

    private async void SemanticQuery_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            await ViewModel.SearchSemanticAsync();
        }
    }

    private void SemanticHit_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is RagHit { LectureId: { } lectureId } hit)
        {
            App.MainWindowInstance?.OpenLecture(lectureId, hit.StartMs);
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not AiModelRow row)
        {
            return;
        }

        var confirm = new CheckBox
        {
            Content = "Confirm descărcarea și instalarea acestui model.",
            IsChecked = false,
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = row.Description,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"Dimensiune: {row.SizeText}\nLicență: {row.License}\nSursă: {row.Source}\nLimbă: {row.Language}",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Descărcarea se face de pe Hugging Face, în fundal, cu reluare și verificare SHA-256. Modelul nu este inclus în aplicație.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.75,
        });
        panel.Children.Add(confirm);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = $"Descarcă „{row.DisplayName}”?",
            Content = panel,
            PrimaryButtonText = "Descarcă",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Close,
            IsPrimaryButtonEnabled = false,
        };
        confirm.Checked += (_, _) => dialog.IsPrimaryButtonEnabled = true;
        confirm.Unchecked += (_, _) => dialog.IsPrimaryButtonEnabled = false;

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.InstallAsync(row);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not AiModelRow row)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Ștergi modelul?",
            Content = row.IsImported
                ? $"Copia importată a modelului „{row.DisplayName}” ({row.SizeText}) va fi eliminată din aplicație."
                : $"„{row.DisplayName}” va fi șters de pe disc ({row.SizeText}). Poți să-l descarci din nou mai târziu.",
            PrimaryButtonText = "Șterge",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.DeleteAsync(row);
        }
    }

    private async void Pause_Click(object sender, RoutedEventArgs e) =>
        await JobActionAsync(sender, "pause");

    private async void Resume_Click(object sender, RoutedEventArgs e) =>
        await JobActionAsync(sender, "resume");

    private async void Retry_Click(object sender, RoutedEventArgs e) =>
        await JobActionAsync(sender, "retry");

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not AiJobRow row)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Anulezi jobul?",
            Content = "Progresul de până acum rămâne în checkpoint, dar jobul nu va mai continua. Un model descărcat parțial poate fi reluat.",
            PrimaryButtonText = "Anulează jobul",
            CloseButtonText = "Păstrează",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.JobActionAsync(row, "cancel");
        }
    }

    private async Task JobActionAsync(object sender, string action)
    {
        if (((FrameworkElement)sender).DataContext is AiJobRow row)
        {
            await ViewModel.JobActionAsync(row, action);
        }
    }
}
