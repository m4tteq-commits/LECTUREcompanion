using System.Collections.Immutable;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public sealed record StudioMaterial(StudyGuideMaterialId Id, string Title, string Detail, bool DefaultSelected);
public sealed record StudioJobState(AiJobInfo Job, ImmutableArray<StudyGuideWindowOutcome> Windows)
{
    public double Percent => Job.State == AiJobStates.Completed && Job.Stage == "ready_for_preview"
        ? 100 : Math.Clamp(Job.Progress * 100, 0, 99);
    public string Coverage => Windows.IsDefaultOrEmpty ? "Ferestre: planul este în pregătire."
        : $"Ferestre: {Windows.Count(item => item.Status == StudyGuideWindowStatus.Processed)}/{Windows.Length} procesate · " +
          $"{Windows.Count(item => item.Status == StudyGuideWindowStatus.Failed)} eșuate · " +
          $"{Windows.Count(item => item.Status == StudyGuideWindowStatus.Skipped)} omise · " +
          $"{Windows.Count(item => item.Status == StudyGuideWindowStatus.Pending)} în așteptare";

    public string Stage => Job.Stage switch
    {
        "queued" or "starting" => "În așteptarea modelului local",
        "validating_sources" => "Verifică sursele și modelul",
        "building_evidence" => "Pregătește snapshot-ul și dovezile",
        "planning_outline" => "Planifică structura capitolelor",
        "extracting_evidence" => "Procesează ferestrele sursă",
        "generating_chapters" => "Redactează capitolele",
        "generating_examples" => "Generează exemplele",
        "generating_examples_skipped" => "Exemple dezactivate",
        "generating_tables" => "Generează tabelele",
        "generating_tables_skipped" => "Tabele dezactivate",
        "generating_diagrams" => "Generează diagramele",
        "generating_diagrams_skipped" => "Diagrame dezactivate",
        "validating_document" => "Validează JSON, schema, citările și acoperirea",
        "saving_document" => "Salvează documentul validat",
        "ready_for_preview" => "Documentul este disponibil pentru editare",
        "pause_requested" => "Pauză solicitată. Se așteaptă backend-ul local.",
        "cancel_requested" => "Oprire solicitată. Se așteaptă backend-ul local.",
        "paused" => "În pauză",
        "cancelled" => "Oprit",
        "failed" => "Generarea a eșuat",
        _ => Job.Stage
    };
}

public sealed class StudyGuideSourceCatalog(ILibraryService library, IDbContextFactory<LectureCompanionDbContext> factory)
{
    public async Task<IReadOnlyList<StudioMaterial>> ListAsync(string lectureId, bool sameCourse,
        CancellationToken ct = default)
    {
        var current = await library.GetLectureDetailAsync(lectureId, ct) ??
            throw new InvalidOperationException("Lecția nu există.");
        var lectures = new List<LectureDetailInfo> { current };
        if (sameCourse && current.Lecture.CourseId is { } courseId)
            foreach (var other in await library.GetLecturesAsync(new(CourseId: courseId), ct))
                if (other.Id != lectureId && await library.GetLectureDetailAsync(other.Id, ct) is { } detail)
                    lectures.Add(detail);

        var results = new List<StudioMaterial>();
        await using var db = await factory.CreateDbContextAsync(ct);
        foreach (var lecture in lectures)
        {
            var id = lecture.Lecture.Id;
            var transcripts = await db.AiTranscripts.AsNoTracking()
                .Where(row => row.LectureId == id && row.Status == AiTranscriptEntity.StateCompleted)
                .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).ToListAsync(ct);
            for (var index = 0; index < transcripts.Count; index++)
            {
                var transcript = transcripts[index];
                var segments = db.AiTranscriptSegments.Where(segment => segment.TranscriptId == transcript.Id);
                var edited = await segments.AnyAsync(segment => segment.TextEdited != null && segment.TextEdited != "", ct);
                var modified = await segments.MaxAsync(segment => (long?)segment.UpdatedAt, ct) ?? transcript.UpdatedAt;
                var date = DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(modified, transcript.UpdatedAt)).LocalDateTime.ToString("g");
                results.Add(new(new(StudyGuideMaterialKind.Transcript, transcript.Id), lecture.Lecture.Title,
                    $"Transcriere {(edited ? "editată" : "raw")} · {date} · {transcript.SegmentCount} segmente",
                    id == lectureId && index == 0));
            }
            foreach (var attachment in lecture.Attachments)
            {
                var extension = Path.GetExtension(attachment.OriginalFilename).ToLowerInvariant();
                if (extension is ".pdf" or ".pptx" or ".docx" or ".txt" or ".md")
                    results.Add(new(new(StudyGuideMaterialKind.Attachment, attachment.Id), attachment.OriginalFilename,
                        $"{extension[1..].ToUpperInvariant()} · {lecture.Lecture.Title}", false));
            }
            results.AddRange(lecture.Notes.Select(note =>
                new StudioMaterial(new(StudyGuideMaterialKind.Note, note.Id), Label(note.Body),
                    $"Notiță · {lecture.Lecture.Title}", false)));
            results.AddRange(lecture.Bookmarks.Select(bookmark =>
                new StudioMaterial(new(StudyGuideMaterialKind.Bookmark, bookmark.Id), Label(bookmark.Label),
                    $"Marcaj · {lecture.Lecture.Title}", false)));
        }
        return results;
    }

    public static StudyGuideSourceSelection Select(string lectureId, bool sameCourse, IEnumerable<StudioMaterial> selected) =>
        new(lectureId, IncludeCurrentTranscript: false, AllowSameCourse: sameCourse,
            Materials: selected.Select(item => item.Id).Distinct().ToImmutableArray());

    private static string Label(string text) => text.Length <= 120 ? text : text[..117] + "…";
}
