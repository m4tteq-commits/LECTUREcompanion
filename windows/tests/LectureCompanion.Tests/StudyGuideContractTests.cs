using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class StudyGuideContractTests
{
    private static readonly string Fixture = """
        {
          "schemaVersion": 2, "title": "Lumina și energia", "language": "ro-RO",
          "executiveSummary": ["Lumina este absorbită de pigmenți."],
          "learningObjectives": ["Explică rolul clorofilei."],
          "chapters": [
            {
              "id": "chapter-01", "title": "Fotosinteză", "order": 1, "sourceAliases": ["S1"],
              "blocks": [
                {"level": 2, "text": "Mecanism", "type": "heading"},
                {"type": "paragraph", "text": "Clorofila absoarbe lumină.", "origin": "course", "sourceAliases": ["P1", "S1"]},
                {"type": "bulletList", "items": [{"text": "Un exemplu ilustrativ.", "origin": "ai", "sourceAliases": []}]},
                {"type": "equation", "latex": "E=h\\nu", "plainText": "E=hν", "variables": [{"symbol": "E", "meaning": "Energie"}], "origin": "course", "sourceAliases": ["P1"]},
                {"type": "tableRef", "tableId": "table-01"},
                {"type": "diagramRef", "diagramId": "diagram-01"},
                {"type": "callout", "kind": "warning", "text": "O analogie pedagogică.", "origin": "ai", "sourceAliases": []}
              ]
            }
          ],
          "keyPoints": [{"text": "Se eliberează oxigen.", "origin": "course", "sourceAliases": ["S1"]}],
          "definitions": [{"term": "Clorofilă", "definition": "Pigment.", "origin": "course", "sourceAliases": ["P1"]}],
          "formulas": [{"name": "Energie", "latex": "E=h\\nu", "plainText": "E=hν", "variables": [],
            "origin": "course", "sourceAliases": ["P1"]}],
          "examples": [{"title": "Soare", "explanation": "Exemplu ipotetic.", "origin": "ai", "sourceAliases": []}],
          "tables": [{"id": "table-01", "title": "Pigmenți", "columns": ["Nume", "Rol"], "rows": [["Clorofilă", "Absorbție"]],
            "origin": "course", "sourceAliases": ["P1"]}],
          "diagrams": [{"id": "diagram-01", "title": "Proces", "kind": "energy_flow", "altText": "Energie luminoasă.",
            "nodes": [{"id": "Light", "label": "Lumină", "kind": "input"}, {"id": "Plant", "label": "Plantă", "kind": "output"}],
            "edges": [{"from": "Light", "to": "Plant"}], "origin": "course", "sourceAliases": ["S1"]}],
          "conclusions": ["Rezumat pedagogic."],
          "glossary": [{"term": "Clorofilă", "definition": "Pigment."}],
          "uncertain": [{"text": "Concentrația exactă rămâne neclară.", "reason": "Notiță neconfirmată.", "sourceAliases": ["N1"]}]
        }
        """;

    private readonly StudyGuideSourceSnapshot _snapshot = CreateSnapshot();

    [Fact]
    public void Embedded_schema_and_typed_document_preserve_provenance_and_authoritative_locators()
    {
        var result = Valid(Fixture);
        var document = result.Document;
        Assert.Equal(2, document.SchemaVersion);
        Assert.Equal("study-guide-v2", document.PromptVersion);
        Assert.Equal(_snapshot.Sha256, document.SourceSnapshotHash);
        Assert.Equal("Explicație AI", document.ExecutiveSummary[0].Provenance.Label);
        Assert.Equal("De verificat", document.Uncertain[0].Provenance.Label);
        Assert.Equal(StudyGuideDiagramKind.EnergyFlow, document.Diagrams[0].Kind);
        var chapter = Assert.Single(document.Chapters);
        Assert.IsType<StudyGuideHeading>(chapter.Blocks[0]);
        var paragraph = Assert.IsType<StudyGuideParagraph>(chapter.Blocks[1]);
        Assert.Equal("Din curs", paragraph.Content.Provenance.Label);
        Assert.Equal(new[] { "pdf-ref", "transcript-ref" }, paragraph.Content.Provenance.ReferenceIds.AsEnumerable());
        Assert.IsType<StudyGuideBulletList>(chapter.Blocks[2]);
        Assert.IsType<StudyGuideEquation>(chapter.Blocks[3]);
        Assert.IsType<StudyGuideTableReference>(chapter.Blocks[4]);
        Assert.IsType<StudyGuideDiagramReference>(chapter.Blocks[5]);
        Assert.IsType<StudyGuideCallout>(chapter.Blocks[6]);
        var source = document.References.Single(reference => reference.Id == "transcript-ref");
        Assert.Equal(new StudyGuideTranscriptLocator("transcript", "segment", 200, 320), source.Locator);
        var pdf = document.References.Single(reference => reference.Id == "pdf-ref");
        Assert.Equal(new StudyGuidePageLocator("attachment", 5), pdf.Locator);
    }

    [Theory]
    [InlineData("unknown", "additionalProperties")]
    [InlineData("missing", "required")]
    [InlineData("wrong-type", "type")]
    [InlineData("too-many", "maxItems")]
    [InlineData("diagram-enum", "enum")]
    [InlineData("diagram-too-many", "maxItems")]
    [InlineData("alias-format", "pattern")]
    [InlineData("alias-duplicate", "uniqueItems")]
    [InlineData("long-title", "maxLength")]
    [InlineData("injected-page", "oneOf")]
    public void Wire_validation_rejects_invalid_structure(string mutation, string code)
    {
        var payload = JsonNode.Parse(Fixture)!.AsObject();
        switch (mutation)
        {
            case "unknown": payload["path"] = "private"; break;
            case "missing": payload.Remove("language"); break;
            case "wrong-type": payload["keyPoints"] = "different"; break;
            case "too-many": payload["executiveSummary"] = new JsonArray(Enumerable.Repeat("Rezumat", 41)
                .Select(text => (JsonNode?)JsonValue.Create(text)).ToArray()); break;
            case "diagram-enum": payload["diagrams"]![0]!["kind"] = "arbitrary-svg"; break;
            case "diagram-too-many":
                var nodes = payload["diagrams"]![0]!["nodes"]!.AsArray();
                for (var index = nodes.Count; index < 21; index++)
                    nodes.Add(nodes[0]!.DeepClone());
                break;
            case "alias-format": Point(payload)["sourceAliases"] = new JsonArray("X1"); break;
            case "alias-duplicate": Point(payload)["sourceAliases"] = new JsonArray("S1", "S1"); break;
            case "long-title": payload["title"] = string.Concat(Enumerable.Repeat("🎓", 181)); break;
            case "injected-page": payload["chapters"]![0]!["blocks"]![1]!["page"] = 20; break;
        }

        AssertIssue(Validate(payload.ToJsonString()), StudyGuideValidationStage.WireSchema, code);
    }

    [Fact]
    public void Schema_accepts_numeric_integer_forms_and_counts_unicode_code_points()
    {
        var json = Fixture.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 2.0")
            .Replace("\"order\": 1", "\"order\": 1e0");
        var payload = JsonNode.Parse(json)!.AsObject();
        payload["title"] = string.Concat(Enumerable.Repeat("🎓", 180));
        Assert.Equal(1, Valid(payload.ToJsonString()).Document.Chapters[0].Order);
    }

    [Theory]
    [InlineData("unknown-alias", "unknown_source_alias")]
    [InlineData("no-source", "course_requires_reference")]
    [InlineData("broken-table", "row_width_mismatch")]
    [InlineData("broken-edge", "unknown_diagram_node")]
    [InlineData("missing-target", "unknown_diagram")]
    [InlineData("heading-only", "missing_chapter_content")]
    [InlineData("no-chapter", "missing_chapters")]
    [InlineData("external-link", "external_locator_or_markup")]
    [InlineData("local-path", "external_locator_or_markup")]
    [InlineData("markup", "external_locator_or_markup")]
    [InlineData("incomplete-text", "blank_text")]
    public void Domain_validation_rejects_untrusted_provenance_or_incomplete_content(string mutation, string code)
    {
        var payload = JsonNode.Parse(Fixture)!.AsObject();
        var blocks = payload["chapters"]![0]!["blocks"]!.AsArray();
        switch (mutation)
        {
            case "unknown-alias": Point(payload)["sourceAliases"] = new JsonArray("S9"); break;
            case "no-source": Point(payload)["sourceAliases"] = new JsonArray(); break;
            case "broken-table": payload["tables"]![0]!["rows"]![0]!.AsArray().Add("Celulă"); break;
            case "broken-edge": payload["diagrams"]![0]!["edges"]![0]!["to"] = "Missing"; break;
            case "missing-target": blocks[5]!["diagramId"] = "diagram-99"; break;
            case "heading-only": while (blocks.Count > 1) blocks.RemoveAt(1); break;
            case "no-chapter": payload["chapters"] = new JsonArray(); break;
            case "external-link": Point(payload)["text"] = "Consultă https://example.test/"; break;
            case "local-path": Point(payload)["text"] = @"Consultă C:\Users\Private\source.pdf"; break;
            case "markup": Point(payload)["text"] = "<svg><text>Conținut</text></svg>"; break;
            case "incomplete-text": Point(payload)["text"] = "   "; break;
        }

        AssertIssue(Validate(payload.ToJsonString()), StudyGuideValidationStage.Domain, code);
    }

    [Fact]
    public void Window_ledger_blocks_missing_duplicate_pending_or_failed_work()
    {
        StudyGuideWindowOutcome[] complete = [new("main", StudyGuideWindowStatus.Processed),
            new("note", StudyGuideWindowStatus.Skipped, "Notița repetă fragmentul principal.")];
        Assert.Equal(complete, Valid(Fixture, [.. complete]).Windows.AsEnumerable());
        AssertIssue(Validate(Fixture, [complete[0]]), StudyGuideValidationStage.Coverage, "missing_or_extra_window_outcome");
        AssertIssue(Validate(Fixture, [complete[0], complete[0]]), StudyGuideValidationStage.Coverage, "unknown_or_duplicate_window");
        AssertIssue(Validate(Fixture, [complete[0], new("note", StudyGuideWindowStatus.Pending)]),
            StudyGuideValidationStage.Coverage, "pending_or_invalid_window");
        AssertIssue(Validate(Fixture, [complete[0], new("note", StudyGuideWindowStatus.Failed, "Timeout")]),
            StudyGuideValidationStage.Coverage, "failed_window");
        AssertIssue(Validate(Fixture, [complete[0], new("note", StudyGuideWindowStatus.Skipped)]),
            StudyGuideValidationStage.Coverage, "skipped_window_needs_reason");
        var payload = JsonNode.Parse(Fixture)!.AsObject();
        Point(payload)["sourceAliases"] = new JsonArray("N1");
        AssertIssue(Validate(payload.ToJsonString(), [.. complete]), StudyGuideValidationStage.Domain, "unprocessed_source_alias");
    }

    [Fact]
    public void Snapshot_and_plan_bind_content_locator_coverage_and_context()
    {
        var plan = Plan(_snapshot);
        var same = StudyGuideSourceSnapshot.Create(_snapshot.LectureId, _snapshot.Fragments.Reverse());
        Assert.Equal(_snapshot.Sha256, same.Sha256);
        Assert.Equal(plan.Sha256, Plan(same).Sha256);
        var updated = CreateSnapshot("Text revizuit.");
        Assert.NotEqual(_snapshot.Sha256, updated.Sha256);
        Assert.NotEqual(plan.Sha256, Plan(_snapshot, 4096).Sha256);
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan(_snapshot, 8193));
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan(_snapshot, 131072));
        Assert.Throws<ArgumentException>(() => StudyGuideGenerationPlan.Create(_snapshot, 8192,
            [new("main", ["S1", "P1"])]));
        var invalid = _snapshot.Fragments[0] with { TextSha256 = "wrong" };
        Assert.Throws<ArgumentException>(() => StudyGuideSourceSnapshot.Create("l1", [invalid]));
    }

    [Fact]
    public void Model_window_exposes_only_its_aliases_and_text_from_the_bound_snapshot()
    {
        var plan = Plan(_snapshot);
        var window = plan.ForModel(_snapshot, "main");
        Assert.Equal(new[] { "S1", "P1" }, window.Fragments.Select(fragment => fragment.Alias));
        Assert.Equal("Clorofila absoarbe lumina.", window.Fragments[0].Text);
        var json = JsonSerializer.Serialize(window);
        Assert.DoesNotContain("transcript-ref", json);
        Assert.DoesNotContain("Locator", json);
        Assert.Throws<ArgumentException>(() => plan.ForModel(CreateSnapshot("Other revision"), "main"));
        Assert.Throws<ArgumentException>(() => plan.ForModel(_snapshot, "unknown"));
    }

    [Fact]
    public void A_fraction_too_small_for_decimal_still_is_not_a_schema_integer()
    {
        var json = Fixture.Replace("\"order\": 1", "\"order\": 1.0000000000000000000000000000000000001");
        AssertIssue(Validate(json), StudyGuideValidationStage.WireSchema, "type");
    }

    [Theory]
    [InlineData("Lumina și energia")]
    [InlineData("ro-RO")]
    [InlineData("P1")]
    public void Invalid_unicode_in_wire_text_produces_a_validation_failure(string original)
    {
        var json = Fixture.Replace(original, @"\uD800");
        var result = Validate(json);
        Assert.Null(result.Value);
        Assert.NotEmpty(result.Issues);
    }
    [Fact]
    public void Versioned_envelope_round_trip_preserves_order_and_revalidates_trusted_snapshot()
    {
        var result = Valid(Fixture);
        var stored = StudyGuideContract.Serialize(result);
        var loaded = Assert.IsType<ValidatedStudyGuide>(StudyGuideContract.ReadV2(stored, _snapshot, Plan(_snapshot)).Value);
        Assert.Equal(stored, StudyGuideContract.Serialize(loaded));
        Assert.Equal(result.Document.Chapters[0].Blocks.Select(block => block.GetType()),
            loaded.Document.Chapters[0].Blocks.Select(block => block.GetType()));
        Assert.Equal(result.Document.References.AsEnumerable(), loaded.Document.References.AsEnumerable());
        Assert.Equal(result.Windows.AsEnumerable(), loaded.Windows.AsEnumerable());
        AssertIssue(StudyGuideContract.ReadV2(stored, CreateSnapshot("Modificat."), Plan(_snapshot)),
            StudyGuideValidationStage.Persistence, "snapshot_or_plan_mismatch");

        var tampered = JsonNode.Parse(stored)!.AsObject();
        tampered["schemaVersion"] = 3;
        AssertIssue(StudyGuideContract.ReadV2(tampered.ToJsonString(), _snapshot, Plan(_snapshot)),
            StudyGuideValidationStage.Persistence, "unsupported_version");
        tampered["schemaVersion"] = 2;
        tampered["wire"]!["executiveSummary"] = "altered";
        AssertIssue(StudyGuideContract.ReadV2(tampered.ToJsonString(), _snapshot, Plan(_snapshot)),
            StudyGuideValidationStage.WireSchema, "type");
    }

    [Fact]
    public async Task Repair_runs_at_most_once_and_never_tries_to_repair_source_coverage()
    {
        var calls = 0;
        var outcomes = Complete();
        var duplicate = Fixture.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 2, \"schemaVersion\": 2");
        AssertIssue(Validate(duplicate), StudyGuideValidationStage.JsonSyntax, "invalid_json");
        var recovered = await StudyGuideContract.ValidateWithRepairAsync("{", _snapshot, Plan(_snapshot), outcomes,
            (_, issues, _) =>
            {
                calls++;
                Assert.Equal(StudyGuideValidationStage.JsonSyntax, Assert.Single(issues).Stage);
                return Task.FromResult(Fixture);
            });
        Assert.NotNull(recovered.Value);
        Assert.Equal(1, calls);
        var rejected = await StudyGuideContract.ValidateWithRepairAsync("{}", _snapshot, Plan(_snapshot), outcomes,
            (_, _, _) => { calls++; return Task.FromResult("{}"); });
        AssertIssue(rejected, StudyGuideValidationStage.WireSchema, "required");
        Assert.Equal(2, calls);
        var uncovered = await StudyGuideContract.ValidateWithRepairAsync(Fixture, _snapshot, Plan(_snapshot), [outcomes[0]],
            (_, _, _) => { calls++; return Task.FromResult(Fixture); });
        AssertIssue(uncovered, StudyGuideValidationStage.Coverage, "missing_or_extra_window_outcome");
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Legacy_v1_documents_keep_their_reader_and_do_not_pass_as_v2()
    {
        var saved = AiLessonDocument.Empty("Document 0.8.0") with
        {
            Chapters = [new AiLessonChapter("Capitol", 200, 320, "Text și diacritice.", ["segment"])]
        };
        var json = JsonSerializer.Serialize(saved, AiTranscriptJson.Options);
        var loaded = JsonSerializer.Deserialize<AiLessonDocument>(json, AiTranscriptJson.Options)!;
        Assert.Equal("Text și diacritice.", Assert.Single(loaded.Chapters).ContentMd);
        Assert.Equal(json, JsonSerializer.Serialize(loaded, AiTranscriptJson.Options));
        Assert.Null(StudyGuideContract.ReadV2(json, _snapshot, Plan(_snapshot)).Value);
    }

    private static JsonNode Point(JsonObject payload) => payload["keyPoints"]![0]!;

    private static StudyGuideSourceSnapshot CreateSnapshot(string transcriptText = "Clorofila absoarbe lumina.")
    {
        static StudyGuideSourceFragment Fragment(string alias, string id, string source, StudyGuideSourceKind kind,
            StudyGuideSourceLocator locator, string text) =>
            new(alias, new StudyGuideSourceReference(id, source, kind, id, "l1", "c1",
                StudyGuideSourceFragment.HashText(text), "rev-1", locator), text, StudyGuideSourceFragment.HashText(text));

        return StudyGuideSourceSnapshot.Create("l1",
        [
            Fragment("S1", "transcript-ref", "transcript", StudyGuideSourceKind.Transcript,
                new StudyGuideTranscriptLocator("transcript", "segment", 200, 320), transcriptText),
            Fragment("P1", "pdf-ref", "attachment", StudyGuideSourceKind.PdfPage,
                new StudyGuidePageLocator("attachment", 5), "Pigment de culoare verde."),
            Fragment("N1", "note-ref", "note", StudyGuideSourceKind.Note,
                new StudyGuideNoteLocator("note"), "Concentrație în curs de verificare.")
        ]);
    }

    private static StudyGuideGenerationPlan Plan(StudyGuideSourceSnapshot snapshot, int context = 8192) =>
        StudyGuideGenerationPlan.Create(snapshot, context, [new("main", ["S1", "P1"]), new("note", ["N1"])]);

    private static ImmutableArray<StudyGuideWindowOutcome> Complete() =>
        [new("main", StudyGuideWindowStatus.Processed), new("note", StudyGuideWindowStatus.Processed)];

    private StudyGuideValidationResult Validate(string json, ImmutableArray<StudyGuideWindowOutcome> windows = default) =>
        StudyGuideContract.Validate(json, _snapshot, Plan(_snapshot), windows.IsDefault ? Complete() : windows);

    private ValidatedStudyGuide Valid(string json, ImmutableArray<StudyGuideWindowOutcome> windows = default)
    {
        var result = Validate(json, windows);
        Assert.Empty(result.Issues);
        return Assert.IsType<ValidatedStudyGuide>(result.Value);
    }

    private static void AssertIssue(StudyGuideValidationResult result, StudyGuideValidationStage stage, string code)
    {
        Assert.Null(result.Value);
        Assert.Contains(result.Issues, issue => issue.Stage == stage && issue.Code == code);
    }
}
