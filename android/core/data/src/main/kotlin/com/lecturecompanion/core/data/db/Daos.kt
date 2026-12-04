package com.lecturecompanion.core.data.db

import androidx.room.ColumnInfo
import androidx.room.Dao
import androidx.room.Embedded
import androidx.room.Insert
import androidx.room.OnConflictStrategy
import androidx.room.Query
import androidx.room.Upsert
import kotlinx.coroutines.flow.Flow

/** Lecture plus local note/bookmark counts for the library and home lists. */
data class LectureSummary(
    @Embedded val lecture: LectureEntity,
    @ColumnInfo(name = "note_count") val noteCount: Int,
    @ColumnInfo(name = "bookmark_count") val bookmarkCount: Int,
)

@Dao
interface CourseDao {
    @Query("SELECT * FROM courses WHERE deleted_at IS NULL ORDER BY title COLLATE NOCASE")
    fun observeAll(): Flow<List<CourseEntity>>

    @Query("SELECT * FROM courses WHERE id = :id AND deleted_at IS NULL")
    suspend fun findById(id: String): CourseEntity?

    @Query("SELECT * FROM courses WHERE id = :id")
    suspend fun findAnyById(id: String): CourseEntity?

    @Query("SELECT * FROM courses WHERE rev != COALESCE(synced_rev, 0)")
    suspend fun dirtyForSync(): List<CourseEntity>

    @Upsert
    suspend fun upsert(course: CourseEntity)

    @Query(
        "UPDATE courses SET synced_rev = :serverRev, " +
            "rev = CASE WHEN rev = :localRevSnapshot THEN :serverRev ELSE rev END " +
            "WHERE id = :id",
    )
    suspend fun markSynced(id: String, serverRev: Long, localRevSnapshot: Long)

    @Query(
        "UPDATE courses SET title = :title, code = :code, professor = :professor, " +
            "semester = :semester, color_argb = :colorArgb, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun update(
        id: String,
        title: String,
        code: String?,
        professor: String?,
        semester: String?,
        colorArgb: Long?,
        now: Long,
    )

    @Query(
        "UPDATE lectures SET course_id = NULL, updated_at = :now, rev = rev + 1 " +
            "WHERE course_id = :courseId AND deleted_at IS NULL",
    )
    suspend fun detachLectures(courseId: String, now: Long)

    @Query(
        "UPDATE courses SET deleted_at = :now, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun softDelete(id: String, now: Long)
}

@Dao
interface LectureDao {
    @Query("SELECT * FROM lectures WHERE deleted_at IS NULL ORDER BY recorded_at DESC")
    fun observeAll(): Flow<List<LectureEntity>>

    @Query("SELECT * FROM lectures WHERE deleted_at IS NULL ORDER BY recorded_at DESC LIMIT :limit")
    fun observeRecent(limit: Int): Flow<List<LectureEntity>>

    @Query("SELECT * FROM lectures WHERE deleted_at IS NOT NULL ORDER BY deleted_at DESC")
    fun observeDeleted(): Flow<List<LectureEntity>>

    @Query("SELECT * FROM lectures WHERE course_id = :courseId AND deleted_at IS NULL ORDER BY recorded_at DESC")
    fun observeByCourse(courseId: String): Flow<List<LectureEntity>>

    @Query("SELECT * FROM lectures WHERE id = :id AND deleted_at IS NULL")
    fun observeById(id: String): Flow<LectureEntity?>

    @Query("SELECT * FROM lectures WHERE id = :id AND deleted_at IS NULL")
    suspend fun findById(id: String): LectureEntity?

    @Query("SELECT * FROM lectures WHERE id = :id")
    suspend fun findAnyById(id: String): LectureEntity?

    @Query("SELECT * FROM lectures WHERE rev != COALESCE(synced_rev, 0)")
    suspend fun dirtyForSync(): List<LectureEntity>

    @Query(
        "SELECT l.*, " +
            "(SELECT COUNT(*) FROM notes n WHERE n.lecture_id = l.id AND n.deleted_at IS NULL) AS note_count, " +
            "(SELECT COUNT(*) FROM bookmarks b WHERE b.lecture_id = l.id AND b.deleted_at IS NULL) AS bookmark_count " +
            "FROM lectures l WHERE l.deleted_at IS NULL ORDER BY l.recorded_at DESC",
    )
    fun observeSummaries(): Flow<List<LectureSummary>>

    @Query("SELECT * FROM lectures WHERE state = :state AND deleted_at IS NULL ORDER BY recorded_at DESC")
    suspend fun findByState(state: String): List<LectureEntity>

    @Query("SELECT * FROM lectures WHERE playback_path IS NOT NULL AND deleted_at IS NULL")
    suspend fun findAllWithPlayback(): List<LectureEntity>

    /**
     * Remote lectures whose audio blob is known but not present locally. A
     * non-null `playback_path` is the single source of truth that the file was
     * downloaded and verified; a stale path is handled by the sync engine.
     */
    @Query(
        "SELECT * FROM lectures WHERE deleted_at IS NULL AND audio_sha256 IS NOT NULL " +
            "AND (playback_path IS NULL OR playback_path = '') " +
            "ORDER BY recorded_at LIMIT :limit",
    )
    suspend fun findPendingDownloads(limit: Int): List<LectureEntity>

    @Query(
        "SELECT COUNT(*) FROM lectures WHERE deleted_at IS NULL AND audio_sha256 IS NOT NULL " +
            "AND (playback_path IS NULL OR playback_path = '')",
    )
    fun observePendingDownloads(): Flow<Int>

    @Query(
        "UPDATE lectures SET playback_path = :playbackPath, " +
            "audio_sha256 = COALESCE(audio_sha256, :sha256), " +
            "audio_size_bytes = COALESCE(audio_size_bytes, :sizeBytes) WHERE id = :id",
    )
    suspend fun attachAudio(
        id: String,
        playbackPath: String?,
        sha256: String?,
        sizeBytes: Long?,
    )

    @Upsert
    suspend fun upsert(lecture: LectureEntity)

    @Query(
        "UPDATE lectures SET synced_rev = :serverRev, " +
            "rev = CASE WHEN rev = :localRevSnapshot THEN :serverRev ELSE rev END " +
            "WHERE id = :id",
    )
    suspend fun markSynced(id: String, serverRev: Long, localRevSnapshot: Long)

    @Query(
        "UPDATE lectures SET title = :title, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun rename(id: String, title: String, now: Long)

    @Query(
        "UPDATE lectures SET course_id = :courseId, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun moveToCourse(id: String, courseId: String?, now: Long)

    @Query(
        "UPDATE lectures SET state = :state, duration_ms = :durationMs, interrupted = :interrupted, " +
            "playback_path = :playbackPath, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun applyRecordingResult(
        id: String,
        state: String,
        durationMs: Long,
        interrupted: Boolean,
        playbackPath: String?,
        now: Long,
    )

    @Query(
        "UPDATE lectures SET state = :state, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun updateState(id: String, state: String, now: Long)

    @Query(
        "UPDATE lectures SET photo_path = :path, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun updatePhoto(id: String, path: String?, now: Long)

    @Query(
        "UPDATE lectures SET deleted_at = :now, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun softDelete(id: String, now: Long)

    /**
     * Moves the audio directory to the local trash and keeps the row as a
     * tombstone. Nothing is deleted irreversibly by this operation.
     */
    @Query(
        "UPDATE lectures SET deleted_at = :now, trash_path = :trashPath, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id AND deleted_at IS NULL",
    )
    suspend fun softDeleteToTrash(id: String, trashPath: String?, now: Long)

    @Query(
        "UPDATE lectures SET deleted_at = NULL, trash_path = NULL, updated_at = :now, rev = rev + 1 " +
            "WHERE id = :id",
    )
    suspend fun restore(id: String, now: Long)
}

@Dao
interface NoteDao {
    @Query(
        "SELECT * FROM notes WHERE lecture_id = :lectureId AND deleted_at IS NULL " +
            "ORDER BY CASE WHEN timestamp_ms IS NULL THEN 1 ELSE 0 END, timestamp_ms, created_at",
    )
    fun observeByLecture(lectureId: String): Flow<List<NoteEntity>>

    @Query("SELECT * FROM notes WHERE id = :id")
    suspend fun findById(id: String): NoteEntity?

    @Query("SELECT * FROM notes WHERE id = :id")
    suspend fun findAnyById(id: String): NoteEntity?

    @Query("SELECT * FROM notes WHERE rev != COALESCE(synced_rev, 0)")
    suspend fun dirtyForSync(): List<NoteEntity>

    @Upsert
    suspend fun upsert(note: NoteEntity)

    @Query("UPDATE notes SET body = :body, updated_at = :now, rev = rev + 1 WHERE id = :id")
    suspend fun updateBody(id: String, body: String, now: Long)

    @Query(
        "UPDATE notes SET synced_rev = :serverRev, " +
            "rev = CASE WHEN rev = :localRevSnapshot THEN :serverRev ELSE rev END " +
            "WHERE id = :id",
    )
    suspend fun markSynced(id: String, serverRev: Long, localRevSnapshot: Long)

    @Query("UPDATE notes SET deleted_at = :now, updated_at = :now, rev = rev + 1 WHERE id = :id")
    suspend fun softDelete(id: String, now: Long)
}

@Dao
interface BookmarkDao {
    @Query("SELECT * FROM bookmarks WHERE lecture_id = :lectureId AND deleted_at IS NULL ORDER BY timestamp_ms")
    fun observeByLecture(lectureId: String): Flow<List<BookmarkEntity>>

    @Query("SELECT * FROM bookmarks WHERE id = :id")
    suspend fun findAnyById(id: String): BookmarkEntity?

    @Query("SELECT * FROM bookmarks WHERE rev != COALESCE(synced_rev, 0)")
    suspend fun dirtyForSync(): List<BookmarkEntity>

    @Upsert
    suspend fun upsert(bookmark: BookmarkEntity)

    @Query(
        "UPDATE bookmarks SET synced_rev = :serverRev, " +
            "rev = CASE WHEN rev = :localRevSnapshot THEN :serverRev ELSE rev END " +
            "WHERE id = :id",
    )
    suspend fun markSynced(id: String, serverRev: Long, localRevSnapshot: Long)

    @Query("UPDATE bookmarks SET deleted_at = :now, updated_at = :now, rev = rev + 1 WHERE id = :id")
    suspend fun softDelete(id: String, now: Long)
}

@Dao
interface RecordingSegmentDao {
    @Query("SELECT * FROM recording_segments WHERE lecture_id = :lectureId ORDER BY segment_index")
    fun observeByLecture(lectureId: String): Flow<List<RecordingSegmentEntity>>

    @Query("SELECT * FROM recording_segments WHERE lecture_id = :lectureId ORDER BY segment_index")
    suspend fun findByLecture(lectureId: String): List<RecordingSegmentEntity>

    @Query("SELECT * FROM recording_segments WHERE id = :id")
    suspend fun findAnyById(id: String): RecordingSegmentEntity?

    @Query("SELECT * FROM recording_segments WHERE rev != COALESCE(synced_rev, 0)")
    suspend fun dirtyForSync(): List<RecordingSegmentEntity>

    @Upsert
    suspend fun upsert(segment: RecordingSegmentEntity)

    @Upsert
    suspend fun upsertAll(segments: List<RecordingSegmentEntity>)

    @Query(
        "UPDATE recording_segments SET synced_rev = :serverRev, " +
            "rev = CASE WHEN rev = :localRevSnapshot THEN :serverRev ELSE rev END " +
            "WHERE id = :id",
    )
    suspend fun markSynced(id: String, serverRev: Long, localRevSnapshot: Long)

    @Query("DELETE FROM recording_segments WHERE lecture_id = :lectureId")
    suspend fun deleteByLecture(lectureId: String)
}

@Dao
interface SyncOutboxDao {
    @Query("SELECT * FROM sync_outbox ORDER BY created_at")
    suspend fun all(): List<SyncOutboxEntity>

    @Query(
        "SELECT * FROM sync_outbox WHERE state IN ('PENDING', 'IN_FLIGHT') " +
            "AND next_attempt_at <= :now " +
            "ORDER BY CASE entity_type " +
            "WHEN 'course' THEN 0 WHEN 'lecture' THEN 1 WHEN 'note' THEN 2 " +
            "WHEN 'bookmark' THEN 3 ELSE 4 END, created_at LIMIT :limit",
    )
    suspend fun ready(now: Long, limit: Int): List<SyncOutboxEntity>

    @Query("SELECT * FROM sync_outbox WHERE entity_type = :entityType AND entity_id = :entityId")
    suspend fun find(entityType: String, entityId: String): SyncOutboxEntity?

    @Query("SELECT * FROM sync_outbox WHERE state = 'CONFLICT'")
    suspend fun conflicted(): List<SyncOutboxEntity>

    @Query("SELECT COUNT(*) FROM sync_outbox WHERE state IN ('PENDING', 'IN_FLIGHT')")
    fun observePendingCount(): Flow<Int>

    @Query("SELECT COUNT(*) FROM sync_outbox WHERE state = 'REJECTED'")
    fun observeRejectedCount(): Flow<Int>

    @Query("SELECT COUNT(*) FROM sync_outbox WHERE state IN ('PENDING', 'IN_FLIGHT', 'CONFLICT', 'REJECTED')")
    suspend fun totalCount(): Int

    @Upsert
    suspend fun upsert(row: SyncOutboxEntity)

    @Query(
        "UPDATE sync_outbox SET state = :state, attempts = :attempts, " +
            "next_attempt_at = :nextAttemptAt, last_error = :lastError WHERE op_id = :opId",
    )
    suspend fun updateState(
        opId: String,
        state: String,
        attempts: Int,
        nextAttemptAt: Long,
        lastError: String?,
    )

    @Query(
        "UPDATE sync_outbox SET base_rev = :baseRev, local_rev = :localRev, op = :op, " +
            "state = 'PENDING', next_attempt_at = 0, last_error = NULL WHERE op_id = :opId",
    )
    suspend fun requeue(opId: String, baseRev: Long, localRev: Long, op: String)

    @Query("DELETE FROM sync_outbox WHERE op_id = :opId")
    suspend fun delete(opId: String)

    @Query("DELETE FROM sync_outbox WHERE entity_type = :entityType AND entity_id = :entityId")
    suspend fun deleteByEntity(entityType: String, entityId: String)
}

@Dao
interface SyncConflictDao {
    @Query("SELECT * FROM sync_conflicts ORDER BY created_at")
    suspend fun all(): List<SyncConflictEntity>

    @Query("SELECT * FROM sync_conflicts ORDER BY created_at")
    fun observeAll(): Flow<List<SyncConflictEntity>>

    @Query("SELECT * FROM sync_conflicts WHERE entity_type = :entityType AND entity_id = :entityId")
    suspend fun find(entityType: String, entityId: String): SyncConflictEntity?

    @Query("SELECT COUNT(*) FROM sync_conflicts")
    fun observeCount(): Flow<Int>

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    suspend fun upsert(conflict: SyncConflictEntity)

    @Query("DELETE FROM sync_conflicts WHERE entity_type = :entityType AND entity_id = :entityId")
    suspend fun delete(entityType: String, entityId: String)
}

@Dao
interface SyncMetaDao {
    @Query("SELECT value FROM sync_meta WHERE key = :key")
    suspend fun get(key: String): String?

    @Query("SELECT * FROM sync_meta")
    fun observeAll(): Flow<List<SyncMetaEntity>>

    @Query("INSERT OR REPLACE INTO sync_meta(key, value) VALUES(:key, :value)")
    suspend fun put(key: String, value: String)

    @Query("DELETE FROM sync_meta WHERE key = :key")
    suspend fun delete(key: String)
}

@Dao
interface BlobUploadDao {
    @Query("SELECT * FROM blob_uploads ORDER BY created_at")
    suspend fun all(): List<BlobUploadEntity>

    @Query(
        "SELECT * FROM blob_uploads WHERE state != 'COMPLETED' " +
            "AND next_attempt_at <= :now ORDER BY created_at LIMIT :limit",
    )
    suspend fun ready(now: Long, limit: Int): List<BlobUploadEntity>

    @Query("SELECT * FROM blob_uploads WHERE sha256 = :sha256")
    suspend fun find(sha256: String): BlobUploadEntity?

    @Query("SELECT * FROM blob_uploads WHERE entity_type = :entityType AND entity_id = :entityId")
    suspend fun findByEntity(entityType: String, entityId: String): BlobUploadEntity?

    @Query("SELECT COUNT(*) FROM blob_uploads WHERE state != 'COMPLETED'")
    fun observePendingCount(): Flow<Int>

    @Upsert
    suspend fun upsert(row: BlobUploadEntity)

    @Query(
        "UPDATE blob_uploads SET upload_id = :uploadId, offset = :offset, state = :state, " +
            "attempts = :attempts, next_attempt_at = :nextAttemptAt, last_error = :lastError, " +
            "updated_at = :now WHERE sha256 = :sha256",
    )
    suspend fun updateProgress(
        sha256: String,
        uploadId: String?,
        offset: Long,
        state: String,
        attempts: Int,
        nextAttemptAt: Long,
        lastError: String?,
        now: Long,
    )

    @Query(
        "UPDATE blob_uploads SET state = :state, last_error = :lastError, updated_at = :now " +
            "WHERE sha256 = :sha256",
    )
    suspend fun updateState(sha256: String, state: String, lastError: String?, now: Long)

    @Query(
        "UPDATE blob_uploads SET state = 'PENDING', attempts = :attempts, " +
            "next_attempt_at = :nextAttemptAt, last_error = :lastError, updated_at = :now " +
            "WHERE sha256 = :sha256",
    )
    suspend fun markPending(
        sha256: String,
        attempts: Int,
        nextAttemptAt: Long,
        lastError: String?,
        now: Long,
    )

    @Query("DELETE FROM blob_uploads WHERE sha256 = :sha256")
    suspend fun delete(sha256: String)
}
