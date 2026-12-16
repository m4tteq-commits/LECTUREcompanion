using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data.Entities;

namespace LectureCompanion.Data.Sync;

/// <summary>
/// Single translation point between local entities and the canonical JSON
/// payloads used by Android and the ZimaOS server. Timestamps are ISO-8601 UTC
/// with milliseconds; enums are lowercase; local columns stay epoch-ms.
/// </summary>
public static class SyncPayloadMapper
{
    public const int SchemaVersion = 1;

    public static string Iso(long millis) =>
        DateTimeOffset.FromUnixTimeMilliseconds(millis)
            .UtcDateTime
            .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static long? ParseTimestamp(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? parsed.ToUnixTimeMilliseconds()
            : null;
    }

    public static string Course(CourseEntity entity) => Common(
            entity.Id,
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.Rev,
            entity.DeletedAt,
            entity.Tags)
        .Apply(json =>
        {
            json["title"] = entity.Title;
            json["code"] = entity.Code;
            json["professor"] = entity.Professor;
            json["semester"] = entity.Semester;
            json["color_argb"] = entity.ColorArgb;
            json["archived_at"] = entity.ArchivedAt is { } archived ? Iso(archived) : null;
        })
        .ToJsonString();

    public static string Lecture(LectureEntity entity) => Common(
            entity.Id,
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.Rev,
            entity.DeletedAt,
            entity.Tags)
        .Apply(json =>
        {
            json["course_id"] = entity.CourseId;
            json["title"] = entity.Title;
            json["recorded_at"] = Iso(entity.RecordedAt);
            json["held_at"] = Iso(entity.RecordedAt);
            json["duration_ms"] = entity.DurationMs;
            json["state"] = entity.State.ToString().ToLowerInvariant();
            json["interrupted"] = entity.Interrupted;
            json["audio_sha256"] = entity.AudioSha256;
            json["audio_size_bytes"] = entity.AudioSizeBytes;
            json["audio_mime_type"] = entity.AudioMimeType;
            json["audio_filename"] = entity.AudioFilename;
            json["archived_at"] = entity.ArchivedAt is { } archived ? Iso(archived) : null;
        })
        .ToJsonString();

    public static string Note(NoteEntity entity) => Common(
            entity.Id,
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.Rev,
            entity.DeletedAt,
            null)
        .Apply(json =>
        {
            json["lecture_id"] = entity.LectureId;
            json["body"] = entity.Body;
            json["text"] = entity.Body;
            json["timestamp_ms"] = entity.TimestampMs;
            json["kind"] = entity.Kind;
        })
        .ToJsonString();

    public static string Bookmark(BookmarkEntity entity) => Common(
            entity.Id,
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.Rev,
            entity.DeletedAt,
            null)
        .Apply(json =>
        {
            json["lecture_id"] = entity.LectureId;
            json["label"] = entity.Label;
            json["title"] = entity.Label;
            json["type"] = entity.Type;
            json["kind"] = entity.Type;
            json["timestamp_ms"] = entity.TimestampMs;
        })
        .ToJsonString();

    public static string Segment(RecordingSegmentEntity entity) => Common(
            entity.Id,
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.Rev,
            entity.DeletedAt,
            null)
        .Apply(json =>
        {
            json["lecture_id"] = entity.LectureId;
            json["segment_index"] = entity.Index;
            json["idx"] = entity.Index;
            json["start_ms"] = entity.StartMs;
            json["end_ms"] = entity.EndMs;
            json["size_bytes"] = entity.SizeBytes;
            json["sha256"] = entity.Sha256;
            json["file_name"] = entity.FileName;
            json["state"] = entity.State;
        })
        .ToJsonString();

    public static CourseEntity CourseFromJson(JsonElement json, string entityId, long serverRev) =>
        new()
        {
            Id = GetString(json, "id") ?? entityId,
            Title = GetString(json, "title") ?? GetString(json, "name") ?? "Materie",
            Code = GetString(json, "code"),
            Professor = GetString(json, "professor"),
            Semester = GetString(json, "semester"),
            Tags = TagsFromJson(json),
            ColorArgb = GetLong(json, "color_argb"),
            ArchivedAt = GetTimestamp(json, "archived_at"),
            CreatedAt = GetTimestamp(json, "created_at") ?? 0,
            UpdatedAt = GetTimestamp(json, "updated_at") ?? 0,
            Rev = serverRev,
            SyncedRev = serverRev,
            DeletedAt = GetTimestamp(json, "deleted_at"),
        };

    public static LectureEntity LectureFromJson(
        JsonElement json,
        string entityId,
        long serverRev,
        LectureEntity? existing)
    {
        var recordedAt = GetTimestamp(json, "recorded_at")
                         ?? GetTimestamp(json, "held_at")
                         ?? existing?.RecordedAt
                         ?? 0;
        var audioHash = GetString(json, "audio_sha256") ?? existing?.AudioSha256;
        var sameAudio = string.Equals(audioHash, existing?.AudioSha256, StringComparison.OrdinalIgnoreCase);
        return new LectureEntity
        {
            Id = GetString(json, "id") ?? entityId,
            CourseId = GetString(json, "course_id"),
            Title = GetString(json, "title") ?? existing?.Title ?? "Lecție",
            RecordedAt = recordedAt,
            DurationMs = GetLong(json, "duration_ms") ?? existing?.DurationMs ?? 0,
            State = ParseState(GetString(json, "state")),
            Interrupted = GetBool(json, "interrupted") ?? existing?.Interrupted ?? false,
            ArchivedAt = GetTimestamp(json, "archived_at") ?? existing?.ArchivedAt,
            Tags = TagsFromJson(json),
            AudioSha256 = audioHash,
            AudioSizeBytes = GetLong(json, "audio_size_bytes") ?? existing?.AudioSizeBytes,
            AudioMimeType = GetString(json, "audio_mime_type") ?? existing?.AudioMimeType,
            AudioFilename = GetString(json, "audio_filename") ?? existing?.AudioFilename,
            PlaybackPath = sameAudio ? existing?.PlaybackPath : null,
            CreatedAt = GetTimestamp(json, "created_at") ?? existing?.CreatedAt ?? 0,
            UpdatedAt = GetTimestamp(json, "updated_at") ?? 0,
            Rev = serverRev,
            SyncedRev = serverRev,
            DeletedAt = GetTimestamp(json, "deleted_at"),
        };
    }

    public static NoteEntity NoteFromJson(
        JsonElement json,
        string entityId,
        long serverRev,
        NoteEntity? existing) =>
        new()
        {
            Id = GetString(json, "id") ?? entityId,
            LectureId = GetString(json, "lecture_id") ?? existing?.LectureId ?? string.Empty,
            Body = GetString(json, "body") ?? GetString(json, "text") ?? existing?.Body ?? string.Empty,
            TimestampMs = GetLong(json, "timestamp_ms") ?? existing?.TimestampMs,
            Kind = NormalizeKind(GetString(json, "kind") ?? existing?.Kind ?? "quick"),
            CreatedAt = GetTimestamp(json, "created_at") ?? existing?.CreatedAt ?? 0,
            UpdatedAt = GetTimestamp(json, "updated_at") ?? 0,
            Rev = serverRev,
            SyncedRev = serverRev,
            DeletedAt = GetTimestamp(json, "deleted_at"),
        };

    public static BookmarkEntity BookmarkFromJson(
        JsonElement json,
        string entityId,
        long serverRev,
        BookmarkEntity? existing) =>
        new()
        {
            Id = GetString(json, "id") ?? entityId,
            LectureId = GetString(json, "lecture_id") ?? existing?.LectureId ?? string.Empty,
            Label = GetString(json, "label")
                    ?? GetString(json, "title")
                    ?? existing?.Label
                    ?? "Marcaj",
            Type = NormalizeKind(
                GetString(json, "type") ?? GetString(json, "kind") ?? existing?.Type ?? "free_note"),
            TimestampMs = GetLong(json, "timestamp_ms") ?? existing?.TimestampMs ?? 0,
            CreatedAt = GetTimestamp(json, "created_at") ?? existing?.CreatedAt ?? 0,
            UpdatedAt = GetTimestamp(json, "updated_at") ?? 0,
            Rev = serverRev,
            SyncedRev = serverRev,
            DeletedAt = GetTimestamp(json, "deleted_at"),
        };

    public static RecordingSegmentEntity SegmentFromJson(
        JsonElement json,
        string entityId,
        long serverRev,
        RecordingSegmentEntity? existing) =>
        new()
        {
            Id = GetString(json, "id") ?? entityId,
            LectureId = GetString(json, "lecture_id") ?? existing?.LectureId ?? string.Empty,
            Index = (int)(GetLong(json, "segment_index") ?? GetLong(json, "idx") ?? existing?.Index ?? 0),
            StartMs = GetLong(json, "start_ms") ?? existing?.StartMs ?? 0,
            EndMs = GetLong(json, "end_ms") ?? existing?.EndMs ?? 0,
            SizeBytes = GetLong(json, "size_bytes") ?? existing?.SizeBytes ?? 0,
            Sha256 = GetString(json, "sha256") ?? existing?.Sha256,
            FileName = GetString(json, "file_name") ?? existing?.FileName ?? "segment.aac",
            State = NormalizeKind(GetString(json, "state") ?? existing?.State ?? "finalized"),
            CreatedAt = GetTimestamp(json, "created_at") ?? existing?.CreatedAt ?? 0,
            UpdatedAt = GetTimestamp(json, "updated_at") ?? existing?.CreatedAt ?? 0,
            Rev = serverRev,
            SyncedRev = serverRev,
            DeletedAt = GetTimestamp(json, "deleted_at"),
        };

    public static string? GetString(JsonElement json, string name)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
    }

    public static long? GetLong(JsonElement json, string name)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String &&
            long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }

        return null;
    }

    public static bool? GetBool(JsonElement json, string name)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(value.GetString(), out var parsed) => parsed,
            _ => null,
        };
    }

    public static long? GetTimestamp(JsonElement json, string name) =>
        ParseTimestamp(GetString(json, name));

    public static string TagsFromJson(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("tags", out var tags))
        {
            return string.Empty;
        }

        if (tags.ValueKind == JsonValueKind.Array)
        {
            var values = tags.EnumerateArray()
                .Where(v => v.ValueKind == JsonValueKind.String)
                .Select(v => v.GetString())
                .Where(v => !string.IsNullOrWhiteSpace(v));
            return SearchText.NormalizeTags(string.Join(", ", values!));
        }

        return tags.ValueKind == JsonValueKind.String
            ? SearchText.NormalizeTags(tags.GetString())
            : string.Empty;
    }

    public static string NormalizeKind(string value)
    {
        var trimmed = value.Trim().ToLowerInvariant();
        return trimmed.Length == 0 ? "quick" : trimmed.Length > 40 ? trimmed[..40] : trimmed;
    }

    private static LectureState ParseState(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "recording" => LectureState.Recording,
        "recorded" => LectureState.Recorded,
        "transcribed" => LectureState.Transcribed,
        "ready" => LectureState.Ready,
        "archived" => LectureState.Archived,
        _ => LectureState.Draft,
    };

    private static JsonObject Common(
        string id,
        long createdAt,
        long updatedAt,
        long rev,
        long? deletedAt,
        string? tags)
    {
        var tagArray = new JsonArray();
        foreach (var tag in SearchText.SplitTags(tags))
        {
            tagArray.Add(tag);
        }

        return new JsonObject
        {
            ["id"] = id,
            ["schema_version"] = SchemaVersion,
            ["created_at"] = Iso(createdAt),
            ["updated_at"] = Iso(updatedAt),
            ["deleted_at"] = deletedAt is { } deleted ? Iso(deleted) : null,
            ["rev"] = rev,
            ["origin"] = "user",
            ["tags"] = tagArray,
        };
    }

    private static JsonObject Apply(this JsonObject json, Action<JsonObject> mutate)
    {
        mutate(json);
        return json;
    }
}
