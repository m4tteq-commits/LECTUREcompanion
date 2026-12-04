using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data.Entities;
using LectureCompanion.Data.Sync;
using Xunit;

namespace LectureCompanion.Tests;

public sealed class SyncPayloadTests
{
    private static readonly long Now = 1_765_848_800_000;

    [Fact]
    public void Course_payload_roundtrips_and_serializes_tags()
    {
        var entity = new CourseEntity
        {
            Id = "course-1",
            Title = "Energetică",
            Code = "EN-101",
            Professor = "Prof. Popescu",
            Semester = "Semestrul 1",
            Tags = "examen, laborator",
            ColorArgb = 0x112233,
            CreatedAt = Now,
            UpdatedAt = Now,
            Rev = 2,
            SyncedRev = 2,
        };

        var json = SyncPayloadMapper.Course(entity);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("Energetică", root.GetProperty("title").GetString());
        Assert.Equal(2, root.GetProperty("tags").GetArrayLength());
        Assert.Equal("2025-12-16T01:33:20.000Z", root.GetProperty("created_at").GetString());
        Assert.Equal(2, root.GetProperty("rev").GetInt64());

        var parsed = SyncPayloadMapper.CourseFromJson(root, entity.Id, 5);
        Assert.Equal(entity.Title, parsed.Title);
        Assert.Equal(entity.Professor, parsed.Professor);
        Assert.Equal("examen, laborator", parsed.Tags);
        Assert.Equal(5, parsed.Rev);
        Assert.Equal(5, parsed.SyncedRev);
    }

    [Fact]
    public void Lecture_payload_carries_audio_metadata_and_reads_android_fields()
    {
        var entity = new LectureEntity
        {
            Id = "lecture-1",
            CourseId = "course-1",
            Title = "Conflict local",
            RecordedAt = Now,
            DurationMs = 2000,
            State = LectureState.Recorded,
            AudioSha256 = new string('a', 64),
            AudioSizeBytes = 17657,
            AudioMimeType = "audio/mp4",
            AudioFilename = "lecture.m4a",
            CreatedAt = Now,
            UpdatedAt = Now,
            Rev = 1,
        };

        var json = SyncPayloadMapper.Lecture(entity);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("recorded", root.GetProperty("state").GetString());
        Assert.Equal("audio/mp4", root.GetProperty("audio_mime_type").GetString());
        Assert.Equal(17657, root.GetProperty("audio_size_bytes").GetInt64());

        var parsed = SyncPayloadMapper.LectureFromJson(root, entity.Id, 2, null);
        Assert.Equal(entity.AudioSha256, parsed.AudioSha256);
        Assert.Equal(17657, parsed.AudioSizeBytes);
        Assert.Equal(LectureState.Recorded, parsed.State);
        Assert.Null(parsed.PlaybackPath);
    }

    [Fact]
    public void Note_bookmark_and_segment_roundtrip()
    {
        var note = new NoteEntity
        {
            Id = "note-1",
            LectureId = "lecture-1",
            Body = "Notă sincronizată",
            TimestampMs = 500,
            Kind = "unclear",
            CreatedAt = Now,
            UpdatedAt = Now,
            Rev = 0,
        };
        var bookmark = new BookmarkEntity
        {
            Id = "bookmark-1",
            LectureId = "lecture-1",
            Label = "Important",
            Type = "important",
            TimestampMs = 900,
            CreatedAt = Now,
            UpdatedAt = Now,
            Rev = 0,
        };
        var segment = new RecordingSegmentEntity
        {
            Id = "segment-1",
            LectureId = "lecture-1",
            Index = 1,
            StartMs = 0,
            EndMs = 600000,
            SizeBytes = 123,
            Sha256 = new string('b', 64),
            FileName = "seg-0001.aac",
            State = "finalized",
            CreatedAt = Now,
            Rev = 0,
        };

        using var noteDoc = JsonDocument.Parse(SyncPayloadMapper.Note(note));
        using var bookmarkDoc = JsonDocument.Parse(SyncPayloadMapper.Bookmark(bookmark));
        using var segmentDoc = JsonDocument.Parse(SyncPayloadMapper.Segment(segment));

        Assert.Equal("unclear", noteDoc.RootElement.GetProperty("kind").GetString());
        Assert.Equal("important", bookmarkDoc.RootElement.GetProperty("type").GetString());
        Assert.Equal(1, segmentDoc.RootElement.GetProperty("idx").GetInt32());
        Assert.Equal("finalized", segmentDoc.RootElement.GetProperty("state").GetString());

        var parsedNote = SyncPayloadMapper.NoteFromJson(noteDoc.RootElement, note.Id, 3, null);
        var parsedBookmark = SyncPayloadMapper.BookmarkFromJson(bookmarkDoc.RootElement, bookmark.Id, 3, null);
        var parsedSegment = SyncPayloadMapper.SegmentFromJson(segmentDoc.RootElement, segment.Id, 3, null);
        Assert.Equal("unclear", parsedNote.Kind);
        Assert.Equal("important", parsedBookmark.Type);
        Assert.Equal(1, parsedSegment.Index);
    }

    [Fact]
    public void Timestamp_parser_accepts_iso_and_utc_offsets()
    {
        Assert.Equal(Now, SyncPayloadMapper.ParseTimestamp("2025-12-16T03:33:20.000+02:00"));
        Assert.Null(SyncPayloadMapper.ParseTimestamp("not-a-date"));
        Assert.Null(SyncPayloadMapper.ParseTimestamp(null));
        Assert.Equal("2025-12-16T01:33:20.000Z", SyncPayloadMapper.Iso(Now));
    }

    [Fact]
    public void Search_query_is_safe_for_fts_operators()
    {
        Assert.Equal("\"ana\"*", SearchText.BuildFtsQuery("ana"));
        Assert.Equal("\"ana\"* AND \"are\"* AND \"mere\"*", SearchText.BuildFtsQuery("ana are mere"));
        Assert.Equal("\"ana\"* AND \"OR\"*", SearchText.BuildFtsQuery("ana\" OR *"));
        Assert.Null(SearchText.BuildFtsQuery("  !!!  "));
        Assert.Null(SearchText.BuildFtsQuery(null));
    }
}
