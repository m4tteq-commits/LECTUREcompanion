using System.Text.Json.Serialization;

namespace LectureCompanion.Core.Domain.StudyGuide;

// These DTOs describe the embedded wire schema. Every model response passes schema validation first.
internal sealed record StudyGuideWireV2(
    int SchemaVersion, string Title, string Language, string[] ExecutiveSummary,
    string[] LearningObjectives, ChapterWire[] Chapters, SourcedTextWire[] KeyPoints,
    DefinitionWire[] Definitions, FormulaWire[] Formulas, ExampleWire[] Examples,
    TableWire[] Tables, DiagramWire[] Diagrams, string[] Conclusions,
    GlossaryWire[] Glossary, UncertainWire[] Uncertain);

internal sealed record ChapterWire(string Id, string Title, int Order, string? Intro,
    BlockWire[] Blocks, string[] SourceAliases);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ParagraphWire), "paragraph")]
[JsonDerivedType(typeof(HeadingWire), "heading")]
[JsonDerivedType(typeof(BulletListWire), "bulletList")]
[JsonDerivedType(typeof(CalloutWire), "callout")]
[JsonDerivedType(typeof(EquationWire), "equation")]
[JsonDerivedType(typeof(TableReferenceWire), "tableRef")]
[JsonDerivedType(typeof(DiagramReferenceWire), "diagramRef")]
internal abstract record BlockWire;

internal sealed record ParagraphWire(string Text, string Origin, string[] SourceAliases) : BlockWire;
internal sealed record HeadingWire(int Level, string Text) : BlockWire;
internal sealed record BulletListWire(SourcedTextWire[] Items) : BlockWire;
internal sealed record CalloutWire(string Kind, string? Title, string Text, string Origin, string[] SourceAliases) : BlockWire;
internal sealed record EquationWire(string Latex, string PlainText, StudyGuideVariable[] Variables,
    string Origin, string[] SourceAliases) : BlockWire;
internal sealed record TableReferenceWire(string TableId) : BlockWire;
internal sealed record DiagramReferenceWire(string DiagramId) : BlockWire;

internal sealed record SourcedTextWire(string Text, string Origin, string[] SourceAliases);
internal sealed record DefinitionWire(string Term, string Definition, string Origin, string[] SourceAliases);
internal sealed record FormulaWire(string Name, string Latex, string PlainText, StudyGuideVariable[] Variables,
    string? Conditions, string Origin, string[] SourceAliases);
internal sealed record ExampleWire(string Title, string? Context, string[]? Steps, string? Result,
    string Explanation, string Origin, string[] SourceAliases);
internal sealed record TableWire(string Id, string Title, string[] Columns, string[][] Rows, string? Caption,
    string Origin, string[] SourceAliases);
internal sealed record DiagramWire(string Id, string Title, string Kind, string AltText, DiagramNodeWire[] Nodes,
    StudyGuideDiagramEdge[] Edges, string Origin, string[] SourceAliases);
internal sealed record DiagramNodeWire(string Id, string Label, string Kind);
internal sealed record GlossaryWire(string Term, string Definition);
internal sealed record UncertainWire(string Text, string Reason, string[]? SourceAliases);
