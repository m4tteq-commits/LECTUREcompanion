using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Services;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class WindowsAiWorkerSourcesTests
{
    [Fact]
    public async Task Remote_capture_keeps_verified_note_and_transcript_locators_and_content_hashes()
    {
        const string note = """{"lecture_id":"lecture","body":"Notiță despre energie cinetică.","timestamp_ms":123}""";
        const string transcript = """
            {"id":"transcript","segments":[{"id":"segment-1","transcriptId":"transcript","segmentIndex":0,
            "startMs":1000,"endMs":2000,"textRaw":"Text inițial.","textEdited":"Energia este exprimată în jouli."}]}
            """;
        var hash = StudyGuideSourceFragment.HashText(transcript);
        AiHostSource[] sources = [new("note", "note", 2, null), new("study_material", "transcript", 3, hash)];
        AiHostManifestEntry[] manifest = [Entry(sources[0], note),
            Entry(sources[1], $$"""{"lectureId":"lecture","kind":"transcript","sha256":"{{hash}}"}""")];
        var request = new AiHostRequest(Guid.NewGuid(), "course", "lecture", 1, sources, new(true, true, true, true));
        AiHostSources.Verify(request, manifest);
        using var root = new TestPaths();
        root.EnsureDirectories();
        var captured = await new AiHostSources(new()).CaptureAsync(request, manifest, root.RootDirectory, (sha, path, ct) =>
        {
            Assert.Equal(hash, sha);
            return File.WriteAllTextAsync(path, transcript, ct);
        }, CancellationToken.None);

        Assert.Equal(2, captured.Materials.Length);
        Assert.Empty(captured.Notices);
        var transcriptFragment = Assert.Single(captured.Fragments, f => f.Reference.Kind == StudyGuideSourceKind.Transcript);
        Assert.Equal(new StudyGuideTranscriptLocator("transcript", "segment-1", 1000, 2000), transcriptFragment.Reference.Locator);
        Assert.Equal(hash, transcriptFragment.Reference.SourceSha256);
        Assert.Equal("Energia este exprimată în jouli.", transcriptFragment.Text);
        var noteFragment = Assert.Single(captured.Fragments, f => f.Reference.Kind == StudyGuideSourceKind.Note);
        Assert.Equal(123, Assert.IsType<StudyGuideNoteLocator>(noteFragment.Reference.Locator).TimestampMs);
        Assert.Equal(manifest[0].PayloadSha256, noteFragment.Reference.SourceSha256);
        Assert.Empty(Directory.GetFiles(root.RootDirectory, "*.part"));
    }

    [Fact]
    public void Remote_manifest_rejects_extra_sources_incorrect_revision_hash_and_ownership()
    {
        var source = new AiHostSource("note", "note", 2, null);
        var request = new AiHostRequest(Guid.NewGuid(), "course", "lecture", 1, [source], new(true, true, true, true));
        var entry = Entry(source, """{"lecture_id":"lecture","body":"Notiță."}""");
        Assert.Throws<InvalidDataException>(() => AiHostSources.Verify(request, [entry, entry]));
        Assert.Throws<InvalidDataException>(() => AiHostSources.Verify(request, [entry with { Source = source with { Revision = 1 } }]));
        Assert.Throws<InvalidDataException>(() => AiHostSources.Verify(request, [entry with { PayloadSha256 = new string('b', 64) }]));
        Assert.Throws<InvalidDataException>(() => AiHostSources.Verify(request, [Entry(source, """{"lecture_id":"other","body":"Notiță."}""")]));
    }

    private static AiHostManifestEntry Entry(AiHostSource source, string payload) =>
        new(source, payload, StudyGuideSourceFragment.HashText(payload));
}
