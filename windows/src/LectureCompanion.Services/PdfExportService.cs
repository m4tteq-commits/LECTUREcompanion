using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using UglyToad.PdfPig;

namespace LectureCompanion.Services;

/// <summary>
/// Offline PDF export. The document is built only from the saved lesson and
/// transcript. AI synthesis is labelled "Explicație AI", grounded material is
/// labelled "Din curs", and unsourced items are labelled "De verificat".
/// </summary>
public sealed partial class PdfExportService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    ILibraryService library,
    ITranscriptService transcripts,
    IStudyService study,
    StudyGuideContextBuilder? sourceContext = null,
    StudyGuideDraftService? studyGuideDrafts = null) : IPdfExportService
{
    private const string PdfFont = "Noto Sans";
    private static readonly CultureInfo Romanian = CultureInfo.GetCultureInfo("ro-RO");

    static PdfExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var assembly = typeof(PdfExportService).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(name => name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            if (stream is not null)
            {
                FontManager.RegisterFont(stream);
            }
        }
    }

    public async Task<PdfExportResult> ExportAsync(
        string lectureId,
        PdfExportOptions options,
        string outputPath,
        CancellationToken ct = default)
    {
        if (options.Template == PdfTemplates.StudyGuideV2)
            throw new ArgumentException("Exportul v2 necesită ID-ul generării validate.", nameof(options));
        var fullPath = NormalizeOutputPath(outputPath);

        var detail = await library.GetLectureDetailAsync(lectureId, ct)
                     ?? throw new InvalidOperationException("Lecția nu există.");
        var lesson = await transcripts.GetLatestLessonAsync(lectureId, ct);
        if (lesson?.Document is null)
        {
            throw new InvalidOperationException("Lecția AI nu este generată încă. Generează lecția înainte de export.");
        }

        var transcript = await transcripts.GetTranscriptAsync(lesson.Generation.TranscriptId, ct);
        var materials = await study.GetMaterialsAsync(lectureId, ct);
        var sections = options.EffectiveSections();
        var content = PdfContent.From(lesson.Document, detail.Lecture.Title);
        var warnings = new List<string>();
        if (sections.Contains(PdfSections.Transcript) && transcript is null)
        {
            warnings.Add("Transcrierea lipsește; anexa cu transcriere a fost omisă.");
        }

        if (sections.Contains(PdfSections.Flashcards) && materials.Flashcards.Count == 0)
        {
            warnings.Add("Nu există flashcards; secțiunea a fost omisă.");
        }

        if (sections.Contains(PdfSections.Quiz) && materials.Quizzes.Count == 0)
        {
            warnings.Add("Nu există quiz-uri; secțiunea a fost omisă.");
        }

        var document = new PdfDocumentModel(detail, lesson, transcript, materials, options, sections, content);
        var outline = BuildOutline(document);
        var theme = PdfTheme.Create(options.Template, options.AccentColor, detail.Course?.ColorArgb);
        var timestamps = transcript?.Segments.ToDictionary(s => s.Id, s => s.StartMs, StringComparer.Ordinal)
                         ?? new Dictionary<string, long>(StringComparer.Ordinal);

        return await WritePdfAsync(lectureId, lesson.Generation.Id, PdfTemplates.Normalize(options.Template),
            JsonSerializer.Serialize(options), fullPath, Document.Create(container =>
            {
                ComposeCover(container, document, theme);
                ComposeTableOfContents(container, document, theme, outline);
                ComposeBody(container, document, theme, timestamps);
            }).WithMetadata(new DocumentMetadata
            {
                Title = document.CoverTitle,
                Author = "Lecture Companion",
                Subject = document.CourseName,
                Keywords = $"curs, {document.CourseName}, {document.LectureTitle}, {PdfTemplates.Label(document.Template)}",
                Creator = "Lecture Companion (local)",
                Producer = "QuestPDF",
                Language = "ro-RO",
                CreationDate = DateTimeOffset.Now,
                ModifiedDate = DateTimeOffset.Now,
            }), warnings, strict: false, overwrite: true, ct);
    }

    private static string NormalizeOutputPath(string outputPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var fullPath = Path.GetFullPath(outputPath);
        return string.Equals(Path.GetExtension(fullPath), ".pdf", StringComparison.OrdinalIgnoreCase)
            ? fullPath : fullPath + ".pdf";
    }

    private readonly SemaphoreSlim _typedPublication = new(1, 1);

    private async Task<PdfExportResult> WritePdfAsync(string lectureId, string? lessonGenerationId,
        string template, string optionsJson, string fullPath, IDocument document, List<string> warnings,
        bool strict, bool overwrite, CancellationToken ct, bool recordHistory = true)
    {
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        if (!overwrite && File.Exists(fullPath))
            throw new IOException("Fișierul există. Pentru înlocuire trebuie confirmare explicită.");

        var temporary = $"{fullPath}.{Guid.NewGuid():N}.part";
        string? backup = null;
        var moved = false;
        try
        {
            document.GeneratePdf(temporary);
            var verified = VerifyPdf(temporary, out var pages, out var diagnostic, requireTextOnEveryPage: strict);
            if (!verified)
            {
                var message = diagnostic ?? "PDF-ul generat nu a trecut verificarea.";
                if (strict)
                    throw new InvalidDataException(message);
                warnings.Add(message);
            }

            var size = new FileInfo(temporary).Length;
            var sha = await ComputeSha256Async(temporary, ct);
            if (strict)
                await _typedPublication.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                if (strict && overwrite && File.Exists(fullPath))
                {
                    backup = $"{fullPath}.{Guid.NewGuid():N}.rollback";
                    File.Replace(temporary, fullPath, backup);
                }
                else
                {
                    File.Move(temporary, fullPath, overwrite: !strict && overwrite);
                }
                moved = true;
                if (!recordHistory)
                    return new(fullPath, Path.GetFileName(fullPath), size, sha, pages, verified, warnings);

                // Finish persisting once the file has been published, even if cancellation arrives after the move.
                await using var db = await factory.CreateDbContextAsync(strict ? CancellationToken.None : ct);
                db.PdfExports.Add(new PdfExportEntity
                {
                    Id = UuidV7.NewId(), LectureId = lectureId, LessonGenerationId = lessonGenerationId,
                    Template = template, FileName = Path.GetFileName(fullPath), FilePath = fullPath, SizeBytes = size,
                    Sha256 = sha, PageCount = pages, OptionsJson = optionsJson,
                    CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                });
                await db.SaveChangesAsync(strict ? CancellationToken.None : ct);
                DeleteExportScratch(backup);
            }
            catch
            {
                if (strict && moved)
                {
                    if (backup is not null)
                        File.Move(backup, fullPath, overwrite: true);
                    else
                        File.Delete(fullPath);
                }
                throw;
            }
            finally
            {
                if (strict)
                    _typedPublication.Release();
            }

            return new(fullPath, Path.GetFileName(fullPath), size, sha, pages, verified, warnings);
        }
        finally
        {
            DeleteExportScratch(temporary);
        }
    }

    private static void DeleteExportScratch(string? path)
    {
        if (path is null)
            return;
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public async Task<IReadOnlyList<PdfExportEntity>> GetHistoryAsync(
        string lectureId,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.PdfExports.AsNoTracking()
            .Where(e => e.LectureId == lectureId)
            .OrderByDescending(e => e.CreatedAt)
            .Take(50)
            .ToListAsync(ct);
    }

    public string SuggestFileName(string lectureTitle, string template)
    {
        var safe = Regex.Replace(lectureTitle, @"[<>:""/\\|?*\x00-\x1F]", " ").Trim();
        if (safe.Length == 0)
        {
            safe = "lectie";
        }

        if (safe.Length > 80)
        {
            safe = safe[..80].Trim();
        }

        var suffix = template switch
        {
            PdfTemplates.StudyGuide or PdfTemplates.StudyGuideV2 => "material-studiu",
            PdfTemplates.ExamSheet => "fisa-examen",
            _ => "notite",
        };
        return $"{safe} - {suffix}.pdf";
    }

    private static bool VerifyPdf(string path, out int pageCount, out string? warning,
        bool requireTextOnEveryPage = false)
    {
        pageCount = 0;
        warning = null;
        try
        {
            using var pdf = PdfDocument.Open(path);
            pageCount = pdf.NumberOfPages;
            var pages = pdf.GetPages().ToArray();
            if (requireTextOnEveryPage && pages.Any(page => !page.GetWords().Any(word =>
                    word.BoundingBox.Bottom > 63 && word.BoundingBox.Top < (double)page.Height - 63)))
            {
                warning = "O pagină nu conține text extractibil în zona de conținut.";
                return false;
            }
            var text = string.Concat(pages.Select(page => page.Text));
            if (pageCount == 0)
            {
                warning = "PDF-ul are zero pagini.";
                return false;
            }

            if (text.Contains('\uFFFD'))
            {
                warning = "Textul extras conține caractere necunoscute; verifică fontul și diacriticele.";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            warning = $"PDF-ul nu poate fi deschis: {ex.Message}";
            return false;
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static IReadOnlyList<PdfOutlineEntry> BuildOutline(PdfDocumentModel document)
    {
        var entries = new List<PdfOutlineEntry>();
        var content = document.Content;
        foreach (var section in document.Sections)
        {
            switch (section)
            {
                case PdfSections.Summary when content.ExecutiveSummary.Count > 0:
                    entries.Add(new("summary", "Rezumat", 0));
                    break;
                case PdfSections.Objectives when content.LearningObjectives.Count > 0:
                    entries.Add(new("objectives", "Obiective de învățare", 0));
                    break;
                case PdfSections.Chapters:
                    for (var i = 0; i < content.Chapters.Count; i++)
                    {
                        var chapter = content.Chapters[i];
                        entries.Add(new($"chapter-{i}", chapter.Title, 0));
                        var subIndex = 0;
                        foreach (var heading in PdfMarkdown.Subheadings(chapter.ContentMd))
                        {
                            entries.Add(new($"chapter-{i}-sub-{subIndex++}", heading, 1));
                        }
                    }

                    break;
                case PdfSections.KeyPoints when content.KeyPoints.Count > 0:
                    entries.Add(new("keyPoints", "Concepte importante", 0));
                    break;
                case PdfSections.Definitions when content.Definitions.Count > 0:
                    entries.Add(new("definitions", "Definiții", 0));
                    break;
                case PdfSections.Formulas when content.Formulas.Count > 0:
                    entries.Add(new("formulas", "Formule", 0));
                    break;
                case PdfSections.Units when UnitExtractor.Extract(document.Lesson.Document!).Count > 0:
                    entries.Add(new("units", "Unități de măsură", 0));
                    break;
                case PdfSections.Examples when content.Examples.Count > 0:
                    entries.Add(new("examples", "Exemple din curs", 0));
                    break;
                case PdfSections.AiExamples when content.AiExamples.Count > 0:
                    entries.Add(new("aiExamples", "Explicații și exemple AI", 0));
                    break;
                case PdfSections.Conclusions when content.Conclusions.Count > 0:
                    entries.Add(new("conclusions", "Concluzii", 0));
                    break;
                case PdfSections.Review when content.OpenQuestions.Count > 0 || content.ExamNotes.Count > 0:
                    entries.Add(new("review", "Recapitulare", 0));
                    break;
                case PdfSections.Glossary when content.Glossary.Count > 0:
                    entries.Add(new("glossary", PdfSections.Label(PdfSections.Glossary), 0));
                    break;
                case PdfSections.Uncertain when content.Uncertain.Count > 0:
                    entries.Add(new("uncertain", PdfSections.Label(PdfSections.Uncertain), 0));
                    break;
                case PdfSections.Transcript when document.Transcript is not null:
                    entries.Add(new("transcript", "Transcriere integrală", 0));
                    break;
                case PdfSections.Flashcards when document.Materials.Flashcards.Count > 0:
                    entries.Add(new("flashcards", "Flashcards", 0));
                    break;
                case PdfSections.Quiz when document.Materials.Quizzes.Count > 0:
                    entries.Add(new("quiz", "Quiz de verificare", 0));
                    break;
            }
        }

        return entries;
    }

    private static void ComposeCover(IDocumentContainer container, PdfDocumentModel document, PdfTheme theme)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(0);
            page.DefaultTextStyle(x => x.FontFamily(PdfFont).DisableFontFeature(FontFeatures.StandardLigatures));
            page.Content().Background(theme.Cover).Padding(58).Column(column =>
            {
                column.Item().Row(row =>
                {
                    row.RelativeItem().Text(text =>
                    {
                        text.Span("Lecture Companion").FontColor(theme.CoverText).FontSize(11).Bold();
                    });
                    row.ConstantItem(130).AlignRight().Text(PdfTemplates.Label(document.Template))
                        .FontFamily(PdfFont).FontColor(theme.CoverMuted).FontSize(10);
                });

                column.Item().PaddingTop(125).Text("SUPORT DE CURS")
                    .FontFamily(PdfFont).FontColor(theme.CoverMuted).FontSize(11).Bold().LetterSpacing(0.16f);
                column.Item().PaddingTop(10).Text(document.CoverTitle)
                    .FontFamily(PdfFont).FontColor(Colors.White).FontSize(34).Bold().LineHeight(1.15f);
                if (!string.IsNullOrWhiteSpace(document.CoverSubtitle))
                {
                    column.Item().PaddingTop(10).Text(document.CoverSubtitle)
                        .FontFamily(PdfFont).FontColor(theme.CoverText).FontSize(15).LineHeight(1.35f);
                }

                column.Item().PaddingTop(26).LineHorizontal(2, Unit.Point).LineColor(theme.Accent);
                column.Item().PaddingTop(24).Row(row =>
                {
                    CoverFact(row, "MATERIE", document.CourseName, theme);
                    CoverFact(row, "DATA", document.DateText, theme);
                    CoverFact(row, "DURATĂ", document.DurationText, theme);
                });

                column.Item().Extend().AlignBottom().Column(footer =>
                {
                    footer.Item().Text("Proveniența informațiilor").FontFamily(PdfFont)
                        .FontColor(theme.CoverMuted).FontSize(9).Bold();
                    footer.Item().PaddingTop(7).Row(row =>
                    {
                        Badge(row, "Din curs", theme.Course, dark: true);
                        row.ConstantItem(8);
                        Badge(row, "Explicație AI", theme.Ai, dark: true);
                        row.ConstantItem(8);
                        Badge(row, "De verificat", theme.Verify, dark: true);
                    });
                    footer.Item().PaddingTop(12).Text(
                            "Sinteza și explicațiile marcate „Explicație AI” nu sunt afirmații directe ale profesorului. " +
                            "Elementele fără sursă sunt marcate „De verificat”.")
                        .FontFamily(PdfFont).FontColor(theme.CoverMuted).FontSize(9).LineHeight(1.35f);
                    footer.Item().PaddingTop(8).Text(
                            $"Generat local · {document.GeneratedAtText} · {document.ModelId} · nivel {document.Level}")
                        .FontFamily(PdfFont).FontColor(theme.CoverMuted).FontSize(8.5f);
                    footer.Item().PaddingTop(2).Text("Fără cloud, fără telemetrie · Lecture Companion")
                        .FontFamily(PdfFont).FontColor(theme.CoverMuted).FontSize(8.5f);
                });
            });
        });
    }

    private static void CoverFact(RowDescriptor row, string label, string value, PdfTheme theme)
    {
        row.RelativeItem().Column(column =>
        {
            column.Item().Text(label).FontFamily(PdfFont).FontColor(theme.CoverMuted)
                .FontSize(8).Bold().LetterSpacing(0.12f);
            column.Item().PaddingTop(3).Text(value).FontFamily(PdfFont)
                .FontColor(Colors.White).FontSize(11).LineHeight(1.3f);
        });
    }

    private static void ComposeTableOfContents(
        IDocumentContainer container,
        PdfDocumentModel document,
        PdfTheme theme,
        IReadOnlyList<PdfOutlineEntry> outline)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(2.1f, Unit.Centimetre);
            page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(10).LineHeight(1.4f).DisableFontFeature(FontFeatures.StandardLigatures));
            ComposeHeaderAndFooter(page, document, theme);
            page.Content().Column(column =>
            {
                column.Item().Text("Cuprins").FontFamily(PdfFont).FontColor(theme.Ink).FontSize(24).Bold();
                column.Item().PaddingTop(4).LineHorizontal(2, Unit.Point).LineColor(theme.Accent);
                column.Item().PaddingTop(20);
                if (outline.Count == 0)
                {
                    column.Item().Text("Documentul nu conține secțiuni selectate.")
                        .FontFamily(PdfFont).FontColor(theme.Muted);
                    return;
                }

                foreach (var entry in outline)
                {
                    column.Item().PaddingBottom(5).Row(row =>
                    {
                        row.RelativeItem().PaddingLeft(entry.Level * 14)
                            .BorderBottom(0.5f).BorderColor(theme.Line).PaddingBottom(3)
                            .Text(text =>
                            {
                                text.DefaultTextStyle(x => x.FontFamily(PdfFont)
                                    .FontSize(entry.Level == 0 ? 10.5f : 9.5f)
                                    .FontColor(entry.Level == 0 ? theme.Ink : theme.Muted));
                                text.SectionLink(entry.Title, entry.Section);
                            });
                        row.ConstantItem(42).AlignRight().BorderBottom(0.5f).BorderColor(theme.Line)
                            .PaddingBottom(3).Text(text =>
                            {
                                text.DefaultTextStyle(x => x.FontFamily(PdfFont)
                                    .FontSize(9.5f).FontColor(theme.Muted));
                                text.BeginPageNumberOfSection(entry.Section);
                            });
                    });
                }

                column.Item().PaddingTop(18).Border(1).BorderColor(theme.Line).Background(theme.Card)
                    .Padding(10).Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f)
                            .FontColor(theme.Muted).LineHeight(1.35f));
                        text.Span("Legendă: ").Bold();
                        text.Span("„Din curs” = informație cu sursă în transcriere; ");
                        text.Span("„Explicație AI” = sinteză sau exemplu generat local; ");
                        text.Span("„De verificat” = element fără sursă identificată.");
                    });
            });
        });
    }

    private static void ComposeBody(
        IDocumentContainer container,
        PdfDocumentModel document,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(2.1f, Unit.Centimetre);
            page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(10).LineHeight(1.42f).DisableFontFeature(FontFeatures.StandardLigatures));
            ComposeHeaderAndFooter(page, document, theme);
            page.Content().Column(column =>
            {
                column.Spacing(8);
                var first = true;
                var content = document.Content;
                foreach (var section in document.Sections)
                {
                    switch (section)
                    {
                        case PdfSections.Summary when content.ExecutiveSummary.Count > 0:
                            SectionStart(column, ref first, "summary", "Rezumat", "Explicație AI", theme);
                            RenderStringList(column, content.ExecutiveSummary, theme);
                            break;
                        case PdfSections.Objectives when content.LearningObjectives.Count > 0:
                            SectionStart(column, ref first, "objectives", "Obiective de învățare", "Explicație AI", theme);
                            RenderNumberedList(column, content.LearningObjectives, theme);
                            break;
                        case PdfSections.Chapters:
                            for (var i = 0; i < content.Chapters.Count; i++)
                            {
                                var spacing = first ? 0 : 14;
                                first = false;
                                var index = i;
                                column.Item().EnsureSpace(135).PaddingTop(spacing).Section($"chapter-{index}").Element(c =>
                                    RenderChapter(c, content.Chapters[index], index, theme, timestamps,
                                        document.Sections.Contains(PdfSections.Transcript)));
                            }

                            break;
                        case PdfSections.KeyPoints when content.KeyPoints.Count > 0:
                        {
                            var items = content.KeyPoints
                                .Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Text))
                                .ToList();
                            CardSection(column, ref first, "keyPoints", "Concepte importante",
                                "Din curs / De verificat", theme, items,
                                (c, item) => RenderSourcedList(c, [item], theme, timestamps));
                            break;
                        }
                        case PdfSections.Definitions when content.Definitions.Count > 0:
                            CardSection(column, ref first, "definitions", "Definiții", "Din curs", theme,
                                content.Definitions,
                                (c, item) => RenderDefinition(c, item, theme, timestamps));
                            break;
                        case PdfSections.Formulas when content.Formulas.Count > 0:
                            CardSection(column, ref first, "formulas", "Formule", "Din curs", theme,
                                content.Formulas,
                                (c, item) => RenderFormula(c, item, theme, timestamps));
                            break;
                        case PdfSections.Units:
                        {
                            var units = UnitExtractor.Extract(document.Lesson.Document!);
                            CardSection(column, ref first, "units", "Unități de măsură", "Din curs", theme,
                                units,
                                (c, item) => RenderUnit(c, item, theme, timestamps));
                            break;
                        }
                        case PdfSections.Examples when content.Examples.Count > 0:
                        {
                            var items = content.Examples
                                .Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Text))
                                .ToList();
                            CardSection(column, ref first, "examples", "Exemple din curs", "Din curs", theme,
                                items,
                                (c, item) => RenderSourcedList(c, [item], theme, timestamps));
                            break;
                        }
                        case PdfSections.AiExamples when content.AiExamples.Count > 0:
                        {
                            var items = content.AiExamples
                                .Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Text))
                                .ToList();
                            CardSection(column, ref first, "aiExamples", "Explicații și exemple AI",
                                "Explicație AI", theme, items,
                                (c, item) => RenderSourcedList(c, [item], theme, timestamps));
                            break;
                        }
                        case PdfSections.Conclusions when content.Conclusions.Count > 0:
                            SectionStart(column, ref first, "conclusions", "Concluzii", "Explicație AI", theme);
                            RenderStringList(column, content.Conclusions, theme);
                            break;
                        case PdfSections.Glossary when content.Glossary.Count > 0:
                            SectionStart(column, ref first, "glossary", PdfSections.Label(PdfSections.Glossary), "Explicație AI", theme);
                            foreach (var entry in content.Glossary)
                            {
                                column.Item().Text(text =>
                                {
                                    text.Span(entry.Term).SemiBold();
                                    text.Span($"  {entry.Definition}");
                                });
                            }
                            break;
                        case PdfSections.Uncertain when content.Uncertain.Count > 0:
                            CardSection(column, ref first, "uncertain", PdfSections.Label(PdfSections.Uncertain),
                                "De verificat", theme, content.Uncertain, (section, item) =>
                            {
                                section.Item().EnsureSpace(44).PaddingTop(4).Column(note =>
                                {
                                    note.Item().Text(item.Text).SemiBold();
                                    note.Item().Text(item.Reason).FontSize(9).FontColor(theme.Muted);
                                });
                            });
                            break;
                        case PdfSections.Review when content.OpenQuestions.Count > 0 || content.ExamNotes.Count > 0:
                            SectionStart(column, ref first, "review", "Recapitulare", "Explicație AI", theme);
                            if (content.OpenQuestions.Count > 0)
                            {
                                column.Item().Text("Întrebări de recapitulare").FontFamily(PdfFont)
                                    .FontColor(theme.Ink).FontSize(11).Bold();
                                RenderNumberedList(column, content.OpenQuestions, theme);
                            }

                            if (content.ExamNotes.Count > 0)
                            {
                                column.Item().PaddingTop(5).Text("Note de examen").FontFamily(PdfFont)
                                    .FontColor(theme.Ink).FontSize(11).Bold();
                                RenderStringList(column, content.ExamNotes, theme);
                            }

                            break;
                        case PdfSections.Transcript when document.Transcript is not null:
                            column.Item().EnsureSpace(105).PaddingTop(first ? 0 : 14).Section("transcript").Element(c =>
                                RenderTranscript(c, document.Transcript, theme));
                            first = false;
                            break;
                        case PdfSections.Flashcards when document.Materials.Flashcards.Count > 0:
                            column.Item().EnsureSpace(105).PaddingTop(first ? 0 : 14).Section("flashcards").Element(c =>
                                RenderFlashcards(c, document.Materials.Flashcards, theme, timestamps));
                            first = false;
                            break;
                        case PdfSections.Quiz when document.Materials.Quizzes.Count > 0:
                            column.Item().EnsureSpace(105).PaddingTop(first ? 0 : 14).Section("quiz").Element(c =>
                                RenderQuiz(c, document.Materials.Quizzes, theme, timestamps));
                            first = false;
                            break;
                    }
                }
            });
        });
    }

    private static void ComposeHeaderAndFooter(PageDescriptor page, PdfDocumentModel document, PdfTheme theme) =>
        ComposeHeaderAndFooter(page, document.CourseName, document.LectureTitle, PdfTemplates.Label(document.Template),
            document.FooterNote, theme);

    private static void ComposeHeaderAndFooter(PageDescriptor page, string course, string lecture,
        string templateLabel, string footer, PdfTheme theme)
    {
        page.Header().Column(header =>
        {
            header.Item().PaddingBottom(4).Row(row =>
            {
                row.RelativeItem().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted));
                    text.Span(course);
                    text.Span("  ·  ").FontColor(theme.Line);
                    text.Span(lecture);
                });
                row.ConstantItem(130).AlignRight().Text(templateLabel)
                    .FontFamily(PdfFont).FontSize(8).FontColor(theme.Accent).Bold();
            });
            header.Item().LineHorizontal(0.6f, Unit.Point).LineColor(theme.Line);
        });

        page.Footer().Column(column =>
        {
            column.Item().LineHorizontal(0.6f, Unit.Point).LineColor(theme.Line);
            column.Item().PaddingTop(3).Row(row =>
            {
                row.RelativeItem().Text(footer)
                    .FontFamily(PdfFont).FontSize(7.5f).FontColor(theme.Muted);
                row.ConstantItem(120).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted));
                    text.Span("Pagina ");
                    text.CurrentPageNumber();
                    text.Span(" din ");
                    text.TotalPages();
                });
            });
        });
    }

    private static void SectionStart(
        ColumnDescriptor column,
        ref bool first,
        string sectionName,
        string title,
        string badge,
        PdfTheme theme)
    {
        if (!first)
        {
            column.Item().PaddingTop(10);
        }

        first = false;
        column.Item().EnsureSpace(65).Section(sectionName).Column(section => SectionHeader(section, title, badge, theme));
    }

    private static void SectionHeader(
        ColumnDescriptor section,
        string title,
        string badge,
        PdfTheme theme)
    {
        section.Item().Row(row =>
        {
            row.RelativeItem().Text(title).FontFamily(PdfFont).FontColor(theme.Ink).FontSize(17).Bold();
            row.ConstantItem(135).AlignRight().Element(c => Badge(c, badge, theme.AccentFor(badge), dark: false));
        });
        section.Item().PaddingTop(2).LineHorizontal(1.5f, Unit.Point).LineColor(theme.Accent);
    }

    private static void CardSection<T>(
        ColumnDescriptor column,
        ref bool first,
        string sectionName,
        string title,
        string badge,
        PdfTheme theme,
        IReadOnlyList<T> items,
        Action<ColumnDescriptor, T> render)
    {
        if (items.Count == 0)
        {
            return;
        }

        if (!first)
        {
            column.Item().PaddingTop(10);
        }

        first = false;
        column.Item().Section(sectionName).Column(section =>
        {
            section.Item().ShowEntire().Column(keepWithFirst =>
            {
                SectionHeader(keepWithFirst, title, badge, theme);
                render(keepWithFirst, items[0]);
            });
            for (var i = 1; i < items.Count; i++)
            {
                render(section, items[i]);
            }
        });
    }

    private static void RenderChapter(
        IContainer container,
        AiLessonChapter chapter,
        int chapterIndex,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps,
        bool linkTranscript)
    {
        var sources = chapter.SourceSegmentIds ?? [];
        var sourceId = sources.Where(timestamps.ContainsKey).OrderBy(id => timestamps[id]).FirstOrDefault();
        var hasSource = sourceId is not null;
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Text(string.IsNullOrWhiteSpace(chapter.Title)
                        ? $"Capitolul {chapterIndex + 1}"
                        : chapter.Title)
                    .FontFamily(PdfFont).FontColor(theme.Ink).FontSize(20).Bold();
                row.ConstantItem(145).AlignRight().Element(c => Badge(
                    c,
                    hasSource ? "Din curs" : "De verificat",
                    hasSource ? theme.Course : theme.Verify,
                    dark: false));
            });
            if (hasSource)
            {
                column.Item().PaddingTop(3).Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontFamily(PdfFont).FontSize(8.5f).FontColor(theme.Muted));
                    text.Span(FormatSources(sources, timestamps));
                    if (linkTranscript)
                    {
                        text.Span("  ");
                        text.SectionLink("Vezi în transcriere", $"transcript-source-{sourceId}").FontColor(theme.Accent).Underline();
                    }
                });
            }

            column.Item().PaddingTop(3).LineHorizontal(2, Unit.Point).LineColor(theme.Accent);
            column.Item().PaddingTop(8);
            var subIndex = 0;
            foreach (var block in PdfMarkdown.Parse(chapter.ContentMd))
            {
                if (block.HeadingLevel > 0)
                {
                    var name = $"chapter-{chapterIndex}-sub-{subIndex++}";
                    column.Item().Section(name).PaddingTop(block.HeadingLevel >= 3 ? 3 : 6)
                        .Text(block.Text).FontFamily(PdfFont).FontColor(theme.Ink)
                        .FontSize(block.HeadingLevel >= 3 ? 11.5f : 13).Bold();
                }
                else if (block.IsBullet)
                {
                    column.Item().Row(row =>
                    {
                        row.ConstantItem(14).Text("•").FontFamily(PdfFont).FontColor(theme.Accent).FontSize(10);
                        row.RelativeItem().Text(block.Text).FontFamily(PdfFont).FontColor(theme.Ink)
                            .FontSize(10).LineHeight(1.4f);
                    });
                }
                else
                {
                    column.Item().Text(block.Text).FontFamily(PdfFont).FontColor(theme.Ink)
                        .FontSize(10).LineHeight(1.42f);
                }
            }
        });
    }

    private static void RenderSourcedList(
        ColumnDescriptor column,
        IReadOnlyList<AiSourcedText> items,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps)
    {
        foreach (var item in items.Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Text)))
        {
            var sources = item.SourceSegmentIds ?? [];
            var hasSource = sources.Any(timestamps.ContainsKey);
            var badge = item.Origin == AiStudyOrigins.Ai
                ? "Explicație AI"
                : hasSource ? "Din curs" : "De verificat";
            column.Item().EnsureSpace(40).ShowEntire().Border(1).BorderColor(theme.Line).Background(theme.Card)
                .Padding(9).Column(card =>
                {
                    card.Item().Text(item.Text).FontFamily(PdfFont).FontColor(theme.Ink)
                        .FontSize(10).LineHeight(1.4f);
                    card.Item().PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().AlignLeft().Element(c => Badge(c, badge, theme.AccentFor(badge), dark: false));
                        if (hasSource)
                        {
                            row.RelativeItem().AlignRight().Text(FormatSources(sources, timestamps))
                                .FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted);
                        }
                    });
                });
        }
    }

    private static void RenderDefinition(
        ColumnDescriptor column,
        AiDefinition definition,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps)
    {
        var sources = definition.SourceSegmentIds ?? [];
        var hasSource = sources.Any(timestamps.ContainsKey);
        column.Item().EnsureSpace(45).ShowEntire().Border(1).BorderColor(theme.Line).Background(theme.Card)
            .Padding(9).Column(card =>
            {
                card.Item().Row(row =>
                {
                    row.RelativeItem().Text(definition.Term).FontFamily(PdfFont)
                        .FontColor(theme.Ink).FontSize(11).Bold();
                    row.ConstantItem(95).AlignRight().Element(c => Badge(
                        c,
                        hasSource ? "Din curs" : "De verificat",
                        hasSource ? theme.Course : theme.Verify,
                        dark: false));
                });
                card.Item().PaddingTop(3).Text(definition.Definition).FontFamily(PdfFont)
                    .FontColor(theme.Ink).FontSize(10).LineHeight(1.4f);
                if (hasSource)
                {
                    card.Item().PaddingTop(3).Text(FormatSources(sources, timestamps))
                        .FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted);
                }
            });
    }

    private static void RenderFormula(
        ColumnDescriptor column,
        AiFormula formula,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps)
    {
        var sources = formula.SourceSegmentIds ?? [];
        var hasSource = sources.Any(timestamps.ContainsKey);
        column.Item().EnsureSpace(50).ShowEntire().Border(1).BorderColor(theme.Accent).Background(theme.Card)
            .Padding(10).Column(card =>
            {
                card.Item().Text(formula.Expression).FontFamily(PdfFont).FontColor(theme.Ink)
                    .FontSize(14).Bold().LineHeight(1.3f);
                if (formula.Variables.Count > 0)
                {
                    card.Item().PaddingTop(4).Text($"Variabile: {string.Join(", ", formula.Variables)}")
                        .FontFamily(PdfFont).FontSize(9).FontColor(theme.Muted);
                }

                card.Item().PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().AlignLeft().Element(c => Badge(
                        c,
                        hasSource ? "Din curs" : "De verificat",
                        hasSource ? theme.Course : theme.Verify,
                        dark: false));
                    if (hasSource)
                    {
                        row.RelativeItem().AlignRight().Text(FormatSources(sources, timestamps))
                            .FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted);
                    }
                });
            });
    }

    private static void RenderUnit(
        ColumnDescriptor column,
        PdfUnitEntry unit,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps)
    {
        column.Item().ShowEntire().Row(row =>
        {
            row.ConstantItem(70).Text(unit.Unit).FontFamily(PdfFont).FontColor(theme.Accent).FontSize(11).Bold();
            row.RelativeItem().Column(c =>
            {
                c.Item().Text(unit.Context).FontFamily(PdfFont).FontColor(theme.Ink)
                    .FontSize(9.5f).LineHeight(1.38f);
                if (unit.SourceSegmentIds.Count > 0)
                {
                    c.Item().Text(FormatSources(unit.SourceSegmentIds, timestamps))
                        .FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted);
                }
            });
        });
        column.Item().PaddingTop(4);
    }

    private static void RenderStringList(ColumnDescriptor column, IReadOnlyList<string> items, PdfTheme theme)
    {
        foreach (var item in items.Where(i => !string.IsNullOrWhiteSpace(i)))
        {
            column.Item().Row(row =>
            {
                row.ConstantItem(14).Text("•").FontFamily(PdfFont).FontColor(theme.Accent);
                row.RelativeItem().Text(item).FontFamily(PdfFont).FontColor(theme.Ink)
                    .FontSize(10).LineHeight(1.4f);
            });
        }
    }

    private static void RenderNumberedList(ColumnDescriptor column, IReadOnlyList<string> items, PdfTheme theme)
    {
        var index = 1;
        foreach (var item in items.Where(i => !string.IsNullOrWhiteSpace(i)))
        {
            var number = index++;
            column.Item().Row(row =>
            {
                row.ConstantItem(20).Text($"{number}.").FontFamily(PdfFont)
                    .FontColor(theme.Accent).FontSize(10).Bold();
                row.RelativeItem().Text(item).FontFamily(PdfFont).FontColor(theme.Ink)
                    .FontSize(10).LineHeight(1.4f);
            });
        }
    }

    private static void RenderTranscript(IContainer container, TranscriptInfo transcript, PdfTheme theme)
    {
        container.Column(column =>
        {
            column.Item().Text("Transcriere integrală").FontFamily(PdfFont).FontColor(theme.Ink).FontSize(17).Bold();
            column.Item().PaddingTop(2).LineHorizontal(1.5f, Unit.Point).LineColor(theme.Accent);
            column.Item().PaddingTop(4).Text(
                    $"{transcript.Transcript.ModelId} · limbă {transcript.Transcript.Language} · " +
                    $"{transcript.Transcript.SegmentCount} segmente · text ASR brut, cu corecturi marcate")
                .FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted);
            foreach (var segment in transcript.Segments)
            {
                var segmentText = string.IsNullOrWhiteSpace(segment.TextEdited) ? segment.TextRaw : segment.TextEdited;
                var edited = !string.IsNullOrWhiteSpace(segment.TextEdited);
                column.Item().Section($"transcript-source-{segment.Id}").PaddingTop(6).Row(row =>
                {
                    row.ConstantItem(52).Text(FormatTime(segment.StartMs))
                        .FontFamily(PdfFont).FontSize(8.5f).FontColor(theme.Muted);
                    row.RelativeItem().Text(text =>
                    {
                        text.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9)
                            .FontColor(theme.Ink).LineHeight(1.35f));
                        if (edited)
                        {
                            text.Span("corectat: ").Bold().FontColor(theme.Accent);
                        }

                        text.Span(segmentText);
                    });
                });
            }
        });
    }

    private static void RenderFlashcards(
        IContainer container,
        IReadOnlyList<StudyFlashcardInfo> cards,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Text("Flashcards").FontFamily(PdfFont).FontColor(theme.Ink).FontSize(17).Bold();
                row.ConstantItem(150).AlignRight().Element(c => Badge(c, "Material de studiu", theme.Ai, dark: false));
            });
            column.Item().PaddingTop(2).LineHorizontal(1.5f, Unit.Point).LineColor(theme.Accent);
            column.Item().PaddingTop(4).Text("Întrebare și răspuns, cu sursa și dificultatea din biblioteca locală.")
                .FontFamily(PdfFont).FontSize(8.5f).FontColor(theme.Muted);
            foreach (var card in cards)
            {
                column.Item().EnsureSpace(55).ShowEntire().PaddingTop(8).Border(1).BorderColor(theme.Line)
                    .Background(theme.Card).Padding(9).Column(c =>
                    {
                        c.Item().Row(row =>
                        {
                            row.RelativeItem().Text(card.Card.Question).FontFamily(PdfFont)
                                .FontColor(theme.Ink).FontSize(10.5f).Bold();
                            row.ConstantItem(80).AlignRight().Text($"Dificultate {card.Card.Difficulty}/5")
                                .FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted);
                        });
                        c.Item().PaddingTop(3).Text(card.Card.Answer).FontFamily(PdfFont)
                            .FontColor(theme.Ink).FontSize(9.5f).LineHeight(1.4f);
                        c.Item().PaddingTop(3).Row(row =>
                        {
                            var label = OriginLabel(card.Card.Origin);
                            row.RelativeItem().Element(x => Badge(x, label, theme.AccentFor(label), dark: false));
                            row.RelativeItem().AlignRight().Text(
                                    $"{CategoryLabel(card.Card.Category)} · {FormatSources(card.SourceSegmentIds, timestamps)}")
                                .FontFamily(PdfFont).FontSize(7.8f).FontColor(theme.Muted);
                        });
                    });
            }
        });
    }

    private static void RenderQuiz(
        IContainer container,
        IReadOnlyList<StudyQuizInfo> quizzes,
        PdfTheme theme,
        IReadOnlyDictionary<string, long> timestamps)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Text("Quiz de verificare").FontFamily(PdfFont)
                    .FontColor(theme.Ink).FontSize(17).Bold();
                row.ConstantItem(160).AlignRight().Element(c => Badge(
                    c, "Răspunsuri și explicații", theme.Ai, dark: false));
            });
            column.Item().PaddingTop(2).LineHorizontal(1.5f, Unit.Point).LineColor(theme.Accent);
            foreach (var quiz in quizzes)
            {
                column.Item().PaddingTop(8).Text(quiz.Quiz.Title).FontFamily(PdfFont)
                    .FontColor(theme.Ink).FontSize(12).Bold();
                var number = 1;
                foreach (var question in quiz.Questions)
                {
                    column.Item().EnsureSpace(60).ShowEntire().PaddingTop(7).Column(c =>
                    {
                        c.Item().Text($"{number++}. {question.Question.Prompt}").FontFamily(PdfFont)
                            .FontColor(theme.Ink).FontSize(10).Bold();
                        foreach (var option in question.Options)
                        {
                            c.Item().PaddingLeft(14).Text($"· {option}").FontFamily(PdfFont)
                                .FontColor(theme.Ink).FontSize(9.5f);
                        }

                        c.Item().PaddingTop(3).Text(text =>
                        {
                            text.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9)
                                .FontColor(theme.Course));
                            text.Span("Răspuns: ").Bold();
                            text.Span(question.Question.CorrectAnswer);
                        });
                        if (!string.IsNullOrWhiteSpace(question.Question.Explanation))
                        {
                            c.Item().Text(text =>
                            {
                                text.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.8f)
                                    .FontColor(theme.Muted));
                                text.Span("Explicație: ").Bold();
                                text.Span(question.Question.Explanation);
                            });
                        }

                        c.Item().Text(FormatSources(question.SourceSegmentIds, timestamps))
                            .FontFamily(PdfFont).FontSize(8).FontColor(theme.Muted);
                    });
                }
            }
        });
    }

    private static void Badge(IContainer container, string label, Color color, bool dark)
    {
        container.Background(color.WithAlpha(dark ? 0.22f : 0.12f))
            .Border(0.8f).BorderColor(color.WithAlpha(0.45f))
            .PaddingHorizontal(7).PaddingVertical(3)
            .Text(label).FontFamily(PdfFont).FontSize(8).Bold().FontColor(dark ? Colors.White : color);
    }

    private static void Badge(RowDescriptor row, string label, Color color, bool dark)
    {
        row.AutoItem().Element(c => Badge(c, label, color, dark));
    }

    private static string OriginLabel(string origin) => origin switch
    {
        AiStudyOrigins.Ai => "Explicație AI",
        AiStudyOrigins.Verify => "De verificat",
        _ => "Din curs",
    };

    private static string CategoryLabel(string category) => category switch
    {
        "definition" => "definiție",
        "concept" => "concept",
        "formula" => "formulă",
        "example" => "exemplu",
        "application" => "aplicație",
        _ => "altele",
    };

    private static string FormatSources(
        IReadOnlyList<string>? sourceIds,
        IReadOnlyDictionary<string, long> timestamps)
    {
        if (sourceIds is not { Count: > 0 })
        {
            return "fără timestamp sursă";
        }

        var found = sourceIds
            .Where(timestamps.ContainsKey)
            .OrderBy(id => timestamps[id])
            .Select(id => FormatTime(timestamps[id]))
            .Distinct(StringComparer.Ordinal)
            .Take(6)
            .ToList();
        return found.Count == 0 ? "repere indisponibile" : $"Surse: {string.Join(", ", found)}";
    }

    private static string FormatTime(long ms)
    {
        var span = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes:00}:{span.Seconds:00}";
    }

    private sealed record PdfOutlineEntry(string Section, string Title, int Level);

    private sealed record PdfContent(
        string Title,
        IReadOnlyList<string> ExecutiveSummary,
        IReadOnlyList<string> LearningObjectives,
        IReadOnlyList<AiLessonChapter> Chapters,
        IReadOnlyList<AiSourcedText> KeyPoints,
        IReadOnlyList<AiDefinition> Definitions,
        IReadOnlyList<AiFormula> Formulas,
        IReadOnlyList<AiSourcedText> Examples,
        IReadOnlyList<AiSourcedText> AiExamples,
        IReadOnlyList<string> OpenQuestions,
        IReadOnlyList<string> Conclusions,
        IReadOnlyList<string> ExamNotes,
        IReadOnlyList<AiGlossaryEntry> Glossary,
        IReadOnlyList<AiUncertainItem> Uncertain)
    {
        public static PdfContent From(AiLessonDocument document, string fallbackTitle) => new(
            string.IsNullOrWhiteSpace(document.Title) ? fallbackTitle : document.Title,
            document.ExecutiveSummary ?? [],
            document.LearningObjectives ?? [],
            (document.Chapters ?? []).Where(c => c is not null).ToArray(),
            document.KeyPoints ?? [],
            document.Definitions ?? [],
            document.Formulas ?? [],
            document.Examples ?? [],
            document.AiExamples ?? [],
            document.OpenQuestions ?? [],
            document.Conclusions ?? [],
            document.ExamNotes ?? [],
            (document.Glossary ?? []).Where(entry => entry is not null && !string.IsNullOrWhiteSpace(entry.Term)).ToArray(),
            (document.Uncertain ?? []).Where(item => item is not null && !string.IsNullOrWhiteSpace(item.Text)).ToArray());
    }

    private sealed class PdfDocumentModel(
        LectureDetailInfo detail,
        LessonInfo lesson,
        TranscriptInfo? transcript,
        StudyMaterialsInfo materials,
        PdfExportOptions options,
        IReadOnlyList<string> sections,
        PdfContent content)
    {
        public LectureDetailInfo Detail { get; } = detail;
        public LessonInfo Lesson { get; } = lesson;
        public TranscriptInfo? Transcript { get; } = transcript;
        public StudyMaterialsInfo Materials { get; } = materials;
        public IReadOnlyList<string> Sections { get; } = sections;
        public PdfContent Content { get; } = content;
        public string Template => PdfTemplates.Normalize(options.Template);
        public string LectureTitle => Detail.Lecture.Title;
        public string CourseName => Detail.Course?.Title ?? "Fără materie";
        public string CoverTitle => string.IsNullOrWhiteSpace(options.CoverTitle)
            ? Detail.Lecture.Title
            : options.CoverTitle!.Trim();
        public string? CoverSubtitle => string.IsNullOrWhiteSpace(options.CoverSubtitle)
            ? PdfTemplates.Description(Template)
            : options.CoverSubtitle!.Trim();
        public string ModelId => Lesson.Generation.ModelId;
        public string Level => Lesson.Generation.Level;
        public string Style => Lesson.Generation.Style;
        public string DateText => DateTimeOffset.FromUnixTimeMilliseconds(Detail.Lecture.RecordedAt)
            .ToLocalTime().ToString("dd MMMM yyyy", Romanian);
        public string DurationText
        {
            get
            {
                if (Detail.Lecture.DurationMs <= 0)
                {
                    return "—";
                }

                var span = TimeSpan.FromMilliseconds(Detail.Lecture.DurationMs);
                return span.TotalHours >= 1
                    ? $"{(int)span.TotalHours} h {span.Minutes:00} min"
                    : $"{span.Minutes} min";
            }
        }

        public string GeneratedAtText => DateTimeOffset.Now.ToString("dd MMM yyyy, HH:mm", Romanian);
        public string FooterNote => string.IsNullOrWhiteSpace(options.FooterNote)
            ? "Lecture Companion · material generat local, fără cloud"
            : options.FooterNote!.Trim();
    }
}
