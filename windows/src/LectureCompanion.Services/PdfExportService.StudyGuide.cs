using System.Text.Json;
using LectureCompanion.Core.Domain.StudyGuide;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace LectureCompanion.Services;

public sealed partial class PdfExportService
{
    public async Task<PdfExportResult> ExportStudyGuideAsync(string lectureId, string jobId, StudyGuidePdfOptions options,
        string outputPath, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        var editor = studyGuideDrafts ?? throw new InvalidDataException("Revizia academică a versiunii v2 nu este disponibilă.");
        var document = await editor.OpenAsync(jobId, ct);
        if (document.Preview.SourceContext?.Snapshot.LectureId != lectureId)
            throw new InvalidDataException("Documentul nu aparține lecției selectate.");
        return await ExportEditedStudyGuideAsync(document, options, outputPath, ct: ct);
    }

    public Task<PdfExportResult> ExportEditedStudyGuideAsync(StudioDocument document, StudyGuidePdfOptions options,
        string outputPath, bool preview = false, CancellationToken ct = default)
    {
        if (!preview && !document.CanPrint)
            throw new InvalidDataException("Documentul este «De verificat». Confirmă evaluarea academică înainte de exportul final.");
        var warnings = document.Warnings.AsEnumerable();
        if (!document.IsAcademicallyApproved)
            warnings = warnings.Append("DE VERIFICAT · Previzualizare pentru revizie academică.");
        return ExportValidatedAsync(document.Preview.SourceContext!.Snapshot.LectureId, document.JobId, document.Version,
            document.Preview, warnings, options, outputPath, preview, ct, document.IsAcademicallyApproved);
    }

    private async Task<PdfExportResult> ExportValidatedAsync(string lectureId, string jobId, int version,
        StudyGuidePreview preview, IEnumerable<string> revisionWarnings, StudyGuidePdfOptions options,
        string outputPath, bool previewOnly, CancellationToken ct, bool approved)
    {
        ArgumentNullException.ThrowIfNull(options);
        var fullPath = NormalizeOutputPath(outputPath);
        var pinned = preview.SourceContext ?? throw new InvalidDataException("Snapshot-ul original nu este disponibil.");
        if (pinned.Snapshot.LectureId != lectureId)
            throw new InvalidDataException("Documentul nu aparține lecției selectate.");
        if (!HasCompleteStudyGuideCoverage(preview))
            throw new InvalidDataException("Exportul cere acoperire integrală și citări verificate în snapshot.");
        var doc = preview.Document.Document;

        var detail = await library.GetLectureDetailAsync(lectureId, ct) ??
            throw new InvalidOperationException("Lecția nu există.");
        var warnings = preview.Result.Warnings.Concat(preview.SourceNotices.Select(notice => $"Snapshot: {notice.Code}.")).Concat(revisionWarnings).ToList();
        if (sourceContext is not null)
        {
            try
            {
                var differences = await sourceContext.InspectSourcesAsync(preview.Result.SnapshotJobId, ct);
                if (differences.Any(item => item.State != StudyGuideSourceState.Unchanged))
                    warnings.Add("Biblioteca diferă de snapshot. PDF-ul reproduce materialele fixate la generare.");
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
            {
                warnings.Add("Versiunile curente ale materialelor nu au putut fi comparate cu snapshot-ul.");
            }
        }

        var theme = PdfTheme.Create(PdfTemplates.StudyGuide, options.AccentColor, detail.Course?.ColorArgb);
        var coverOptions = approved ? options : options with { CoverSubtitle = "DE VERIFICAT · Previzualizare pentru revizie academică" };
        var renderer = new StudyGuideLayout(doc, detail, pinned.CreatedUtc, coverOptions, theme, warnings, approved);
        var pdf = Document.Create(renderer.Compose).WithMetadata(new DocumentMetadata
        {
            Title = doc.Title, Author = "Lecture Companion", Subject = renderer.Course, Language = doc.Language,
            Creator = "Lecture Companion (local)", Producer = "QuestPDF",
            CreationDate = pinned.CreatedUtc, ModifiedDate = pinned.CreatedUtc
        });

        return await WritePdfAsync(lectureId, null, PdfTemplates.StudyGuideV2, JsonSerializer.Serialize(new
        {
            jobId, version, preview.Result.SnapshotJobId, doc.SourceSnapshotHash, doc.SchemaVersion, doc.PromptVersion, options
        }), fullPath, pdf, warnings, strict: true, overwrite: !previewOnly && options.ConfirmOverwrite, ct, recordHistory: !previewOnly);
    }

    internal static bool HasCompleteStudyGuideCoverage(StudyGuidePreview preview) =>
        preview.SourceContext is { } pinned &&
        preview.Document.Document.SourceSnapshotHash == pinned.Snapshot.Sha256 &&
        preview.Document.Windows.All(outcome => outcome.Status == StudyGuideWindowStatus.Processed) &&
        pinned.Materials.All(material => material.Issue is null) &&
        pinned.Snapshot.Fragments.Select(fragment => fragment.Reference.Id).ToHashSet(StringComparer.Ordinal)
            .IsSubsetOf(CourseReferences(preview.Document.Document));

    private static IEnumerable<string> CourseReferences(StudyGuideDocumentV2 doc)
    {
        var blocks = doc.Chapters.SelectMany(chapter => chapter.Blocks).SelectMany(block => block switch
        {
            StudyGuideParagraph paragraph => [paragraph.Content.Provenance],
            StudyGuideCallout callout => [callout.Content.Provenance],
            StudyGuideEquation equation => [equation.Provenance],
            StudyGuideBulletList bullets => bullets.Items.Select(item => item.Provenance),
            StudyGuideNumberedList numbers => numbers.Items.Select(item => item.Provenance),
            _ => Enumerable.Empty<StudyGuideProvenance>()
        });
        return blocks.Concat(doc.KeyPoints.Select(item => item.Provenance))
            .Concat(doc.Definitions.Select(item => item.Provenance))
            .Concat(doc.Formulas.Select(item => item.Provenance))
            .Concat(doc.Examples.Select(item => item.Provenance))
            .Concat(doc.Tables.Select(item => item.Provenance))
            .Concat(doc.Diagrams.Select(item => item.Provenance))
            .Where(item => item.Origin == StudyGuideOrigin.Course)
            .SelectMany(item => item.ReferenceIds);
    }

    private sealed class StudyGuideLayout
    {
        private readonly StudyGuideDocumentV2 _doc;
        private readonly LectureDetailInfo _detail;
        private readonly DateTimeOffset _captured;
        private readonly StudyGuidePdfOptions _options;
        private readonly PdfTheme _theme;
        private readonly bool _approved;
        private readonly IReadOnlyDictionary<string, int> _references;
        private readonly Dictionary<string, SvgImage?> _diagrams;
        private readonly List<PdfOutlineEntry> _outline = [];
        private readonly HashSet<string> _inlineTables;
        private readonly HashSet<string> _inlineDiagrams;

        public StudyGuideLayout(StudyGuideDocumentV2 doc, LectureDetailInfo detail, DateTimeOffset captured,
            StudyGuidePdfOptions options, PdfTheme theme, List<string> warnings, bool approved)
        {
            _doc = doc;
            _detail = detail;
            _captured = captured;
            _options = options;
            _theme = theme;
            _approved = approved;
            _references = doc.References.Select((reference, index) => (reference.Id, Number: index + 1))
                .ToDictionary(item => item.Id, item => item.Number, StringComparer.Ordinal);
            _diagrams = new(StringComparer.Ordinal);
            foreach (var diagram in doc.Diagrams)
            {
                SvgImage? image = null;
                try
                {
                    if (DiagramSvgRenderer.Render(diagram) is { } svg)
                        image = SvgImage.FromText(svg);
                }
                catch (Exception ex) when (ex is DocumentComposeException or ArgumentException or InvalidOperationException)
                {
                    // A graphical layout failure must preserve the validated textual alternative.
                }
                if (image is null)
                    warnings.Add($"Diagrama {diagram.Id} folosește descrierea textuală.");
                _diagrams.Add(diagram.Id, image);
            }

            var blocks = doc.Chapters.SelectMany(chapter => chapter.Blocks).ToArray();
            _inlineTables = blocks.OfType<StudyGuideTableReference>().Select(block => block.TableId).ToHashSet(StringComparer.Ordinal);
            _inlineDiagrams = blocks.OfType<StudyGuideDiagramReference>().Select(block => block.DiagramId).ToHashSet(StringComparer.Ordinal);

            Add(doc.ExecutiveSummary.Length > 0, "summary", "Rezumat");
            Add(doc.LearningObjectives.Length > 0, "objectives", "Obiective de învățare");
            foreach (var chapter in doc.Chapters)
            {
                Add(true, chapter.Id, $"{chapter.Order}. {chapter.Title}");
                for (var index = 0; index < chapter.Blocks.Length; index++)
                    if (chapter.Blocks[index] is StudyGuideHeading heading)
                        Add(true, HeadingAnchor(chapter, index), heading.Content.Text, heading.Level - 1);
            }
            Add(doc.KeyPoints.Length > 0, "key-points", "Idei-cheie");
            Add(doc.Definitions.Length > 0, "definitions", "Definiții");
            Add(doc.Formulas.Length > 0, "formulas", "Formule");
            Add(doc.Examples.Length > 0, "examples", "Exemple practice");
            Add(doc.Tables.Any(table => !_inlineTables.Contains(table.Id)), "tables", "Tabele");
            Add(doc.Diagrams.Any(diagram => !_inlineDiagrams.Contains(diagram.Id)), "diagrams", "Diagrame");
            Add(doc.Conclusions.Length > 0, "conclusions", "Concluzii");
            Add(doc.Glossary.Length > 0, "glossary", "Glosar");
            Add(doc.Uncertain.Length > 0, "uncertain", "De verificat");
            Add(true, "sources", "Surse și trimiteri");

            void Add(bool show, string id, string title, int level = 0)
            {
                if (show)
                    _outline.Add(new(id, title, level));
            }
        }

        internal string Course => _detail.Course?.Title ?? _detail.Lecture.CourseName ?? "Materie neatribuită";

        internal void Compose(IDocumentContainer container)
        {
            Cover(container);
            container.Page(page =>
            {
                ContentPage(page);
                page.Content().PaddingVertical(18).Column(column =>
                {
                    column.Spacing(5);
                    column.Item().PaddingBottom(10).Text("Cuprins").FontSize(27).Bold().FontColor(_theme.Ink);
                    foreach (var entry in _outline)
                    {
                        column.Item().ShowEntire().PaddingLeft(entry.Level * 15).BorderBottom(.5f)
                            .BorderColor(_theme.Line).PaddingBottom(4).Row(row =>
                            {
                                row.RelativeItem().Text(text => text.SectionLink(entry.Title, entry.Section));
                                row.ConstantItem(38).AlignRight().Text(text => text.BeginPageNumberOfSection(entry.Section));
                            });
                    }
                });
            });
            container.Page(page =>
            {
                ContentPage(page);
                page.Content().PaddingVertical(15).Column(Body);
            });
        }

        private void Cover(IDocumentContainer container)
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.DefaultTextStyle(style => style.FontFamily(PdfFont).DisableFontFeature(FontFeatures.StandardLigatures));
                page.Content().Background(_theme.Cover).Padding(54).Column(column =>
                {
                    column.Item().Text("LECTURE COMPANION").FontSize(10).Bold().LetterSpacing(.12f).FontColor(_theme.CoverMuted);
                    column.Item().PaddingTop(100).Text("SUPORT DE CURS").FontSize(12).Bold().LetterSpacing(.14f).FontColor(_theme.CoverMuted);
                    column.Item().PaddingTop(12).Text(_doc.Title).FontSize(34).Bold().LineHeight(1.14f).FontColor(_theme.CoverText);
                    if (!string.IsNullOrWhiteSpace(_options.CoverSubtitle))
                        column.Item().PaddingTop(12).Text(_options.CoverSubtitle).FontSize(14).FontColor(_theme.CoverText);
                    column.Item().PaddingTop(26).LineHorizontal(2).LineColor(_theme.Accent);
                    column.Item().PaddingTop(18).Row(row =>
                    {
                        CoverFact(row, "MATERIE", Course, _theme);
                        CoverFact(row, "LECȚIE", _detail.Lecture.Title, _theme);
                    });
                    if (_detail.Course?.Professor is { Length: > 0 } professor)
                        column.Item().PaddingTop(14).Text(professor).FontSize(11).FontColor(_theme.CoverText);
                    column.Item().PaddingTop(7).Text($"Snapshot · {_captured.ToString("d MMMM yyyy", Romanian)} · Document v{_doc.SchemaVersion}")
                        .FontSize(9).FontColor(_theme.CoverMuted);
                    column.Item().PaddingTop(28).Row(row =>
                    {
                        Badge(row, "Din curs", _theme.Course, dark: true);
                        row.ConstantItem(7);
                        Badge(row, "Explicație AI", _theme.Ai, dark: true);
                        row.ConstantItem(7);
                        Badge(row, "De verificat", _theme.Verify, dark: true);
                    });
                });
            });
        }

        private void ContentPage(PageDescriptor page)
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(47);
            page.MarginVertical(39);
            page.DefaultTextStyle(style => style.FontFamily(PdfFont).FontSize(10.2f).LineHeight(1.42f)
                .FontColor(_theme.Ink).DisableFontFeature(FontFeatures.StandardLigatures));
            ComposeHeaderAndFooter(page, Course, _detail.Lecture.Title, "Suport de curs v2",
                _options.FooterNote ?? "Lecture Companion · AI Studio", _theme);
        }

        private void Body(ColumnDescriptor column)
        {
            RenderSection(column, "summary", "Rezumat", _doc.ExecutiveSummary, TextBlock);
            RenderSection(column, "objectives", "Obiective de învățare", _doc.LearningObjectives, TextBlock);
            foreach (var chapter in _doc.Chapters)
            {
                Heading(column, chapter.Id, $"{chapter.Order}. {chapter.Title}", 19);
                if (chapter.Intro is { } intro)
                    TextBlock(column, intro);
                if (!chapter.ReferenceIds.IsEmpty)
                    column.Item().PaddingBottom(5).Text(text => Citations(text, chapter.ReferenceIds));
                for (var index = 0; index < chapter.Blocks.Length; index++)
                {
                    switch (chapter.Blocks[index])
                    {
                        case StudyGuideParagraph paragraph: TextBlock(column, paragraph.Content); break;
                        case StudyGuideHeading heading:
                            Heading(column, HeadingAnchor(chapter, index), heading.Content.Text, heading.Level == 2 ? 14 : 12);
                            Origin(column.Item().PaddingBottom(4), heading.Content.Provenance);
                            break;
                        case StudyGuideBulletList bullets: List(column, bullets.Items, false); break;
                        case StudyGuideNumberedList numbers: List(column, numbers.Items, true); break;
                        case StudyGuideCallout callout:
                            column.Item().PaddingBottom(8).BorderLeft(2).BorderColor(_theme.AccentFor(callout.Content.Provenance.Label))
                                .PaddingLeft(10).Column(card =>
                                {
                                    if (callout.Title is { Length: > 0 } title)
                                        card.Item().Text(title).Bold();
                                    TextBlock(card, callout.Content);
                                });
                            break;
                        case StudyGuideEquation formula:
                            Formula(column, formula.PlainText, formula.Variables, formula.Provenance);
                            break;
                        case StudyGuideTableReference table:
                            Table(column, _doc.Tables.Single(item => item.Id == table.TableId)); break;
                        case StudyGuideDiagramReference figure:
                            Diagram(column, _doc.Diagrams.Single(item => item.Id == figure.DiagramId)); break;
                    }
                }
            }

            RenderSection(column, "key-points", "Idei-cheie", _doc.KeyPoints, TextBlock);
            RenderSection(column, "definitions", "Definiții", _doc.Definitions, Definition);
            RenderSection(column, "formulas", "Formule", _doc.Formulas, (section, formula) =>
            {
                section.Item().EnsureSpace(75).Text(formula.Name).Bold();
                Formula(section, formula.PlainText, formula.Variables, formula.Provenance, formula.Conditions);
            });
            RenderSection(column, "examples", "Exemple practice", _doc.Examples, Example);
            RenderSection(column, "tables", "Tabele", _doc.Tables.Where(item => !_inlineTables.Contains(item.Id)).ToArray(), Table);
            RenderSection(column, "diagrams", "Diagrame", _doc.Diagrams.Where(item => !_inlineDiagrams.Contains(item.Id)).ToArray(), Diagram);
            RenderSection(column, "conclusions", "Concluzii", _doc.Conclusions, TextBlock);
            RenderSection(column, "glossary", "Glosar", _doc.Glossary, Definition);
            RenderSection(column, "uncertain", "De verificat", _doc.Uncertain, (section, item) =>
            {
                TextBlock(section, new(item.Text, item.Provenance));
                section.Item().PaddingBottom(8).Text(item.Reason).Italic().FontColor(_theme.Muted);
            });
            column.Item().ShowEntire().Column(section =>
            {
                Heading(section, "sources", "Surse și trimiteri", 19);
                for (var index = 0; index < Math.Min(2, _doc.References.Length); index++)
                    Reference(section, index);
            });
            for (var index = 2; index < _doc.References.Length; index++)
                Reference(column, index);
        }

        private void Reference(ColumnDescriptor column, int index)
        {
            var reference = _doc.References[index];
            column.Item().ShowEntire().Section(SourceAnchor(index + 1)).PaddingBottom(9).Text(text =>
            {
                text.Span($"[{index + 1}] {reference.DisplayName}").Bold();
                text.Span($" · {Location(reference.Locator)}").FontColor(_theme.Muted);
            });
        }

        private void RenderSection<T>(ColumnDescriptor column, string id, string title, IReadOnlyList<T> items,
            Action<ColumnDescriptor, T> render)
        {
            if (items.Count == 0)
                return;
            Heading(column, id, title, 19);
            foreach (var item in items)
                render(column, item);
        }

        private void Heading(ColumnDescriptor column, string id, string title, float size)
        {
            column.Item().PaddingTop(9).EnsureSpace(size + 34).Section(id).PaddingBottom(5)
                .Text(title).FontSize(size).Bold().FontColor(_theme.Ink);
        }

        private void TextBlock(ColumnDescriptor column, StudyGuideText item)
        {
            Origin(column.Item().EnsureSpace(28), item.Provenance);
            column.Item().PaddingTop(2).PaddingBottom(6).Text(item.Text);
        }

        private void List(ColumnDescriptor column, IReadOnlyList<StudyGuideText> items, bool numbered)
        {
            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                var marker = numbered ? $"{index + 1}." : "•";
                column.Item().Row(row =>
                {
                    row.ConstantItem(24).Text(marker).FontColor(_theme.Accent).Bold();
                    row.RelativeItem().Column(content => TextBlock(content, item));
                });
            }
        }

        private void Definition(ColumnDescriptor column, StudyGuideDefinition item)
        {
            column.Item().EnsureSpace(51).Text(item.Term).Bold();
            TextBlock(column, new(item.Definition, item.Provenance));
        }

        private void Formula(ColumnDescriptor column, string plain, IReadOnlyList<StudyGuideVariable> variables,
            StudyGuideProvenance provenance, string? conditions = null)
        {
            column.Item().EnsureSpace(65).PaddingBottom(9).BorderLeft(2).BorderColor(_theme.Accent)
                .Background(_theme.Card).Padding(10).Column(card =>
                {
                    Origin(card.Item(), provenance);
                    card.Item().PaddingVertical(4).Text(plain).FontSize(14).SemiBold();
                    foreach (var variable in variables)
                        card.Item().Text(text =>
                        {
                            text.Span(variable.Symbol).Bold();
                            text.Span($" — {variable.Meaning}");
                            if (!string.IsNullOrWhiteSpace(variable.Unit))
                                text.Span($" ({variable.Unit})");
                        });
                    if (!string.IsNullOrWhiteSpace(conditions))
                        card.Item().Text(conditions).Italic();
                });
        }

        private void Example(ColumnDescriptor column, StudyGuideExample item)
        {
            column.Item().EnsureSpace(62).Text(item.Title).Bold();
            Origin(column.Item(), item.Provenance);
            if (!string.IsNullOrWhiteSpace(item.Context))
                column.Item().Text(item.Context);
            for (var index = 0; index < item.Steps.Length; index++)
                column.Item().PaddingLeft(12).Text($"{index + 1}. {item.Steps[index]}");
            if (!string.IsNullOrWhiteSpace(item.Result))
                column.Item().Text(item.Result).SemiBold();
            column.Item().PaddingBottom(9).Text(item.Explanation);
        }

        private void Table(ColumnDescriptor column, StudyGuideTable item)
        {
            column.Item().EnsureSpace(90).PaddingTop(5).Text(item.Title).FontSize(12).Bold();
            Origin(column.Item().PaddingBottom(4), item.Provenance);
            if (item.Caption is { Length: > 0 })
                column.Item().PaddingBottom(5).Text(item.Caption).Italic();
            column.Item().PaddingBottom(10).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    foreach (var _ in item.Columns)
                        columns.RelativeColumn();
                });
                table.Header(header =>
                {
                    foreach (var text in item.Columns)
                        Cell(header.Cell(), text, true);
                });
                foreach (var (row, index) in item.Rows.Select((row, index) => (row, index)))
                {
                    var keepRow = item.Columns.Length <= 5 && row.All(text => text.Count(character => character == '\n') < 24);
                    foreach (var cell in row)
                        Cell(table.Cell(), cell, false, index % 2 == 0, keepRow);
                }
            });
        }

        private void Cell(IContainer cell, string text, bool header, bool shaded = false, bool keep = false)
        {
            if (keep)
                cell = cell.ShowEntire();
            cell = cell.BorderBottom(.55f).BorderColor(_theme.Line)
                .Background(header || shaded ? _theme.Card : Colors.White).Padding(5);
            var style = cell.Text(text).FontSize(9);
            if (header)
                style.Bold();
        }

        private void Diagram(ColumnDescriptor column, StudyGuideDiagram diagram)
        {
            var compact = diagram.Nodes.Length <= 7 && diagram.Edges.Length <= 8 &&
                diagram.Nodes.Sum(node => node.Label.Length) + diagram.Edges.Sum(edge => edge.Label?.Length ?? 0) <= 460;
            column.Item().ShowEntire().PaddingTop(8).Column(figure =>
            {
                figure.Item().Text(diagram.Title).FontSize(12).Bold();
                Origin(figure.Item().PaddingBottom(4), diagram.Provenance);
                if (_diagrams[diagram.Id] is { } image)
                    figure.Item().Svg(image).FitWidth();
                figure.Item().PaddingBottom(4).Text(diagram.AltText).Italic();
                if (compact)
                    DiagramLegend(figure, diagram);
            });
            if (!compact)
            {
                column.Item().EnsureSpace(45).PaddingTop(3).Text($"Legendă · {diagram.Title}").FontSize(9).Bold();
                DiagramLegend(column, diagram);
            }
        }

        private static void DiagramLegend(ColumnDescriptor column, StudyGuideDiagram diagram)
        {
            column.Item().PaddingBottom(2).Text(string.Join(" · ", diagram.Nodes.Select((node, index) => $"{index + 1}. {node.Label}"))).FontSize(9);
            var positions = diagram.Nodes.Select((node, index) => (node.Id, Index: index + 1)).ToDictionary(item => item.Id, item => item.Index);
            column.Item().PaddingBottom(7).Text(string.Join(" · ", diagram.Edges.Select(edge =>
                $"{positions[edge.From]} → {positions[edge.To]}" + (edge.Label is { Length: > 0 } label ? $" ({label})" : "")))).FontSize(9);
        }

        private void Origin(IContainer container, StudyGuideProvenance provenance) => container.Text(text =>
        {
            text.Span(!_approved && provenance.Origin != StudyGuideOrigin.Verify
                ? provenance.Label + " · De verificat" : provenance.Label).FontSize(8).SemiBold().FontColor(_theme.AccentFor(provenance.Label));
            Citations(text, provenance.ReferenceIds);
        });

        private void Citations(TextDescriptor text, IEnumerable<string> ids)
        {
            foreach (var id in ids.Distinct(StringComparer.Ordinal))
            {
                var number = _references[id];
                text.SectionLink($" [{number}]", SourceAnchor(number)).FontSize(8).FontColor(_theme.Accent);
            }
        }

        private static string SourceAnchor(int number) => FormattableString.Invariant($"reference-{number}");
        private static string HeadingAnchor(StudyGuideChapter chapter, int index) => $"{chapter.Id}-heading-{index}";

        private static string PreciseTime(long milliseconds) => milliseconds % 1000 == 0
            ? FormatTime(milliseconds)
            : FormattableString.Invariant($"{FormatTime(milliseconds)}.{milliseconds % 1000:000}");

        private static string Location(StudyGuideSourceLocator locator) => locator switch
        {
            StudyGuideTranscriptLocator transcript => $"Transcriere, {PreciseTime(transcript.StartMs)} – {PreciseTime(transcript.EndMs)}",
            StudyGuidePageLocator pdf => $"PDF, pagina {pdf.Page}",
            StudyGuideSlideLocator slide => $"Prezentare, diapozitivul {slide.Slide}",
            StudyGuideAttachmentLocator file => $"Atașament, {file.SectionId}",
            StudyGuideNoteLocator note => note.TimestampMs is { } stamp ? $"Notiță, {PreciseTime(stamp)}" : "Notiță",
            StudyGuideBookmarkLocator bookmark => $"Marcaj, {PreciseTime(bookmark.TimestampMs)}",
            _ => throw new InvalidDataException("Locator de sursă necunoscut.")
        };
    }
}
