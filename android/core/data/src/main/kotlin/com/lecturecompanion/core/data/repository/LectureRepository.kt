package com.lecturecompanion.core.data.repository

import com.lecturecompanion.core.data.db.LectureDao
import com.lecturecompanion.core.data.db.LectureSummary as EntitySummary
import com.lecturecompanion.core.data.db.toDomain
import com.lecturecompanion.core.data.db.toEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.domain.Lecture
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.LectureSummary
import com.lecturecompanion.core.domain.UuidV7
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map

class LectureRepository(
    private val dao: LectureDao,
    private val files: RecordingFiles,
) {

    fun observeAll(): Flow<List<Lecture>> = dao.observeAll().map { rows -> rows.map { it.toDomain() } }

    fun observeRecent(limit: Int = 5): Flow<List<Lecture>> =
        dao.observeRecent(limit).map { rows -> rows.map { it.toDomain() } }

    fun observeSummaries(): Flow<List<LectureSummary>> = dao.observeSummaries().map { rows ->
        rows.map { row ->
            LectureSummary(
                lecture = row.lecture.toDomain(),
                noteCount = row.noteCount,
                bookmarkCount = row.bookmarkCount,
            )
        }
    }

    fun observeById(id: String): Flow<Lecture?> = dao.observeById(id).map { it?.toDomain() }

    fun observeTrash(): Flow<List<Lecture>> = dao.observeDeleted().map { rows -> rows.map { it.toDomain() } }

    suspend fun findById(id: String): Lecture? = dao.findById(id)?.toDomain()

    suspend fun findAnyById(id: String): Lecture? = dao.findAnyById(id)?.toDomain()

    suspend fun recordingLectures(): List<Lecture> =
        dao.findByState(LectureState.RECORDING.name).map { it.toDomain() }

    suspend fun createRecording(
        courseId: String?,
        title: String,
        now: Long = System.currentTimeMillis(),
    ): Lecture {
        val cleanTitle = title.trim().ifEmpty { "Curs" }
        val lecture = Lecture(
            id = UuidV7.generate(now),
            courseId = courseId,
            title = cleanTitle,
            recordedAt = now,
            durationMs = 0,
            state = LectureState.RECORDING,
            createdAt = now,
            updatedAt = now,
        )
        dao.upsert(lecture.toEntity())
        files.ensureLectureDir(lecture.id)
        return lecture
    }

    suspend fun rename(id: String, title: String, now: Long = System.currentTimeMillis()) {
        val clean = title.trim()
        if (clean.isEmpty()) return
        dao.rename(id, clean, now)
    }

    suspend fun moveToCourse(id: String, courseId: String?, now: Long = System.currentTimeMillis()) {
        dao.moveToCourse(id, courseId, now)
    }

    suspend fun updateState(id: String, state: LectureState, now: Long = System.currentTimeMillis()) {
        dao.updateState(id, state.name, now)
    }

    suspend fun applyRecordingResult(
        id: String,
        durationMs: Long,
        interrupted: Boolean,
        playbackPath: String?,
        now: Long = System.currentTimeMillis(),
    ) {
        dao.applyRecordingResult(
            id = id,
            state = if (interrupted) LectureState.INTERRUPTED.name else LectureState.RECORDED.name,
            durationMs = durationMs.coerceAtLeast(0),
            interrupted = interrupted,
            playbackPath = playbackPath,
            now = now,
        )
    }

    suspend fun attachPhoto(id: String, uri: android.net.Uri): Lecture? {
        val lecture = dao.findById(id) ?: return null
        val imported = files.importPhoto(id, uri)
        dao.updatePhoto(id, imported.absolutePath, System.currentTimeMillis())
        files.deletePhoto(lecture.photoPath)
        return dao.findById(id)?.toDomain()
    }

    /**
     * Soft-deletes the lecture and moves its audio to the local trash. The row
     * remains a tombstone so the deletion syncs; no file is removed permanently
     * and [restore] can bring the lecture back.
     */
    suspend fun delete(id: String, now: Long = System.currentTimeMillis()) {
        val trashPath = files.moveLectureToTrash(id, now)
        dao.softDeleteToTrash(id, trashPath, now)
    }

    suspend fun restore(id: String, now: Long = System.currentTimeMillis()): Boolean {
        val lecture = dao.findAnyById(id) ?: return false
        files.restoreLectureFromTrash(id, lecture.trashPath)
        dao.restore(id, now)
        return true
    }

    /** Used by recovery when a lecture row vanished but a folder remained. */
    suspend fun exists(id: String): Boolean = dao.findById(id) != null
}
