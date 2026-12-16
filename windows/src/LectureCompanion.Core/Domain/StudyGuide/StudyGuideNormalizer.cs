using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LectureCompanion.Core.Domain.StudyGuide;

internal sealed class StudyGuideNormalizer(StudyGuideSourceSnapshot snapshot, HashSet<string> processedAliases)
{
    private static readonly StudyGuideProvenance Ai = new(StudyGuideOrigin.Ai, []);
    private static readonly Regex UnsafeText = new(
        @"(?:\b(?:https?|ftp|file):\s*//|\b(?:javascript|vbscript|data):\s*[^\s]+|(?<!\w)[a-z]:[\\/]|\\\\[^\\\s]+\\|</?[a-z][a-z0-9:-]*(?:\s+[^<>]*?)?\s*/?>)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly Dictionary<string, StudyGuideSourceReference> _references =
        snapshot.Fragments.ToDictionary(fragment => fragment.Alias, fragment => fragment.Reference, StringComparer.Ordinal);
    private readonly HashSet<string> _citedIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StudyGuideTable> _tables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StudyGuideDiagram> _diagrams = new(StringComparer.Ordinal);

    public List<StudyGuideValidationIssue> Issues { get; } = [];

    public StudyGuideDocumentV2 Normalize(StudyGuideWireV2 wire, JsonElement root)
    {
        CheckPlainText(root, "$");
        if (wire.Chapters.Length == 0)
            Add("$.chapters", "missing_chapters");
        CheckUnique(wire.Chapters.Select(chapter => chapter.Id), "$.chapters", "duplicate_chapter_id");
        CheckUnique(wire.Chapters.Select(chapter => chapter.Order), "$.chapters", "duplicate_chapter_order");

        var tables = wire.Tables.Select((value, i) => Table(value, $"$.tables[{i}]")).ToImmutableArray();
        foreach (var table in tables)
            if (!_tables.TryAdd(table.Id, table))
                Add("$.tables", "duplicate_table_id");
        var diagrams = wire.Diagrams.Select((value, i) => Diagram(value, $"$.diagrams[{i}]")).ToImmutableArray();
        foreach (var diagram in diagrams)
            if (!_diagrams.TryAdd(diagram.Id, diagram))
                Add("$.diagrams", "duplicate_diagram_id");

        var chapters = wire.Chapters.Select((value, i) => Chapter(value, $"$.chapters[{i}]")).ToImmutableArray();
        var points = wire.KeyPoints.Select((item, i) => Text(item, $"$.keyPoints[{i}]")).ToImmutableArray();
        var definitions = wire.Definitions.Select((item, i) => new StudyGuideDefinition(item.Term, item.Definition,
            Provenance(item.Origin, item.SourceAliases, $"$.definitions[{i}]"))).ToImmutableArray();
        var formulas = wire.Formulas.Select((item, i) => new StudyGuideFormula(item.Name, item.Latex, item.PlainText,
            [.. item.Variables], item.Conditions, Provenance(item.Origin, item.SourceAliases, $"$.formulas[{i}]"))).ToImmutableArray();
        var examples = wire.Examples.Select((item, i) => new StudyGuideExample(item.Title, item.Context, [.. item.Steps ?? []],
            item.Result, item.Explanation, Provenance(item.Origin, item.SourceAliases, $"$.examples[{i}]"))).ToImmutableArray();
        var uncertain = wire.Uncertain.Select((item, i) => new StudyGuideUncertain(item.Text, item.Reason,
            new StudyGuideProvenance(StudyGuideOrigin.Verify, Resolve(item.SourceAliases ?? [], $"$.uncertain[{i}]", false))))
            .ToImmutableArray();

        return new StudyGuideDocumentV2(wire.SchemaVersion, StudyGuideContract.PromptVersion, wire.Title, wire.Language,
            snapshot.Sha256, AiTexts(wire.ExecutiveSummary), AiTexts(wire.LearningObjectives), chapters, points, definitions,
            formulas, examples, tables, diagrams, AiTexts(wire.Conclusions),
            wire.Glossary.Select(item => new StudyGuideDefinition(item.Term, item.Definition, Ai)).ToImmutableArray(),
            uncertain, snapshot.Fragments.Select(fragment => fragment.Reference)
                .Where(reference => _citedIds.Contains(reference.Id)).ToImmutableArray());
    }

    private StudyGuideChapter Chapter(ChapterWire chapter, string path)
    {
        if (chapter.Blocks.All(block => block is HeadingWire))
            Add($"{path}.blocks", "missing_chapter_content");

        return new StudyGuideChapter(chapter.Id, chapter.Title, chapter.Order,
            chapter.Intro is null ? null : new StudyGuideText(chapter.Intro, Ai),
            chapter.Blocks.Select((block, i) => Block(block, $"{path}.blocks[{i}]")).ToImmutableArray(),
            Resolve(chapter.SourceAliases, path, true));
    }

    private StudyGuideBlock Block(BlockWire block, string path) => block switch
    {
        ParagraphWire item => new StudyGuideParagraph(new(item.Text, Provenance(item.Origin, item.SourceAliases, path))),
        HeadingWire item => new StudyGuideHeading(item.Level, new(item.Text, Ai)),
        BulletListWire item => new StudyGuideBulletList(
            item.Items.Select((text, i) => Text(text, $"{path}.items[{i}]")).ToImmutableArray()),
        CalloutWire item => new StudyGuideCallout(Enum.Parse<StudyGuideCalloutKind>(item.Kind, true), item.Title,
            new(item.Text, Provenance(item.Origin, item.SourceAliases, path))),
        EquationWire item => new StudyGuideEquation(item.Latex, item.PlainText, [.. item.Variables],
            Provenance(item.Origin, item.SourceAliases, path)),
        TableReferenceWire item => new StudyGuideTableReference(item.TableId, TableProvenance(item.TableId, path)),
        DiagramReferenceWire item => new StudyGuideDiagramReference(item.DiagramId, DiagramProvenance(item.DiagramId, path)),
        _ => throw new InvalidOperationException("Unexpected validated block.")
    };

    private StudyGuideTable Table(TableWire item, string path)
    {
        if (item.Rows.Any(row => row.Length != item.Columns.Length))
            Add($"{path}.rows", "row_width_mismatch");
        return new(item.Id, item.Title, [.. item.Columns], item.Rows.Select(row => row.ToImmutableArray()).ToImmutableArray(),
            item.Caption, Provenance(item.Origin, item.SourceAliases, path));
    }

    private StudyGuideDiagram Diagram(DiagramWire item, string path)
    {
        var ids = CheckUnique(item.Nodes.Select(node => node.Id), $"{path}.nodes", "duplicate_node_id");
        if (item.Edges.Any(edge => !ids.Contains(edge.From) || !ids.Contains(edge.To)))
            Add($"{path}.edges", "unknown_diagram_node");
        return new(item.Id, item.Title, Enum.Parse<StudyGuideDiagramKind>(item.Kind.Replace("_", ""), true), item.AltText,
            item.Nodes.Select(node => new StudyGuideDiagramNode(node.Id, node.Label,
                Enum.Parse<StudyGuideNodeKind>(node.Kind, true))).ToImmutableArray(),
            [.. item.Edges], Provenance(item.Origin, item.SourceAliases, path));
    }

    private StudyGuideProvenance TableProvenance(string id, string path) =>
        _tables.TryGetValue(id, out var table) ? table.Provenance : MissingTarget(path, "unknown_table");

    private StudyGuideProvenance DiagramProvenance(string id, string path) =>
        _diagrams.TryGetValue(id, out var diagram) ? diagram.Provenance : MissingTarget(path, "unknown_diagram");

    private StudyGuideProvenance MissingTarget(string path, string code)
    {
        Add(path, code);
        return Ai;
    }

    private StudyGuideText Text(SourcedTextWire text, string path) =>
        new(text.Text, Provenance(text.Origin, text.SourceAliases, path));

    private StudyGuideProvenance Provenance(string origin, string[] aliases, string path)
    {
        var course = origin == "course";
        var refs = Resolve(aliases, path, true);
        if (course && refs.IsEmpty)
            Add(path, "course_requires_reference");
        return new(course ? StudyGuideOrigin.Course : StudyGuideOrigin.Ai, refs);
    }

    private ImmutableArray<string> Resolve(string[] aliases, string path, bool requireProcessed)
    {
        var ids = ImmutableArray.CreateBuilder<string>();
        foreach (var alias in aliases)
        {
            if (!_references.TryGetValue(alias, out var reference))
                Add($"{path}.sourceAliases", "unknown_source_alias");
            else if (requireProcessed && !processedAliases.Contains(alias))
                Add($"{path}.sourceAliases", "unprocessed_source_alias");
            else
            {
                ids.Add(reference.Id);
                _citedIds.Add(reference.Id);
            }
        }
        return ids.ToImmutable();
    }

    private HashSet<T> CheckUnique<T>(IEnumerable<T> values, string path, string code)
    {
        var seen = new HashSet<T>();
        foreach (var value in values)
            if (!seen.Add(value))
                Add(path, code);
        return seen;
    }

    private void CheckPlainText(JsonElement value, string path)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in value.EnumerateObject())
                    CheckPlainText(property.Value, $"{path}.{property.Name}");
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in value.EnumerateArray())
                    CheckPlainText(item, $"{path}[{index++}]");
                break;
            case JsonValueKind.String:
                var text = value.GetString()!;
                if (text.Length != 0 && string.IsNullOrWhiteSpace(text))
                    Add(path, "blank_text");
                if (UnsafeText.IsMatch(text) || text.TrimStart().StartsWith('/'))
                    Add(path, "external_locator_or_markup");
                break;
        }
    }

    private static ImmutableArray<StudyGuideText> AiTexts(IEnumerable<string> values) =>
        values.Select(value => new StudyGuideText(value, Ai)).ToImmutableArray();

    private void Add(string path, string code) => Issues.Add(new(StudyGuideValidationStage.Domain, path, code));
}
