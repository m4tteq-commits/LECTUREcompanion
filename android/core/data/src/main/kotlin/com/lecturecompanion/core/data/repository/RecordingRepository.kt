package com.lecturecompanion.core.data.repository

import com.lecturecompanion.core.data.audio.AdtsToM4aRemuxer
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.db.toDomain
import com.lecturecompanion.core.data.db.toEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.domain.FinalizedSegment
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.RecordingSegment
import com.lecturecompanion.core.domain.SegmentState
import com.lecturecompanion.core.domain.UuidV7
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.withContext
import java.io.File

class RecordingRepository(
    private val database: LectureCompanionDatabase,
    private val files: RecordingFiles,
    private val remuxer: AdtsToM4aRemuxer,
) {
    private val lectureDao = database.lectureDao()
    private val segmentDao = database.recordingSegmentDao()

    fun observeSegments(lectureId: String): Flow<List<RecordingSegment>> =
        segmentDao.observeByLecture(lectureId).map { rows -> rows.map { it.toDomain() } }

    suspend fun segments(lectureId: String): List<RecordingSegment> =
        segmentDao.findByLecture(lectureId).map { it.toDomain() }

    suspend fun saveFinalizedSegment(
        lectureId: String,
        segment: FinalizedSegment,
        state: SegmentState = SegmentState.FINALIZED,
        now: Long = System.currentTimeMillis(),
    ): RecordingSegment {
        val entity = RecordingSegment(
            id = UuidV7.generate(now),
            lectureId = lectureId,
            index = segment.index,
            startMs = segment.startMs,
            endMs = segment.endMs,
            sizeBytes = segment.sizeBytes,
            sha256 = segment.sha256,
            fileName = segment.fileName,
            state = state,
            createdAt = now,
        ).toEntity()
        segmentDao.upsert(entity)
        return entity.toDomain()
    }

    /** Bulk, idempotent save used when the recorder stops. */
    suspend fun saveFinalizedSegments(
        lectureId: String,
        segments: List<FinalizedSegment>,
        now: Long = System.currentTimeMillis(),
    ) {
        if (segments.isEmpty()) return
        segmentDao.upsertAll(
            segments.map { segment ->
                RecordingSegment(
                    id = UuidV7.generate(now),
                    lectureId = lectureId,
                    index = segment.index,
                    startMs = segment.startMs,
                    endMs = segment.endMs,
                    sizeBytes = segment.sizeBytes,
                    sha256 = segment.sha256,
                    fileName = segment.fileName,
                    state = SegmentState.FINALIZED,
                    createdAt = now,
                ).toEntity()
            },
        )
    }

    suspend fun totalDurationMs(lectureId: String): Long =
        segments(lectureId).sumOf { (it.endMs - it.startMs).coerceAtLeast(0) }

    /**
     * Finalizes the lecture: derives the playable M4A from the archived ADTS
     * segments, then persists duration/state. A remux failure never deletes the
     * original segments; it is reported to the UI instead.
     */
    suspend fun finalizeLecture(
        lectureId: String,
        interrupted: Boolean,
        now: Long = System.currentTimeMillis(),
    ): FinalizeOutcome = withContext(Dispatchers.IO) {
        val lecture = lectureDao.findById(lectureId)
            ?: return@withContext FinalizeOutcome(0, null, "Lecture not found")
        val segments = segments(lectureId)
        val duration = segments.sumOf { (it.endMs - it.startMs).coerceAtLeast(0) }

        val playback: File = files.playbackFile(lectureId)
        val segmentFiles = segments
            .filter { it.sizeBytes > 0 }
            .sortedBy { it.index }
            .map { files.audioFile(lectureId, it.fileName) }
            .filter { it.isFile }
        val remux = if (segmentFiles.isNotEmpty()) {
            remuxer.remux(segmentFiles, playback)
        } else {
            AdtsToM4aRemuxer.Result(false, 0, 0, "No segments")
        }
        val playbackPath = if (remux.success) playback.absolutePath else null

        lectureDao.applyRecordingResult(
            id = lectureId,
            state = if (interrupted) LectureState.INTERRUPTED.name else LectureState.RECORDED.name,
            durationMs = duration,
            interrupted = interrupted,
            playbackPath = playbackPath,
            now = now,
        )
        if (lecture.state == LectureState.RECORDING.name && segments.isEmpty()) {
            lectureDao.updateState(lectureId, LectureState.INTERRUPTED.name, now)
        }
        FinalizeOutcome(
            durationMs = duration,
            playbackPath = playbackPath,
            remuxError = remux.error,
        )
    }
}

data class FinalizeOutcome(
    val durationMs: Long,
    val playbackPath: String?,
    val remuxError: String?,
) {
    val playable: Boolean get() = playbackPath != null
}
