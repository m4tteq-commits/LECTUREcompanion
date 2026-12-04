package com.lecturecompanion.core.data.sync

import com.lecturecompanion.core.data.db.BlobUploadEntity
import com.lecturecompanion.core.data.db.BookmarkEntity
import com.lecturecompanion.core.data.db.CourseEntity
import com.lecturecompanion.core.data.db.LectureEntity
import com.lecturecompanion.core.data.db.NoteEntity
import com.lecturecompanion.core.data.db.RecordingSegmentEntity
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.NoteKind
import com.lecturecompanion.core.domain.SegmentState
import org.json.JSONArray
import org.json.JSONObject
import java.time.Instant
import java.time.OffsetDateTime
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter

object SyncTime {
    private val formatter: DateTimeFormatter =
        DateTimeFormatter.ofPattern("yyyy-MM-dd'T'HH:mm:ss.SSS'Z'").withZone(ZoneOffset.UTC)

    fun iso(millis: Long): String = formatter.format(Instant.ofEpochMilli(millis))

    fun parse(value: String?): Long? {
        if (value.isNullOrBlank()) return null
        return runCatching { Instant.parse(value).toEpochMilli() }
            .recoverCatching { OffsetDateTime.parse(value).toInstant().toEpochMilli() }
            .getOrNull()
    }
}

/**
 * Canonical JSON for the Phase 3 sync payloads.
 *
 * The server treats payloads as opaque JSON. Room uses local camelCase columns
 * and epoch milliseconds, so this mapper is the single place that translates
 * between the two representations. Timestamps are ISO-8601 UTC with
 * milliseconds; enums are lowercase in the payload and uppercase in Room.
 */
object SyncPayloads {
    const val SCHEMA_VERSION = 1

    fun course(entity: CourseEntity): String = common(
        id = entity.id,
        createdAt = entity.createdAt,
        updatedAt = entity.updatedAt,
        rev = entity.rev,
        deletedAt = entity.deletedAt,
    )
        .put("title", entity.title)
        .put("code", entity.code ?: JSONObject.NULL)
        .put("professor", entity.professor ?: JSONObject.NULL)
        .put("semester", entity.semester ?: JSONObject.NULL)
        .put("color_argb", entity.colorArgb ?: JSONObject.NULL)
        .toString()

    fun lecture(entity: LectureEntity, audio: BlobUploadEntity?): String = common(
        id = entity.id,
        createdAt = entity.createdAt,
        updatedAt = entity.updatedAt,
        rev = entity.rev,
        deletedAt = entity.deletedAt,
    )
        .put("course_id", entity.courseId ?: JSONObject.NULL)
        .put("title", entity.title)
        .put("recorded_at", SyncTime.iso(entity.recordedAt))
        .put("held_at", SyncTime.iso(entity.recordedAt))
        .put("duration_ms", entity.durationMs)
        .put("state", entity.state.lowercase())
        .put("interrupted", entity.interrupted)
        .put("audio_sha256", audio?.sha256 ?: entity.audioSha256 ?: JSONObject.NULL)
        .put("audio_size_bytes", audio?.sizeBytes ?: entity.audioSizeBytes ?: JSONObject.NULL)
        .put("audio_mime_type", audio?.mimeType ?: entity.audioMimeType ?: JSONObject.NULL)
        .put("audio_filename", audio?.fileName ?: JSONObject.NULL)
        .toString()

    fun note(entity: NoteEntity): String = common(
        id = entity.id,
        createdAt = entity.createdAt,
        updatedAt = entity.updatedAt,
        rev = entity.rev,
        deletedAt = entity.deletedAt,
    )
        .put("lecture_id", entity.lectureId)
        .put("body", entity.body)
        .put("text", entity.body)
        .put("timestamp_ms", entity.timestampMs ?: JSONObject.NULL)
        .put("kind", entity.kind.lowercase())
        .toString()

    fun bookmark(entity: BookmarkEntity): String = common(
        id = entity.id,
        createdAt = entity.createdAt,
        updatedAt = entity.updatedAt,
        rev = entity.rev,
        deletedAt = entity.deletedAt,
    )
        .put("lecture_id", entity.lectureId)
        .put("label", entity.label)
        .put("title", entity.label)
        .put("type", entity.type.lowercase())
        .put("kind", entity.type.lowercase())
        .put("timestamp_ms", entity.timestampMs)
        .toString()

    fun segment(entity: RecordingSegmentEntity): String = common(
        id = entity.id,
        createdAt = entity.createdAt,
        updatedAt = entity.createdAt,
        rev = entity.rev,
        deletedAt = entity.deletedAt,
    )
        .put("lecture_id", entity.lectureId)
        .put("segment_index", entity.index)
        .put("idx", entity.index)
        .put("start_ms", entity.startMs)
        .put("end_ms", entity.endMs)
        .put("size_bytes", entity.sizeBytes)
        .put("sha256", entity.sha256 ?: JSONObject.NULL)
        .put("file_name", entity.fileName)
        .put("state", entity.state.lowercase())
        .toString()

    fun courseFromJson(json: JSONObject, entityId: String, serverRev: Long): CourseEntity {
        return CourseEntity(
            id = json.optString("id").ifBlank { entityId },
            title = json.optString("title").ifBlank { json.optString("name") },
            code = json.optStringOrNull("code"),
            professor = json.optStringOrNull("professor"),
            semester = json.optStringOrNull("semester"),
            colorArgb = json.optLongOrNull("color_argb"),
            createdAt = SyncTime.parse(json.optStringOrNull("created_at")) ?: 0,
            updatedAt = SyncTime.parse(json.optStringOrNull("updated_at")) ?: 0,
            rev = serverRev,
            syncedRev = serverRev,
            deletedAt = deletedAt(json),
        )
    }

    fun lectureFromJson(
        json: JSONObject,
        entityId: String,
        serverRev: Long,
        existing: LectureEntity?,
    ): LectureEntity {
        val recordedAt = SyncTime.parse(json.optStringOrNull("recorded_at"))
            ?: SyncTime.parse(json.optStringOrNull("held_at"))
            ?: existing?.recordedAt
            ?: 0
        val state = json.optString("state", "draft").uppercase().let { value ->
            LectureState.entries.firstOrNull { it.name == value }?.name ?: LectureState.DRAFT.name
        }
        return LectureEntity(
            id = json.optString("id").ifBlank { entityId },
            courseId = json.optStringOrNull("course_id"),
            title = json.optString("title").ifBlank { existing?.title ?: "Curs" },
            recordedAt = recordedAt,
            durationMs = json.optLong("duration_ms", existing?.durationMs ?: 0),
            state = state,
            photoPath = existing?.photoPath,
            playbackPath = existing?.playbackPath,
            audioSha256 = json.optStringOrNull("audio_sha256") ?: existing?.audioSha256,
            audioSizeBytes = json.optLongOrNull("audio_size_bytes") ?: existing?.audioSizeBytes,
            audioMimeType = json.optStringOrNull("audio_mime_type") ?: existing?.audioMimeType,
            interrupted = json.optBoolean("interrupted", existing?.interrupted ?: false),
            trashPath = null,
            createdAt = SyncTime.parse(json.optStringOrNull("created_at"))
                ?: existing?.createdAt
                ?: 0,
            updatedAt = SyncTime.parse(json.optStringOrNull("updated_at")) ?: 0,
            rev = serverRev,
            syncedRev = serverRev,
            deletedAt = deletedAt(json),
        )
    }

    fun noteFromJson(
        json: JSONObject,
        entityId: String,
        serverRev: Long,
        existing: NoteEntity?,
    ): NoteEntity {
        val kind = json.optString("kind", "quick").uppercase().let { value ->
            NoteKind.entries.firstOrNull { it.name == value }?.name ?: NoteKind.QUICK.name
        }
        return NoteEntity(
            id = json.optString("id").ifBlank { entityId },
            lectureId = json.optStringOrNull("lecture_id") ?: existing?.lectureId ?: "",
            body = json.optString("body").ifBlank { json.optString("text") },
            timestampMs = json.optLongOrNull("timestamp_ms") ?: existing?.timestampMs,
            kind = kind,
            createdAt = SyncTime.parse(json.optStringOrNull("created_at"))
                ?: existing?.createdAt
                ?: 0,
            updatedAt = SyncTime.parse(json.optStringOrNull("updated_at")) ?: 0,
            rev = serverRev,
            syncedRev = serverRev,
            deletedAt = deletedAt(json),
        )
    }

    fun bookmarkFromJson(
        json: JSONObject,
        entityId: String,
        serverRev: Long,
        existing: BookmarkEntity?,
    ): BookmarkEntity {
        val rawType = json.optStringOrNull("type") ?: json.optStringOrNull("kind") ?: "FREE_NOTE"
        val type = BookmarkType.fromStorage(rawType.uppercase()).name
        return BookmarkEntity(
            id = json.optString("id").ifBlank { entityId },
            lectureId = json.optStringOrNull("lecture_id") ?: existing?.lectureId ?: "",
            label = json.optString("label").ifBlank {
                json.optString("title").ifBlank { existing?.label ?: type }
            },
            type = type,
            timestampMs = json.optLong("timestamp_ms", existing?.timestampMs ?: 0),
            createdAt = SyncTime.parse(json.optStringOrNull("created_at"))
                ?: existing?.createdAt
                ?: 0,
            updatedAt = SyncTime.parse(json.optStringOrNull("updated_at")) ?: 0,
            rev = serverRev,
            syncedRev = serverRev,
            deletedAt = deletedAt(json),
        )
    }

    fun segmentFromJson(
        json: JSONObject,
        entityId: String,
        serverRev: Long,
        existing: RecordingSegmentEntity?,
    ): RecordingSegmentEntity {
        val state = json.optString("state", "finalized").uppercase().let { value ->
            SegmentState.entries.firstOrNull { it.name == value }?.name ?: SegmentState.FINALIZED.name
        }
        return RecordingSegmentEntity(
            id = json.optString("id").ifBlank { entityId },
            lectureId = json.optStringOrNull("lecture_id") ?: existing?.lectureId ?: "",
            index = json.optInt("segment_index", json.optInt("idx", existing?.index ?: 0)),
            startMs = json.optLong("start_ms", existing?.startMs ?: 0),
            endMs = json.optLong("end_ms", existing?.endMs ?: 0),
            sizeBytes = json.optLong("size_bytes", existing?.sizeBytes ?: 0),
            sha256 = json.optStringOrNull("sha256") ?: existing?.sha256,
            fileName = json.optString("file_name").ifBlank {
                existing?.fileName ?: "segment.aac"
            },
            state = state,
            createdAt = SyncTime.parse(json.optStringOrNull("created_at"))
                ?: existing?.createdAt
                ?: 0,
            rev = serverRev,
            syncedRev = serverRev,
            deletedAt = deletedAt(json),
        )
    }

    private fun common(
        id: String,
        createdAt: Long,
        updatedAt: Long,
        rev: Long,
        deletedAt: Long?,
    ): JSONObject = JSONObject()
        .put("id", id)
        .put("schema_version", SCHEMA_VERSION)
        .put("created_at", SyncTime.iso(createdAt))
        .put("updated_at", SyncTime.iso(updatedAt))
        .put("deleted_at", deletedAt?.let(SyncTime::iso) ?: JSONObject.NULL)
        .put("rev", rev)
        .put("origin", "user")
        .put("tags", JSONArray())

    private fun deletedAt(json: JSONObject): Long? =
        SyncTime.parse(json.optStringOrNull("deleted_at"))
}
