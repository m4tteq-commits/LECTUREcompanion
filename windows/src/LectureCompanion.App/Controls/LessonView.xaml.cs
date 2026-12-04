using System.Windows.Input;
using LectureCompanion.App.ViewModels;
using LectureCompanion.Core.Domain;
using LectureCompanion.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace LectureCompanion.App.Controls;

public sealed partial class LessonView : UserControl
{
    private static readonly SolidColorBrush CourseBrush = new(Color.FromArgb(46, 46, 160, 67));
    private static readonly SolidColorBrush AiBrush = new(Color.FromArgb(46, 30, 120, 210));
    private static readonly SolidColorBrush CheckBrush = new(Color.FromArgb(58, 239, 108, 0));

    public LessonView()
    {
        InitializeComponent();
    }

    public event EventHandler<long>? SeekRequested;
    public event EventHandler<string>? RegenerateRequested;

    public void Render(LessonInfo? lesson, IReadOnlyList<TranscriptSegmentRow> segments)
    {
        ContentPanel.Children.Clear();
        ErrorBar.IsOpen = false;
        WarningsText.Text = string.Empty;
        MetaText.Text = string.Empty;

        if (lesson is null)
        {
            EmptyBar.IsOpen = true;
            EmptyBar.Title = "Fără lecție AI";
            EmptyBar.Message = "Nu există o lecție generată. Este necesară o transcriere.";
            return;
        }

        if (lesson.Document is null)
        {
            EmptyBar.IsOpen = true;
            EmptyBar.Title = lesson.Generation.Status == "processing" ? "Se generează lecția…" : "Lecție incompletă";
            EmptyBar.Message = lesson.Generation.Status == "processing"
                ? "Modelul local procesează transcrierea. Poți continua să folosești aplicația."
                : lesson.Generation.Error ?? "Documentul generat lipsește.";
            ErrorBar.IsOpen = lesson.Generation.Status == "failed";
            ErrorBar.Message = lesson.Generation.Error ?? string.Empty;
            return;
        }

        EmptyBar.IsOpen = false;
        var document = lesson.Document;
        var map = segments.ToDictionary(s => s.Id, StringComparer.Ordinal);

        AddTextList("Rezumat", "Explicație AI", document.ExecutiveSummary, "executiveSummary");
        AddTextList("Obiective de învățare", "Explicație AI", document.LearningObjectives, "learningObjectives");

        foreach (var (chapter, index) in (document.Chapters ?? Array.Empty<AiLessonChapter>()).Select((c, i) => (c, i)))
        {
            if (chapter is null)
            {
                continue;
            }

            var sources = chapter.SourceSegmentIds ?? Array.Empty<string>();
            var card = CreateCard(
                string.IsNullOrWhiteSpace(chapter.Title) ? $"Capitolul {index + 1}" : chapter.Title,
                sources.Count > 0 ? "Din curs" : "De verificat",
                sources.Count > 0 ? CourseBrush : CheckBrush,
                $"chapter:{index}");
            var stack = (StackPanel)card.Child;
            if (!string.IsNullOrWhiteSpace(chapter.ContentMd))
            {
                stack.Children.Add(Paragraph(chapter.ContentMd));
            }

            stack.Children.Add(new TextBlock
            {
                Text = $"{AppFormats.Time(chapter.StartMs)}–{AppFormats.Time(chapter.EndMs)}",
                Style = (Style)Application.Current.Resources["MutedTextStyle"],
            });
            stack.Children.Add(SourceChips(sources, map));
            ContentPanel.Children.Add(card);
        }

        AddSourcedList("Idei centrale", document.KeyPoints, "keyPoints", map);
        AddSourcedList("Exemple din curs", document.Examples, "examples", map);
        AddSourcedList("Explicații și exemple AI", document.AiExamples, "aiExamples", map);
        AddDefinitions(document.Definitions, map);
        AddFormulas(document.Formulas, map);
        AddTextList("Întrebări de recapitulare", "Explicație AI", document.OpenQuestions, "openQuestions");
        AddTextList("Concluzii", "Explicație AI", document.Conclusions, "conclusions");
        AddTextList("Note de examen", "Explicație AI", document.ExamNotes, "examNotes");
        AddGlossary(document.Glossary);
        AddUncertain(document.Uncertain);

        var generation = lesson.Generation;
        MetaText.Text =
            $"{generation.ModelId} · nivel {generation.Level} · {generation.Style} · " +
            $"{generation.TokensPerSecond:0.0} tok/s · {generation.Passes} treceri · " +
            $"{generation.InvalidSourceRefsRemoved} referințe invalide eliminate · " +
            $"prompt {generation.PromptVersion}";
        if (!string.IsNullOrWhiteSpace(generation.Error))
        {
            WarningsText.Text = generation.Error;
        }
    }

    private void AddTextList(string title, string badge, IReadOnlyList<string>? items, string sectionKey)
    {
        if (items is null || items.Count == 0)
        {
            return;
        }

        var card = CreateCard(title, badge, AiBrush, sectionKey);
        var stack = (StackPanel)card.Child;
        foreach (var item in items)
        {
            stack.Children.Add(Bullet(item ?? string.Empty));
        }

        ContentPanel.Children.Add(card);
    }

    private void AddSourcedList(
        string title,
        IReadOnlyList<AiSourcedText>? items,
        string sectionKey,
        IReadOnlyDictionary<string, TranscriptSegmentRow> map)
    {
        if (items is null || items.Count == 0)
        {
            return;
        }

        var hasSources = items.Any(i => i is not null && (i.SourceSegmentIds?.Count ?? 0) > 0);
        var card = CreateCard(title, hasSources ? "Din curs" : "De verificat",
            hasSources ? CourseBrush : CheckBrush, sectionKey);
        var stack = (StackPanel)card.Child;
        foreach (var item in items)
        {
            if (item is null)
            {
                continue;
            }

            var sources = item.SourceSegmentIds ?? Array.Empty<string>();
            var row = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(Bullet(item.Text ?? string.Empty));
            row.Children.Add(SourceChips(sources, map));
            stack.Children.Add(row);
        }

        ContentPanel.Children.Add(card);
    }

    private void AddDefinitions(IReadOnlyList<AiDefinition>? definitions, IReadOnlyDictionary<string, TranscriptSegmentRow> map)
    {
        if (definitions is null || definitions.Count == 0)
        {
            return;
        }

        var card = CreateCard("Definiții", "Din curs", CourseBrush, "definitions");
        var stack = (StackPanel)card.Child;
        foreach (var definition in definitions)
        {
            if (definition is null)
            {
                continue;
            }

            var row = new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new TextBlock { Text = definition.Term ?? string.Empty, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(Paragraph(definition.Definition ?? string.Empty));
            row.Children.Add(SourceChips(definition.SourceSegmentIds ?? Array.Empty<string>(), map));
            stack.Children.Add(row);
        }

        ContentPanel.Children.Add(card);
    }

    private void AddFormulas(IReadOnlyList<AiFormula>? formulas, IReadOnlyDictionary<string, TranscriptSegmentRow> map)
    {
        if (formulas is null || formulas.Count == 0)
        {
            return;
        }

        var card = CreateCard("Formule detectate", "Din curs", CourseBrush, "formulas");
        var stack = (StackPanel)card.Child;
        foreach (var formula in formulas)
        {
            if (formula is null)
            {
                continue;
            }

            var row = new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new TextBlock
            {
                Text = formula.Expression ?? string.Empty,
                FontFamily = new FontFamily("Consolas"),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
            });
            if (formula.Variables is { Count: > 0 })
            {
                row.Children.Add(new TextBlock
                {
                    Text = "Variabile: " + string.Join(", ", formula.Variables),
                    Style = (Style)Application.Current.Resources["MutedTextStyle"],
                });
            }

            row.Children.Add(SourceChips(formula.SourceSegmentIds ?? Array.Empty<string>(), map));
            stack.Children.Add(row);
        }

        ContentPanel.Children.Add(card);
    }

    private void AddGlossary(IReadOnlyList<AiGlossaryEntry>? glossary)
    {
        if (glossary is null || glossary.Count == 0)
        {
            return;
        }

        var card = CreateCard("Glosar", "Explicație AI", AiBrush, "glossary");
        var stack = (StackPanel)card.Child;
        foreach (var entry in glossary)
        {
            if (entry is null)
            {
                continue;
            }

            var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 0, 6) };
            row.Children.Add(new TextBlock { Text = entry.Term ?? string.Empty, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(Paragraph(entry.Definition ?? string.Empty));
            stack.Children.Add(row);
        }

        ContentPanel.Children.Add(card);
    }

    private void AddUncertain(IReadOnlyList<AiUncertainItem>? items)
    {
        if (items is null || items.Count == 0)
        {
            return;
        }

        var card = CreateCard("De verificat", "De verificat", CheckBrush, "uncertain");
        var stack = (StackPanel)card.Child;
        foreach (var item in items)
        {
            if (item is null)
            {
                continue;
            }

            var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 0, 6) };
            row.Children.Add(Bullet(item.Text ?? string.Empty));
            row.Children.Add(new TextBlock
            {
                Text = item.Reason ?? string.Empty,
                Style = (Style)Application.Current.Resources["MutedTextStyle"],
            });
            stack.Children.Add(row);
        }

        ContentPanel.Children.Add(card);
    }

    private Border CreateCard(string title, string badge, Brush badgeBrush, string? sectionKey)
    {
        var stack = new StackPanel { Spacing = 8 };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleBlock = new TextBlock
        {
            Text = title,
            Style = (Style)Application.Current.Resources["SectionTitleStyle"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        header.Children.Add(titleBlock);

        var border = new Border
        {
            Background = badgeBrush,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0),
        };
        border.Child = new TextBlock { Text = badge, FontSize = 11 };
        Grid.SetColumn(border, 1);
        header.Children.Add(border);

        if (!string.IsNullOrWhiteSpace(sectionKey))
        {
            var regenerate = new Button
            {
                Content = "Regenerează",
                Tag = sectionKey,
                VerticalAlignment = VerticalAlignment.Center,
            };
            regenerate.Click += (_, _) => RegenerateRequested?.Invoke(this, (string)regenerate.Tag);
            Grid.SetColumn(regenerate, 2);
            header.Children.Add(regenerate);
        }

        stack.Children.Add(header);
        var card = new Border
        {
            Style = (Style)Application.Current.Resources["CardStyle"],
            Child = stack,
            Margin = new Thickness(0, 0, 0, 2),
        };
        return card;
    }

    private UIElement SourceChips(IReadOnlyList<string>? sourceIds, IReadOnlyDictionary<string, TranscriptSegmentRow> map)
    {
        sourceIds ??= Array.Empty<string>();
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var seen = new HashSet<long>();
        foreach (var id in sourceIds)
        {
            if (!map.TryGetValue(id, out var segment) || !seen.Add(segment.StartMs))
            {
                continue;
            }

            var button = new Button
            {
                Content = AppFormats.Time(segment.StartMs),
                Tag = segment.StartMs,
                Padding = new Thickness(8, 2, 8, 2),
            };
            button.Click += (_, _) =>
            {
                if (button.Tag is long timestamp)
                {
                    SeekRequested?.Invoke(this, timestamp);
                }
            };
            panel.Children.Add(button);
        }

        if (panel.Children.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "fără timestamp sursă",
                Style = (Style)Application.Current.Resources["MutedTextStyle"],
            });
        }

        return panel;
    }

    private static TextBlock Bullet(string text) => new()
    {
        Text = "• " + PlainText(text),
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = true,
    };

    private static TextBlock Paragraph(string text) => new()
    {
        Text = PlainText(text),
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = true,
    };

    private static string PlainText(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = value.Replace("\r\n", "\n");
        text = text.Replace("**", string.Empty).Replace("`", string.Empty);
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.StartsWith('#'))
            {
                line = line.TrimStart('#').TrimStart();
            }

            lines[i] = line;
        }

        return string.Join("\n", lines).Trim();
    }
}
