using System.Collections.Immutable;

namespace LectureCompanion.Core.Domain.StudyGuide;

public enum StudyGuideOrigin { Course, Ai, Verify }

public sealed record StudyGuideProvenance(StudyGuideOrigin Origin, ImmutableArray<string> ReferenceIds)
{
    public string Label => Origin switch
    {
        StudyGuideOrigin.Course => "Din curs",
        StudyGuideOrigin.Ai => "Explicație AI",
        StudyGuideOrigin.Verify => "De verificat",
        _ => throw new ArgumentOutOfRangeException(nameof(Origin))
    };
}

public sealed record StudyGuideText(string Text, StudyGuideProvenance Provenance);
public sealed record StudyGuideDefinition(string Term, string Definition, StudyGuideProvenance Provenance);
public sealed record StudyGuideVariable(string Symbol, string Meaning, string? Unit);
public sealed record StudyGuideFormula(string Name, string Latex, string PlainText,
    ImmutableArray<StudyGuideVariable> Variables, string? Conditions, StudyGuideProvenance Provenance);
public sealed record StudyGuideExample(string Title, string? Context, ImmutableArray<string> Steps,
    string? Result, string Explanation, StudyGuideProvenance Provenance);
public sealed record StudyGuideTable(string Id, string Title, ImmutableArray<string> Columns,
    ImmutableArray<ImmutableArray<string>> Rows, string? Caption, StudyGuideProvenance Provenance);

public enum StudyGuideDiagramKind { Flowchart, Process, Cycle, ConceptMap, Sequence, EnergyFlow, BlockDiagram }
public enum StudyGuideNodeKind { Process, Input, Output, Decision, Concept, Storage, Actor }
public enum StudyGuideCalloutKind { Important, Definition, Warning, Example }

public sealed record StudyGuideDiagramNode(string Id, string Label, StudyGuideNodeKind Kind);
public sealed record StudyGuideDiagramEdge(string From, string To, string? Label);
public sealed record StudyGuideDiagram(string Id, string Title, StudyGuideDiagramKind Kind, string AltText,
    ImmutableArray<StudyGuideDiagramNode> Nodes, ImmutableArray<StudyGuideDiagramEdge> Edges,
    StudyGuideProvenance Provenance);

public abstract record StudyGuideBlock;
public sealed record StudyGuideParagraph(StudyGuideText Content) : StudyGuideBlock;
public sealed record StudyGuideHeading(int Level, StudyGuideText Content) : StudyGuideBlock;
public sealed record StudyGuideBulletList(ImmutableArray<StudyGuideText> Items) : StudyGuideBlock;
public sealed record StudyGuideNumberedList(ImmutableArray<StudyGuideText> Items) : StudyGuideBlock;
public sealed record StudyGuideCallout(StudyGuideCalloutKind Kind, string? Title, StudyGuideText Content) : StudyGuideBlock;
public sealed record StudyGuideEquation(string Latex, string PlainText, ImmutableArray<StudyGuideVariable> Variables,
    StudyGuideProvenance Provenance) : StudyGuideBlock;
public sealed record StudyGuideTableReference(string TableId, StudyGuideProvenance Provenance) : StudyGuideBlock;
public sealed record StudyGuideDiagramReference(string DiagramId, StudyGuideProvenance Provenance) : StudyGuideBlock;

public sealed record StudyGuideChapter(string Id, string Title, int Order, StudyGuideText? Intro,
    ImmutableArray<StudyGuideBlock> Blocks, ImmutableArray<string> ReferenceIds);
public sealed record StudyGuideUncertain(string Text, string Reason, StudyGuideProvenance Provenance);

/// <summary>Canonical content for WinUI and PDF. Page layout belongs to the renderer.</summary>
public sealed record StudyGuideDocumentV2(
    int SchemaVersion,
    string PromptVersion,
    string Title,
    string Language,
    string SourceSnapshotHash,
    ImmutableArray<StudyGuideText> ExecutiveSummary,
    ImmutableArray<StudyGuideText> LearningObjectives,
    ImmutableArray<StudyGuideChapter> Chapters,
    ImmutableArray<StudyGuideText> KeyPoints,
    ImmutableArray<StudyGuideDefinition> Definitions,
    ImmutableArray<StudyGuideFormula> Formulas,
    ImmutableArray<StudyGuideExample> Examples,
    ImmutableArray<StudyGuideTable> Tables,
    ImmutableArray<StudyGuideDiagram> Diagrams,
    ImmutableArray<StudyGuideText> Conclusions,
    ImmutableArray<StudyGuideDefinition> Glossary,
    ImmutableArray<StudyGuideUncertain> Uncertain,
    ImmutableArray<StudyGuideSourceReference> References);
