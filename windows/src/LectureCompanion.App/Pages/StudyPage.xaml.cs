using LectureCompanion.App.ViewModels;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace LectureCompanion.App.Pages;

public sealed record StudyNavigation(string LectureId, string? GenerateKind = null);

public sealed partial class StudyPage : Page
{
    private readonly StudyViewModel _viewModel;
    private readonly DispatcherQueueTimer _timer;
    private bool _active;
    private bool _polling;
    private bool _suppressSelection;
    private string? _startupLectureId;

    public StudyPage()
    {
        InitializeComponent();
        _viewModel = App.GetService<StudyViewModel>();
        DataContext = _viewModel;

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(2);
        _timer.IsRepeating = true;
        _timer.Tick += async (_, _) =>
        {
            if (_active && !_polling)
            {
                _polling = true;
                try
                {
                    if (_viewModel.HasActiveGeneration)
                    {
                        await _viewModel.RefreshGenerationAsync();
                    }
                }
                catch (Exception ex)
                {
                    _viewModel.ErrorMessage = ex.Message;
                }
                finally
                {
                    _polling = false;
                }
            }
        };
    }

    private StudyViewModel ViewModel => (StudyViewModel)DataContext;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _active = true;
        var navigation = e.Parameter as StudyNavigation;
        _startupLectureId = navigation?.LectureId ?? e.Parameter as string;
        _suppressSelection = true;
        try
        {
            await ViewModel.LoadAsync(_startupLectureId);
        }
        finally
        {
            _suppressSelection = false;
        }

        _timer.Start();
        if (navigation?.GenerateKind is { } kind)
        {
            await GenerateAsync(
                kind,
                kind == AiStudyKinds.Flashcards ? 12 : 8,
                "all",
                "mixed");
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _active = false;
        _timer.Stop();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        _suppressSelection = true;
        try
        {
            await ViewModel.LoadAsync(_startupLectureId);
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private async void Course_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection)
        {
            return;
        }

        if (CourseBox.SelectedItem is CourseOption)
        {
            await ViewModel.SelectCourseAsync();
        }
    }

    private async void Lecture_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection)
        {
            return;
        }

        if (LectureList.SelectedItem is StudyLectureRow lecture)
        {
            await ViewModel.SelectLectureAsync(lecture);
        }
    }

    private async void GenerateFlashcards_Click(object sender, RoutedEventArgs e) =>
        await GenerateAsync(AiStudyKinds.Flashcards, 12, "all", "mixed");

    private async void GenerateQuiz_Click(object sender, RoutedEventArgs e) =>
        await GenerateAsync(AiStudyKinds.Quiz, 8, "all", "mixed");

    private async Task GenerateAsync(string kind, int defaultCount, string defaultFocus, string defaultDifficulty)
    {
        try
        {
            if (ViewModel.SelectedLecture is null)
            {
                await ShowErrorAsync("Alege o lecție", "Selectează mai întâi materia și lecția din panoul din stânga.");
                return;
            }

            if (ViewModel.LlmModels.Count == 0)
            {
                await ShowErrorAsync(
                    "Niciun model LLM instalat",
                    "Deschide pagina „AI local” și instalează un model Qwen din catalog, după confirmare.");
                return;
            }

            var modelBox = new ComboBox
            {
                Header = "Model LLM",
                ItemsSource = ViewModel.LlmModels,
                DisplayMemberPath = "Label",
                SelectedIndex = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var countBox = new NumberBox
            {
                Header = "Număr de elemente",
                Value = defaultCount,
                Minimum = kind == AiStudyKinds.Flashcards ? 4 : 3,
                Maximum = kind == AiStudyKinds.Flashcards ? 30 : 20,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            };
            var focusBox = BuildCombo(
                "Concentrare",
                [("all", "Toată lecția"), ("definitions", "Definiții"), ("concepts", "Concepte"),
                    ("formulas", "Formule"), ("examples", "Exemple"), ("applications", "Aplicații")],
                defaultFocus);
            var difficultyBox = BuildCombo(
                "Dificultate",
                [("mixed", "Mixtă"), ("easy", "Ușoară"), ("medium", "Medie"), ("hard", "Grea")],
                defaultDifficulty);
            var panel = new StackPanel { Spacing = 10 };
            panel.Children.Add(modelBox);
            panel.Children.Add(countBox);
            panel.Children.Add(focusBox);
            panel.Children.Add(difficultyBox);
            panel.Children.Add(new TextBlock
            {
                Text = "Generarea rulează local, din lecția AI salvată și transcriere. Fiecare card/întrebare păstrează sursa; elementele fără sursă sunt marcate „De verificat”.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.72,
            });
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = kind == AiStudyKinds.Flashcards ? "Generează flashcards" : "Generează quiz",
                Content = panel,
                PrimaryButtonText = "Generează",
                CloseButtonText = "Anulează",
                DefaultButton = ContentDialogButton.Primary,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            var model = modelBox.SelectedItem as AiModelOption;
            if (model is null)
            {
                return;
            }

            var focus = (focusBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
            var difficulty = (difficultyBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "mixed";
            await ViewModel.StartGenerationAsync(
                kind,
                model.Id,
                (int)Math.Clamp(countBox.Value, countBox.Minimum, countBox.Maximum),
                focus,
                difficulty);
            StudyTabs.SelectedIndex = kind == AiStudyKinds.Flashcards ? 0 : 1;
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Generarea nu a pornit", ex.Message);
        }
    }

    private async void StartReview_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.StartReviewAsync();
            StudyTabs.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Repetarea nu a pornit", ex.Message);
        }
    }

    private void StopReview_Click(object sender, RoutedEventArgs e) => ViewModel.StopReview();

    private void ShowAnswer_Click(object sender, RoutedEventArgs e) => ViewModel.ShowAnswer();

    private async void RateAgain_Click(object sender, RoutedEventArgs e) => await RateAsync("again");

    private async void RateHard_Click(object sender, RoutedEventArgs e) => await RateAsync("hard");

    private async void RateGood_Click(object sender, RoutedEventArgs e) => await RateAsync("good");

    private async void RateEasy_Click(object sender, RoutedEventArgs e) => await RateAsync("easy");

    private async Task RateAsync(string rating)
    {
        try
        {
            await ViewModel.RateCurrentAsync(rating);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Recapitulare", ex.Message);
        }
    }

    private async void ToggleDifficult_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StudyFlashcardRow row)
        {
            return;
        }

        try
        {
            await ViewModel.ToggleDifficultAsync(row);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Card", ex.Message);
        }
    }

    private async void EditFlashcard_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StudyFlashcardRow row)
        {
            return;
        }

        var questionBox = new TextBox
        {
            Header = "Întrebare",
            Text = row.Question,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 80,
        };
        var answerBox = new TextBox
        {
            Header = "Răspuns",
            Text = row.Answer,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 110,
        };
        var categoryBox = BuildCombo(
            "Categorie",
            [("definition", "Definiție"), ("concept", "Concept"), ("formula", "Formulă"),
                ("example", "Exemplu"), ("application", "Aplicație"), ("other", "Altele")],
            row.Info.Card.Category);
        var difficultyBox = new NumberBox
        {
            Header = "Dificultate (1–5)",
            Value = row.Info.Card.Difficulty,
            Minimum = 1,
            Maximum = 5,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
        };
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(questionBox);
        panel.Children.Add(answerBox);
        panel.Children.Add(categoryBox);
        panel.Children.Add(difficultyBox);
        panel.Children.Add(new TextBlock
        {
            Text = row.SourceText + " · sursa nu poate fi inventată; editează doar textul cardului.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.7,
        });
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Editează cardul",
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
            await ViewModel.EditFlashcardAsync(
                row,
                questionBox.Text,
                answerBox.Text,
                (categoryBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "other",
                (int)Math.Clamp(difficultyBox.Value, 1, 5));
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Cardul nu a fost salvat", ex.Message);
        }
    }

    private async void DeleteFlashcard_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StudyFlashcardRow row)
        {
            return;
        }

        if (!await ConfirmAsync(
                "Ștergi cardul?",
                $"„{row.Question}” va fi șters din biblioteca locală. Istoricul recapitulărilor acestui card se pierde.",
                "Șterge"))
        {
            return;
        }

        try
        {
            await ViewModel.DeleteFlashcardAsync(row);
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Cardul nu a fost șters", ex.Message);
        }
    }

    private async void StartQuiz_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StudyQuizRow row)
        {
            return;
        }

        try
        {
            await ViewModel.StartQuizAsync(row.Id);
            StudyTabs.SelectedIndex = 1;
            RenderQuiz();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Quizul nu a pornit", ex.Message);
        }
    }

    private async void DeleteQuiz_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StudyQuizRow row)
        {
            return;
        }

        if (!await ConfirmAsync(
                "Ștergi quiz-ul?",
                $"„{row.Title}” și istoricul încercărilor vor fi șterse local.",
                "Șterge"))
        {
            return;
        }

        try
        {
            await ViewModel.DeleteQuizAsync(row);
            QuizSessionPanel.Children.Clear();
        }
        catch (Exception ex)
        {
            await ShowErrorAsync("Quizul nu a fost șters", ex.Message);
        }
    }

    private void CloseQuiz_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CloseQuiz();
        QuizSessionPanel.Children.Clear();
    }

    private void RenderQuiz()
    {
        QuizSessionPanel.Children.Clear();
        if (ViewModel.CurrentQuiz is not { } quiz)
        {
            return;
        }

        var header = new StackPanel { Spacing = 3 };
        header.Children.Add(new TextBlock
        {
            Text = quiz.Quiz.Title,
            FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        });
        header.Children.Add(new TextBlock
        {
            Text = ViewModel.QuizSubmitted
                ? $"Rezultat: {ViewModel.QuizResultText}"
                : $"{quiz.Questions.Count} întrebări · răspunde, apoi trimite testul",
            Opacity = 0.72,
            TextWrapping = TextWrapping.Wrap,
        });
        QuizSessionPanel.Children.Add(header);

        var answerReaders = new List<(string QuestionId, Func<string> Read)>();
        var answersByQuestion = ViewModel.LastAttempt?.Answers
            .ToDictionary(a => a.QuestionId, a => a, StringComparer.Ordinal)
            ?? new Dictionary<string, LectureCompanion.Data.Entities.StudyQuizAnswerEntity>(StringComparer.Ordinal);

        var index = 1;
        foreach (var question in quiz.Questions)
        {
            var card = new Border
            {
                Style = (Style)Application.Current.Resources["CardStyle"],
                Margin = new Thickness(0, 0, 0, 8),
            };
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock
            {
                Text = $"{index++}. {question.Question.Prompt}",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
            });

            if (ViewModel.QuizSubmitted)
            {
                if (answersByQuestion.TryGetValue(question.Question.Id, out var answer))
                {
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"Răspunsul tău: {(string.IsNullOrWhiteSpace(answer.AnswerText) ? "—" : answer.AnswerText)}",
                        TextWrapping = TextWrapping.Wrap,
                    });
                    panel.Children.Add(new TextBlock
                    {
                        Text = answer.Feedback ?? (answer.IsCorrect ? "Corect." : "Greșit."),
                        Foreground = new SolidColorBrush(answer.IsCorrect
                            ? Microsoft.UI.Colors.SeaGreen
                            : Microsoft.UI.Colors.DarkOrange),
                        TextWrapping = TextWrapping.Wrap,
                    });
                }

                panel.Children.Add(new TextBlock
                {
                    Text = $"Răspuns corect: {question.Question.CorrectAnswer}",
                    TextWrapping = TextWrapping.Wrap,
                });
                if (!string.IsNullOrWhiteSpace(question.Question.Explanation))
                {
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"Explicație: {question.Question.Explanation}",
                        Opacity = 0.78,
                        TextWrapping = TextWrapping.Wrap,
                    });
                }

                panel.Children.Add(new TextBlock
                {
                    Text = question.SourceTimestamps.Count == 0
                        ? "Fără timestamp sursă"
                        : $"Surse: {string.Join(", ", question.SourceTimestamps.Select(AppFormats.Time))}",
                    Opacity = 0.65,
                    FontSize = 12,
                });
            }
            else if (question.Question.Kind == "free_text")
            {
                var box = new TextBox
                {
                    Header = "Răspuns liber",
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    MinHeight = 80,
                };
                panel.Children.Add(box);
                answerReaders.Add((question.Question.Id, () => box.Text));
            }
            else
            {
                var options = question.Options.Count > 0
                    ? question.Options
                    : ["Adevărat", "Fals"];
                var radio = new RadioButtons
                {
                    ItemsSource = options,
                    MaxColumns = 1,
                };
                panel.Children.Add(radio);
                answerReaders.Add((question.Question.Id, () => radio.SelectedItem as string ?? string.Empty));
            }

            card.Child = panel;
            QuizSessionPanel.Children.Add(card);
        }

        if (!ViewModel.QuizSubmitted)
        {
            var submit = new Button
            {
                Content = "Trimite răspunsurile",
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            submit.Click += async (_, _) =>
            {
                try
                {
                    var answers = answerReaders.ToDictionary(
                        pair => pair.QuestionId,
                        pair => pair.Read(),
                        StringComparer.Ordinal);
                    await ViewModel.SubmitQuizAsync(answers);
                    RenderQuiz();
                }
                catch (Exception ex)
                {
                    await ShowErrorAsync("Quiz", ex.Message);
                }
            };
            QuizSessionPanel.Children.Add(submit);
        }
    }

    private static ComboBox BuildCombo(
        string header,
        IReadOnlyList<(string Tag, string Label)> options,
        string selected)
    {
        var combo = new ComboBox { Header = header, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (tag, label) in options)
        {
            combo.Items.Add(new ComboBoxItem { Content = label, Tag = tag });
        }

        combo.SelectedIndex = Math.Max(0, options.ToList().FindIndex(o => o.Tag == selected));
        return combo;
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
