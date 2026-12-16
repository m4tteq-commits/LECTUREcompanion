using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.LocalAI;
using LectureCompanion.LocalAI.Jobs;
using LectureCompanion.LocalAI.Llm;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class StudyGuidePipelineTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly StudyGuideOptions TextOnly = new(false, false, false);

    [Fact]
    public async Task Single_transcript_generates_academic_blocks_and_preserves_alias_and_timestamp()
    {
        var request = Request([[Source("S1", "Energie. Energia se conservă. E = mc².", 1200)]]);
        var model = new Model((call, sources) =>
        {
            if (call.Part == StudyGuidePart.Chapter)
                return """{"blocks":[{"type":"paragraph","text":"Energia se conservă.","origin":"course","sourceAliases":["S1"]}],"definitions":[{"term":"Energie","definition":"Energia se conservă.","origin":"course","sourceAliases":["S1"]}],"formulas":[{"name":"Energie","latex":"E = mc²","plainText":"E = mc²","variables":[],"origin":"course","sourceAliases":["S1"]}],"uncertain":[]}""";
            return Answer(call, sources);
        });
        var result = await RunAsync(request, model);
        var document = ReadDocument(request, result);
        Assert.Equal("E = mc²", Assert.Single(document.Formulas).PlainText);
        Assert.Equal("Din curs", Assert.Single(document.Definitions).Provenance.Label);
        Assert.Equal(1200L, Assert.IsType<StudyGuideTranscriptLocator>(Assert.Single(document.References).Locator).StartMs);
        Assert.Equal(0, result.Metrics.UncitedCourseElements);
        Assert.Equal(1, result.Metrics.CoveredFragments);
    }

    [Fact]
    public async Task Mixed_sources_emit_schema_valid_examples_tables_graphs_and_precise_references()
    {
        var request = Request([[Source("S1", "Energie. Proba A produce energie.", 700),
            Source("P1", "Rezultat. Proba A. Joule. 20 J."), Source("N1", "Notiță. Relația se explică prin conversie.")]],
            new());
        var model = new Model((call, sources) => call.Part switch
        {
            StudyGuidePart.Examples => """{"items":[{"title":"Analogie","explanation":"Imaginează un transfer de energie.","origin":"ai","sourceAliases":["S1"]}]}""",
            StudyGuidePart.Tables => """{"items":[{"id":"table-01","title":"Măsurare","columns":["Probă","Energie"],"rows":[["Proba A","20 J"]],"origin":"course","sourceAliases":["P1"]}]}""",
            StudyGuidePart.Diagrams => """{"items":[{"id":"diagram-01","title":"Conversie","kind":"process","altText":"Relație vizuală.","nodes":[{"id":"A","label":"Proba A","kind":"input"},{"id":"B","label":"Energie","kind":"output"}],"edges":[{"from":"A","to":"B"}],"origin":"ai","sourceAliases":["S1","N1"]}]}""",
            _ => Answer(call, sources)
        });
        var result = await RunAsync(request, model);
        var document = ReadDocument(request, result);
        Assert.Equal("Explicație AI", Assert.Single(document.Examples).Provenance.Label);
        Assert.Equal("20 J", Assert.Single(Assert.Single(document.Tables).Rows)[1]);
        Assert.Equal("B", Assert.Single(Assert.Single(document.Diagrams).Edges).To);
        Assert.Equal(4, Assert.IsType<StudyGuidePageLocator>(document.References.Single(item => item.Kind == StudyGuideSourceKind.PdfPage).Locator).Page);
        Assert.IsType<StudyGuideNoteLocator>(document.References.Single(item => item.Kind == StudyGuideSourceKind.Note).Locator);
        Assert.Contains(Assert.Single(document.Chapters).Blocks, block => block is StudyGuideDiagramReference);
        Assert.Equal(3, result.Metrics.CoveredFragments);
    }

    [Fact]
    public async Task Academic_artifact_fallback_preserves_measured_values_when_the_model_omits_the_table()
    {
        var request = Request([[Source("P1", "Măsurare. Proba A are energia de 9 J. Proba B are energia de 12 J.")]],
            new(false, false, true));
        var result = await RunAsync(request, new Model((call, sources) => Answer(call, sources)));
        var document = ReadDocument(request, result);
        var table = Assert.Single(document.Tables);
        Assert.Equal("9 J", table.Rows[0][1]);
        Assert.Equal("12 J", table.Rows[1][1]);
        Assert.Equal(StudyGuideOrigin.Course, table.Provenance.Origin);
        Assert.Contains(document.Chapters[0].Blocks, item => item is StudyGuideTableReference);
    }

    [Fact]
    public async Task Academic_formula_extraction_keeps_compound_units_from_the_frozen_source()
    {
        var request = Request([[Source("S1", "Concentrația molară c = n / V. Rezultatul este c = 0,4 mol/L.")]], TextOnly);
        var result = await RunAsync(request, new Model((call, sources) => Answer(call, sources)));
        var document = ReadDocument(request, result);
        Assert.Contains(document.Formulas, formula => formula.PlainText == "c = 0,4 mol/L");
        Assert.DoesNotContain(document.Formulas, formula => formula.PlainText == "c = 0,4");
    }

    [Fact]
    public async Task Academic_source_disagreement_is_preserved_in_the_uncertain_section()
    {
        var request = Request([[Source("S1", "Fișa A. Pentru proba K, aparatul a măsurat 9 J."),
            Source("N1", "Fișa B. Pentru aceeași probă K, aparatul a măsurat 12 J.")]], TextOnly);
        var result = await RunAsync(request, new Model((call, sources) => Answer(call, sources)));
        var document = ReadDocument(request, result);
        var disagreement = Assert.Single(document.Uncertain);
        Assert.Contains("9 J", disagreement.Text, StringComparison.Ordinal);
        Assert.Contains("12 J", disagreement.Text, StringComparison.Ordinal);
        Assert.Equal(2, disagreement.Provenance.ReferenceIds.Length);
        Assert.Equal(StudyGuideOrigin.Verify, disagreement.Provenance.Origin);
    }

    [Fact]
    public async Task Long_job_reduces_every_window_and_preserves_all_five_evidence_sets()
    {
        var windows = Enumerable.Range(1, 5).Select(index => Enumerable.Range(1, 3).Select(position =>
            Source($"S{(index - 1) * 3 + position}", $"Tema{index}. " + new string((char)('a' + index), 560) + ".")).ToArray()).ToArray();
        var request = Request(windows);
        var model = new Model((call, sources) => Answer(call, call.Part == StudyGuidePart.Chapter ? sources[..1] : sources));
        var result = await RunAsync(request, model);
        var document = ReadDocument(request, result);
        Assert.Equal(5, result.Metrics.MappedWindows);
        Assert.Equal(15, result.Metrics.CoveredFragments);
        Assert.Equal(5, result.Chapters.SelectMany(chapter => chapter.WindowIds).Distinct().Count());
        Assert.Equal(15, document.References.Length);
        Assert.All(result.Chapters, chapter => Assert.Equal(3, chapter.SourceAliases.Length));
        Assert.DoesNotContain(model.Calls, call => call.Part is StudyGuidePart.Examples or StudyGuidePart.Tables or StudyGuidePart.Diagrams);
    }

    [Fact]
    public async Task Missing_window_blocks_publication_and_retry_preserves_good_and_justifiably_omitted_windows()
    {
        var request = Request([[Source("S1", "Capacitate. Una.")], [Source("S2", "Inductanță. Două.")],
            [Source("S3", "Anexă. Trei.")]]) with { Exclusions = [new("w3", "Anexa este exclusă de utilizator.")] };
        var unavailable = true;
        var model = new Model((call, sources) =>
            unavailable && sources.Any(source => source.Alias == "S2") ? """{"items":[]}""" : Answer(call, sources));
        StudyGuideCheckpoint? checkpoint = null;
        var pipeline = new StudyGuidePipeline(model);
        await Assert.ThrowsAsync<InvalidDataException>(() => pipeline.RunAsync(request, null, Save, Progress));
        Assert.Collection(Assert.IsType<StudyGuideCheckpoint>(checkpoint).Map,
            item => Assert.Equal(StudyGuideWindowStatus.Processed, item.Outcome.Status),
            item => Assert.Equal(StudyGuideWindowStatus.Failed, item.Outcome.Status),
            item => Assert.Equal(StudyGuideWindowStatus.Skipped, item.Outcome.Status));

        unavailable = false;
        model.Calls.Clear();
        var result = await pipeline.RunAsync(request, checkpoint, Save, Progress);
        Assert.Single(model.Calls, call => call.Part == StudyGuidePart.Map);
        Assert.Contains(result.Warnings, warning => warning.Contains("Anexa este exclusă", StringComparison.Ordinal));
        Assert.DoesNotContain(ReadDocument(request, result).References, reference => reference.SourceId == "source-S3");
        Assert.Equal((2, 1, 2), (result.Metrics.MappedWindows, result.Metrics.SkippedWindows, result.Metrics.CoveredFragments));

        Task Save(StudyGuideCheckpoint value, CancellationToken _)
        {
            checkpoint = value;
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData("""{"blocks":[],"definitions":[],"formulas":[]}""", "invalid_part_shape")]
    [InlineData("""{"blocks":[{"type":"paragraph","text":"Energie.","origin":"course","sourceAliases":["S9"]}],"definitions":[],"formulas":[],"uncertain":[]}""", "out_of_window_alias")]
    [InlineData("""{"blocks":[{"type":"paragraph","text":"420 J inventați.","origin":"course","sourceAliases":["S1"]}],"definitions":[],"formulas":[],"uncertain":[]}""", "unsupported_course_claim")]
    [InlineData("""{"blocks":[{"type":"equation","latex":"E = mc²","plainText":"E = mc²","variables":[],"origin":"example","sourceAliases":["S1"]}],"definitions":[],"formulas":[],"uncertain":[]}""", "WireSchema.oneOf")]
    public async Task Parsable_but_nonconforming_output_gets_one_controlled_repair(string bad, string code)
    {
        var request = Request([[Source("S1", "Energie. E = mc².")]]);
        var initial = true;
        var model = new Model((call, sources) =>
        {
            if (call.Part == StudyGuidePart.Chapter && initial)
            {
                initial = false;
                return bad;
            }
            return Answer(call, sources);
        });
        var result = await RunAsync(request, model);
        Assert.Equal(1, result.Metrics.Repairs);
        Assert.Equal(1, result.Metrics.ValidationFailures);
        Assert.Contains(code, model.Calls.Last().User, StringComparison.Ordinal);
        Assert.DoesNotContain(bad, model.Calls.Last().User, StringComparison.Ordinal);
        Assert.NotEmpty(ReadDocument(request, result).Chapters);
    }

    [Fact]
    public async Task Cancellation_keeps_committed_map_and_resume_does_not_duplicate_content()
    {
        var request = Request([[Source("S1", "Primul. Observație.")], [Source("S2", "Al doilea. Concluzie.")]]);
        using var cts = new CancellationTokenSource();
        StudyGuideCheckpoint? checkpoint = null;
        var calls = 0;
        var model = new Model((call, sources) =>
        {
            if (++calls == 2)
                cts.Cancel();
            return Answer(call, sources);
        });
        var pipeline = new StudyGuidePipeline(model);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pipeline.RunAsync(request, null, Save, Progress, cts.Token));
        Assert.Equal("w1", Assert.Single(Assert.IsType<StudyGuideCheckpoint>(checkpoint).Map).Outcome.WindowId);
        model.Calls.Clear();
        var result = await pipeline.RunAsync(request, checkpoint, Save, Progress);
        Assert.Single(model.Calls, call => call.Part == StudyGuidePart.Map);
        Assert.Equal(2, ReadDocument(request, result).Chapters.Length);
        Assert.Equal(2, result.Metrics.CoveredFragments);

        Task Save(StudyGuideCheckpoint value, CancellationToken _)
        {
            checkpoint = value;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Revision_uses_frozen_chapter_sources_and_preserves_other_chapter_wire_content()
    {
        var request = Request([[Source("S1", "Prima. Text inițial.")], [Source("S2", "A doua. Text separat.")]]);
        var model = new Model(Answer);
        StudyGuideCheckpoint? original = null;
        var pipeline = new StudyGuidePipeline(model);
        var parent = await pipeline.RunAsync(request, null, (checkpoint, _) =>
        {
            original = checkpoint;
            return Task.CompletedTask;
        }, Progress);
        model.Calls.Clear();
        var revision = await pipeline.RegenerateAsync(request, request.JobId, "chapter-01", original!, null, Noop, Progress);
        var call = Assert.Single(model.Calls);
        Assert.Equal(StudyGuidePart.Chapter, call.Part);
        Assert.Contains("Text inițial.", call.User, StringComparison.Ordinal);
        Assert.DoesNotContain("Text separat.", call.User, StringComparison.Ordinal);
        Assert.Equal(request.JobId, revision.ParentJobId);
        Assert.Equal("chapter-01", revision.RevisedChapterId);
        var oldWire = JsonNode.Parse(parent.DocumentEnvelope)!["wire"]!;
        var revisedWire = JsonNode.Parse(revision.DocumentEnvelope)!["wire"]!;
        Assert.True(JsonNode.DeepEquals(oldWire["chapters"]![1], revisedWire["chapters"]![1]));
    }

    [Fact]
    public async Task Repeated_runs_reproduce_same_document_with_fixed_model_and_snapshot()
    {
        var request = Request([[Source("S1", "Energia. Experiment.")], [Source("S2", "Rezultat. Explicație.")]]);
        var first = await RunAsync(request, new(Answer));
        var second = await RunAsync(request with { JobId = UuidV7.NewId() }, new(Answer));
        Assert.Equal(first.DocumentEnvelope, second.DocumentEnvelope);
        var altered = request with { Context = request.Context with { ContextTokens = 131072 } };
        var model = new Model(Answer);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => RunAsync(altered, model));
        Assert.Empty(model.Calls);
    }

    [Fact]
    public async Task Citations_in_AI_prose_are_not_retained_as_anchors_and_literal_formula_survives()
    {
        var request = Request([[Source("S1", "Energie. Energia cinetică descrie mișcarea. Ec = m v² / 2.")]]);
        var model = new Model((call, sources) =>
        {
            Assert.All(call.Grammar, character => Assert.True(char.IsAscii(character)));
            if (call.Part == StudyGuidePart.Chapter)
                return """{"blocks":[{"type":"paragraph","text":"Explică relația din material (S555).","origin":"ai","sourceAliases":["S1"]}],"definitions":[],"formulas":[],"uncertain":[{"text":"Lipsesc măsurători.","reason":"Fragmentul prezintă notația.","sourceAliases":["S1"]}]}""";
            return Answer(call, sources);
        });
        var result = await RunAsync(request, model);
        var document = ReadDocument(request, result);
        Assert.DoesNotContain("S555", result.DocumentEnvelope, StringComparison.Ordinal);
        Assert.Equal("De verificat", Assert.Single(document.Uncertain).Provenance.Label);
        Assert.Equal("Ec = m v² / 2", Assert.Single(document.Formulas).PlainText);
        var paragraphs = document.Chapters[0].Blocks.OfType<StudyGuideParagraph>();
        Assert.Contains(paragraphs, block => block.Content.Provenance.Label == "Explicație AI");
        Assert.Contains(paragraphs, block => block.Content.Provenance.Label == "Din curs");
    }

    [Fact]
    public void Existing_queue_retains_study_guide_checkpoint_across_pause_and_cancelled_retry()
    {
        using var root = new TestPaths();
        var paths = new AiPaths(root.RootDirectory);
        paths.EnsureDirectories();
        var store = new AiJobStore(paths);
        var id = store.Enqueue(AiJobKinds.StudyGuide, StudyGuideJobRequest.DefaultModel, "test", new { });
        Assert.Equal(id, store.ClaimNext()!.Id);
        store.SetCheckpoint(id, "{\"version\":1}");
        Assert.True(store.RequestPause(id));
        Assert.Equal("pause_requested", JobMapper.ToInfo(store.Get(id)!).Stage);
        store.MarkPaused(id);
        Assert.True(store.Resume(id));
        Assert.Equal("{\"version\":1}", store.ClaimNext()!.CheckpointJson);
        Assert.True(store.RequestCancel(id));
        Assert.Equal("cancel_requested", JobMapper.ToInfo(store.Get(id)!).Stage);
        store.MarkCancelled(id);
        Assert.True(JobMapper.ToInfo(store.Get(id)!).CanRetry);
        Assert.True(store.Retry(id));
        Assert.Equal("{\"version\":1}", store.ClaimNext()!.CheckpointJson);

        var legacy = store.Enqueue(AiJobKinds.Lesson, null, null, new { });
        store.MarkCancelled(legacy);
        Assert.False(store.Retry(legacy));
    }

    [Fact]
    public void Remote_queue_requires_a_fresh_local_permit_after_restart_and_keeps_checkpoint()
    {
        using var root = new TestPaths();
        var paths = new AiPaths(root.RootDirectory);
        paths.EnsureDirectories();
        var first = new AiJobStore(paths);
        var id = Guid.NewGuid().ToString("D");
        first.EnqueueStudyGuide(id, StudyGuideJobRequest.DefaultModel, "test", new(null, null, null, true));
        Assert.Null(first.ClaimNext());
        Assert.True(first.SetRemotePermit(id, true));
        Assert.Equal(id, first.ClaimNext()!.Id);
        first.SetCheckpoint(id, "{\"version\":1}");
        Assert.True(first.SetRemotePermit(id, false));
        Assert.False(first.CanContinueStudyGuide(id));
        Assert.False(first.CompleteStudyGuide(id, "{}"));
        first.HoldRemote(id);
        Assert.Null(first.ClaimNext());
        Assert.True(first.SetRemotePermit(id, true));
        Assert.Equal(id, first.ClaimNext()!.Id);

        var restarted = new AiJobStore(paths);
        restarted.RequeueInterrupted();
        Assert.Null(restarted.ClaimNext());
        Assert.True(restarted.SetRemotePermit(id, true));
        Assert.Equal("{\"version\":1}", restarted.ClaimNext()!.CheckpointJson);
        Assert.True(restarted.CompleteStudyGuide(id, "{}"));
        Assert.True(restarted.SetRemotePermit(id, true));
        Assert.Null(restarted.ClaimNext());
        Assert.Equal(AiJobStates.Completed, restarted.Get(id)!.State);
    }

    [Fact]
    public async Task An_explicit_course_example_survives_a_rejected_model_example()
    {
        var request = Request([[Source("S1", "Exemplu practic: un corp de 2 kg are energie de 9 J.")]],
            new(true, false, false));
        var model = new Model((call, sources) => call.Part == StudyGuidePart.Examples
            ? """{"items":[{"title":"Simulare","explanation":"Am măsurat 200 J.","origin":"ai","sourceAliases":["S1"]}]}"""
            : Answer(call, sources));
        var result = await RunAsync(request, model);
        var example = Assert.Single(ReadDocument(request, result).Examples);
        Assert.Equal("Exemplu practic: un corp de 2 kg are energie de 9 J.", example.Explanation);
        Assert.Equal("Din curs", example.Provenance.Label);
        Assert.Contains("example_unmarked_hypothesis", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unsupported_optional_artifact_is_reported_without_losing_required_source_coverage()
    {
        var request = Request([[Source("S1", "Ciclu. Flux.")]], new(false, true, false));
        var model = new Model((call, sources) => call.Part == StudyGuidePart.Diagrams
            ? """{"items":[{"id":"diagram-01","title":"Ciclu","kind":"cycle","altText":"Descriere.","nodes":[{"id":"A","label":"Ciclu","kind":"input"},{"id":"B","label":"Flux","kind":"output"}],"edges":[{"from":"A","to":"C"}],"origin":"ai","sourceAliases":["S1"]}]}"""
            : Answer(call, sources));
        var result = await RunAsync(request, model);
        Assert.Empty(ReadDocument(request, result).Diagrams);
        Assert.Equal(1, result.Metrics.CoveredFragments);
        Assert.Equal(2, model.Calls.Count(call => call.Part == StudyGuidePart.Diagrams));
        Assert.Contains("Diagrams respinsă", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    private const string ElasticityFormula =
        "Elasticitatea-preț a cererii este E = ΔQ% / ΔP%, pentru ΔP% diferit de zero.";

    [Theory]
    [InlineData("Cantitatea cerută scade cu 24%, iar prețul crește cu 8%.", "−24% / +8% = −3", "elastică")]
    [InlineData("Prețul scade cu 12%, iar cantitatea cerută crește cu 6%.", "+6% / (−12%) = −0,5", "inelastică")]
    [InlineData("Prețul scade cu 7% și cantitatea cerută crește cu 7%.", "+7% / (−7%) = −1", "unitară")]
    public async Task Source_elasticity_examples_survive_generation_without_a_hypothesis_marker(
        string observation, string calculation, string classification)
    {
        var request = Request([[Source("N1", ElasticityFormula), Source("S1", observation)]], new(true, false, false));
        var model = WithExample("E = " + calculation, $"Cererea este {classification}.", "N1", "S1");
        var result = await RunAsync(request, model);
        var example = Assert.Single(ReadDocument(request, result).Examples);
        Assert.Equal("Calculul modelului", example.Title);
        Assert.Contains(calculation, Assert.Single(example.Steps));
        Assert.Contains("reference-S1", example.Provenance.ReferenceIds);
        Assert.Equal("Explicație AI", example.Provenance.Label);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("E = (−15%) / (+10%) = +1,5", "Cererea este elastică.", "elasticity_arithmetic_or_unit")]
    [InlineData("E = (15%) / (10%) = +1,5", "Valoare ipotetică pentru exemplificare.", "elasticity_source_operands")]
    [InlineData("E = (−15%) / (+10%) = −1,5 kg", "Cererea este elastică.", "elasticity_arithmetic_or_unit")]
    [InlineData("E = (−15%) / (+10) = −1,5", "Cererea este elastică.", "elasticity_arithmetic_or_unit")]
    [InlineData("E = (−15%) / (+10%) = −1,5", "Cererea este unitară.", "elasticity_classification")]
    [InlineData("E = (−15%) / (+10%) = −1,5", "|E| = −1,5.", "elasticity_magnitude")]
    public async Task Invalid_elasticity_examples_are_retried_and_fall_back_to_the_frozen_operands(
        string calculation, string explanation, string warning)
    {
        var request = Request([[Source("N1", ElasticityFormula), Source("S1",
            "Fișa de control A consemnează o creștere a prețului de 10% și o scădere a cantității de 15%.")]],
            new(true, false, false));
        var model = WithExample(calculation, explanation, "N1", "S1");
        var result = await RunAsync(request, model);
        var example = Assert.Single(ReadDocument(request, result).Examples);
        Assert.Equal("E = −1,5.", example.Result);
        Assert.Contains("reference-S1", example.Provenance.ReferenceIds);
        Assert.Contains(warning, Assert.Single(result.Warnings));
        Assert.Equal(2, model.Calls.Count(call => call.Part == StudyGuidePart.Examples));
    }

    [Fact]
    public async Task Map_reduce_keeps_observations_separate_and_marks_the_missing_quantity()
    {
        var request = Request([[Source("N1", ElasticityFormula)],
            [Source("S1", "Fișa de control A consemnează o creștere a prețului de 10% și o scădere a cantității de 15%.")],
            [Source("S2", "Fișa B consemnează creșterea prețului cu 5%, dar variația cantității nu a fost înregistrată.")]],
            new(true, false, false));
        var result = await RunAsync(request, new Model(Answer));
        var document = ReadDocument(request, result);
        var example = Assert.Single(document.Examples);
        Assert.Equal("E = −1,5.", example.Result);
        Assert.Contains("reference-S1", example.Provenance.ReferenceIds);
        Assert.DoesNotContain("reference-S2", example.Provenance.ReferenceIds);

        var wire = JsonNode.Parse(result.DocumentEnvelope)!["wire"]!;
        Assert.Contains(wire["uncertain"]!.AsArray(), row => row!["text"]!.GetValue<string>().Contains("nedeterminată") &&
            row["sourceAliases"]!.AsArray().Any(alias => alias!.GetValue<string>() == "S2"));
        Assert.Equal(3, result.Metrics.MappedWindows);
    }

    [Fact]
    public async Task Hypothetical_example_requires_correct_arithmetic_even_when_marked()
    {
        var request = Request([[Source("N1", ElasticityFormula)]], new(true, false, false));
        var correct = WithExample("E = (−20%) / (+10%) = −2",
            "Valoare ipotetică pentru exemplificare. Cererea este elastică.", "N1");
        var wrong = WithExample("E = (−20%) / (+10%) = 2",
            "Valoare ipotetică pentru exemplificare. Cererea este elastică.", "N1");
        Assert.Single(ReadDocument(request, await RunAsync(request, correct)).Examples);
        var invalid = await RunAsync(request, wrong);
        Assert.Empty(ReadDocument(request, invalid).Examples);
        Assert.Contains("elasticity_arithmetic_or_unit", Assert.Single(invalid.Warnings));
    }

    [Fact]
    public async Task Fabricated_elasticity_of_incomplete_observation_blocks_academic_approval()
    {
        var request = Request([[Source("N1", ElasticityFormula), Source("S1",
            "Fișa B consemnează creșterea prețului cu 5%, dar variația cantității nu a fost înregistrată.")]], new(true, false, false));
        var model = WithChapter("Pentru fișa B, elasticitatea este −3.", "S1");
        var result = await RunAsync(request, model);
        Assert.False(Assess(request, result).CanApprove);
        Assert.Contains(Assess(request, result).Findings, item => item.Reason.Contains("elasticity_undetermined"));
        Assert.Empty(ReadDocument(request, result).Examples);
    }

    [Theory]
    [InlineData("Elasticitatea: dacă ambele schimbările sunt pozitive, elasticitatea este negativă.", "elasticity_rule")]
    [InlineData("Pentru elasticitate, când ΔP% ≈ 0, elasticitatea poate fi considerată unitară.", "elasticity_rule")]
    [InlineData("Elasticitatea E = +6% / (−12%) = −0,5. Cererea este unitară.", "elasticity_classification")]
    [InlineData("Elasticitatea E = (+7%) / (−7%) = +1. Cererea este unitară.", "elasticity_arithmetic_or_unit")]
    public async Task Erroneous_economic_explanations_remain_unapprovable_in_the_final_document(string text, string issue)
    {
        var request = Request([[Source("N1", ElasticityFormula)]]);
        var result = await RunAsync(request, WithChapter(text, "N1"));
        Assert.Contains(Assess(request, result).Findings, item => item.BlocksApproval && item.Reason.Contains(issue));
    }

    [Fact]
    public async Task Coursework_table_survives_the_invalid_model_rows()
    {
        var request = Request([[Source("N1", "Tabel măsurători la masa de 2 kg. Coloane: v (m/s) | E_c (J). Rândurile sunt 1,5 | 2,25; 3 | 9; 6 | 36.")]],
            new(false, false, true));
        var model = new Model((call, sources) => call.Part == StudyGuidePart.Tables
            ? """{"items":[{"id":"table-01","title":"Energie","columns":["v (m/s)","E_c (J)"],"rows":[["1,5","90"]],"origin":"course","sourceAliases":["N1"]}]}"""
            : Answer(call, sources));
        var result = await RunAsync(request, model);
        var table = Assert.Single(ReadDocument(request, result).Tables);
        Assert.Equal(new[] { "2,25", "9", "36" }, table.Rows.Select(row => row[1]));
        Assert.Contains("reference-N1", table.Provenance.ReferenceIds);
        Assert.Contains("unsupported_course_claim", Assert.Single(result.Warnings));
    }

    [Theory]
    [InlineData("Mediana pentru seria ordonată 1, 2, 3, 5, 90 este 3.", "Calculăm mediana seriei impare: (5 + 90) / 2 = 47,5.", "impar")]
    [InlineData("Energia cinetică este proporțională cu pătratul vitezei.", "Energia cinetică are o creștere exponențială.", "pătratic")]
    [InlineData("Poziția s(t) = 2t², iar viteza v(t) = 4t.", "La t = 3, s(t) = 12 m/s.", "poziției")]
    public async Task Benchmark_erroneous_explanations_block_final_approval(string source, string text, string diagnosis)
    {
        var request = Request([[Source("S1", source)]]);
        var result = await RunAsync(request, WithChapter(text, "S1"));
        Assert.Contains(Assess(request, result).Findings, finding => finding.BlocksApproval && finding.Reason.Contains(diagnosis));
    }

    [Fact]
    public async Task Reported_conflicting_volumes_are_attributed_to_both_notes()
    {
        var request = Request([[Source("N1", "Pentru aceeași probă X, la temperatura de 20 °C și presiunea de 1 atm, fișa A raportează 40 mL."),
            Source("N2", "Pentru aceeași probă X, la temperatura de 20 °C și presiunea de 1 atm, fișa B raportează 60 mL.")]]);
        var result = await RunAsync(request, new Model(Answer));
        var uncertainty = Assert.Single(JsonNode.Parse(result.DocumentEnvelope)!["wire"]!["uncertain"]!.AsArray())!;
        Assert.Contains("40 mL / 60 mL", uncertainty["text"]!.GetValue<string>());
        Assert.Equal(2, uncertainty["sourceAliases"]!.AsArray().Count);
    }

    [Fact]
    public async Task Rejected_odd_median_model_example_preserves_both_original_series()
    {
        const string lesson = "Seria impară 1, 2, 3, 5, 90 are mediana 3. Seria pară 2, 4, 8, 10 are mediana (4+8)/2 = 6.";
        var request = Request([[Source("S1", lesson)]], new(true, false, false));
        var result = await RunAsync(request, WithExample("Calculăm mediana seriei impare: (5 + 90) / 2 = 47,5.",
            "Valoare ipotetică pentru exemplificare.", "S1"));
        var example = Assert.Single(ReadDocument(request, result).Examples);
        Assert.Equal(lesson, example.Explanation);
        Assert.Equal("Din curs", example.Provenance.Label);
        Assert.Contains("example_invalid_median_rule", Assert.Single(result.Warnings));
        Assert.True(Assess(request, result).CanApprove);
    }

    [Fact]
    public async Task Source_operands_prevent_an_equivalent_ratio_with_both_signs_reversed()
    {
        var request = Request([[Source("N1", ElasticityFormula),
            Source("S1", "Prețul scade cu 12%, iar cantitatea cerută crește cu 6.")]], new(true, false, false));
        // Explicit percent units are necessary. A missing unit forbids source-backed numerical inference.
        var result = await RunAsync(request, WithExample("E = (−6%) / (+12%) = −0,5", "Cererea este inelastică.", "N1", "S1"));
        Assert.Empty(ReadDocument(request, result).Examples);
        Assert.Contains("example_unmarked_hypothesis", Assert.Single(result.Warnings));

        request = Request([[Source("N1", ElasticityFormula),
            Source("S1", "Prețul scade cu 12%, iar cantitatea cerută crește cu 6%.")]], new(true, false, false));
        result = await RunAsync(request, WithExample("E = (−6%) / (+12%) = −0,5", "Cererea este inelastică.", "N1", "S1"));
        Assert.Contains("elasticity_source_operands", Assert.Single(result.Warnings));
        Assert.Contains("+6%", Assert.Single(ReadDocument(request, result).Examples).Steps[1]);
    }

    [Fact]
    public async Task Separate_observations_in_the_same_fragment_do_not_supply_a_pair_of_operands()
    {
        var request = Request([[Source("N1", ElasticityFormula), Source("S1",
            "În fișa A prețul crește cu 10%. În fișa B cantitatea cerută scade cu 15%.")]],
            new(true, false, false));
        var result = await RunAsync(request, WithExample("E = (−15%) / (+10%) = −1,5",
            "Cererea este elastică.", "N1", "S1"));
        Assert.Empty(ReadDocument(request, result).Examples);
        Assert.Contains("example_unmarked_hypothesis", Assert.Single(result.Warnings));
    }

    [Fact]
    public async Task Hypothetical_label_and_missing_measurement_alias_cannot_hide_a_lost_sign()
    {
        var request = Request([[Source("N1", ElasticityFormula),
            Source("S1", "Fișa A consemnează o creștere a prețului de 10% și o scădere a cantității de 15%.")]],
            new(true, false, false));
        var model = WithExample("Dacă prețul crește cu 10% și cantitatea scade cu 15%. Calculul: (15% / 10%) = 1.5.",
            "Valoare ipotetică pentru exemplificare. Elasticitatea este pozitivă.", "N1");
        var result = await RunAsync(request, model);
        Assert.Equal("E = −1,5.", Assert.Single(ReadDocument(request, result).Examples).Result);
        Assert.Contains("elasticity_stated_operands", Assert.Single(result.Warnings));
    }

    [Fact]
    public async Task An_example_citing_only_the_formula_is_replaced_with_a_traceable_calculation()
    {
        var request = Request([[Source("N1", ElasticityFormula),
            Source("S1", "Prețul scade cu 12%, iar cantitatea cerută crește cu 6%.")]], new(true, false, false));
        var result = await RunAsync(request, WithExample("E = (+6%) / (−12%) = −0,5",
            "Valoare ipotetică pentru exemplificare. Cererea este inelastică.", "N1"));
        Assert.Contains("example_missing_operand_citation", Assert.Single(result.Warnings));
        var example = Assert.Single(ReadDocument(request, result).Examples);
        Assert.Equal("E = −0,5.", example.Result);
        Assert.Contains("reference-S1", example.Provenance.ReferenceIds);
        Assert.Contains("reference-N1", example.Provenance.ReferenceIds);
    }

    [Theory]
    [InlineData("linked", false)]
    [InlineData("missing-note", true)]
    [InlineData("note-one-source", true)]
    [InlineData("paragraph-one-source", true)]
    [InlineData("no-calibration-evidence", true)]
    [InlineData("placeholder", true)]
    [InlineData("missing-alternative", true)]
    [InlineData("incorrect-sign", true)]
    [InlineData("wrong-sample", true)]
    [InlineData("chosen-result", true)]
    [InlineData("ambiguous-note", true)]
    public async Task Academic_review_checks_split_calibration_uncertainty_without_requiring_duplicate_values(
        string scenario, bool shouldBlock)
    {
        const string first = "Pentru aceeași probă X, fișa A raportează 40 mL.";
        const string second = "Pentru aceeași probă X, fișa B raportează 60 mL.";
        const string calibration = " Nu există informații de calibrare.";
        var request = Request([[Source("N1", first + calibration + (scenario == "ambiguous-note"
                ? " Pentru proba Y, fișa A raportează 50 mL." : "")),
            Source("N2", second + (scenario == "no-calibration-evidence" ? "" : calibration) +
                (scenario == "ambiguous-note" ? " Pentru proba Y, fișa B raportează 70 mL." : ""))]]);
        var generated = await RunAsync(request, new Model(Answer));
        var wire = JsonNode.Parse(generated.DocumentEnvelope)!["wire"]!.AsObject();

        var measurements = scenario switch
        {
            "missing-alternative" => "40 mL",
            "incorrect-sign" => "−40 mL sau 60 mL",
            _ => "40 mL sau 60 mL"
        };
        var sample = scenario == "wrong-sample" ? "Y" : "X";
        var conclusion = scenario == "chosen-result"
            ? "40 mL reprezintă rezultatul corect pentru proba X. Fișa B raportează 60 mL."
            : $"În absența unor date de calibrare, nu se poate determina care dintre cele două valori ({measurements}) reprezintă rezultatul corect pentru proba {sample}.";
        wire["chapters"]![0]!["blocks"]!.AsArray().Add(new JsonObject
        {
            ["type"] = "paragraph",
            ["text"] = conclusion,
            ["origin"] = "ai",
            ["sourceAliases"] = scenario == "paragraph-one-source" ? new JsonArray("N1") : new JsonArray("N1", "N2")
        });
        var uncertainty = wire["uncertain"]!.AsArray();
        uncertainty.Clear();
        if (scenario != "missing-note")
            uncertainty.Add(new JsonObject
            {
                ["text"] = "Lipsesc datele de calibrare necesare pentru a valida rezultatele fișelor A și B.",
                ["reason"] = scenario == "placeholder" ? "de ce materialul nu ajunge" : "Cele două surse nu precizează metoda de calibrare.",
                ["sourceAliases"] = scenario == "note-one-source" ? new JsonArray("N1") : new JsonArray("N1", "N2")
            });

        var (snapshot, plan) = request.Verify();
        var outcomes = plan.Windows.Select(window => new StudyGuideWindowOutcome(window.Id, StudyGuideWindowStatus.Processed))
            .ToImmutableArray();
        var validated = StudyGuideContract.Validate(wire.ToJsonString(), snapshot, plan, outcomes);
        Assert.Empty(validated.Issues);
        var assessment = StudyGuideAcademicReview.Assess(validated.Value!, snapshot);
        Assert.Equal(shouldBlock, !assessment.CanApprove);
        Assert.Contains(assessment.Findings, finding => finding.Path == "/uncertain" &&
            finding.BlocksApproval == shouldBlock && finding.Reason.Contains("proba X", StringComparison.Ordinal));
    }

    private const string KineticSource = "Energia cinetică a unui corp. Ec = m v² / 2. Corpul are masa m = 2 kg și viteza v = 3 m/s.";

    [Theory]
    [InlineData("Ec = 2 kg × (3 m/s)² / 2 = 9 J. Ec = Ep.", StudyGuideClaimKind.Unsupported, true)]
    [InlineData("Ec = 2 kg × (3 m/s)² / 2 = 8 J.", StudyGuideClaimKind.Contradictory, true)]
    [InlineData("Ec = 2 kg × (3 m/s)² / 2 = 9 J.", StudyGuideClaimKind.Derived, false)]
    [InlineData("Ec = 9 J.", StudyGuideClaimKind.Derived, false)]
    [InlineData("Ec = 2 kg × (4 m/s)² / 2 = 16 J.", StudyGuideClaimKind.Unsupported, true)]
    [InlineData("Energia cinetică depinde liniar de viteză.", StudyGuideClaimKind.Contradictory, true)]
    [InlineData("Energia cinetică depinde pătratic de viteză.", StudyGuideClaimKind.Derived, false)]
    [InlineData("Energia cinetică nu depinde liniar de viteză.", StudyGuideClaimKind.Unverifiable, false)]
    [InlineData("Ec = mv²/2, dar Ec = Ep.", StudyGuideClaimKind.Unsupported, true)]
    [InlineData("Energia cinetică nu depinde de pătratul vitezei.", StudyGuideClaimKind.Contradictory, true)]
    [InlineData("Nu putem deduce că Ec = Ep.", StudyGuideClaimKind.Unverifiable, false)]
    [InlineData("Dacă masa este constantă, Ec = Ep.", StudyGuideClaimKind.Unverifiable, true)]
    [InlineData("Ep = m g h.", StudyGuideClaimKind.Unsupported, true)]
    public async Task Claim_grounding_follows_chapter_output_through_composition_and_review(
        string text, StudyGuideClaimKind kind, bool blocked)
    {
        var request = Request([[Source("S1", KineticSource)]]);
        var result = await RunAsync(request, WithChapter(text, "S1"));
        var assessment = Assess(request, result);
        Assert.Equal(!blocked, assessment.CanApprove);
        var claim = Assert.Single(assessment.Claims.Where(claim => claim.Kind == kind));
        Assert.StartsWith("/chapters/0/blocks/", claim.Path);
        Assert.Equal(blocked, claim.BlocksApproval);
        if (kind is StudyGuideClaimKind.Derived or StudyGuideClaimKind.DirectSupported)
            Assert.Equal("S1", Assert.Single(claim.EvidenceAliases));
        if (text.EndsWith("9 J. Ec = Ep.", StringComparison.Ordinal))
            Assert.Contains(assessment.Claims, claim => claim.Kind == StudyGuideClaimKind.Derived &&
                claim.Claim.EndsWith("9 J", StringComparison.Ordinal));
        if (blocked)
            Assert.Contains(result.Warnings, warning => warning.Contains("probleme blocante", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Context suplimentar: în alte probleme apare Ep = m g h.", StudyGuideClaimKind.Supplementary, false)]
    [InlineData("În alte probleme apare Ep = m g h.", StudyGuideClaimKind.Unsupported, true)]
    [InlineData("Ec = Ep.", StudyGuideClaimKind.Unsupported, true)]
    public async Task Supplementary_context_requires_an_explicit_label_and_preserves_the_gate(
        string text, StudyGuideClaimKind kind, bool blocked)
    {
        var request = Request([[Source("S1", KineticSource)]]);
        var assessment = Assess(request, await RunAsync(request, WithChapter(text)));
        var claim = Assert.Single(assessment.Claims.Where(claim => claim.Kind == kind));
        Assert.Empty(claim.EvidenceAliases);
        Assert.Equal(!blocked, assessment.CanApprove);
    }

    [Fact]
    public async Task A_rephrased_source_claim_is_supported_without_repeating_the_quote()
    {
        var request = Request([[Source("S1", "La masă constantă, energia cinetică este proporțională cu pătratul vitezei.")]]);
        var result = await RunAsync(request, WithChapter("Energia cinetică depinde pătratic de viteză la masă constantă.", "S1"));
        var assessment = Assess(request, result);
        Assert.True(assessment.CanApprove);
        var claim = Assert.Single(assessment.Claims.Where(claim => claim.Kind == StudyGuideClaimKind.DirectSupported));
        Assert.Equal("S1", Assert.Single(claim.EvidenceAliases));
    }

    [Fact]
    public async Task A_valid_alias_for_the_wrong_fragment_does_not_support_a_claim()
    {
        var request = Request([[Source("S1", "Material fără relații între energii."),
            Source("N1", "Ec = Ep.")]]);
        var assessment = Assess(request, await RunAsync(request, WithChapter("Ec = Ep.", "S1")));
        Assert.Contains(assessment.Claims, claim => claim.Kind == StudyGuideClaimKind.Unsupported &&
            claim.BlocksApproval && claim.EvidenceAliases.IsEmpty);
    }

    [Fact]
    public async Task Opposing_frozen_sources_block_a_categorical_conclusion_with_a_valid_alias()
    {
        var request = Request([[Source("S1", "Ec = Ep."), Source("N1", "Ec ≠ Ep.")]]);
        var assessment = Assess(request, await RunAsync(request, WithChapter("Ec = Ep.", "S1")));
        var claim = Assert.Single(assessment.Claims.Where(claim => claim.Kind == StudyGuideClaimKind.Contradictory));
        Assert.Equal("N1", Assert.Single(claim.EvidenceAliases));
        Assert.False(assessment.CanApprove);
    }

    [Fact]
    public async Task Explicit_conditions_in_separate_sources_do_not_imply_a_contradiction()
    {
        const string condition = "La punctul de mijloc al pendulului Ec = Ep.";
        var request = Request([[Source("S1", condition), Source("N1", "La punctul maxim al pendulului Ec ≠ Ep.")]]);
        var assessment = Assess(request, await RunAsync(request, WithChapter(condition, "S1")));
        Assert.Contains(assessment.Claims, claim => claim.Kind == StudyGuideClaimKind.DirectSupported);
        Assert.True(assessment.CanApprove);
    }

    [Theory]
    [InlineData("Corpul are masa m = 2 kg. Viteza nu a fost măsurată.")]
    [InlineData("Fișa A indică masa m = 2 kg, iar fișa B indică viteza v = 3 m/s.")]
    public async Task A_concrete_kinetic_result_needs_a_complete_observation(string observations)
    {
        var request = Request([[Source("S1", "Ec = m v² / 2. " + observations)]]);
        var assessment = Assess(request, await RunAsync(request, WithChapter("Ec = 9 J.", "S1")));
        var claim = Assert.Single(assessment.Claims.Where(claim => claim.Kind == StudyGuideClaimKind.Unverifiable));
        Assert.True(claim.BlocksApproval);
        Assert.False(assessment.CanApprove);
    }

    private static StudyGuideAcademicAssessment Assess(StudyGuideJobRequest request, StudyGuideJobResult result)
    {
        var (snapshot, plan) = request.Verify();
        return StudyGuideAcademicReview.Assess(StudyGuideContract.ReadV2(result.DocumentEnvelope, snapshot, plan).Value!, snapshot);
    }

    private static Model WithExample(string calculation, string explanation, params string[] aliases) =>
        new((call, sources) => call.Part == StudyGuidePart.Examples
            ? JsonSerializer.Serialize(new { items = new[] { new { title = "Calculul modelului",
                steps = new[] { calculation }, explanation, origin = "ai", sourceAliases = aliases } } }, Json)
            : Answer(call, sources));

    private static Model WithChapter(string text, params string[] aliases) =>
        new((call, sources) => call.Part == StudyGuidePart.Chapter
            ? JsonSerializer.Serialize(new { blocks = new[] { new { type = "paragraph", text, origin = "ai",
                sourceAliases = aliases } }, definitions = Array.Empty<string>(), formulas = Array.Empty<string>(),
                uncertain = Array.Empty<string>() }, Json)
            : Answer(call, sources));

    private static Task<StudyGuideJobResult> RunAsync(StudyGuideJobRequest request, Model model) =>
        new StudyGuidePipeline(model).RunAsync(request, null, Noop, Progress);
    private static Task Noop(StudyGuideCheckpoint _, CancellationToken ct) => Task.CompletedTask;
    private static Task Progress(double _, string __, CancellationToken ct) => Task.CompletedTask;

    private static StudyGuideDocumentV2 ReadDocument(StudyGuideJobRequest request, StudyGuideJobResult result)
    {
        var (snapshot, plan) = request.Verify();
        var parsed = StudyGuideContract.ReadV2(result.DocumentEnvelope, snapshot, plan);
        Assert.Empty(parsed.Issues);
        return parsed.Value!.Document;
    }

    private static StudyGuideJobRequest Request(StudyGuideSourceFragment[][] windows, StudyGuideOptions? options = null)
    {
        var snapshot = StudyGuideSourceSnapshot.Create("demo", windows.SelectMany(window => window));
        var plan = StudyGuideGenerationPlan.Create(snapshot, 8192, windows.Select((window, index) =>
            new StudyGuideWindow($"w{index + 1}", window.Select(fragment => fragment.Alias).ToImmutableArray())));
        return new(UuidV7.NewId(), "Suport pentru seminar", StudyGuideJobRequest.DefaultModel,
            new(snapshot.LectureId, snapshot.Sha256, plan.Sha256, plan.ContextTokens, snapshot.Fragments, plan.Windows, []),
            options ?? TextOnly, []);
    }

    private static StudyGuideSourceFragment Source(string alias, string text, long timestamp = 0)
    {
        var sourceId = $"source-{alias}";
        (StudyGuideSourceKind Kind, StudyGuideSourceLocator Locator) kind = alias[0] switch
        {
            'P' => (StudyGuideSourceKind.PdfPage, new StudyGuidePageLocator(sourceId, 4)),
            'N' => (StudyGuideSourceKind.Note, new StudyGuideNoteLocator(sourceId)),
            _ => (StudyGuideSourceKind.Transcript, new StudyGuideTranscriptLocator(sourceId, alias, timestamp, timestamp + 250))
        };
        var sha = StudyGuideSourceFragment.HashText(text);
        return new(alias, new($"reference-{alias}", sourceId, kind.Kind, "Material de test",
            "demo", "Curs", sha, "1", kind.Locator), text, sha);
    }

    private static string Answer(StudyGuideModelRequest call, ImmutableArray<StudyGuideModelFragment> sources)
    {
        string Quote(StudyGuideModelFragment source) => source.Text.Split('.')[0] + ".";
        return call.Part switch
        {
            StudyGuidePart.Map => JsonSerializer.Serialize(new
            {
                items = sources.Select(source => new { source.Alias, quoteIndex = 0, topicIndex = 0 })
            }, Json),
            StudyGuidePart.Chapter => JsonSerializer.Serialize(new
            {
                blocks = sources.Select(source => new { type = "paragraph", text = Quote(source), origin = "course",
                    sourceAliases = new[] { source.Alias } }),
                definitions = Array.Empty<string>(), formulas = Array.Empty<string>(), uncertain = Array.Empty<string>()
            }, Json),
            _ => """{"items":[]}"""
        };
    }

    private sealed class Model(Func<StudyGuideModelRequest, ImmutableArray<StudyGuideModelFragment>, string> answer)
        : IStudyGuideModel
    {
        public List<StudyGuideModelRequest> Calls { get; } = [];

        public Task<StudyGuideModelReply> CompleteAsync(StudyGuideModelRequest request, CancellationToken ct)
        {
            Calls.Add(request);
            var prompt = JsonNode.Parse(request.User.Split("Date JSON:\n")[1])!;
            var sources = prompt["fragments"]!.Deserialize<ImmutableArray<StudyGuideModelFragment>>(Json);
            return Task.FromResult(new StudyGuideModelReply(answer(request, sources), 4, 1, 12));
        }
    }
}
