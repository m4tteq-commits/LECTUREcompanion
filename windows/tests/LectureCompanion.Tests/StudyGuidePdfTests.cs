using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using UglyToad.PdfPig;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class StudyGuidePdfTests : IDisposable
{
    private const string LectureId = "energy";
    private readonly TestHarness _harness = new(offlineOnly: true, paired: false);
    private readonly FakeClient _client = new();
    private StudyGuideDraftService _drafts = null!;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Exports_typed_document_with_extractable_content_and_verified_history(bool full, bool longDocument)
    {
        var (pdf, request) = await SeedAsync(full, longData: longDocument);
        var wire = Wire(full, longDocument);
        Prepare(request, wire);
        await ApproveAsync(request.JobId);
        var file = Path.Combine(_harness.Paths.RootDirectory, "suport.pdf");
        var result = await pdf.ExportStudyGuideAsync(LectureId, request.JobId, new("Seminar universitar"), file);
        Assert.True(result.Verified);
        Assert.Empty(result.Warnings);
        Assert.Equal(Hash(file), result.Sha256);
        Assert.True(result.PageCount >= (longDocument ? 15 : 3));
        using (var document = PdfDocument.Open(file))
        {
            var pages = document.GetPages().ToArray();
            Assert.All(pages, page =>
            {
                Assert.InRange((double)page.Width, 594, 596);
                Assert.InRange((double)page.Height, 840, 843);
                Assert.True(page.GetWords().Count() > 14);
                Assert.DoesNotContain('\uFFFD', page.Text);
            });
            var text = string.Concat(pages.Select(page => page.Text));
            Assert.Contains("ă â î ș ț Ă Â Î Ș Ț", text, StringComparison.Ordinal);
            Assert.Contains("Cuprins", pages[1].Text, StringComparison.Ordinal);
            Assert.Matches(@"1\. Energie și conversie\s*[3-9]", pages[1].Text);
            Assert.Contains("00:12", text, StringComparison.Ordinal);
            Assert.Contains("Surse și trimiteri", text, StringComparison.Ordinal);
            Assert.Contains("Din curs", text, StringComparison.Ordinal);
            Assert.Contains("Explicație AI", text, StringComparison.Ordinal);
            Assert.Contains("De verificat", text, StringComparison.Ordinal);
            if (full)
            {
                Assert.Contains("PDF, pagina 1", text, StringComparison.Ordinal);
                Assert.Contains("Eₖ = m v² / 2", text, StringComparison.Ordinal);
                Assert.Contains("√", text, StringComparison.Ordinal);
                Assert.Contains("Schema conversiei energiei", text, StringComparison.Ordinal);
                Assert.Contains("Mișcare & control", text, StringComparison.Ordinal);
                Assert.Contains("Intrarea alimentează transformarea.", text, StringComparison.Ordinal);
                Assert.Contains("Exemplu practic", text, StringComparison.Ordinal);
                Assert.Contains("[2]", text, StringComparison.Ordinal);
                Assert.Contains("41 J", text, StringComparison.Ordinal);
                if (longDocument)
                {
                    Assert.True(pages.Count(page => page.Text.Contains("Energie măsurată", StringComparison.Ordinal)) >= 2);
                    Assert.Contains("Rândul 40", text, StringComparison.Ordinal);
                }
            }
        }

        var history = Assert.Single(await pdf.GetHistoryAsync(LectureId));
        Assert.Equal("study_guide_v2", history.Template);
        Assert.Null(history.LessonGenerationId);
        Assert.Contains(request.JobId, history.OptionsJson, StringComparison.Ordinal);
        Assert.Contains(request.Context.SnapshotSha256, history.OptionsJson, StringComparison.Ordinal);
        Assert.Equal(result.Sha256, history.Sha256);

        if (!longDocument)
        {
            await Assert.ThrowsAsync<IOException>(() => pdf.ExportStudyGuideAsync(LectureId, request.JobId, new(), file));
            var copy = await pdf.ExportStudyGuideAsync(LectureId, request.JobId, new("Seminar universitar", ConfirmOverwrite: true), file);
            Assert.Equal(result.Sha256, copy.Sha256);
            Assert.Equal(2, (await pdf.GetHistoryAsync(LectureId)).Count);
        }
        Assert.Empty(Directory.GetFiles(_harness.Paths.RootDirectory, "*.part"));
        Assert.Empty(Directory.GetFiles(_harness.Paths.RootDirectory, "*.rollback"));

        if (full && Environment.GetEnvironmentVariable("LC_AS06_EVIDENCE_DIRECTORY") is { Length: > 0 } evidence)
        {
            Directory.CreateDirectory(evidence);
            File.Copy(file, Path.Combine(evidence, longDocument ? "suport-extins.pdf" : "suport-energie.pdf"), overwrite: true);
        }
    }

    [Theory]
    [InlineData("false_reference")]
    [InlineData("skipped_window")]
    [InlineData("uncited_source")]
    public async Task Rejects_invalid_provenance_or_coverage_without_writing_a_pdf(string failure)
    {
        var (pdf, request) = await SeedAsync(mixed: true, longSnapshot: failure == "skipped_window");
        var root = Wire(full: false, longDocument: false);
        var (snapshot, plan) = request.Verify();
        var windows = plan.Windows.Select((window, index) => new StudyGuideWindowOutcome(window.Id,
            failure == "skipped_window" && index > 0 ? StudyGuideWindowStatus.Skipped : StudyGuideWindowStatus.Processed,
            failure == "skipped_window" && index > 0 ? "Omis explicit în fixture." : null)).ToImmutableArray();
        if (failure == "uncited_source")
            root["chapters"]![0]!["blocks"]![2]!["sourceAliases"] = new JsonArray(JsonValue.Create("P1"));
        var result = StudyGuideContract.Validate(root.ToJsonString(), snapshot, plan, windows);
        var valid = Assert.IsType<ValidatedStudyGuide>(result.Value);
        var envelope = StudyGuideContract.Serialize(valid);
        if (failure == "false_reference")
        {
            var corrupted = JsonNode.Parse(envelope)!;
            corrupted["wire"]!["chapters"]![0]!["blocks"]![1]!["sourceAliases"] = new JsonArray(JsonValue.Create("S9999"));
            envelope = corrupted.ToJsonString();
        }
        _client.SetResult(request, envelope);
        var file = Path.Combine(_harness.Paths.RootDirectory, "never.pdf");
        await Assert.ThrowsAsync<InvalidDataException>(() => pdf.ExportStudyGuideAsync(LectureId, request.JobId, new(), file));
        Assert.False(File.Exists(file));
        Assert.Empty(await pdf.GetHistoryAsync(LectureId));
        Assert.Empty(Directory.GetFiles(_harness.Paths.RootDirectory, "*.part"));
    }

    [Fact]
    public async Task Diagram_fallback_and_source_drift_keep_original_text_and_warn()
    {
        var (pdf, request) = await SeedAsync(mixed: true);
        var wire = Wire(full: true, longDocument: false);
        wire["diagrams"]![0]!["edges"]![0]!["to"] = "Input";
        Prepare(request, wire);
        await ApproveAsync(request.JobId);
        await using (var db = _harness.Factory.CreateDbContext())
        {
            var segment = await db.AiTranscriptSegments.SingleAsync();
            segment.TextEdited = "Această frază ulterioară nu face parte din captură.";
            await db.SaveChangesAsync();
        }
        var file = Path.Combine(_harness.Paths.RootDirectory, "fallback.pdf");
        var result = await pdf.ExportStudyGuideAsync(LectureId, request.JobId, new(), file);
        Assert.Contains(result.Warnings, warning => warning.Contains("descrierea textuală", StringComparison.Ordinal));
        Assert.Contains(result.Warnings, warning => warning.Contains("Biblioteca diferă", StringComparison.Ordinal));
        using var rendered = PdfDocument.Open(file);
        var text = string.Concat(rendered.GetPages().Select(page => page.Text));
        Assert.Contains("Intrarea alimentează transformarea.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Această frază ulterioară", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_history_insert_restores_the_original_file()
    {
        var (pdf, request) = await SeedAsync(mixed: false);
        Prepare(request, Wire(full: false, longDocument: false));
        await ApproveAsync(request.JobId);
        var file = Path.Combine(_harness.Paths.RootDirectory, "existing.pdf");
        await File.WriteAllTextAsync(file, "Original bytes");
        var prior = Hash(file);
        await using (var db = _harness.Factory.CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER test_fail BEFORE INSERT ON pdf_exports
                BEGIN SELECT RAISE(FAIL, 'AS-06 transaction fixture'); END;
                """);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            pdf.ExportStudyGuideAsync(LectureId, request.JobId, new(ConfirmOverwrite: true), file));
        Assert.Equal(prior, Hash(file));
        Assert.Empty(await pdf.GetHistoryAsync(LectureId));
        Assert.Empty(Directory.GetFiles(_harness.Paths.RootDirectory, "*.part"));
        Assert.Empty(Directory.GetFiles(_harness.Paths.RootDirectory, "*.rollback"));
    }

    [Fact]
    public async Task Studio_edits_reopen_and_review_gates_export_without_preview_history()
    {
        var (pdf, request) = await SeedAsync(mixed: true);
        Prepare(request, Wire(full: true, longDocument: false));
        var selection = new StudyGuideSourceCatalog(_harness.Library, _harness.Factory);
        var materials = await selection.ListAsync(LectureId, false);
        Assert.Equal(2, materials.Count);
        Assert.Single(materials, material => material.DefaultSelected);
        Assert.Equal(2, StudyGuideSourceCatalog.Select(LectureId, false, materials).Materials.Length);

        var original = await _drafts.OpenAsync(request.JobId);
        Assert.False(original.CanPrint);
        Assert.True(original.CanPreview);
        var edited = await _drafts.SaveAsync(original, [new("title", "Energie revizuita local")]);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _drafts.SaveAsync(original, [new("title", "Stale edit")]));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _drafts.SaveAsync(edited, [new("title", "")]));
        var reopened = await _drafts.OpenAsync(request.JobId);
        Assert.Equal(1, reopened.Version);
        Assert.Equal("Energie revizuita local", reopened.Document.Title);
        Assert.Equal(original.Document.SourceSnapshotHash, reopened.Document.SourceSnapshotHash);
        var previewFile = Path.Combine(_harness.Paths.RootDirectory, "preview.pdf");
        var exportFile = Path.Combine(_harness.Paths.RootDirectory, "saved.pdf");
        var preview = await pdf.ExportEditedStudyGuideAsync(reopened, new(), previewFile, true);
        Assert.Empty(await pdf.GetHistoryAsync(LectureId));
        await Assert.ThrowsAsync<InvalidDataException>(() => pdf.ExportEditedStudyGuideAsync(reopened, new(), exportFile));
        Assert.False(File.Exists(exportFile));
        using (var draftPdf = PdfDocument.Open(previewFile))
            Assert.Contains("DE VERIFICAT", draftPdf.GetPage(1).Text, StringComparison.Ordinal);
        var approved = await _drafts.ApproveAcademicReviewAsync(reopened);
        Assert.True((await _drafts.OpenAsync(request.JobId)).CanPrint);
        var export = await pdf.ExportEditedStudyGuideAsync(approved, new(), exportFile);
        Assert.NotEqual(preview.Sha256, export.Sha256);
        Assert.Equal(Hash(exportFile), Assert.Single(await pdf.GetHistoryAsync(LectureId)).Sha256);
        using var rendered = PdfDocument.Open(exportFile);
        Assert.Contains("Energie revizuita local", rendered.GetPage(1).Text, StringComparison.Ordinal);

        var course = _drafts.Fields(reopened).Single(field => field.Key == "chapters/0/blocks/1/text");
        var changed = await _drafts.SaveAsync(approved, [new(course.Key, "Observatie modificata manual.")]);
        Assert.False(changed.IsAcademicallyApproved);
        Assert.Contains(changed.Warnings, warning => warning.Contains("Citarea", StringComparison.Ordinal));
        var after = _drafts.Fields(changed).Single(field => field.Key == course.Key);
        Assert.NotEqual(course.Origin, after.Origin);
    }

    [Fact]
    public async Task Studio_chapter_proposal_keeps_other_saved_edits_and_reuses_original_snapshot()
    {
        var (_, request) = await SeedAsync(mixed: true);
        var wire = Wire(full: true, longDocument: false);
        Prepare(request, wire);
        var original = await _drafts.OpenAsync(request.JobId);
        var edited = await _drafts.SaveAsync(original,
            [new("title", "Saved title"), new("chapters/1/title", "Saved second chapter")]);

        edited = await _drafts.ApproveAcademicReviewAsync(edited);
        var revisionId = Guid.NewGuid().ToString();
        wire["chapters"]![0]!["title"] = "New proposed chapter";
        Prepare(request, wire, revisionId, "chapter-01");
        Assert.Equal(original.Document.Chapters[0].Title, (await _drafts.OpenAsync(request.JobId)).Document.Chapters[0].Title);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _drafts.ApplyChapterAsync(edited, revisionId, "chapter-02"));
        var result = await _drafts.ApplyChapterAsync(edited, revisionId, "chapter-01");
        Assert.False(result.IsAcademicallyApproved);
        Assert.Equal("New proposed chapter", result.Document.Chapters[0].Title);
        Assert.Equal("Saved second chapter", result.Document.Chapters[1].Title);
        Assert.Equal("Saved title", result.Document.Title);
        Assert.Equal(original.Document.SourceSnapshotHash, result.Document.SourceSnapshotHash);
    }

    [Theory]
    [InlineData("Ec = Ep. Energia potențială se calculează cu Ep = m g h.", true)]
    [InlineData("Rezultatul este 5 / 2 = 4.", true)]
    [InlineData("În valoare absolută, elasticitatea poate fi pozitivă (cererea este elastică) sau negativă.", true)]
    [InlineData("Rezultatul este 5 / 2 = 2,5.", false)]
    [InlineData("În seria 1, 2, 3, 5, 90 mediana este media valorilor centrale.", true)]
    [InlineData("Pentru un număr impar de elemente mediana este valoarea centrală.", false)]
    [InlineData("Exemplificare: pentru 2 + 3 × 4 = 14 folosim ordinea operațiilor.", false)]
    public async Task Academic_review_deterministically_blocks_supported_error_patterns(string text, bool blocks)
    {
        var (pdf, request) = await SeedAsync(mixed: false);
        var wire = Wire(full: false, longDocument: false);
        wire["chapters"]![0]!["blocks"]![2]!["text"] = text;
        Prepare(request, wire);
        var draft = await _drafts.OpenAsync(request.JobId);
        Assert.Equal(blocks, !draft.AcademicReview.CanApprove);
        Assert.False(draft.CanPrint);
        if (blocks)
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => _drafts.ApproveAcademicReviewAsync(draft));
            await Assert.ThrowsAsync<InvalidDataException>(() => pdf.ExportEditedStudyGuideAsync(draft, new(),
                Path.Combine(_harness.Paths.RootDirectory, "blocked.pdf")));
        }
    }

    [Fact]
    public async Task Academic_review_rejects_an_existing_alias_that_does_not_support_the_claim()
    {
        var (_, request) = await SeedAsync(mixed: false);
        var wire = Wire(full: false, longDocument: false);
        wire["chapters"]![0]!["blocks"]![1]!["text"] = "Energia cinetică depinde numai de lungime.";
        Prepare(request, wire);
        var draft = await _drafts.OpenAsync(request.JobId);
        Assert.Contains(draft.AcademicReview.Findings, finding =>
            finding.BlocksApproval && finding.Path == "/chapters/0/blocks/1");
        await Assert.ThrowsAsync<InvalidDataException>(() => _drafts.ApproveAcademicReviewAsync(draft));
    }

    [Fact]
    public async Task Academic_review_blocks_placeholder_uncertainty_until_corrected()
    {
        var (_, request) = await SeedAsync(mixed: false);
        var wire = Wire(full: false, longDocument: false);
        wire["uncertain"]![0]!["text"] = "ce lipsește";
        Prepare(request, wire);
        var original = await _drafts.OpenAsync(request.JobId);
        Assert.Contains(original.AcademicReview.Findings, finding => finding.Path == "/uncertain/0" && finding.BlocksApproval);
        var corrected = await _drafts.SaveAsync(original,
            [new("uncertain/0/text", "Randamentul necesită măsurători suplimentare.")]);
        Assert.True(corrected.AcademicReview.CanApprove);
        Assert.False(corrected.CanPrint);
    }

    [Fact]
    public void Studio_progress_requires_final_validation_and_displays_all_window_statuses()
    {
        var job = new AiJobInfo("job", AiJobKinds.StudyGuide, AiJobStates.Running, 1, "validating_document",
            null, null, null, 0, null, 0, 0, null, null, true, false, true, false);
        var windows = Enum.GetValues<StudyGuideWindowStatus>().Select((status, i) =>
            new StudyGuideWindowOutcome($"w{i}", status)).ToImmutableArray();
        var state = new StudioJobState(job, windows);
        Assert.Equal(99, state.Percent);
        Assert.Contains("1/4 procesate", state.Coverage, StringComparison.Ordinal);
        Assert.Contains("1 omise", state.Coverage, StringComparison.Ordinal);
        Assert.Contains("1 eșuate", state.Coverage, StringComparison.Ordinal);
        Assert.Equal(100, (state with { Job = job with { State = AiJobStates.Completed, Stage = "ready_for_preview" } }).Percent);
    }

    private async Task ApproveAsync(string jobId)
    {
        var document = await _drafts.OpenAsync(jobId);
        Assert.True(document.AcademicReview.CanApprove,
            string.Join("\n", document.AcademicReview.Findings.Where(finding => finding.BlocksApproval)));
        await _drafts.ApproveAcademicReviewAsync(document);
    }

    private void Prepare(StudyGuideJobRequest request, JsonObject wire, string? revisionId = null, string? chapter = null)
    {
        var (snapshot, plan) = request.Verify();
        var outcomes = plan.Windows.Select(window => new StudyGuideWindowOutcome(window.Id, StudyGuideWindowStatus.Processed))
            .ToImmutableArray();
        var result = StudyGuideContract.Validate(wire.ToJsonString(), snapshot, plan, outcomes);
        Assert.Empty(result.Issues);
        _client.SetResult(request, StudyGuideContract.Serialize(Assert.IsType<ValidatedStudyGuide>(result.Value)), revisionId, chapter);
    }

    private async Task<(IPdfExportService Service, StudyGuideJobRequest Request)> SeedAsync(bool mixed, bool longSnapshot = false, bool longData = false)
    {
        await using var db = _harness.Factory.CreateDbContext();
        db.Courses.Add(new CourseEntity { Id = "science", Title = "Fizică aplicată", Professor = "Prof. Șerban" });
        db.Lectures.Add(new LectureEntity { Id = LectureId, CourseId = "science", Title = "Conversia energiei", State = LectureState.Ready });
        db.AiTranscripts.Add(new AiTranscriptEntity
        {
            Id = "tx", LectureId = LectureId, JobId = "fixture", ModelId = "fixture",
            Status = AiTranscriptEntity.StateCompleted, CreatedAt = 1, UpdatedAt = 1, SegmentCount = longSnapshot ? 5 : 1
        });
        db.AiTranscriptSegments.Add(new AiTranscriptSegmentEntity
        {
            Id = "segment-0", TranscriptId = "tx", StartMs = 12_500, EndMs = 20_600,
            TextRaw = "Energia cinetică depinde de masă și de viteză. Eₖ = m v² / 2. Masa se măsoară în kg. Viteza se măsoară în m/s."
        });
        if (longSnapshot)
        {
            db.AiTranscriptSegments.AddRange(Enumerable.Range(1, 4).Select(index => new AiTranscriptSegmentEntity
            {
                Id = $"segment-{index}", TranscriptId = "tx", SegmentIndex = index, StartMs = index * 30_000,
                EndMs = index * 30_000 + 5_000, TextRaw = new string((char)('a' + index), 820)
            }));
        }

        if (mixed)
        {
            var attachmentPath = Path.Combine(_harness.Paths.RootDirectory, "Fișă de laborator.pdf");
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
            var readings = string.Join("; ", Enumerable.Range(1, longData ? 40 : 1)
                .Select(index => $"{index:00}: {index + 40} J"));
            Document.Create(doc => doc.Page(page => page.Content().Text(
                "Fișa de laborator conține măsurători ale energiei. " + readings))).GeneratePdf(attachmentPath);
            db.Attachments.Add(new AttachmentEntity
            {
                Id = "sheet", LectureId = LectureId, Kind = "document", OriginalFilename = Path.GetFileName(attachmentPath),
                StoredPath = attachmentPath, MimeType = "application/pdf", Sha256 = Hash(attachmentPath),
                SizeBytes = new FileInfo(attachmentPath).Length
            });
        }
        await db.SaveChangesAsync();

        var extractor = new DocumentTextExtractor();
        var store = new StudyGuideContextStore(_harness.Paths);
        var builder = new StudyGuideContextBuilder(_harness.Factory, extractor, new RagIndexService(_harness.Factory, extractor), store);
        var workflow = new StudyGuideWorkflow(builder, store, _client);
        _drafts = new StudyGuideDraftService(workflow, _harness.Paths);
        var selected = new StudyGuideSourceSelection(LectureId, Materials: mixed ? [new(StudyGuideMaterialKind.Attachment, "sheet")] : []);
        await workflow.StartAsync(new("Energie și conversie", selected, []));
        return (new PdfExportService(_harness.Factory, _harness.Library, new TranscriptService(_harness.Factory),
            new StudyService(_harness.Factory), builder, _drafts), Assert.IsType<StudyGuideJobRequest>(_client.Request));
    }

    private static JsonObject Wire(bool full, bool longDocument)
    {
        var root = JsonNode.Parse("""
            {
              "schemaVersion": 2, "title": "Energie și conversie", "language": "ro-RO",
              "executiveSummary": ["Relația dintre mișcare și energia cinetică."],
              "learningObjectives": ["Interpretează o măsurătoare și verifică unitățile."],
              "chapters": [
                {"id":"chapter-01","title":"Energie și conversie","order":1,"sourceAliases":["S1"],"blocks":[
                  {"type":"heading","level":2,"text":"Observații și unități"},
                  {"type":"paragraph","text":"Energia cinetică depinde de masă și de viteză.","origin":"course","sourceAliases":["S1"]},
                  {"type":"paragraph","text":"Diacritice românești în document: ă â î ș ț Ă Â Î Ș Ț.","origin":"ai","sourceAliases":[]}
                ]}
              ],
              "keyPoints":[],"definitions":[],"formulas":[],"examples":[],"tables":[],"diagrams":[],
              "conclusions":[],"glossary":[],
              "uncertain":[{"text":"Randamentul aparaturii trebuie confirmat.","reason":"Condițiile de măsurare nu sunt complete.","sourceAliases":["S1"]}]
            }
            """)!.AsObject();
        if (!full)
            return root;

        root["chapters"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"chapter-02","title":"Măsurare și interpretare","order":2,"sourceAliases":["P1"],"blocks":[
              {"type":"paragraph","text":"Fișa de laborator conține măsurători ale energiei.","origin":"course","sourceAliases":["P1"]},
              {"type":"tableRef","tableId":"table-01"},
              {"type":"diagramRef","diagramId":"diagram-01"}
            ]}
            """));
        root["formulas"] = JsonNode.Parse("""
            [{"name":"Energia cinetică","latex":"E_k=mv^2/2","plainText":"Eₖ = m v² / 2","variables":[
            {"symbol":"m","meaning":"masă","unit":"kg"},{"symbol":"v","meaning":"viteză","unit":"m/s"}],
            "origin":"course","sourceAliases":["S1"]},{"name":"Viteza","latex":"v=...","plainText":"v = √(2 Eₖ / m)",
            "variables":[],"origin":"ai","sourceAliases":["S1"]}]
            """);
        root["definitions"] = JsonNode.Parse("""
            [{"term":"Energie cinetică","definition":"Energia asociată mișcării.","origin":"ai","sourceAliases":["S1"]}]
            """);
        root["examples"] = JsonNode.Parse("""
            [{"title":"Exemplu practic","explanation":"Compară două măsurători de laborator.","steps":["Notează energia.","Verifică unitatea."],
             "result":"Rezultatele pot fi comparate în jouli.","origin":"ai","sourceAliases":["P1"]}]
            """);
        root["tables"] = JsonNode.Parse("""
            [{"id":"table-01","title":"Jurnal de laborator","columns":["Probă","Energie măsurată","Observații"],
              "rows":[["Proba 01","41 J","Citire din fișă"]],"origin":"ai","sourceAliases":["P1"]}]
            """);
        root["diagrams"] = JsonNode.Parse("""
            [{"id":"diagram-01","title":"Schema conversiei energiei","kind":"process","altText":"Intrarea alimentează transformarea.",
              "nodes":[{"id":"Input","label":"Mișcare & control","kind":"input"},{"id":"Process","label":"Conversie","kind":"process"},
              {"id":"Output","label":"Energie măsurată","kind":"output"}],
              "edges":[{"from":"Input","to":"Process","label":"Transfer"},{"from":"Process","to":"Output","label":"Măsurare"}],
              "origin":"ai","sourceAliases":["S1","P1"]}]
            """);
        if (longDocument)
        {
            var rows = root["tables"]![0]!["rows"]!.AsArray();
            for (var index = 2; index <= 40; index++)
                rows.Add(new JsonArray(JsonValue.Create($"Rândul {index:00}"), JsonValue.Create($"{index + 40} J"),
                    JsonValue.Create(string.Concat(Enumerable.Repeat("S-au notat unitățile și condițiile de măsurare pentru a putea compara citirile. ", 4)).Trim())));
            var chapters = root["chapters"]!.AsArray();
            for (var chapter = 3; chapter <= 11; chapter++)
            {
                var blocks = new JsonArray(Enumerable.Range(1, 16).Select(index => (JsonNode)new JsonObject
                {
                    ["type"] = "paragraph", ["origin"] = "ai", ["sourceAliases"] = new JsonArray(JsonValue.Create("S1")),
                    ["text"] = $"Analiza {chapter}.{index}. " + string.Concat(Enumerable.Repeat(
                        "Pentru interpretare folosim aceeași unitate. Comparăm măsurătorile și precizăm contextul fizic. ", 5)).Trim()
                }).ToArray());
                chapters.Add(new JsonObject { ["id"] = $"chapter-{chapter:00}", ["title"] = $"Analiză aplicată {chapter}",
                    ["order"] = chapter, ["sourceAliases"] = new JsonArray(JsonValue.Create("S1")), ["blocks"] = blocks });
            }
        }
        return root;
    }

    private static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
    public void Dispose() => _harness.Dispose();

    private sealed class FakeClient : IStudyGuideJobClient
    {
        private readonly Dictionary<string, string> _results = new(StringComparer.Ordinal);
        public StudyGuideJobRequest? Request { get; private set; }
        public Task<AiJobCreated> StartStudyGuideAsync(StudyGuideJobRequest request, CancellationToken ct = default)
        {
            Request = request;
            return Task.FromResult(new AiJobCreated(request.JobId));
        }
        public Task<AiJobCreated> RegenerateStudyGuideChapterAsync(string parentJobId, string chapterId,
            CancellationToken ct = default) => throw new NotSupportedException();
        public Task<string?> GetResultJsonAsync(string jobId, CancellationToken ct = default) => Task.FromResult(_results.GetValueOrDefault(jobId));
        public void SetResult(StudyGuideJobRequest request, string envelope, string? revisionId = null, string? chapter = null) =>
            _results[revisionId ?? request.JobId] = JsonSerializer.Serialize(new StudyGuideJobResult(request.JobId,
                revisionId is null ? null : request.JobId, chapter, request.ModelId,
                "Q4_K_M", "fixture", request.Options, envelope, [], [],
                new(0, 0, 0, null, 0, null, null, null, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}
