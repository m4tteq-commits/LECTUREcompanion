using System.ComponentModel;
using System.Text;
using LectureCompanion.App.ViewModels;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System;

namespace LectureCompanion.App.Pages;

public sealed partial class StudyGuidePage : Page
{
    private readonly StudyGuideViewModel _vm;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;
    private CancellationTokenSource? _navigation;
    private bool _initialized;
    private bool _selecting;

    public StudyGuidePage()
    {
        _vm = App.GetService<StudyGuideViewModel>();
        InitializeComponent();
        DataContext = _vm;
        _vm.PropertyChanged += ModelChanged;
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(2);
        _timer.Tick += (_, _) => _ = DuringNavigationAsync(ct => _vm.PollAsync(ct));
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _navigation = new CancellationTokenSource();
        await DuringNavigationAsync(async ct =>
        {
            _selecting = true;
            try
            {
                if (!_initialized)
                {
                    await _vm.InitializeAsync(e.Parameter as string, ct);
                    _initialized = true;
                }
                else if (e.Parameter is string id && id != _vm.LectureId)
                {
                    await _vm.LoadLecturesAsync(null, ct);
                    await _vm.SelectLectureAsync(id, ct);
                }
                LecturePicker.SelectedItem = _vm.Lectures.FirstOrDefault(item => item.Id == _vm.LectureId);
                ModelPicker.SelectedItem = _vm.ModelSelection;
            }
            finally { _selecting = false; }
            await _vm.PollAsync(ct);
        });
        if (_navigation?.IsCancellationRequested == false)
            _timer.Start();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        _timer.Stop();
        _navigation?.Cancel();
        _navigation?.Dispose();
        _navigation = null;
        base.OnNavigatedFrom(e);
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudyGuideViewModel.Error))
            ErrorBar.IsOpen = !string.IsNullOrWhiteSpace(_vm.Error);
        if (e.PropertyName == nameof(StudyGuideViewModel.Warning))
            WarningBar.IsOpen = !string.IsNullOrWhiteSpace(_vm.Warning);
        if (e.PropertyName == nameof(StudyGuideViewModel.HasDocument) && _vm.HasDocument &&
            ProgressPanel.Visibility == Visibility.Visible)
            DispatcherQueue.TryEnqueue(() => ShowStage("edit"));
        if (e.PropertyName == nameof(StudyGuideViewModel.DocumentStatus))
            DispatcherQueue.TryEnqueue(() => SectionPicker.SelectedItem = _vm.CurrentSection);
    }

    private void Stage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string stage })
            ShowStage(stage);
    }

    private void ShowStage(string stage)
    {
        CreatePanel.Visibility = stage == "create" ? Visibility.Visible : Visibility.Collapsed;
        ProgressPanel.Visibility = stage == "progress" ? Visibility.Visible : Visibility.Collapsed;
        EditPanel.Visibility = stage == "edit" ? Visibility.Visible : Visibility.Collapsed;
        PdfPanel.Visibility = stage == "pdf" ? Visibility.Visible : Visibility.Collapsed;
        if (stage == "edit")
        {
            SectionPicker.SelectedItem = _vm.CurrentSection;
            _ = DuringNavigationAsync(ShowStructuredAsync);
        }
    }

    private async void Course_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_selecting && CoursePicker.SelectedItem is StudioOption course)
            await DuringNavigationAsync(ct => _vm.LoadLecturesAsync(course.Id, ct));
    }

    private async void Lecture_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_selecting || _vm.Busy || LecturePicker.SelectedItem is not StudioOption lecture)
            return;
        await DuringNavigationAsync(async ct =>
        {
            await _vm.SelectLectureAsync(lecture.Id, ct);
            ModelPicker.SelectedItem = _vm.ModelSelection;
        });
        if (_vm.LectureId != lecture.Id)
        {
            _selecting = true;
            LecturePicker.SelectedItem = _vm.Lectures.FirstOrDefault(item => item.Id == _vm.LectureId);
            _selecting = false;
        }
    }

    private async void Scope_Click(object sender, RoutedEventArgs e) => await DuringNavigationAsync(ct => _vm.ReloadSourcesAsync(ct));
    private void Detail_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox picker)
            _vm.Detailed = picker.SelectedIndex != 1;
    }
    private void Model_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: StudioOption model })
            _vm.ModelSelection = model;
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (LecturePicker.SelectedItem is not StudioOption)
        {
            _vm.Error = "Alege o lecție din lista afișată.";
            return;
        }
        ShowStage("progress");
        await DuringNavigationAsync(_vm.StartAsync);
    }

    private async void OpenRun_Click(object sender, RoutedEventArgs e)
    {
        if (RunPicker.SelectedItem is not StudioRun run)
            return;
        await DuringNavigationAsync(ct => _vm.OpenAsync(run.Id, ct));
        if (_vm.HasDocument && _vm.Error.Length == 0)
            ShowStage("edit");
    }

    private async void JobAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string action })
            await DuringNavigationAsync(ct => _vm.JobActionAsync(action, ct));
    }

    private async void Section_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (SectionPicker.SelectedItem is not StudioOption section)
            return;
        _vm.ShowSection(section);
        await DuringNavigationAsync(ShowStructuredAsync);
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        await DuringNavigationAsync(_vm.SaveAsync);
        await DuringNavigationAsync(ShowStructuredAsync);
    }

    private async void ImportAndroidEdits_Click(object sender, RoutedEventArgs e)
    {
        await DuringNavigationAsync(_vm.ImportAndroidEditsAsync);
    }

    private async void Share_Click(object sender, RoutedEventArgs e)
    {
        StudioShareOptions? options = null;
        await DuringNavigationAsync(async ct => options = await _vm.GetShareOptionsAsync(ct));
        if (options is null)
            return;

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock { Text = $"Curs ┬Ě {options.CourseTitle}", TextWrapping = TextWrapping.Wrap });
        var recipient = new ComboBox
        {
            Header = "Dispozitiv Android ├«mperecheat",
            PlaceholderText = "Alege dispozitivul",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        foreach (var device in options.Recipients)
            recipient.Items.Add(new ComboBoxItem { Content = $"{device.Name} ({device.Id})", Tag = device });
        content.Children.Add(recipient);
        var access = new TextBlock
        {
            Text = options.Recipients.Length == 0 ? "Nu exist─â dispozitive Android active." : "Alege dispozitivul pentru a vedea accesul.",
            TextWrapping = TextWrapping.Wrap,
        };
        content.Children.Add(access);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = "Alege destinatarul documentului", Content = content,
            PrimaryButtonText = "Confirm─â ╚Öi public─â", CloseButtonText = "Anuleaz─â",
            IsPrimaryButtonEnabled = false, DefaultButton = ContentDialogButton.Close,
        };
        recipient.SelectionChanged += (_, _) =>
        {
            if (recipient.SelectedItem is not ComboBoxItem { Tag: StudioShareRecipient device })
                return;
            dialog.IsPrimaryButtonEnabled = device.Eligible;
            var grant = device.HasCourseGrant ? "Grant de curs activ" : "F─âr─â grant pentru acest curs";
            var eligibility = device.Eligible ? "Eligibil pentru publicare" : "Ineligibil pentru acest document";
            access.Text = $"{grant} ┬Ě {eligibility}";
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary &&
            recipient.SelectedItem is ComboBoxItem { Tag: StudioShareRecipient { Eligible: true } selected })
            await DuringNavigationAsync(ct => _vm.ShareAsync(selected.Id, ct));
    }

    private async void Regenerate_Click(object sender, RoutedEventArgs e)
    {
        await DuringNavigationAsync(_vm.RegenerateAsync);
        if (_vm.Error.Length == 0)
            ShowStage("progress");
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        string? proposal = null;
        await DuringNavigationAsync(async ct => proposal = await _vm.ReadRevisionTextAsync(ct));
        if (proposal is null)
            return;
        var confirm = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = "Aplici propunerea?",
            Content = new ScrollViewer { MaxHeight = 450, Content = new TextBlock
            {
                Text = "Textul capitolului vizat va fi înlocuit. Celelalte capitole și artefactele editate sunt păstrate.\n\n" + proposal,
                TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true
            } },
            PrimaryButtonText = "Aplică propunerea", CloseButtonText = "Păstrează versiunea curentă",
            DefaultButton = ContentDialogButton.Close
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            await DuringNavigationAsync(_vm.ApplyRevisionAsync);
            await DuringNavigationAsync(ShowStructuredAsync);
        }
    }

    private async Task ShowStructuredAsync(CancellationToken ct)
    {
        StructuredPreview.Children.Clear();
        var section = _vm.CurrentSection?.Id;
        EditorFields.Visibility = section == "tables/" ? Visibility.Collapsed : Visibility.Visible;
        if (section == "tables/")
        {
            foreach (var table in _vm.Fields.GroupBy(field => field.Field.Key.Split('/')[1]))
            {
                foreach (var field in table.Where(item => !item.Field.Key.Contains("/rows/", StringComparison.Ordinal) &&
                                                           !item.Field.Key.Contains("/columns/", StringComparison.Ordinal)))
                    StructuredPreview.Children.Add(FieldBox(field, multiline: true));
                var columns = table.Where(field => field.Field.Key.Contains("/columns/", StringComparison.Ordinal)).ToArray();
                var cells = table.Where(field => field.Field.Key.Contains("/rows/", StringComparison.Ordinal))
                    .GroupBy(field => field.Field.Key.Split('/')[3]).ToArray();
                if (columns.Length == 0)
                    continue;
                var grid = new Grid { ColumnSpacing = 6, RowSpacing = 4 };
                for (var index = 0; index < columns.Length; index++)
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(156) });
                AddGridRow(columns, 0);
                for (var row = 0; row < cells.Length; row++)
                    AddGridRow(cells[row], row + 1);
                StructuredPreview.Children.Add(new ScrollViewer
                {
                    HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollMode = ScrollMode.Disabled, Content = grid
                });

                void AddGridRow(IEnumerable<StudioFieldRow> values, int row)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var column = 0;
                    foreach (var value in values)
                    {
                        var editor = FieldBox(value, multiline: row != 0);
                        Grid.SetRow(editor, row);
                        Grid.SetColumn(editor, column++);
                        grid.Children.Add(editor);
                    }
                }
            }
        }
        else if (section == "diagrams/")
        {
            foreach (var diagram in _vm.PreviewDiagrams)
            {
                if (StudyGuideDraftService.DiagramPreview(diagram) is not { } markup)
                    continue;
                using var buffer = new InMemoryRandomAccessStream();
                using (var writer = new DataWriter(buffer))
                {
                    writer.WriteBytes(Encoding.UTF8.GetBytes(markup));
                    await writer.StoreAsync();
                    writer.DetachStream();
                }
                ct.ThrowIfCancellationRequested();
                buffer.Seek(0);
                var svg = new SvgImageSource();
                await svg.SetSourceAsync(buffer);
                if (_vm.CurrentSection?.Id != section)
                    return;
                var image = new Image { Source = svg, MaxWidth = 480, MaxHeight = 350, HorizontalAlignment = HorizontalAlignment.Left };
                AutomationProperties.SetName(image, diagram.AltText);
                StructuredPreview.Children.Add(image);
            }
        }
    }

    private static TextBox FieldBox(StudioFieldRow field, bool multiline)
    {
        var box = new TextBox { Header = field.Label, DataContext = field, AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap };
        box.SetBinding(TextBox.TextProperty, new Binding
        {
            Path = new PropertyPath(nameof(StudioFieldRow.Value)), Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
        AutomationProperties.SetName(box, field.Label);
        return box;
    }

    private async void ApproveAcademic_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = "Confirmi revizia academică?",
            Content = "Confirmă după ce ai verificat sursele, explicațiile, calculele și omisiunile din versiunea salvată. " +
                "Elementele rămase incerte trebuie identificate ca «De verificat».",
            PrimaryButtonText = "Confirmă versiunea", CloseButtonText = "Continuă verificarea",
            DefaultButton = ContentDialogButton.Close
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
            await DuringNavigationAsync(_vm.ApproveAcademicAsync);
    }

    private async void Preview_Click(object sender, RoutedEventArgs e) => await DuringNavigationAsync(async ct =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"LectureCompanion-preview-{Guid.NewGuid():N}.pdf");
        try
        {
            if (await _vm.ExportAsync(path, preview: true, ct) is null)
                return;
            var pdf = await PdfDocument.LoadFromFileAsync(await StorageFile.GetFileFromPathAsync(path));
            var image = new Image { Width = 470, Stretch = Stretch.Uniform };
            AutomationProperties.SetName(image, "Pagina PDF previzualizată");
            var pager = new NumberBox { Minimum = 1, Maximum = pdf.PageCount, Value = 1,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, Header = $"Pagina din {pdf.PageCount}" };
            var dialog = new ContentDialog { XamlRoot = XamlRoot, Title = "Previzualizare PDF", CloseButtonText = "Închide" };
            var layout = new StackPanel { Spacing = 8 };
            layout.Children.Add(pager);
            layout.Children.Add(new ScrollViewer { MaxHeight = 540, Content = image });
            dialog.Content = layout;
            var render = new SemaphoreSlim(1, 1);
            async Task PageAsync()
            {
                await render.WaitAsync(ct);
                try
                {
                    if (double.IsNaN(pager.Value))
                        return;
                    using var page = pdf.GetPage((uint)Math.Clamp((int)pager.Value - 1, 0, (int)pdf.PageCount - 1));
                    using var stream = new InMemoryRandomAccessStream();
                    await page.RenderToStreamAsync(stream, new PdfPageRenderOptions { DestinationWidth = 800 });
                    stream.Seek(0);
                    var bitmap = new BitmapImage();
                    await bitmap.SetSourceAsync(stream);
                    image.Source = bitmap;
                }
                finally { render.Release(); }
            }
            pager.ValueChanged += (_, _) => _ = DuringNavigationAsync(_ => PageAsync());
            await PageAsync();
            await dialog.ShowAsync();
        }
        finally
        {
            try { File.Delete(path); } catch (IOException) { }
        }
    });

    private async void Export_Click(object sender, RoutedEventArgs e) => await DuringNavigationAsync(async ct =>
    {
        var path = await FilePickerHelper.PickSaveFileAsync(App.MainWindowInstance, _vm.SuggestedName, ".pdf", "Document PDF");
        if (path is not null && await _vm.ExportAsync(path, preview: false, ct) is { } result)
            _vm.Status = $"PDF salvat · {result.PageCount} pagini · disponibil în istoric";
    });

    private async void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path })
            await DuringNavigationAsync(_ => LaunchAsync(path));
    }

    private async void Citation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: StudioCitation item })
            return;
        await DuringNavigationAsync(async ct =>
        {
            var reference = item.Reference;
            switch (reference.Locator)
            {
                case StudyGuideTranscriptLocator transcript:
                    App.MainWindowInstance?.OpenLecture(reference.LectureId, transcript.StartMs);
                    break;
                case StudyGuideBookmarkLocator bookmark:
                    App.MainWindowInstance?.OpenLecture(reference.LectureId, bookmark.TimestampMs);
                    break;
                case StudyGuideNoteLocator note:
                    App.MainWindowInstance?.OpenLecture(reference.LectureId, note.TimestampMs);
                    break;
                default:
                    var library = App.GetService<ILibraryService>();
                    var detail = await library.GetLectureDetailAsync(reference.LectureId, ct);
                    var attachment = detail?.Attachments.FirstOrDefault(candidate => candidate.Id == reference.SourceId);
                    if (attachment is null)
                        throw new FileNotFoundException("Materialul original nu mai este disponibil.");
                    _vm.Status = item.Detail;
                    await LaunchAsync(attachment.StoredPath);
                    break;
            }
        });
    }

    private static async Task LaunchAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        if (!await Launcher.LaunchFileAsync(file))
            throw new InvalidOperationException("Windows nu poate deschide fișierul.");
    }

    private async Task DuringNavigationAsync(Func<CancellationToken, Task> action)
    {
        if (_navigation is not { } lifetime)
            return;
        try { await action(lifetime.Token); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) { _vm.Error = ex.Message; }
    }
}
