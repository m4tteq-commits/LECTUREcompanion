using System.Globalization;
using LectureCompanion.App.ViewModels;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.System;

namespace LectureCompanion.App.Pages;

public sealed partial class LectureDetailPage : Page
{
    private readonly LectureDetailViewModel _viewModel;
    private readonly MediaPlayer _player = new()
    {
        AutoPlay = false,
        AudioCategory = MediaPlayerAudioCategory.Speech,
    };
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _positionTimer;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _aiTimer;
    private readonly Rectangle _playhead;
    private MediaSource? _source;
    private int _suppressSlider;
    private bool _isDraggingSlider;
    private bool _isDisposed;
    private bool _pollingAi;

    public LectureDetailPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<LectureDetailViewModel>();
        DataContext = _viewModel;

        _player.MediaOpened += Player_MediaOpened;
        _player.MediaFailed += Player_MediaFailed;
        _player.MediaEnded += Player_MediaEnded;

        _playhead = new Rectangle
        {
            Width = 2,
            Height = 40,
            Fill = new SolidColorBrush(Colors.OrangeRed),
            Visibility = Visibility.Collapsed,
        };
        TimelineCanvas.Children.Add(_playhead);

        _positionTimer = DispatcherQueue.CreateTimer();
        _positionTimer.Interval = TimeSpan.FromMilliseconds(250);
        _positionTimer.IsRepeating = true;
        _positionTimer.Tick += (_, _) => UpdatePosition();

        Transcript.SeekRequested += Transcript_SeekRequested;
        Transcript.EditRequested += Transcript_EditRequested;
        LessonViewControl.SeekRequested += Transcript_SeekRequested;
        LessonViewControl.RegenerateRequested += LessonView_RegenerateRequested;

        _aiTimer = DispatcherQueue.CreateTimer();
        _aiTimer.Interval = TimeSpan.FromSeconds(2);
        _aiTimer.IsRepeating = true;
        _aiTimer.Tick += async (_, _) => await PollAiAsync();
    }

    private LectureDetailViewModel ViewModel => (LectureDetailViewModel)DataContext;

    private void OpenStudio_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ViewModel.LectureId))
            App.MainWindowInstance?.OpenStudyGuide(ViewModel.LectureId);
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var lectureId = e.Parameter switch
        {
            string id when !string.IsNullOrWhiteSpace(id) => id,
            LectureNavigation navigation when !string.IsNullOrWhiteSpace(navigation.LectureId) => navigation.LectureId,
            _ => null,
        };
        if (lectureId is null)
        {
            ViewModel.ErrorMessage = "Lecția nu a fost specificată.";
            return;
        }

        await ViewModel.LoadAsync(lectureId);
        await SetAudioSourceAsync(ViewModel.AudioPath);
        DrawTimeline();
        RenderAiState();
        InitializePdfForm();
        _aiTimer.Start();
        if (e.Parameter is LectureNavigation { PositionMs: { } positionMs } && _player.Source is not null)
        {
            await Task.Delay(250);
            SeekTo(positionMs);
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        DisposePlayer();
    }

    private void DisposePlayer()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _positionTimer.Stop();
        _aiTimer.Stop();
        Transcript.SeekRequested -= Transcript_SeekRequested;
        Transcript.EditRequested -= Transcript_EditRequested;
        LessonViewControl.SeekRequested -= Transcript_SeekRequested;
        LessonViewControl.RegenerateRequested -= LessonView_RegenerateRequested;
        try
        {
            _player.Pause();
            _player.Source = null;
            _source?.Dispose();
            _source = null;
            _player.Dispose();
        }
        catch (Exception)
        {
            // The media stack can already be torn down when the window closes.
        }
    }

    private async Task SetAudioSourceAsync(string? path)
    {
        try
        {
            _player.Source = null;
            _source?.Dispose();
            _source = null;

            if (string.IsNullOrWhiteSpace(path))
            {
                NoAudioLocalBar.IsOpen = !ViewModel.PendingAudio;
                return;
            }

            var file = await StorageFile.GetFileFromPathAsync(path);
            _source = MediaSource.CreateFromStorageFile(file);
            _player.Source = _source;
            NoAudioLocalBar.IsOpen = false;
            PlayButton.Content = "\u25B6 Redă";
        }
        catch (Exception ex)
        {
            NoAudioLocalBar.IsOpen = true;
            NoAudioLocalBar.Message = $"Fișierul audio nu poate fi deschis: {ex.Message}";
        }
    }

    private long CurrentPositionMs =>
        _player.Source is null ? 0 : (long)Math.Max(0, _player.PlaybackSession.Position.TotalMilliseconds);

    private long DurationMs
    {
        get
        {
            var natural = _player.Source is null
                ? 0
                : _player.PlaybackSession.NaturalDuration.TotalMilliseconds;
            return natural > 0 ? (long)natural : ViewModel.DurationMs;
        }
    }

    private void Player_MediaOpened(MediaPlayer sender, object args) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            var duration = sender.PlaybackSession.NaturalDuration.TotalMilliseconds;
            if (duration > 0)
            {
                _suppressSlider++;
                PositionSlider.Maximum = duration;
                _suppressSlider--;
            }

            DurationText.Text = duration > 0 ? AppFormats.Time((long)duration) : "—";
            _positionTimer.Start();
            DrawTimeline();
        });

    private void Player_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            NoAudioLocalBar.IsOpen = true;
            NoAudioLocalBar.Message = $"Redarea a eșuat: {args.ErrorMessage}";
            PlayButton.Content = "\u25B6 Redă";
            _positionTimer.Stop();
        });

    private void Player_MediaEnded(MediaPlayer sender, object args) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            PlayButton.Content = "\u25B6 Redă";
            UpdatePosition();
        });

    private void UpdatePosition()
    {
        if (_isDisposed || _player.Source is null)
        {
            return;
        }

        var position = _player.PlaybackSession.Position.TotalMilliseconds;
        var duration = _player.PlaybackSession.NaturalDuration.TotalMilliseconds;
        if (!_isDraggingSlider)
        {
            _suppressSlider++;
            PositionSlider.Value = Math.Clamp(position, 0, Math.Max(1, duration));
            _suppressSlider--;
        }

        PositionText.Text = AppFormats.Time((long)position);
        if (duration > 0)
        {
            DurationText.Text = AppFormats.Time((long)duration);
        }

        MovePlayhead(position);
    }

    private void MovePlayhead(double positionMs)
    {
        var duration = DurationMs;
        var width = TimelineCanvas.ActualWidth;
        if (width <= 0 || duration <= 0)
        {
            _playhead.Visibility = Visibility.Collapsed;
            return;
        }

        var x = Math.Clamp(positionMs / duration, 0, 1) * width;
        Canvas.SetLeft(_playhead, x);
        _playhead.Visibility = Visibility.Visible;
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (_player.Source is null)
        {
            return;
        }

        if (_player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _player.Pause();
            PlayButton.Content = "\u25B6 Redă";
        }
        else
        {
            if (DurationMs > 0 && CurrentPositionMs >= DurationMs)
            {
                SeekTo(0);
            }

            _player.Play();
            PlayButton.Content = "\u23F8 Pauză";
        }
    }

    private void Back10_Click(object sender, RoutedEventArgs e) =>
        SeekTo(Math.Max(0, CurrentPositionMs - 10_000));

    private void Forward10_Click(object sender, RoutedEventArgs e) =>
        SeekTo(Math.Min(DurationMs, CurrentPositionMs + 10_000));

    private void Speed_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (SpeedBox.SelectedItem is ComboBoxItem { Tag: string tag } &&
            double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) &&
            rate is > 0.25 and <= 2.0 &&
            _player.Source is not null)
        {
            _player.PlaybackSession.PlaybackRate = rate;
        }
    }

    private void PositionSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_suppressSlider > 0 || _player.Source is null)
        {
            return;
        }

        PositionText.Text = AppFormats.Time((long)e.NewValue);
        if (!_isDraggingSlider)
        {
            SeekTo((long)e.NewValue);
        }
    }

    private void PositionSlider_PointerPressed(object sender, PointerRoutedEventArgs e) =>
        _isDraggingSlider = true;

    private void PositionSlider_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _isDraggingSlider = false;
        SeekTo((long)PositionSlider.Value);
    }

    private void PositionSlider_PointerCaptureLost(object sender, PointerRoutedEventArgs e) =>
        _isDraggingSlider = false;

    private void SeekTo(long positionMs)
    {
        if (_player.Source is null)
        {
            return;
        }

        var duration = DurationMs;
        var target = Math.Clamp(positionMs, 0, duration > 0 ? duration : positionMs);
        _player.PlaybackSession.Position = TimeSpan.FromMilliseconds(target);
        PositionText.Text = AppFormats.Time(target);
        MovePlayhead(target);
    }

    private void Transcript_SeekRequested(object? sender, long positionMs) => SeekTo(positionMs);

    private void DrawTimeline()
    {
        if (TimelineCanvas is null)
        {
            return;
        }

        var width = TimelineCanvas.ActualWidth > 0 ? TimelineCanvas.ActualWidth : 600;
        var height = TimelineCanvas.ActualHeight > 0 ? TimelineCanvas.ActualHeight : 40;

        TimelineCanvas.Children.Clear();
        var baseline = new Rectangle
        {
            Width = width,
            Height = 2,
            Fill = new SolidColorBrush(Colors.Gray),
            Opacity = 0.45,
        };
        Canvas.SetLeft(baseline, 0);
        Canvas.SetTop(baseline, height / 2 - 1);
        TimelineCanvas.Children.Add(baseline);

        var duration = DurationMs;
        if (duration > 0)
        {
            foreach (var note in ViewModel.Notes.Where(n => n.TimestampMs is not null))
            {
                var x = Math.Clamp(note.TimestampMs!.Value / (double)duration, 0, 1) * width;
                var dot = new Ellipse
                {
                    Width = 9,
                    Height = 9,
                    Fill = new SolidColorBrush(Colors.SeaGreen),
                };
                Canvas.SetLeft(dot, x - 4.5);
                Canvas.SetTop(dot, height / 2 - 4.5);
                ToolTipService.SetToolTip(dot, $"{note.TimestampText} · {note.Body}");
                TimelineCanvas.Children.Add(dot);
            }

            foreach (var bookmark in ViewModel.Bookmarks)
            {
                var x = Math.Clamp(bookmark.TimestampMs / (double)duration, 0, 1) * width;
                var marker = new Rectangle
                {
                    Width = 3,
                    Height = 18,
                    Fill = new SolidColorBrush(Colors.DodgerBlue),
                };
                Canvas.SetLeft(marker, x - 1.5);
                Canvas.SetTop(marker, height / 2 - 9);
                ToolTipService.SetToolTip(marker, $"{bookmark.TimestampText} · {bookmark.Label}");
                TimelineCanvas.Children.Add(marker);
            }
        }

        TimelineCanvas.Children.Add(_playhead);
        MovePlayhead(CurrentPositionMs);
    }

    private void TimelineCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawTimeline();

    private void TimelineCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var duration = DurationMs;
        if (duration <= 0 || TimelineCanvas.ActualWidth <= 0)
        {
            return;
        }

        var point = e.GetCurrentPoint(TimelineCanvas);
        var fraction = Math.Clamp(point.Position.X / TimelineCanvas.ActualWidth, 0, 1);
        SeekTo((long)(fraction * duration));
        e.Handled = true;
    }

    private async void AddNote_Click(object sender, RoutedEventArgs e)
    {
        var result = await ShowNoteDialogAsync(
            "Notiță nouă",
            string.Empty,
            "note",
            includeTimestamp: _player.Source is not null);
        if (result is null)
        {
            return;
        }

        await ViewModel.AddNoteAsync(result.Body, result.TimestampMs, result.Kind);
        DrawTimeline();
    }

    private async void EditNote_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not NoteRow note)
        {
            return;
        }

        var result = await ShowNoteDialogAsync(
            "Editează notița",
            note.Body,
            note.Kind,
            includeTimestamp: note.TimestampMs is not null && _player.Source is not null,
            initialTimestampMs: note.TimestampMs);
        if (result is null)
        {
            return;
        }

        await ViewModel.UpdateNoteAsync(note, result.Body, result.TimestampMs, result.Kind);
        DrawTimeline();
    }

    private async void DeleteNote_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not NoteRow note)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Ștergi notița?",
            "Notița va fi ștearsă local și, la următoarea sincronizare, pe server.",
            "Șterge");
        if (confirmed)
        {
            await ViewModel.DeleteNoteAsync(note);
            DrawTimeline();
        }
    }

    private void SeekNote_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is NoteRow { TimestampMs: { } timestamp })
        {
            SeekTo(timestamp);
        }
    }

    private async void AddBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (_player.Source is null && !await ConfirmAsync(
                "Fără audio local",
                "Marcajul va fi salvat la 00:00 pentru că fișierul audio nu este disponibil local.",
                "Salvează"))
        {
            return;
        }

        var positionMs = CurrentPositionMs;
        var result = await ShowBookmarkDialogAsync(string.Empty, "bookmark", positionMs);
        if (result is null)
        {
            return;
        }

        await ViewModel.AddBookmarkAsync(result.Label, result.TimestampMs, result.Type);
        DrawTimeline();
    }

    private async void DeleteBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not BookmarkRow bookmark)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Ștergi marcajul?",
            $"„{bookmark.Label}” va fi șters.",
            "Șterge");
        if (confirmed)
        {
            await ViewModel.DeleteBookmarkAsync(bookmark);
            DrawTimeline();
        }
    }

    private void SeekBookmark_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is BookmarkRow bookmark)
        {
            SeekTo(bookmark.TimestampMs);
        }
    }

    private async void ImportAttachment_Click(object sender, RoutedEventArgs e)
    {
        var extensions = ImportPolicy.DocumentExtensions
            .Concat(ImportPolicy.ImageExtensions)
            .ToArray();
        var path = await FilePickerHelper.PickFileAsync(App.MainWindowInstance, extensions);
        if (path is null)
        {
            return;
        }

        try
        {
            await ViewModel.ImportAttachmentAsync(path);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Importul atașamentului a eșuat", ex.Message);
        }
    }

    private async void OpenAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not AttachmentRow attachment)
        {
            return;
        }

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(attachment.StoredPath);
            if (!await Launcher.LaunchFileAsync(file))
            {
                await ShowErrorAsync(
                    "Fișierul nu poate fi deschis",
                    "Nu există o aplicație asociată pentru acest tip de fișier.");
            }
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Fișierul lipsește", ex.Message);
        }
    }

    private async void DeleteAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not AttachmentRow attachment)
        {
            return;
        }

        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Ștergi referința atașamentului?",
            "Referința este ștearsă din lecție. Fișierul original din sursa ta rămâne neatins.",
            "Șterge referința");
        if (confirmed)
        {
            await ViewModel.DeleteAttachmentAsync(attachment);
        }
    }

    private async void EditLecture_Click(object sender, RoutedEventArgs e)
    {
        var titleBox = new TextBox { Header = "Titlu", Text = ViewModel.Title };
        var courseBox = new ComboBox
        {
            Header = "Materie",
            ItemsSource = ViewModel.Courses,
            DisplayMemberPath = "Title",
            SelectedValuePath = "Id",
            SelectedValue = ViewModel.CourseId,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var datePicker = new DatePicker
        {
            Header = "Data lecției",
            Date = ViewModel.RecordedAt > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(ViewModel.RecordedAt).ToLocalTime()
                : DateTimeOffset.Now,
        };
        var error = new TextBlock
        {
            Foreground = new SolidColorBrush(Colors.OrangeRed),
            Visibility = Visibility.Collapsed,
            Text = "Titlul este obligatoriu.",
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(titleBox);
        panel.Children.Add(courseBox);
        panel.Children.Add(datePicker);
        panel.Children.Add(error);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Editează lecția",
            Content = panel,
            PrimaryButtonText = "Salvează",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(titleBox.Text))
            {
                error.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        await ViewModel.UpdateLectureAsync(
            courseBox.SelectedValue as string,
            titleBox.Text.Trim(),
            datePicker.Date.ToUnixTimeMilliseconds());
    }

    private async void Archive_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ToggleArchivedAsync();

    private async void Restore_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.ToggleArchivedAsync();

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Ștergi lecția?",
            $"„{ViewModel.Title}” va fi ștearsă logic. Fișierul audio original rămâne pe disc.",
            "Șterge");
        if (!confirmed)
        {
            return;
        }

        await ViewModel.DeleteLectureAsync();
        App.MainWindowInstance?.OpenLibrary();
    }

    private async Task PollAiAsync()
    {
        if (_pollingAi || _isDisposed)
        {
            return;
        }

        _pollingAi = true;
        try
        {
            if (ViewModel.IsTranscribing)
            {
                await ViewModel.RefreshTranscriptionAsync();
            }

            if (ViewModel.IsGeneratingLesson)
            {
                await ViewModel.RefreshLessonAsync();
            }

            if (!string.IsNullOrWhiteSpace(ViewModel.ActiveSectionJobId))
            {
                await ViewModel.RefreshSectionAsync();
            }

            RenderAiState();
        }
        catch (Exception ex)
        {
            ViewModel.ErrorMessage = $"AI local: {ex.Message}";
        }
        finally
        {
            _pollingAi = false;
        }
    }

    private void RenderAiState()
    {
        Transcript.Segments = ViewModel.TranscriptSegments;
        Transcript.Status = ViewModel.TranscriptMeta;
        Transcript.ErrorMessage = ViewModel.TranscriptError;
        Transcript.IsLoading = ViewModel.IsTranscribing && ViewModel.TranscriptSegments.Count == 0;
        LessonViewControl.Render(ViewModel.Lesson, ViewModel.TranscriptSegments);
    }

    private async void Transcribe_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!await ViewModel.LoadAiOptionsAsync())
            {
                await ShowErrorAsync(
                    "Niciun model ASR instalat",
                    "Deschide pagina „AI local” și instalează un model Whisper din catalog, după confirmare.");
                return;
            }

            if (ViewModel.AsrModels.Count == 0)
            {
                await ShowErrorAsync("Niciun model ASR instalat", "Instalează un model Whisper din pagina AI local.");
                return;
            }

            var languageBox = new ComboBox { Header = "Limbă", HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var option in new (string Tag, string Label)[]
                     {
                         ("auto", "Automată"),
                         ("ro", "Română"),
                         ("en", "Engleză"),
                         ("fr", "Franceză"),
                         ("de", "Germană"),
                         ("es", "Spaniolă"),
                         ("it", "Italiană"),
                     })
            {
                languageBox.Items.Add(new ComboBoxItem { Content = option.Label, Tag = option.Tag });
            }

            languageBox.SelectedIndex = 0;
            var modelBox = new ComboBox
            {
                Header = "Model ASR",
                ItemsSource = ViewModel.AsrModels,
                DisplayMemberPath = "Label",
                SelectedIndex = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var panel = new StackPanel { Spacing = 10 };
            panel.Children.Add(languageBox);
            panel.Children.Add(modelBox);
            var vocabulary = new TextBox
            {
                Header = "Vocabularul cursului (opțional)",
                PlaceholderText = "Nume și termeni separați prin virgule",
                MaxLength = AiContract.MaxAsrVocabularyLength,
            };
            panel.Children.Add(vocabulary);
            var accuracy = new CheckBox { Content = "Decodare mai atentă, cu timp de procesare mai mare", IsChecked = true };
            panel.Children.Add(accuracy);
            var reverberation = new CheckBox { Content = "Sală mare sau cu ecou" };
            panel.Children.Add(reverberation);
            panel.Children.Add(new TextBlock
            {
                Text = "Transcrierea rulează local, pe segmente, cu checkpoint. Poți închide pagina; jobul continuă și poate fi reluat.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.72,
            });
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Transcrie audio local",
                Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                PrimaryButtonText = "Pornește",
                CloseButtonText = "Anulează",
                DefaultButton = ContentDialogButton.Primary,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            var languageTag = (languageBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";
            var model = (AiModelOption)modelBox.SelectedItem;
            await ViewModel.StartTranscriptionAsync(
                languageTag == "auto" ? "auto" : "manual",
                languageTag == "auto" ? null : languageTag,
                model.Id,
                vocabulary.Text.Trim(),
                accuracy.IsChecked == true,
                reverberation.IsChecked == true);
            DetailTabs.SelectedIndex = 3;
            RenderAiState();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Transcrierea nu a pornit", ex.Message);
        }
    }

    private async void GenerateLesson_Click(object sender, RoutedEventArgs e) => await GenerateLessonAsync(forPdf: false);

    private async void GeneratePdfLesson_Click(object sender, RoutedEventArgs e) => await GenerateLessonAsync(forPdf: true);

    private async Task GenerateLessonAsync(bool forPdf)
    {
        if (ViewModel.IsGeneratingLesson)
        {
            return;
        }

        try
        {
            if (!await ViewModel.LoadAiOptionsAsync() || ViewModel.LlmModels.Count == 0)
            {
                await ShowErrorAsync(
                    "Niciun model LLM instalat",
                    "Deschide pagina „AI local” și instalează un model Qwen din catalog, după confirmare.");
                return;
            }

            if (!ViewModel.HasTranscript)
            {
                await ShowErrorAsync("Lipsește transcrierea", "Transcrie audio înainte de a genera lecția.");
                return;
            }

            var levelBox = new ComboBox { Header = "Nivel", HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var option in new (string Tag, string Label)[]
                     {
                         ("short", "Scurt"),
                         ("balanced", "Echilibrat"),
                         ("deep", "Aprofundat"),
                     })
            {
                levelBox.Items.Add(new ComboBoxItem { Content = option.Label, Tag = option.Tag });
            }

            levelBox.SelectedIndex = 1;
            var styleBox = new ComboBox { Header = "Stil", HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var option in new (string Tag, string Label)[]
                     {
                         ("lecture_notes", "Notițe de curs"),
                         ("study_guide", "Ghid de studiu"),
                         ("exam_sheet", "Fișă de examen"),
                     })
            {
                styleBox.Items.Add(new ComboBoxItem { Content = option.Label, Tag = option.Tag });
            }

            styleBox.SelectedIndex = forPdf ? 1 : 0;
            var modelBox = new ComboBox
            {
                Header = "Model LLM",
                ItemsSource = ViewModel.LlmModels,
                DisplayMemberPath = "Label",
                SelectedIndex = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var panel = new StackPanel { Spacing = 10 };
            panel.Children.Add(levelBox);
            panel.Children.Add(styleBox);
            panel.Children.Add(modelBox);
            panel.Children.Add(new TextBlock
            {
                Text = "Rezultatul separă conținutul din curs (cu surse și timestamp-uri), explicațiile AI și elementele „De verificat”. Modelul poate rula pe CPU dacă VRAM este insuficientă.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.72,
            });
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = forPdf ? "Pregătește lecția pentru PDF" : "Generează lecția local",
                Content = panel,
                PrimaryButtonText = "Generează",
                CloseButtonText = "Anulează",
                DefaultButton = ContentDialogButton.Primary,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            var level = (levelBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "balanced";
            var style = (styleBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "lecture_notes";
            var model = (AiModelOption)modelBox.SelectedItem;
            await ViewModel.StartLessonAsync(level, style, model.Id);
            if (!forPdf)
            {
                DetailTabs.SelectedIndex = 4;
            }
            RenderAiState();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Generarea nu a pornit", ex.Message);
        }
    }

    private async void RefreshTranscript_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.RefreshTranscriptionAsync();
            RenderAiState();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Transcriere", ex.Message);
        }
    }

    private async void RefreshLesson_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.RefreshLessonAsync();
            RenderAiState();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Lecție AI", ex.Message);
        }
    }

    private async void Transcript_EditRequested(object? sender, TranscriptSegmentRow segment)
    {
        var box = new TextBox
        {
            Header = "Text corectat",
            Text = segment.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 120,
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(box);
        panel.Children.Add(new TextBlock
        {
            Text = $"Text ASR brut (păstrat): {segment.RawText}",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.65,
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Golește câmpul pentru a reveni la textul ASR brut. Originalul audio nu este modificat.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.65,
        });
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = $"Corectează segmentul {segment.TimestampText}",
            Content = panel,
            PrimaryButtonText = "Salvează",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        try
        {
            await ViewModel.UpdateSegmentTextAsync(segment, box.Text.Trim());
            RenderAiState();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Corectura nu a fost salvată", ex.Message);
        }
    }

    private async void LessonView_RegenerateRequested(object? sender, string sectionKey)
    {
        var confirmed = await DialogHelper.ConfirmAsync(
            XamlRoot,
            "Regenerezi secțiunea?",
            "Secțiunea este regenerată local din transcriere; celelalte secțiuni rămân neschimbate. Versiunea anterioară a secțiunii este păstrată în istoricul local.",
            "Regenerează");
        if (!confirmed)
        {
            return;
        }

        try
        {
            await ViewModel.RegenerateSectionAsync(sectionKey);
            RenderAiState();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Regenerarea nu a pornit", ex.Message);
        }
    }

    private sealed record NoteDialogResult(string Body, string Kind, long? TimestampMs);

    private sealed record BookmarkDialogResult(string Label, string Type, long TimestampMs);

    private async Task<NoteDialogResult?> ShowNoteDialogAsync(
        string title,
        string initialBody,
        string initialKind,
        bool includeTimestamp,
        long? initialTimestampMs = null)
    {
        var bodyBox = new TextBox
        {
            Header = "Text",
            Text = initialBody,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 110,
        };
        var kindBox = BuildKindCombo(initialKind);
        var timestampMs = initialTimestampMs ?? (includeTimestamp ? CurrentPositionMs : null);
        var timestampCheck = new CheckBox
        {
            Content = includeTimestamp
                ? timestampMs is { } current
                    ? $"Leagă de poziția curentă ({AppFormats.Time(current)})"
                    : "Leagă de poziția curentă"
                : timestampMs is { } existing
                    ? $"Păstrează timestamp-ul existent ({AppFormats.Time(existing)})"
                    : "Fără timestamp (nu există audio local)",
            IsChecked = timestampMs is not null,
            IsEnabled = includeTimestamp,
        };
        var error = new TextBlock
        {
            Text = "Textul notiței este obligatoriu.",
            Foreground = new SolidColorBrush(Colors.OrangeRed),
            Visibility = Visibility.Collapsed,
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(bodyBox);
        panel.Children.Add(kindBox);
        panel.Children.Add(timestampCheck);
        panel.Children.Add(error);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = panel,
            PrimaryButtonText = "Salvează",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(bodyBox.Text))
            {
                error.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return null;
        }

        var kind = (kindBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "note";
        var linkedTimestamp = timestampCheck.IsChecked == true ? timestampMs : null;
        return new NoteDialogResult(bodyBox.Text.Trim(), kind, linkedTimestamp);
    }

    private async Task<BookmarkDialogResult?> ShowBookmarkDialogAsync(
        string initialLabel,
        string initialType,
        long positionMs)
    {
        var labelBox = new TextBox { Header = "Etichetă", Text = initialLabel };
        var typeBox = BuildBookmarkCombo(initialType);
        var error = new TextBlock
        {
            Text = "Eticheta este obligatorie.",
            Foreground = new SolidColorBrush(Colors.OrangeRed),
            Visibility = Visibility.Collapsed,
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(labelBox);
        panel.Children.Add(typeBox);
        panel.Children.Add(new TextBlock
        {
            Text = $"Poziție: {AppFormats.Time(positionMs)}",
            Style = (Style)Application.Current.Resources["MutedTextStyle"],
        });
        panel.Children.Add(error);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Marcaj nou",
            Content = panel,
            PrimaryButtonText = "Salvează",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(labelBox.Text))
            {
                error.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return null;
        }

        var type = (typeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "bookmark";
        return new BookmarkDialogResult(labelBox.Text.Trim(), type, positionMs);
    }

    private static ComboBox BuildKindCombo(string selected)
    {
        var options = new (string Value, string Label)[]
        {
            ("note", "Notiță"),
            ("important", "Important"),
            ("question", "Întrebare"),
            ("unclear", "Nu am înțeles"),
            ("exam", "Examen"),
            ("homework", "Temă"),
            ("free_note", "Notiță liberă"),
        };
        return BuildCombo("Tip notiță", options, selected);
    }

    private static ComboBox BuildBookmarkCombo(string selected)
    {
        var options = new (string Value, string Label)[]
        {
            ("bookmark", "Marcaj"),
            ("important", "Important"),
            ("question", "Întrebare"),
            ("unclear", "Neclar"),
            ("exam", "Examen"),
            ("homework", "Temă"),
        };
        return BuildCombo("Tip marcaj", options, selected);
    }

    private static ComboBox BuildCombo(
        string header,
        IReadOnlyList<(string Value, string Label)> options,
        string selected)
    {
        var combo = new ComboBox { Header = header, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (value, label) in options)
        {
            combo.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        }

        combo.SelectedIndex = Math.Max(
            0,
            options.ToList().FindIndex(option => option.Value == selected));
        return combo;
    }

    private void InitializePdfForm()
    {
        if (PdfTemplateBox.SelectedIndex < 0)
        {
            PdfTemplateBox.SelectedIndex = 1;
        }

        if (string.IsNullOrWhiteSpace(PdfCoverTitleBox.Text))
        {
            PdfCoverTitleBox.Text = ViewModel.Title;
        }

        var template = (PdfTemplateBox.SelectedItem as ComboBoxItem)?.Tag as string
                       ?? PdfTemplates.LectureNotes;
        if (string.IsNullOrWhiteSpace(PdfCoverSubtitleBox.Text))
        {
            PdfCoverSubtitleBox.Text = PdfTemplates.Description(template);
        }
    }

    private void PdfTemplate_Changed(object sender, SelectionChangedEventArgs e)
    {
        var template = (PdfTemplateBox.SelectedItem as ComboBoxItem)?.Tag as string
                       ?? PdfTemplates.LectureNotes;
        PdfCoverSubtitleBox.Text = PdfTemplates.Description(template);
    }

    private void OpenStudy_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.OpenStudy(ViewModel.LectureId);

    private void OpenStudyFlashcards_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.OpenStudy(ViewModel.LectureId, AiStudyKinds.Flashcards);

    private void OpenStudyQuiz_Click(object sender, RoutedEventArgs e) =>
        App.MainWindowInstance?.OpenStudy(ViewModel.LectureId, AiStudyKinds.Quiz);

    private async void ExportPdf_Click(object sender, RoutedEventArgs e) =>
        await ExportPdfAsync(preview: false);

    private async void PreviewPdf_Click(object sender, RoutedEventArgs e) =>
        await ExportPdfAsync(preview: true);

    private async Task ExportPdfAsync(bool preview)
    {
        try
        {
            if (ViewModel.Lesson?.Document is null)
            {
                await ShowErrorAsync("Lecția AI lipsește", "Generează întâi lecția AI, apoi exportă PDF-ul.");
                return;
            }

            var template = (PdfTemplateBox.SelectedItem as ComboBoxItem)?.Tag as string
                           ?? PdfTemplates.LectureNotes;
            var sections = await ChoosePdfSectionsAsync(template);
            if (sections is null)
            {
                return;
            }

            var service = App.GetService<IPdfExportService>();
            var suggested = service.SuggestFileName(ViewModel.Title, template);
            var options = new PdfExportOptions(
                Template: template,
                CoverTitle: string.IsNullOrWhiteSpace(PdfCoverTitleBox.Text) ? ViewModel.Title : PdfCoverTitleBox.Text.Trim(),
                CoverSubtitle: string.IsNullOrWhiteSpace(PdfCoverSubtitleBox.Text) ? null : PdfCoverSubtitleBox.Text.Trim(),
                IncludeTranscript: PdfTranscriptCheck.IsChecked == true,
                IncludeFlashcards: PdfFlashcardsCheck.IsChecked == true,
                IncludeQuiz: PdfQuizCheck.IsChecked == true,
                Sections: sections);

            string? path;
            if (preview)
            {
                var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LectureCompanion", "preview");
                Directory.CreateDirectory(folder);
                path = System.IO.Path.Combine(folder, suggested);
            }
            else
            {
                path = await FilePickerHelper.PickSaveFileAsync(
                    App.MainWindowInstance,
                    suggested,
                    ".pdf",
                    "Document PDF");
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            ViewModel.PdfStatus = "Se generează PDF-ul local…";
            var result = await service.ExportAsync(ViewModel.LectureId, options, path);
            ViewModel.PdfStatus = result.Verified
                ? $"PDF generat: {result.PageCount} pagini · {AppFormats.Bytes(result.SizeBytes)}"
                : $"PDF generat cu avertismente: {string.Join("; ", result.Warnings)}";
            await ViewModel.LoadStudyStateAsync();
            if (preview)
            {
                await OpenPdfFileAsync(result.FilePath);
            }
        }
        catch (Exception ex)
        {
            ViewModel.PdfStatus = null;
            await ShowErrorAsync("Exportul PDF a eșuat", ex.Message);
        }
    }

    private async Task<IReadOnlyList<string>?> ChoosePdfSectionsAsync(string template)
    {
        var defaults = PdfSections.Defaults(template);
        var choices = new[]
        {
            PdfSections.Summary,
            PdfSections.Objectives,
            PdfSections.Chapters,
            PdfSections.KeyPoints,
            PdfSections.Definitions,
            PdfSections.Formulas,
            PdfSections.Units,
            PdfSections.Examples,
            PdfSections.AiExamples,
            PdfSections.Glossary,
            PdfSections.Conclusions,
            PdfSections.Review,
            PdfSections.Uncertain,
        };
        var checks = new List<(string Key, CheckBox Box)>();
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock
        {
            Text = "Alege secțiunile incluse. Transcrierea, flashcards și quiz-ul se adaugă din opțiunile de sub formular.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.72,
            Margin = new Thickness(0, 0, 0, 8),
        });
        foreach (var key in choices)
        {
            var check = new CheckBox
            {
                Content = PdfSections.Label(key),
                IsChecked = defaults.Contains(key),
            };
            checks.Add((key, check));
            panel.Children.Add(check);
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Secțiuni PDF",
            Content = new ScrollViewer { Content = panel, MaxHeight = 500 },
            PrimaryButtonText = "Continuă",
            CloseButtonText = "Anulează",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return null;
        }

        return checks.Where(c => c.Box.IsChecked == true).Select(c => c.Key).ToArray();
    }

    private async void OpenPdf_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StudyPdfExportRow row)
        {
            return;
        }

        await OpenPdfFileAsync(row.Path);
    }

    private async Task OpenPdfFileAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            if (!await Launcher.LaunchFileAsync(file))
            {
                await ShowErrorAsync(
                    "PDF-ul nu poate fi deschis",
                    "Nu există o aplicație asociată pentru fișiere PDF.");
            }
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("PDF-ul lipsește", ex.Message);
        }
    }

    private async Task<bool> ConfirmAsync(string title, string message, string primaryText) =>
        await DialogHelper.ConfirmAsync(XamlRoot, title, message, primaryText);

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
