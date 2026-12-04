package com.lecturecompanion.core.data.db

import androidx.room.ColumnInfo
import androidx.room.Entity
import androidx.room.ForeignKey
import androidx.room.Index
import androidx.room.PrimaryKey

/**
 * Local Room schema, version 3.
 *
 * Every synchronised row carries `rev` (local optimistic counter), `synced_rev`
 * (the last server revision observed) and `deleted_at` (tombstone), matching
 * the sync protocol agreed in Phase 0. `updated_at` and `rev` are maintained by
 * the repository layer, not by Room.
 *
 * Version 2 added the Phase 2 capture fields. Version 3 adds the Phase 3 sync
 * bookkeeping (synced_rev, outbox, conflicts, cursor, resumable blob uploads)
 * and a local trash path. Every new column/table is additive, so existing
 * recordings and notes survive the migration.
 */
@Entity(tableName = "courses")
data class CourseEntity(
    @PrimaryKey val id: String,
    val title: String,
    val code: String?,
    val professor: String? = null,
    val semester: String? = null,
    @ColumnInfo(name = "color_argb") val colorArgb: Long?,
    @ColumnInfo(name = "created_at") val createdAt: Long,
    @ColumnInfo(name = "updated_at") val updatedAt: Long,
    val rev: Long = 1,
    @ColumnInfo(name = "synced_rev") val syncedRev: Long? = null,
    @ColumnInfo(name = "deleted_at") val deletedAt: Long? = null,
)

@Entity(
    tableName = "lectures",
    foreignKeys = [
        ForeignKey(
            entity = CourseEntity::class,
            parentColumns = ["id"],
            childColumns = ["course_id"],
            onDelete = ForeignKey.SET_NULL,
        ),
    ],
    indices = [Index("course_id"), Index("recorded_at")],
)
data class LectureEntity(
    @PrimaryKey val id: String,
    @ColumnInfo(name = "course_id") val courseId: String?,
    val title: String,
    @ColumnInfo(name = "recorded_at") val recordedAt: Long,
    @ColumnInfo(name = "duration_ms") val durationMs: Long = 0,
    val state: String,
    @ColumnInfo(name = "photo_path") val photoPath: String? = null,
    @ColumnInfo(name = "playback_path") val playbackPath: String? = null,
    @ColumnInfo(name = "audio_sha256") val audioSha256: String? = null,
    @ColumnInfo(name = "audio_size_bytes") val audioSizeBytes: Long? = null,
    @ColumnInfo(name = "audio_mime_type") val audioMimeType: String? = null,
    @ColumnInfo(name = "interrupted", defaultValue = "0") val interrupted: Boolean = false,
    @ColumnInfo(name = "trash_path") val trashPath: String? = null,
    @ColumnInfo(name = "created_at") val createdAt: Long,
    @ColumnInfo(name = "updated_at") val updatedAt: Long,
    val rev: Long = 1,
    @ColumnInfo(name = "synced_rev") val syncedRev: Long? = null,
    @ColumnInfo(name = "deleted_at") val deletedAt: Long? = null,
)

@Entity(
    tableName = "notes",
    foreignKeys = [
        ForeignKey(
            entity = LectureEntity::class,
            parentColumns = ["id"],
            childColumns = ["lecture_id"],
            onDelete = ForeignKey.CASCADE,
        ),
    ],
    indices = [Index("lecture_id")],
)
data class NoteEntity(
    @PrimaryKey val id: String,
    @ColumnInfo(name = "lecture_id") val lectureId: String,
    val body: String,
    @ColumnInfo(name = "timestamp_ms") val timestampMs: Long?,
    @ColumnInfo(defaultValue = "'QUICK'") val kind: String = "QUICK",
    @ColumnInfo(name = "created_at") val createdAt: Long,
    @ColumnInfo(name = "updated_at") val updatedAt: Long,
    val rev: Long = 1,
    @ColumnInfo(name = "synced_rev") val syncedRev: Long? = null,
    @ColumnInfo(name = "deleted_at") val deletedAt: Long? = null,
)

@Entity(
    tableName = "bookmarks",
    foreignKeys = [
        ForeignKey(
            entity = LectureEntity::class,
            parentColumns = ["id"],
            childColumns = ["lecture_id"],
            onDelete = ForeignKey.CASCADE,
        ),
    ],
    indices = [Index("lecture_id")],
)
data class BookmarkEntity(
    @PrimaryKey val id: String,
    @ColumnInfo(name = "lecture_id") val lectureId: String,
    val label: String,
    @ColumnInfo(name = "type", defaultValue = "'FREE_NOTE'") val type: String = "FREE_NOTE",
    @ColumnInfo(name = "timestamp_ms") val timestampMs: Long,
    @ColumnInfo(name = "created_at") val createdAt: Long,
    @ColumnInfo(name = "updated_at") val updatedAt: Long,
    val rev: Long = 1,
    @ColumnInfo(name = "synced_rev") val syncedRev: Long? = null,
    @ColumnInfo(name = "deleted_at") val deletedAt: Long? = null,
)

@Entity(
    tableName = "recording_segments",
    foreignKeys = [
        ForeignKey(
            entity = LectureEntity::class,
            parentColumns = ["id"],
            childColumns = ["lecture_id"],
            onDelete = ForeignKey.CASCADE,
        ),
    ],
    indices = [Index(value = ["lecture_id", "segment_index"], unique = true)],
)
data class RecordingSegmentEntity(
    @PrimaryKey val id: String,
    @ColumnInfo(name = "lecture_id") val lectureId: String,
    @ColumnInfo(name = "segment_index") val index: Int,
    @ColumnInfo(name = "start_ms") val startMs: Long,
    @ColumnInfo(name = "end_ms") val endMs: Long,
    @ColumnInfo(name = "size_bytes") val sizeBytes: Long,
    val sha256: String?,
    @ColumnInfo(name = "file_name") val fileName: String,
    @ColumnInfo(name = "state", defaultValue = "'FINALIZED'") val state: String = "FINALIZED",
    @ColumnInfo(name = "created_at") val createdAt: Long,
    @ColumnInfo(defaultValue = "1") val rev: Long = 1,
    @ColumnInfo(name = "synced_rev") val syncedRev: Long? = null,
    @ColumnInfo(name = "deleted_at") val deletedAt: Long? = null,
)

/** One local operation waiting to be pushed to the server. */
@Entity(
    tableName = "sync_outbox",
    indices = [
        Index(value = ["entity_type", "entity_id"], unique = true),
        Index(value = ["state"]),
    ],
)
data class SyncOutboxEntity(
    @PrimaryKey @ColumnInfo(name = "op_id") val opId: String,
    @ColumnInfo(name = "entity_type") val entityType: String,
    @ColumnInfo(name = "entity_id") val entityId: String,
    val op: String,
    @ColumnInfo(name = "base_rev") val baseRev: Long,
    @ColumnInfo(name = "local_rev") val localRev: Long,
    @ColumnInfo(name = "created_at") val createdAt: Long,
    val state: String = STATE_PENDING,
    val attempts: Int = 0,
    @ColumnInfo(name = "next_attempt_at") val nextAttemptAt: Long = 0,
    @ColumnInfo(name = "last_error") val lastError: String? = null,
) {
    companion object {
        const val STATE_PENDING = "PENDING"
        const val STATE_IN_FLIGHT = "IN_FLIGHT"
        const val STATE_CONFLICT = "CONFLICT"
        const val STATE_REJECTED = "REJECTED"
    }
}

/**
 * Both versions of a conflicting entity are kept. Nothing is overwritten until
 * the user explicitly chooses a resolution.
 */
@Entity(tableName = "sync_conflicts", primaryKeys = ["entity_type", "entity_id"])
data class SyncConflictEntity(
    @ColumnInfo(name = "entity_type") val entityType: String,
    @ColumnInfo(name = "entity_id") val entityId: String,
    @ColumnInfo(name = "local_payload") val localPayload: String,
    @ColumnInfo(name = "server_payload") val serverPayload: String?,
    @ColumnInfo(name = "server_rev") val serverRev: Long,
    @ColumnInfo(name = "server_deleted", defaultValue = "0") val serverDeleted: Boolean = false,
    @ColumnInfo(name = "created_at") val createdAt: Long,
)

/** Small key/value store for device id, cursor and last sync state. */
@Entity(tableName = "sync_meta")
data class SyncMetaEntity(
    @PrimaryKey val key: String,
    val value: String,
)

/** Resumable upload of one immutable blob (the derived playable M4A). */
@Entity(
    tableName = "blob_uploads",
    indices = [Index(value = ["state"]), Index(value = ["entity_type", "entity_id"])],
)
data class BlobUploadEntity(
    @PrimaryKey val sha256: String,
    @ColumnInfo(name = "entity_type") val entityType: String,
    @ColumnInfo(name = "entity_id") val entityId: String,
    @ColumnInfo(name = "file_path") val filePath: String,
    @ColumnInfo(name = "file_name") val fileName: String,
    @ColumnInfo(name = "mime_type") val mimeType: String,
    @ColumnInfo(name = "size_bytes") val sizeBytes: Long,
    @ColumnInfo(name = "upload_id") val uploadId: String? = null,
    val offset: Long = 0,
    val state: String = STATE_PENDING,
    val attempts: Int = 0,
    @ColumnInfo(name = "next_attempt_at") val nextAttemptAt: Long = 0,
    @ColumnInfo(name = "last_error") val lastError: String? = null,
    @ColumnInfo(name = "created_at") val createdAt: Long,
    @ColumnInfo(name = "updated_at") val updatedAt: Long,
) {
    companion object {
        const val STATE_PENDING = "PENDING"
        const val STATE_UPLOADING = "UPLOADING"
        const val STATE_COMPLETED = "COMPLETED"
        const val STATE_FAILED = "FAILED"
    }
}
