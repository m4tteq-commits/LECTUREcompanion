using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class Phase7RagEvidenceTests
{
    private const string LectureText =
        "Un arbore binar de cautare este o structura in care fiecare nod are cel mult doi copii. " +
        "Stergerea are trei cazuri: un nod frunza, un nod cu un singur copil si un nod cu doi copii.";

    [Fact]
    public void Off_topic_question_that_only_shares_stopwords_is_not_evidence()
    {
        // Acceptance regression: this question was answered from the lecture
        // because "care/este/de/cu" pushed the lexical cosine to 0.377.
        var hit = Hit(LectureText, vectorScore: 0.377, ftsMatch: false);

        Assert.False(RagEvidence.IsSupported("Care este rețeta de sarmale cu mămăligă?", hit));
    }

    [Fact]
    public void Question_sharing_a_content_word_is_evidence()
    {
        var hit = Hit(LectureText, vectorScore: 0.505, ftsMatch: false);

        Assert.True(RagEvidence.IsSupported("Cum se șterge un nod cu doi copii?", hit));
    }

    [Fact]
    public void Stopword_only_question_is_never_evidence()
    {
        var hit = Hit(LectureText, vectorScore: 0.99, ftsMatch: true);

        Assert.False(RagEvidence.IsSupported("care este de cu la", hit));
    }

    [Fact]
    public void Fts_match_counts_as_evidence()
    {
        var hit = Hit("arbore binar de cautare", vectorScore: 0.0, ftsMatch: true);

        Assert.True(RagEvidence.IsSupported("arbore binar", hit));
    }

    [Fact]
    public void Weak_vector_without_content_overlap_is_not_evidence()
    {
        var hit = Hit(LectureText, vectorScore: 0.10, ftsMatch: false);

        Assert.False(RagEvidence.IsSupported("rețeta de sarmale", hit));
    }

    [Fact]
    public void Low_vector_is_evidence_when_a_content_word_overlaps()
    {
        // "drumul cel mai scurt într-o rețea" scored only 0.160 against the
        // graphing lecture, but it shares the exact word "drumul".
        var graphText = "Algoritmul lui Dijkstra calculează drumul minim de la o sursă.";
        var hit = Hit(graphText, vectorScore: 0.160, ftsMatch: false);

        Assert.True(RagEvidence.IsSupported("drumul cel mai scurt într-o rețea", hit));
    }

    [Fact]
    public void Content_tokens_fold_diacritics()
    {
        var tokens = RagEvidence.ContentTokens("Ștergerea unui nod, cu diacritice: ș ț ă â î");

        Assert.Contains("stergerea", tokens);
        Assert.Contains("nod", tokens);
        Assert.DoesNotContain("cu", tokens);
    }

    private static RagHit Hit(string text, double vectorScore, bool ftsMatch) => new(
        ChunkId: "chunk",
        DocumentId: "document",
        SourceType: "transcript",
        SourceId: "source",
        LectureId: "lecture",
        CourseId: null,
        Title: "Curs demo",
        Section: "Transcriere",
        StartMs: 0,
        EndMs: 1000,
        Page: null,
        Text: text,
        Origin: "course",
        Score: 0.01,
        VectorScore: vectorScore,
        FtsMatch: ftsMatch,
        SourceSegmentIds: []);
}
