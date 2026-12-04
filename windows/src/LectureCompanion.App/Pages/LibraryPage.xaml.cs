using LectureCompanion.App.ViewModels;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed partial class LibraryPage : Page
{
    private readonly LibraryViewModel _viewModel;
    private readonly DispatcherQueueTimer _searchTimer;
    private bool _loaded;

    public LibraryPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<LibraryViewModel>();
        DataContext = _viewModel;
        _searchTimer = DispatcherQueue.CreateTimer();
        _searchTimer.Interval = TimeSpan.FromMilliseconds(250);
        _searchTimer.IsRepeating = false;
        _searchTimer.Tick += async (_, _) =>
        {
            _viewModel.SearchText = SearchBox.Text;
            await SafeLoadAsync();
        };
    }

    private LibraryViewModel ViewModel => (LibraryViewModel)DataContext;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await SafeLoadAsync();
        _loaded = true;
    }

    private async Task SafeLoadAsync()
    {
        try
        {
            await ViewModel.LoadAsync();
        }
        catch (Exception ex)
        {
            ViewModel.ErrorMessage = ex.Message;
        }
    }

    public void FocusSearch()
    {
        SearchBox.Focus(FocusState.Programmatic);
        SearchBox.SelectAll();
    }

    public async Task BeginImportAudioAsync()
    {
        var path = await FilePickerHelper.PickFileAsync(
            App.MainWindowInstance,
            ImportPolicy.AudioExtensions);
        if (path is null)
        {
            return;
        }

        await ImportPathAsync(path);
    }

    private async Task ImportPathAsync(string path)
    {
        var titleBox = new TextBox
        {
            Header = "Titlul lecției",
            Text = Path.GetFileNameWithoutExtension(path),
        };
        var courseBox = new ComboBox
        {
            Header = "Materie (opțional)",
            ItemsSource = ViewModel.Courses.Where(c => c.Id is not null).ToArray(),
            DisplayMemberPath = "Title",
            SelectedValuePath = "Id",
            SelectedValue = ViewModel.SelectedCourseId,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(titleBox);
        panel.Children.Add(courseBox);
        panel.Children.Add(new TextBlock
        {
            Text = $"Fișier: {Path.GetFileName(path)} · originalul nu este modificat.",
            Style = (Style)Application.Current.Resources["MutedTextStyle"],
        });
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Importă audio local",
            Content = panel,
            PrimaryButtonText = "Importă",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var title = titleBox.Text.Trim();
        if (title.Length == 0)
        {
            title = Path.GetFileNameWithoutExtension(path);
        }

        try
        {
            var result = await ViewModel.ImportAudioAsync(
                path,
                title,
                courseId: courseBox.SelectedValue as string);
            await HandleImportResultAsync(result, path, title, courseBox.SelectedValue as string);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Importul a eșuat", ex.Message);
        }
    }

    private async Task HandleImportResultAsync(
        AudioImportResult result,
        string path,
        string title,
        string? courseId)
    {
        if (!result.Created && result.DuplicateOfLectureId is not null)
        {
            var proceed = await DialogHelper.ConfirmAsync(
                XamlRoot,
                "Audio deja importat",
                "Un fișier cu același SHA-256 există deja în bibliotecă. " +
                "Poți importa o copie separată; originalul rămâne neatins.",
                "Importă oricum",
                "Anulează");
            if (!proceed)
            {
                App.MainWindowInstance?.OpenLecture(result.DuplicateOfLectureId);
                return;
            }

            result = await ViewModel.ImportAudioAsync(path, title, allowDuplicate: true, courseId: courseId);
        }

        await ViewModel.LoadAsync();
        if (result.Created)
        {
            App.MainWindowInstance?.OpenLecture(result.LectureId);
        }
    }

    private async void ImportAudio_Click(object sender, RoutedEventArgs e) =>
        await BeginImportAudioAsync();

    private async void NewLecture_Click(object sender, RoutedEventArgs e)
    {
        var titleBox = new TextBox { Header = "Titlul lecției" };
        var courseBox = new ComboBox
        {
            Header = "Materie (opțional)",
            ItemsSource = ViewModel.Courses.Where(c => c.Id is not null).ToArray(),
            DisplayMemberPath = "Title",
            SelectedValuePath = "Id",
            SelectedValue = ViewModel.SelectedCourseId,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var datePicker = new DatePicker
        {
            Header = "Data",
            Date = DateTimeOffset.Now,
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(titleBox);
        panel.Children.Add(courseBox);
        panel.Children.Add(datePicker);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Lecție nouă",
            Content = panel,
            PrimaryButtonText = "Creează",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary ||
            string.IsNullOrWhiteSpace(titleBox.Text))
        {
            return;
        }

        var id = await ViewModel.CreateLectureAsync(
            courseBox.SelectedValue as string,
            titleBox.Text.Trim(),
            datePicker.Date.ToUnixTimeMilliseconds());
        App.MainWindowInstance?.OpenLecture(id);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private async void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded)
        {
            return;
        }

        ViewModel.SelectedCourse = CourseFilterBox.SelectedItem as CourseOption;
        ViewModel.SortIndex = SortBox.SelectedIndex;
        await SafeLoadAsync();
    }

    private async void Filter_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loaded)
        {
            return;
        }

        ViewModel.IncludeArchived = ArchiveSwitch.IsOn;
        ViewModel.OnlyPendingAudio = PendingSwitch.IsOn;
        await SafeLoadAsync();
    }

    private void LectureList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is LectureCard card)
        {
            App.MainWindowInstance?.OpenLecture(card.Id);
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is LectureCard card)
        {
            App.MainWindowInstance?.OpenLecture(card.Id);
        }
    }

    private async void Archive_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is LectureCard card)
        {
            await ViewModel.SetArchivedAsync(card.Id, true);
        }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is LectureCard card)
        {
            await ViewModel.SetArchivedAsync(card.Id, false);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not LectureCard card)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Ștergi lecția?",
            $"„{card.Title}” va fi ștearsă logic (poate fi restaurată doar dacă există pe server). " +
            "Fișierul audio original rămâne pe disc.",
            "Șterge");
        if (confirmed)
        {
            await ViewModel.DeleteAsync(card.Id);
        }
    }

    private async Task ShowErrorAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "Închide",
        };
        await dialog.ShowAsync();
    }
}
