using System.Collections.Immutable;
using System.IO.Compression;
using System.Security.Cryptography;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class StudyGuideContextTests : IDisposable
{
    private const string Lecture = "lecture";
    private const string SameCourse = "lecture-also";
    private const string OtherCourse = "lecture-other";
    private const string Original = "Fotosinteza folosește lumina și produce oxigen.";
    private const string Replacement = "Respirația celulară eliberează energie.";
    private readonly TestHarness _harness = new(offlineOnly: true, paired: false);
    private readonly DocumentTextExtractor _extractor = new();
    private readonly RagIndexService _rag;
    private readonly StudyGuideContextStore _store;
    private readonly StudyGuideContextBuilder _builder;

    public StudyGuideContextTests()
    {
        _rag = new(_harness.Factory, _extractor);
        _store = new(_harness.Paths);
        _builder = new(_harness.Factory, _extractor, _rag, _store);
    }

    [Fact]
    public async Task Transcript_only_uses_edited_text_and_keeps_real_segment_identity()
    {
        await SeedLecturesAsync();
        await AddTranscriptAsync("transcript-current", Lecture, [("Text brut", Original, 2150), ("   ", null, 4000)]);
        await AddTranscriptAsync("transcript-newer-pending", Lecture, [("Pending", null, 40)], completed: false);
        var context = await _builder.StartAsync("transcript-only", new(Lecture), [new("chapter", "fotosinteza")], 8192);

        var fragment = Assert.Single(context.Snapshot.Fragments);
        Assert.Equal("S1", fragment.Alias);
        Assert.Equal(Original, fragment.Text);
        Assert.Equal(StudyGuideSourceFragment.HashText(Original), fragment.TextSha256);
        var locator = Assert.IsType<StudyGuideTranscriptLocator>(fragment.Reference.Locator);
        Assert.Equal(("transcript-current", "transcript-current-0", 2150L, 3150L),
            (locator.TranscriptId, locator.SegmentId, locator.StartMs, locator.EndMs));
        Assert.Equal(fragment.Reference.Id, Assert.Single(context.ResolveChapterCitations("chapter", ["S1"])).Reference.Id);
    }

    [Fact]
    public async Task Pdf_change_is_detected_and_original_page_is_used_for_resume_and_regeneration()
    {
        await SeedLecturesAsync();
        var path = Path.Combine(_harness.Paths.RootDirectory, "course.pdf");
        WritePdf(path, Original, "Clorofila este un pigment.");
        var selected = await AttachAsync("pdf", Lecture, path);
        var selection = new StudyGuideSourceSelection(Lecture, false, Materials: [selected]);
        StudyGuideTopic[] topics = [new("chapter", "clorofila")];
        await _rag.IndexAttachmentAsync("pdf");
        var first = await _builder.StartAsync("pdf-job", selection, topics, 8192);
        var reference = Assert.Single(first.ResolveChapterCitations("chapter", ["P2"])).Reference;
        Assert.Equal(2, Assert.IsType<StudyGuidePageLocator>(reference.Locator).Page);
        Assert.Equal(FileHash(path), reference.SourceSha256);

        WritePdf(path, Replacement);
        var comparison = Assert.Single(await _builder.InspectSourcesAsync("pdf-job"));
        Assert.Equal(StudyGuideSourceState.Changed, comparison.State);
        Assert.Equal("content_hash_mismatch", comparison.Current.Issue);
        Assert.Equal(FileHash(path), comparison.Current.Sha256);

        var freshStore = new StudyGuideContextStore(_harness.Paths);
        var regenerated = await freshStore.PrepareRegenerationAsync("pdf-job", "chapter", "requested-1");
        Assert.Equal(first.Snapshot.Sha256, regenerated.SnapshotSha256);
        Assert.Equal("Clorofila este un pigment.", Assert.Single(regenerated.Fragments).Text);
        var alreadyStarted = await _builder.StartAsync("pdf-job", selection, topics, 8192);
        Assert.Equal(first.Snapshot.Sha256, alreadyStarted.Snapshot.Sha256);
        Assert.Equal(first.Plan.Sha256, alreadyStarted.Plan.Sha256);
        var operation = Assert.Single(await freshStore.ReadHistoryAsync("pdf-job"));
        Assert.Equal("regeneration_requested", operation.Kind);
        Assert.Equal(reference.Id, Assert.Single(operation.ReferenceIds));

        await UpdateAttachmentHashAsync("pdf", path);
        var next = await _builder.StartAsync("pdf-job-new", selection, topics, 8192);
        Assert.NotEqual(first.Snapshot.Sha256, next.Snapshot.Sha256);
        Assert.True(next.ForChapter("chapter").RequiresVerification);
    }

    [Fact]
    public async Task Deleted_assets_and_invalid_replacements_report_drift_and_do_not_rewrite_context()
    {
        await SeedLecturesAsync();
        await AddTranscriptAsync("transcript", Lecture, [(Original, null, 0)]);
        var path = Path.Combine(_harness.Paths.RootDirectory, "notes.txt");
        await File.WriteAllTextAsync(path, "Dovadă din material.");
        var attachment = await AttachAsync("attachment", Lecture, path);
        var selection = new StudyGuideSourceSelection(Lecture, Materials: [attachment]);
        var first = await _builder.StartAsync("job", selection, [], 8192);
        File.Delete(path);
        var deleted = Assert.Single(await _builder.InspectSourcesAsync("job"), item => item.AtStart.Material == attachment);
        Assert.Equal(StudyGuideSourceState.Missing, deleted.State);

        await File.WriteAllTextAsync(path, "Fișier înlocuit.");
        var replaced = await _builder.StartAsync("job-replacement", selection, [], 8192);
        Assert.Single(replaced.Snapshot.Fragments);
        Assert.Contains(replaced.Notices, item => item.Material == attachment && item.Code == "content_hash_mismatch");

        await using (var db = _harness.Factory.CreateDbContext())
        {
            db.Attachments.Remove(await db.Attachments.SingleAsync(row => row.Id == attachment.Id));
            await db.SaveChangesAsync();
        }
        var removed = Assert.Single(await _builder.InspectSourcesAsync("job"), item => item.AtStart.Material == attachment);
        Assert.Equal(StudyGuideSourceState.Missing, removed.State);
        var resumed = await _store.ReadAsync("job");
        Assert.Equal(first.Snapshot.Sha256, resumed.Snapshot.Sha256);
        Assert.Contains(resumed.Snapshot.Fragments, fragment => fragment.Text == "Dovadă din material.");
    }

    [Fact]
    public async Task Map_reduce_reuses_every_window_after_sources_and_index_change()
    {
        await SeedLecturesAsync();
        var source = Enumerable.Range(0, 9).Select(index =>
            ($"Segmentul {index} " + new string((char)('a' + index), 750), (string?)null, index * 2000L)).ToArray();
        await AddTranscriptAsync("transcript", Lecture, source);
        await _rag.IndexLectureAsync(Lecture);
        var context = await _builder.StartAsync("map", new(Lecture), [new("chapter", "segmentul")], 8192);
        Assert.True(context.Plan.Windows.Length > 1);
        var mapped = context.Plan.Windows.Select(window => context.ForWindow(window.Id)).ToArray();
        Assert.Equal(9, mapped.SelectMany(window => window.Fragments).Count());
        var ledger = context.Plan.Windows.Select((window, index) => new StudyGuideWindowOutcome(window.Id,
            index == 0 ? StudyGuideWindowStatus.Processed : StudyGuideWindowStatus.Skipped,
            index == 0 ? null : "Acoperită separat în raport.")).ToArray();
        var coverage = context.MeasureCoverage(ledger);
        Assert.Equal(1, coverage.ProcessedWindows);
        Assert.Equal(9, coverage.SelectedFragments);
        Assert.Equal(mapped[0].Fragments.Length, coverage.CoveredFragments);
        Assert.Throws<InvalidDataException>(() => context.MeasureCoverage([new(context.Plan.Windows[0].Id, StudyGuideWindowStatus.Skipped)]));
        Assert.Equal(context.Plan.Windows.Length, context.MeasureCoverage([]).PendingWindows);

        await using (var db = _harness.Factory.CreateDbContext())
        {
            var segment = await db.AiTranscriptSegments.SingleAsync(row => row.Id == "transcript-0");
            segment.TextEdited = Replacement;
            segment.UpdatedAt = 2000;
            await db.SaveChangesAsync();
        }
        await _rag.IndexLectureAsync(Lecture);
        var resumed = await _store.ReadAsync("map");
        Assert.Equal(context.Plan.Sha256, resumed.Plan.Sha256);
        Assert.Equal(context.Snapshot.Sha256, resumed.Snapshot.Sha256);
        Assert.Equal(mapped.SelectMany(window => window.Fragments),
            resumed.Plan.Windows.SelectMany(window => resumed.ForWindow(window.Id).Fragments));
        Assert.Equal(StudyGuideSourceState.Changed, Assert.Single(await _builder.InspectSourcesAsync("map")).State);
    }

    [Fact]
    public async Task Retrieval_excludes_unselected_and_other_course_material_even_when_indexed()
    {
        await SeedLecturesAsync();
        await AddTranscriptAsync("transcript", Lecture, [(Original, null, 0)]);
        var unselected = await AddNoteAsync("not-selected", Lecture, "pinguin ispititor", null);
        var allowed = await AddNoteAsync("optional", SameCourse, "geologie stratificată", 800);
        var denied = await AddNoteAsync("outside", OtherCourse, "megafauna periferică", null);
        foreach (var note in new[] { unselected, allowed, denied })
            await _rag.IndexNoteAsync(note.Id);
        await _rag.IndexLectureAsync(Lecture);

        StudyGuideTopic[] topics =
        [
            new("home", "fotosinteza"), new("unselected", "pinguin"),
            new("course", "geologie"), new("outside", "megafauna")
        ];
        var selection = new StudyGuideSourceSelection(Lecture, Materials: [allowed, denied]);
        var limited = await _builder.StartAsync("limited", selection, topics, 8192);
        Assert.False(limited.ForChapter("home").RequiresVerification);
        Assert.True(limited.ForChapter("course").RequiresVerification);
        Assert.Contains(limited.Notices, notice => notice.Material == allowed && notice.Code == "outside_approved_scope");

        var expanded = await _builder.StartAsync("expanded", selection with { AllowSameCourse = true }, topics, 8192);
        Assert.True(expanded.ForChapter("unselected").RequiresVerification);
        Assert.True(expanded.ForChapter("outside").RequiresVerification);
        Assert.Equal("geologie stratificată", Assert.Single(expanded.ForChapter("course").Fragments).Text);
        Assert.DoesNotContain(expanded.Snapshot.Fragments, item => item.Reference.SourceId == denied.Id ||
            item.Reference.SourceId == unselected.Id);
        Assert.Throws<InvalidDataException>(() => expanded.ResolveChapterCitations("home", ["N1"]));
        Assert.Throws<InvalidDataException>(() => expanded.ResolveChapterCitations("home", ["S9999"]));
        var noteLocator = Assert.IsType<StudyGuideNoteLocator>(Assert.Single(expanded.Snapshot.Fragments,
            item => item.Reference.SourceId == allowed.Id).Reference.Locator);
        Assert.Equal(800, noteLocator.TimestampMs);
    }

    [Fact]
    public async Task Office_locators_follow_real_paragraphs_and_presentation_order()
    {
        await SeedLecturesAsync();
        var docx = Path.Combine(_harness.Paths.RootDirectory, "material.docx");
        WriteZip(docx, ("word/document.xml", """
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
              <w:body><w:p/><w:p><w:r><w:t>Al doilea paragraf.</w:t></w:r></w:p></w:body>
            </w:document>
            """));
        var pptx = Path.Combine(_harness.Paths.RootDirectory, "material.pptx");
        WriteZip(pptx,
            ("ppt/presentation.xml", """
                <p:presentation xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"
                    xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <p:sldIdLst><p:sldId id="20" r:id="rId3"/><p:sldId id="30" r:id="rId1"/></p:sldIdLst>
                </p:presentation>
                """),
            ("ppt/_rels/presentation.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide3.xml"/>
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide1.xml"/>
                </Relationships>
                """),
            ("ppt/slides/slide3.xml", Slide("Prima pagină din prezentare.")),
            ("ppt/slides/slide1.xml", Slide("A doua pagină din prezentare.")));

        var docs = await AttachAsync("docx", Lecture, docx);
        var slides = await AttachAsync("pptx", Lecture, pptx);
        var bookmark = await AddBookmarkAsync("bookmark");
        var context = await _builder.StartAsync("office", new(Lecture, false, Materials: [docs, slides, docs, bookmark]), [], 8192);
        Assert.Equal(4, context.Snapshot.Fragments.Length);
        var locators = context.Snapshot.Fragments.ToDictionary(fragment => fragment.Text, fragment => fragment.Reference.Locator);
        Assert.Equal("word/document.xml#p2", Assert.IsType<StudyGuideAttachmentLocator>(locators["Al doilea paragraf."]).SectionId);
        Assert.Equal(1, Assert.IsType<StudyGuideSlideLocator>(locators["Prima pagină din prezentare."]).Slide);
        Assert.Equal(2, Assert.IsType<StudyGuideSlideLocator>(locators["A doua pagină din prezentare."]).Slide);
        Assert.Equal(5800, Assert.IsType<StudyGuideBookmarkLocator>(locators["Moment important"]).TimestampMs);
    }

    [Fact]
    public async Task Chapter_history_records_references_from_a_validated_v2_document_only()
    {
        await SeedLecturesAsync();
        await AddTranscriptAsync("transcript", Lecture, [(Original, null, 0), (Replacement, null, 4000)]);
        var context = await _builder.StartAsync("citations", new(Lecture), [new("chapter-01", "fotosinteza")], 8192);
        var outcomes = context.Plan.Windows.Select(window =>
            new StudyGuideWindowOutcome(window.Id, StudyGuideWindowStatus.Processed)).ToImmutableArray();
        const string wire = """
            {
              "schemaVersion": 2, "title": "Fotosinteză", "language": "ro-RO",
              "executiveSummary": [], "learningObjectives": [],
              "chapters": [
                { "id": "chapter-01", "title": "Procesul", "order": 1, "sourceAliases": ["S1"], "blocks": [
                  { "type": "paragraph", "text": "Fotosinteza folosește lumina.", "origin": "course", "sourceAliases": ["S1"] }
                ] }
              ],
              "keyPoints": [], "definitions": [], "formulas": [], "examples": [], "tables": [], "diagrams": [],
              "conclusions": [], "glossary": [], "uncertain": []
            }
            """;
        var valid = StudyGuideContract.Validate(wire, context.Snapshot, context.Plan, outcomes);
        Assert.Empty(valid.Issues);
        var studyGuide = Assert.IsType<ValidatedStudyGuide>(valid.Value);
        await _store.RecordChapterCitationsAsync("citations", "chapter-01", "record-1", studyGuide);
        var recorded = Assert.Single(await _store.ReadHistoryAsync("citations"));
        Assert.Equal("citations_recorded", recorded.Kind);
        Assert.Equal(context.Snapshot.Sha256, recorded.SnapshotSha256);
        Assert.Equal(Assert.Single(studyGuide.Document.Chapters[0].ReferenceIds), Assert.Single(recorded.ReferenceIds));

        var outOfChapter = StudyGuideContract.Validate(wire.Replace("S1", "S2", StringComparison.Ordinal),
            context.Snapshot, context.Plan, outcomes);
        Assert.Empty(outOfChapter.Issues);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _store.RecordChapterCitationsAsync("citations", "chapter-01", "record-2",
                Assert.IsType<ValidatedStudyGuide>(outOfChapter.Value)));
        Assert.Single(await _store.ReadHistoryAsync("citations"));
    }

    [Fact]
    public async Task Corrupt_snapshot_fails_closed_and_same_job_cannot_switch_materials()
    {
        await SeedLecturesAsync();
        await AddTranscriptAsync("transcript", Lecture, [(Original, null, 0)]);
        var snapshot = await _builder.StartAsync("immutable", new(Lecture), [], 8192);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _builder.StartAsync("immutable", new(Lecture), [], 4096));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _builder.StartAsync("new", new(Lecture), [], 131072));
        var path = Assert.Single(Directory.GetFiles(Path.Combine(_harness.Paths.RootDirectory, "ai-studio"), "context.json",
            SearchOption.AllDirectories));
        var json = await File.ReadAllTextAsync(path);
        Assert.Contains(snapshot.Snapshot.Sha256, json, StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, json.Replace(snapshot.Snapshot.Sha256, new string('1', 64), StringComparison.Ordinal));
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.ReadAsync("immutable"));
        await Assert.ThrowsAsync<InvalidDataException>(() => _builder.StartAsync("immutable", new(Lecture), [], 8192));
    }

    [Fact]
    public async Task Concurrent_start_and_operation_replay_choose_a_single_context_and_history_entry()
    {
        await SeedLecturesAsync();
        await AddTranscriptAsync("transcript", Lecture, [(Original, null, 0)]);
        var tasks = Enumerable.Range(0, 4)
            .Select(_ => _builder.StartAsync("concurrent", new(Lecture), [new("chapter", "fotosinteza")], 8192));
        var results = await Task.WhenAll(tasks);
        Assert.Single(results.Select(result => result.Snapshot.Sha256).Distinct());
        Assert.Single(results.Select(result => result.CreatedUtc).Distinct());
        var history = Enumerable.Range(0, 4).Select(_ => _store.PrepareRegenerationAsync("concurrent", "chapter", "once"));
        await Task.WhenAll(history);
        Assert.Single(await _store.ReadHistoryAsync("concurrent"));
    }

    [Fact]
    public async Task Unverifiable_fragments_are_reported_and_empty_snapshots_are_rejected()
    {
        await SeedLecturesAsync();
        await AddTranscriptAsync("transcript", Lecture, [("Marcaj nevalid.", null, -30), (" ", null, 0)]);
        var failure = await Assert.ThrowsAsync<StudyGuideNoSourcesException>(() =>
            _builder.StartAsync("unverifiable", new(Lecture), [], 8192));
        Assert.Contains(failure.Notices, item => item.Code == "invalid_segment_locator");
        Assert.Contains(failure.Notices, item => item.Code == "no_verifiable_text");
        await Assert.ThrowsAsync<FileNotFoundException>(() => _store.ReadAsync("unverifiable"));
    }

    private async Task SeedLecturesAsync()
    {
        await using var db = _harness.Factory.CreateDbContext();
        db.Courses.AddRange(new CourseEntity { Id = "science", Title = "Științe" },
            new CourseEntity { Id = "other", Title = "Alt curs" });
        db.Lectures.AddRange(
            new LectureEntity { Id = Lecture, CourseId = "science", Title = "Lecția", State = LectureState.Ready },
            new LectureEntity { Id = SameCourse, CourseId = "science", Title = "Alta", State = LectureState.Ready },
            new LectureEntity { Id = OtherCourse, CourseId = "other", Title = "Externă", State = LectureState.Ready });
        await db.SaveChangesAsync();
    }

    private async Task AddTranscriptAsync(string id, string lectureId, (string Text, string? Edited, long Start)[] segments,
        bool completed = true)
    {
        await using var db = _harness.Factory.CreateDbContext();
        db.AiTranscripts.Add(new AiTranscriptEntity
        {
            Id = id, LectureId = lectureId, JobId = id + "-job", ModelId = "fixture",
            Status = completed ? AiTranscriptEntity.StateCompleted : AiTranscriptEntity.StateProcessing,
            CreatedAt = completed ? 1 : 2, UpdatedAt = 1, SegmentCount = segments.Length
        });
        db.AiTranscriptSegments.AddRange(segments.Select((row, index) => new AiTranscriptSegmentEntity
        {
            Id = $"{id}-{index}", TranscriptId = id, SegmentIndex = index, StartMs = row.Start,
            EndMs = row.Start + 1000, TextRaw = row.Text, TextEdited = row.Edited, UpdatedAt = 1
        }));
        await db.SaveChangesAsync();
    }

    private async Task<StudyGuideMaterialId> AttachAsync(string id, string lectureId, string path)
    {
        await using var db = _harness.Factory.CreateDbContext();
        db.Attachments.Add(new AttachmentEntity
        {
            Id = id, LectureId = lectureId, Kind = "document", StoredPath = path, OriginalFilename = Path.GetFileName(path),
            MimeType = "application/octet-stream", Sha256 = FileHash(path), SizeBytes = new FileInfo(path).Length, UpdatedAt = 1
        });
        await db.SaveChangesAsync();
        return new(StudyGuideMaterialKind.Attachment, id);
    }

    private async Task UpdateAttachmentHashAsync(string id, string path)
    {
        await using var db = _harness.Factory.CreateDbContext();
        var attachment = await db.Attachments.SingleAsync(row => row.Id == id);
        attachment.Sha256 = FileHash(path);
        attachment.UpdatedAt++;
        await db.SaveChangesAsync();
    }

    private async Task<StudyGuideMaterialId> AddNoteAsync(string id, string lecture, string text, long? timestamp)
    {
        await using var db = _harness.Factory.CreateDbContext();
        db.Notes.Add(new NoteEntity { Id = id, LectureId = lecture, Kind = "quick", Body = text, TimestampMs = timestamp, Rev = 1 });
        await db.SaveChangesAsync();
        return new(StudyGuideMaterialKind.Note, id);
    }

    private async Task<StudyGuideMaterialId> AddBookmarkAsync(string id)
    {
        await using var db = _harness.Factory.CreateDbContext();
        db.Bookmarks.Add(new BookmarkEntity { Id = id, LectureId = Lecture, Type = "important", Label = "Moment important",
            TimestampMs = 5800, Rev = 1 });
        await db.SaveChangesAsync();
        return new(StudyGuideMaterialKind.Bookmark, id);
    }

    private static void WritePdf(string path, params string[] pages)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        Document.Create(document =>
        {
            foreach (var text in pages)
                document.Page(page => page.Content().Text(text));
        }).GeneratePdf(path);
    }

    private static string FileHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static void WriteZip(string path, params (string Entry, string Text)[] entries)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
    }

    private static string Slide(string text) => $"""
        <p:sld xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"
            xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><a:t>{text}</a:t></p:sld>
        """;

    public void Dispose() => _harness.Dispose();
}
