using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using LectureCompanion.Services;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class Phase7RagChatTests
{
    private const string CourseA = "course-a";
    private const string CourseB = "course-b";
    private const string LectureA = "lecture-a";
    private const string LectureB = "lecture-b";

    [Fact]
    public async Task Semantic_index_ranks_paraphrases_and_tracks_the_embedding_model()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(harness, CourseA, "Biologie", LectureA, "Celula",
            ("Celulele produc energie în mitocondrii.", 120_000L));
        await SeedLectureAsync(harness, CourseB, "Economie", LectureB, "Investiții",
            ("Criza financiară a redus investițiile.", 10_000L));
        var current = await harness.Settings.LoadAsync();
        await harness.Settings.SaveAsync(current with { EmbeddingModelId = "embedding-a" });
        var rag = new RagIndexService(harness.Factory, new DocumentTextExtractor(),
            localModels: new SemanticFixture(), settings: harness.Settings);
        Assert.True(await rag.IndexSemanticAsync() >= 2);
        Assert.Equal(0, await rag.IndexSemanticAsync());

        var query = new RagQuery("Organitele generează ATP.", SourceTypes: [RagSourceTypes.Transcript], RequireSemantic: true);
        var hit = Assert.Single(await rag.SearchAsync(query));
        Assert.Equal(LectureA, hit.LectureId);
        Assert.Equal(120_000L, hit.StartMs);
        Assert.False(hit.FtsMatch);
        Assert.Equal(1, hit.VectorScore, 6);

        await harness.Settings.SaveAsync(current with { EmbeddingModelId = "embedding-b" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => rag.SearchAsync(query));
        Assert.True(await rag.IndexSemanticAsync() >= 2);
        Assert.Equal(LectureA, Assert.Single(await rag.SearchAsync(query)).LectureId);
    }

    private sealed class SemanticFixture : ILocalModelClient
    {
        public Task<string> ImportModelAsync(AiModelImportRequest request, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<AiEmbeddingResult> EmbedAsync(AiEmbeddingRequest request, CancellationToken ct = default)
        {
            var vectors = request.Texts.Select(text => text.Contains("mitocondrii", StringComparison.Ordinal) ||
                text.Contains("ATP", StringComparison.Ordinal) ? new[] { 4f, 0f } : new[] { 0f, 2f }).ToList();
            return Task.FromResult(new AiEmbeddingResult(vectors));
        }
    }

    [Fact]
    public async Task Rebuild_indexes_transcripts_and_returns_timestamps()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Un arbore binar are noduri cu cel mult doi copii.", 125_000L),
            ("Rădăcina este primul nod al arborelui.", 180_000L));

        var rag = CreateRag(harness);
        var result = await rag.RebuildAsync();

        Assert.True(result.Documents >= 2);
        Assert.True(result.Chunks >= 2);
        var hits = await rag.SearchAsync(new RagQuery("arbore binar doi copii", LectureId: LectureA));
        Assert.NotEmpty(hits);
        Assert.Equal(RagSourceTypes.Transcript, hits[0].SourceType);
        Assert.Equal(125_000L, hits[0].StartMs);
        Assert.Contains("doi copii", hits[0].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Rebuild_is_idempotent_and_removes_duplicates()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Un arbore binar are cel mult doi copii.", 0L));
        var rag = CreateRag(harness);

        await rag.RebuildAsync();
        var first = await rag.GetStatsAsync();
        await rag.RebuildAsync();
        var second = await rag.GetStatsAsync();

        Assert.Equal(first.Documents, second.Documents);
        Assert.Equal(first.Chunks, second.Chunks);
    }

    [Fact]
    public async Task Note_edit_updates_incrementally_without_duplicating()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 0L));
        var noteId = "note-1";
        await using (var db = harness.Factory.CreateDbContext())
        {
            db.Notes.Add(new NoteEntity
            {
                Id = noteId,
                LectureId = LectureA,
                Body = "Termen unicat alpha pentru notiță.",
                Kind = "quick",
                CreatedAt = 1000,
                UpdatedAt = 1000,
                Rev = 1,
            });
            await db.SaveChangesAsync();
        }

        var rag = CreateRag(harness);
        await rag.IndexNoteAsync(noteId);
        var before = await rag.GetStatsAsync();
        var oldHits = await rag.SearchAsync(new RagQuery("termen unicat alpha", SourceTypes: [RagSourceTypes.Note]));
        Assert.NotEmpty(oldHits);

        await using (var db = harness.Factory.CreateDbContext())
        {
            var note = await db.Notes.FirstAsync(n => n.Id == noteId);
            note.Body = "Termen unicat beta după editare.";
            note.UpdatedAt = 2000;
            await db.SaveChangesAsync();
        }

        await rag.IndexNoteAsync(noteId);
        var after = await rag.GetStatsAsync();
        var newHits = await rag.SearchAsync(new RagQuery("termen unicat beta", SourceTypes: [RagSourceTypes.Note]));
        var staleHits = await rag.SearchAsync(new RagQuery("termen unicat alpha", SourceTypes: [RagSourceTypes.Note]));

        Assert.Equal(before.Documents, after.Documents);
        Assert.Equal(before.Chunks, after.Chunks);
        Assert.NotEmpty(newHits);
        Assert.DoesNotContain(staleHits, h => h.Text.Contains("alpha", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Search_filters_by_course_and_lecture()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are rădăcină și frunze.", 0L));
        await SeedLectureAsync(
            harness,
            CourseB,
            "Baze de date",
            LectureB,
            "Indexare",
            ("Un index accelerează căutarea în tabel.", 0L));
        var rag = CreateRag(harness);
        await rag.RebuildAsync();

        var courseAHits = await rag.SearchAsync(new RagQuery("arbore binar", CourseId: CourseA));
        var courseBHits = await rag.SearchAsync(new RagQuery("arbore binar", CourseId: CourseB));
        var allHits = await rag.SearchAsync(new RagQuery("index căutare tabel", LectureId: LectureB));

        Assert.NotEmpty(courseAHits);
        Assert.All(courseAHits, h => Assert.Equal(CourseA, h.CourseId));
        Assert.Empty(courseBHits);
        Assert.NotEmpty(allHits);
        Assert.All(allHits, h => Assert.Equal(LectureB, h.LectureId));
    }

    [Fact]
    public async Task Romanian_diacritics_are_searchable_without_diacritics()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Matematică",
            LectureA,
            "Definiții",
            ("O definiție riguroasă a șirului și a mulțimii.", 0L));
        var rag = CreateRag(harness);
        await rag.RebuildAsync();

        var hits = await rag.SearchAsync(new RagQuery("definitie sir multime"));

        Assert.NotEmpty(hits);
        Assert.Contains("definiție", hits[0].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Pdf_attachment_is_extracted_with_page_metadata()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 0L));
        QuestPDF.Settings.License = LicenseType.Community;
        var pdfPath = Path.Combine(harness.Paths.RootDirectory, "curs.pdf");
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.Content().Text("Un arbore binar de căutare păstrează ordinea cheilor.");
            });
        }).GeneratePdf(pdfPath);
        var attachmentId = "attachment-pdf";
        await using (var db = harness.Factory.CreateDbContext())
        {
            db.Attachments.Add(new AttachmentEntity
            {
                Id = attachmentId,
                LectureId = LectureA,
                Kind = "document",
                OriginalFilename = "curs.pdf",
                StoredPath = pdfPath,
                MimeType = "application/pdf",
                SizeBytes = new FileInfo(pdfPath).Length,
                Sha256 = "test",
                CreatedAt = 1000,
                UpdatedAt = 1000,
            });
            await db.SaveChangesAsync();
        }

        var rag = CreateRag(harness);
        await rag.IndexAttachmentAsync(attachmentId);
        var hits = await rag.SearchAsync(new RagQuery("arbore binar căutare chei", SourceTypes: [RagSourceTypes.Attachment]));

        Assert.NotEmpty(hits);
        Assert.Equal(1, hits[0].Page);
    }

    [Fact]
    public async Task Txt_attachment_is_extracted_locally()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 0L));
        var path = Path.Combine(harness.Paths.RootDirectory, "notite.txt");
        await File.WriteAllTextAsync(path, "Notiță despre traversarea în preordine și postordine.", Encoding.UTF8);
        await using (var db = harness.Factory.CreateDbContext())
        {
            db.Attachments.Add(new AttachmentEntity
            {
                Id = "attachment-txt",
                LectureId = LectureA,
                Kind = "document",
                OriginalFilename = "notite.txt",
                StoredPath = path,
                MimeType = "text/plain",
                SizeBytes = new FileInfo(path).Length,
                Sha256 = "test",
                CreatedAt = 1000,
                UpdatedAt = 1000,
            });
            await db.SaveChangesAsync();
        }

        var rag = CreateRag(harness);
        await rag.IndexAttachmentAsync("attachment-txt");
        var hits = await rag.SearchAsync(new RagQuery("traversare preordine postordine", SourceTypes: [RagSourceTypes.Attachment]));

        Assert.NotEmpty(hits);
        Assert.Contains("preordine", hits[0].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Chat_refuses_when_no_source_exists()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 0L));
        var completion = new RecordingCompletion();
        var chat = CreateChat(harness, completion);
        var conversation = await chat.CreateConversationAsync();

        var result = await chat.AskAsync(new ChatAskRequest(
            conversation,
            "Care este capitala Franței?",
            new ChatScope(AiChatModes.Lecture, LectureId: LectureA, CourseOnly: true)));

        Assert.True(result.AssistantMessage.Message.InsufficientEvidence);
        Assert.Empty(result.AssistantMessage.Citations);
        Assert.Contains("nu găsesc", result.AssistantMessage.Message.Content, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, completion.Calls);
        var messages = await chat.GetMessagesAsync(conversation);
        Assert.Equal(2, messages.Count);
        Assert.Equal("user", messages[0].Message.Role);
        Assert.Equal("assistant", messages[1].Message.Role);
    }

    [Fact]
    public async Task Chat_returns_grounded_answer_with_citations()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Un arbore binar are cel mult doi copii pe nod.", 90_000L));
        var completion = new RecordingCompletion(
            origin: AiChatOrigins.Course,
            citeFirst: true,
            text: "Un nod are cel mult doi copii.");
        var chat = CreateChat(harness, completion);
        var conversation = await chat.CreateConversationAsync();

        var result = await chat.AskAsync(new ChatAskRequest(
            conversation,
            "Câți copii are un nod într-un arbore binar?",
            new ChatScope(AiChatModes.Lecture, LectureId: LectureA, CourseOnly: true)));

        Assert.False(result.AssistantMessage.Message.InsufficientEvidence);
        Assert.NotEmpty(result.AssistantMessage.Citations);
        Assert.Equal(AiChatOrigins.Course, result.AssistantMessage.Citations[0].Origin);
        Assert.Equal(90_000L, result.AssistantMessage.Citations[0].StartMs);
        Assert.Contains("doi copii", result.AssistantMessage.Message.Content, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, completion.Calls);
    }

    [Fact]
    public async Task Chat_general_mode_marks_general_knowledge_and_does_not_fake_course_citations()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 0L));
        var completion = new RecordingCompletion(origin: AiChatOrigins.General, citeFirst: false, text: "Paris este capitala Franței.");
        var chat = CreateChat(harness, completion);
        var conversation = await chat.CreateConversationAsync();

        var result = await chat.AskAsync(new ChatAskRequest(
            conversation,
            "Care este capitala Franței?",
            new ChatScope(AiChatModes.All, CourseOnly: false)));

        Assert.True(result.UsedGeneralKnowledge);
        Assert.Empty(result.AssistantMessage.Citations);
        Assert.Single(result.AssistantMessage.Segments);
        Assert.Equal(AiChatOrigins.General, result.AssistantMessage.Segments[0].Origin);
        Assert.Equal("Paris este capitala Franței.", result.AssistantMessage.Message.Content);
    }

    [Fact]
    public async Task Conversation_lifecycle_titles_archive_and_delete()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 0L));
        var completion = new RecordingCompletion();
        var chat = CreateChat(harness, completion);
        var first = await chat.CreateConversationAsync();
        var second = await chat.CreateConversationAsync("Titlu manual");

        await chat.AskAsync(new ChatAskRequest(
            first,
            "Explică ce este un arbore binar.",
            new ChatScope(AiChatModes.Lecture, LectureId: LectureA)));
        var firstInfo = await chat.GetConversationAsync(first);
        Assert.NotNull(firstInfo);
        Assert.StartsWith("Explică ce este un arbore binar", firstInfo!.Conversation.Title);

        await chat.SetArchivedAsync(second, true);
        var visible = await chat.GetConversationsAsync();
        var all = await chat.GetConversationsAsync(includeArchived: true);
        Assert.DoesNotContain(visible, c => c.Conversation.Id == second);
        Assert.Contains(all, c => c.Conversation.Id == second);

        await chat.DeleteConversationAsync(first);
        var afterDelete = await chat.GetConversationsAsync(includeArchived: true);
        Assert.DoesNotContain(afterDelete, c => c.Conversation.Id == first);
        Assert.Empty(await chat.GetMessagesAsync(first));
    }

    [Fact]
    public async Task App_commands_parse_and_require_confirmation_for_mutations()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 120_000L));
        var commands = new AppCommandService(harness.Library);
        var context = new AppCommandContext(
            [
                new LectureOption(LectureA, "Arbori binari", CourseA, "Structuri de date", 2000),
            ],
            [new CourseOption(CourseA, "Structuri de date")],
            CurrentLectureId: LectureA,
            CurrentPositionMs: 120_000);

        var open = commands.Parse("Deschide lecția despre arbori", context, fromVoice: false);
        Assert.True(open.Recognized);
        Assert.Equal(AppCommandKinds.OpenLecture, open.Command!.Kind);

        var timestamp = commands.Parse("Mergi la minutul 2:30", context, fromVoice: true);
        Assert.True(timestamp.Recognized);
        Assert.Equal(150_000L, timestamp.Command!.PositionMs);

        var note = commands.Parse("Creează o notiță cu arborii au doi copii", context, fromVoice: true);
        Assert.True(note.Recognized);
        Assert.True(note.Command!.RequiresConfirmation);
        var unconfirmed = await commands.ExecuteAsync(note.Command, confirmed: false, context);
        Assert.False(unconfirmed.Executed);
        var confirmed = await commands.ExecuteAsync(note.Command, confirmed: true, context);
        Assert.True(confirmed.Executed);
        Assert.NotNull(confirmed.CreatedNoteId);

        var ambiguous = commands.Parse("Deschide lecția", new AppCommandContext([], []), fromVoice: true);
        Assert.False(ambiguous.Recognized);
    }

    [Fact]
    public async Task App_command_delete_note_requires_confirmation_and_an_explicit_target()
    {
        using var harness = new TestHarness();
        await SeedLectureAsync(
            harness,
            CourseA,
            "Structuri de date",
            LectureA,
            "Arbori binari",
            ("Arborele binar are noduri.", 0L));
        var firstNoteId = await harness.Library.CreateNoteAsync(LectureA, "Notița aleasă", null, "quick");
        var secondNoteId = await harness.Library.CreateNoteAsync(LectureA, "Notiță păstrată", null, "quick");
        var commands = new AppCommandService(harness.Library);
        var context = new AppCommandContext(
            [new LectureOption(LectureA, "Arbori binari", CourseA, "Structuri de date", 2000)],
            [new CourseOption(CourseA, "Structuri de date")],
            CurrentLectureId: LectureA);

        var parsed = commands.Parse("Șterge notița", context, fromVoice: true);
        Assert.True(parsed.Recognized);
        Assert.True(parsed.Command!.RequiresConfirmation);

        var unconfirmed = await commands.ExecuteAsync(
            parsed.Command with { NoteId = firstNoteId },
            confirmed: false,
            context);
        Assert.False(unconfirmed.Executed);

        var missingTarget = await commands.ExecuteAsync(
            parsed.Command,
            confirmed: true,
            context);
        Assert.False(missingTarget.Executed);
        Assert.True(missingTarget.RequiresConfirmation);

        await using (var beforeDelete = await harness.Factory.CreateDbContextAsync())
        {
            Assert.True(await beforeDelete.Notes.AnyAsync(note => note.Id == firstNoteId));
            Assert.True(await beforeDelete.Notes.AnyAsync(note => note.Id == secondNoteId));
        }

        var deleted = await commands.ExecuteAsync(
            parsed.Command with { NoteId = firstNoteId },
            confirmed: true,
            context);
        Assert.True(deleted.Executed);

        await using var afterDelete = await harness.Factory.CreateDbContextAsync();
        Assert.False(await afterDelete.Notes.AnyAsync(note => note.Id == firstNoteId));
        Assert.True(await afterDelete.Notes.AnyAsync(note => note.Id == secondNoteId));
    }

    private static RagIndexService CreateRag(TestHarness harness) =>
        new(harness.Factory, new DocumentTextExtractor());

    private static ChatService CreateChat(TestHarness harness, IChatCompletion completion) =>
        new(harness.Factory, CreateRag(harness), completion);

    private static async Task SeedLectureAsync(
        TestHarness harness,
        string courseId,
        string courseTitle,
        string lectureId,
        string lectureTitle,
        params (string Text, long StartMs)[] segments)
    {
        await using var db = harness.Factory.CreateDbContext();
        if (!await db.Courses.AnyAsync(c => c.Id == courseId))
        {
            db.Courses.Add(new CourseEntity
            {
                Id = courseId,
                Title = courseTitle,
                CreatedAt = 1000,
                UpdatedAt = 1000,
                Rev = 1,
            });
        }

        if (await db.Lectures.AnyAsync(l => l.Id == lectureId))
        {
            await db.SaveChangesAsync();
            return;
        }

        db.Lectures.Add(new LectureEntity
        {
            Id = lectureId,
            CourseId = courseId,
            Title = lectureTitle,
            RecordedAt = 1000,
            DurationMs = 600_000,
            State = LectureState.Ready,
            CreatedAt = 1000,
            UpdatedAt = 1000,
            Rev = 1,
        });
        var transcriptId = "transcript-" + lectureId;
        db.AiTranscripts.Add(new AiTranscriptEntity
        {
            Id = transcriptId,
            LectureId = lectureId,
            JobId = "job-" + lectureId,
            Language = "ro",
            LanguageMode = "manual",
            ModelId = "whisper-small-q5_1",
            Status = AiTranscriptEntity.StateCompleted,
            SegmentCount = segments.Length,
            CreatedAt = 1000,
            UpdatedAt = 1000,
        });
        var index = 0;
        foreach (var (text, start) in segments)
        {
            db.AiTranscriptSegments.Add(new AiTranscriptSegmentEntity
            {
                Id = $"seg-{lectureId}-{index}",
                TranscriptId = transcriptId,
                SegmentIndex = index,
                StartMs = start,
                EndMs = start + 4000,
                TextRaw = text,
                Confidence = 0.9,
                CreatedAt = 1000,
                UpdatedAt = 1000,
            });
            index++;
        }

        var document = new AiLessonDocument(
            lectureTitle,
            ["Rezumat despre " + lectureTitle],
            ["Obiectiv: înțelegerea conceptului"],
            [new AiLessonChapter("Introducere", 0, 5000, "Capitol despre " + lectureTitle, [$"seg-{lectureId}-0"])],
            [new AiSourcedText("Idee-cheie din curs", [$"seg-{lectureId}-0"], AiChatOrigins.Course)],
            [new AiDefinition("Concept", "Definiția conceptului din curs", [$"seg-{lectureId}-0"])],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [new AiUncertainItem("Afirmație de verificat", "Nu are sursă explicită")]);
        db.AiLessonGenerations.Add(new AiLessonGenerationEntity
        {
            Id = "lesson-" + lectureId,
            LectureId = lectureId,
            TranscriptId = transcriptId,
            JobId = "lesson-job-" + lectureId,
            ModelId = "qwen2.5-3b-instruct-q4_k_m",
            Level = "balanced",
            Style = "lecture_notes",
            PromptVersion = "lesson-v1",
            Status = AiLessonGenerationEntity.StateCompleted,
            DocumentJson = JsonSerializer.Serialize(document, AiTranscriptJson.Options),
            CreatedAt = 1000,
            UpdatedAt = 1000,
        });
        await db.SaveChangesAsync();
    }

    private sealed class RecordingCompletion(
        string origin = AiChatOrigins.Course,
        bool citeFirst = true,
        string text = "Răspuns verificat din curs.") : IChatCompletion
    {
        public int Calls { get; private set; }

        public Task<AiChatResult> CompleteAsync(AiChatRequest request, CancellationToken ct = default)
        {
            Calls++;
            var ids = citeFirst && request.Context.Count > 0
                ? new[] { request.Context[0].Id }
                : Array.Empty<string>();
            var segments = new[]
            {
                new AiChatAnswerSegment(text, origin, ids),
            };
            return Task.FromResult(new AiChatResult(
                request.ModelId,
                "test-v1",
                "CPU",
                0,
                1,
                null,
                1,
                1,
                null,
                null,
                text,
                segments,
                ids,
                false,
                []));
        }
    }
}
