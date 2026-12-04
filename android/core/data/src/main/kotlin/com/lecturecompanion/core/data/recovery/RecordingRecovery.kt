package com.lecturecompanion.core.data.recovery

import android.util.Log
import com.lecturecompanion.core.data.audio.AdtsFileScanner
import com.lecturecompanion.core.data.audio.AdtsToM4aRemuxer
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.db.toEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.domain.Adts
import com.lecturecompanion.core.domain.FinalizedSegment
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.RecordingSegment
import com.lecturecompanion.core.domain.SegmentNaming
import com.lecturecompanion.core.domain.SegmentState
import com.lecturecompanion.core.domain.UuidV7
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.io.File

/**
 * Cold-start recovery for interrupted recordings.
 *
 * Rules:
 *  - only bytes written to disk are recovered;
 *  - an incomplete trailing ADTS frame is truncated, never "repaired" with
 *    invented samples;
 *  - sessions still marked RECORDING when the app starts are marked
 *    INTERRUPTED, because no service survived the process death;
 *  - the playable M4A is re-derived when possible; ADTS stays the archive.
 */
class RecordingRecovery(
    private val database: LectureCompanionDatabase,
    private val files: RecordingFiles,
    private val remuxer: AdtsToM4aRemuxer,
) {
    private val lectureDao = database.lectureDao()
    private val segmentDao = database.recordingSegmentDao()

    suspend fun recover(): RecoverySummary = withContext(Dispatchers.IO) {
        var recoveredParts = 0
        var truncatedParts = 0
        var corruptParts = 0
        var orphanParts = 0
        var interruptedLectures = 0
        var remuxed = 0
        val touchedLectures = linkedSetOf<String>()

        val partsByLecture = files.pendingParts().groupBy { it.parentFile?.name.orEmpty() }
        for ((lectureId, parts) in partsByLecture) {
            val lecture = lectureDao.findById(lectureId)
            if (lecture == null) {
                orphanParts += parts.size
                Log.w(TAG, "event=recovery_orphan_parts count=${parts.size}")
                continue
            }
            touchedLectures += lectureId
            var nextStart = segmentDao.findByLecture(lectureId)
                .maxOfOrNull { it.endMs } ?: 0L

            for (part in parts.sortedBy { SegmentNaming.indexOf(it.name) ?: Int.MAX_VALUE }) {
                val index = SegmentNaming.indexOf(part.name)
                if (index == null) continue
                val scan = try {
                    AdtsFileScanner.scanAndTruncate(part)
                } catch (error: Exception) {
                    Log.w(TAG, "event=recovery_scan_failed error=${error.javaClass.simpleName}")
                    corruptParts++
                    continue
                }
                if (scan.frameCount == 0) {
                    part.delete()
                    corruptParts++
                    continue
                }
                if (scan.truncated) truncatedParts++

                val finalFile = files.segmentFile(lectureId, index)
                finalFile.delete()
                if (!part.renameTo(finalFile)) {
                    Log.w(TAG, "event=recovery_rename_failed")
                    corruptParts++
                    continue
                }
                val sha = files.sha256(finalFile)
                val segment = FinalizedSegment(
                    index = index,
                    fileName = SegmentNaming.fileName(index),
                    startMs = nextStart,
                    endMs = nextStart + Adts.durationMsForFrames(scan.frameCount, scan.sampleRate),
                    sizeBytes = finalFile.length(),
                    sha256 = sha,
                )
                segmentDao.upsert(
                    RecordingSegment(
                        id = UuidV7.generate(),
                        lectureId = lectureId,
                        index = index,
                        startMs = segment.startMs,
                        endMs = segment.endMs,
                        sizeBytes = segment.sizeBytes,
                        sha256 = sha,
                        fileName = segment.fileName,
                        state = SegmentState.RECOVERED,
                        createdAt = System.currentTimeMillis(),
                    ).toEntity(),
                )
                nextStart = segment.endMs
                recoveredParts++
            }
        }

        // Any recording row still in RECORDING at cold start has no service.
        val interrupted = lectureDao.findByState(LectureState.RECORDING.name)
        for (row in interrupted) {
            touchedLectures += row.id
            interruptedLectures++
        }

        // Reconcile completed .aac files whose metadata insert did not survive
        // the crash (the file rename and the Room write are not one transaction).
        files.rootDir.listFiles().orEmpty().filter { it.isDirectory }.forEach lectureDir@{ dir ->
            val lectureId = dir.name
            if (lectureDao.findById(lectureId) == null) return@lectureDir
            val known = segmentDao.findByLecture(lectureId).map { it.fileName }.toSet()
            var nextStart = segmentDao.findByLecture(lectureId).maxOfOrNull { it.endMs } ?: 0L
            files.completedSegments(lectureId)
                .filter { it.name !in known }
                .forEach segmentLoop@{ completed ->
                    val index = SegmentNaming.indexOf(completed.name) ?: return@segmentLoop
                    val scan = try {
                        AdtsFileScanner.scanAndTruncate(completed)
                    } catch (error: Exception) {
                        corruptParts++
                        return@segmentLoop
                    }
                    if (scan.frameCount == 0) return@segmentLoop
                    val segment = RecordingSegment(
                        id = UuidV7.generate(),
                        lectureId = lectureId,
                        index = index,
                        startMs = nextStart,
                        endMs = nextStart + Adts.durationMsForFrames(scan.frameCount, scan.sampleRate),
                        sizeBytes = completed.length(),
                        sha256 = files.sha256(completed),
                        fileName = completed.name,
                        state = SegmentState.RECOVERED,
                        createdAt = System.currentTimeMillis(),
                    )
                    segmentDao.upsert(segment.toEntity())
                    nextStart = segment.endMs
                    touchedLectures += lectureId
                    recoveredParts++
                }
        }

        for (lectureId in touchedLectures) {
            val row = lectureDao.findById(lectureId) ?: continue
            val segments = segmentDao.findByLecture(lectureId)
            val duration = segments.sumOf { (it.endMs - it.startMs).coerceAtLeast(0) }
            val segmentFiles = segments
                .filter { it.sizeBytes > 0 }
                .sortedBy { it.index }
                .map { files.audioFile(lectureId, it.fileName) }
                .filter { it.isFile }
            val playbackFile = files.playbackFile(lectureId)
            val remux = if (segmentFiles.isNotEmpty()) {
                remuxer.remux(segmentFiles, playbackFile)
            } else {
                AdtsToM4aRemuxer.Result(false, 0, 0, "No segments")
            }
            if (remux.success) remuxed++
            val wasRecording = row.state == LectureState.RECORDING.name
            lectureDao.applyRecordingResult(
                id = lectureId,
                state = if (wasRecording) LectureState.INTERRUPTED.name else row.state,
                durationMs = duration,
                interrupted = wasRecording || row.interrupted,
                playbackPath = if (remux.success) playbackFile.absolutePath else row.playbackPath,
                now = System.currentTimeMillis(),
            )
        }

        RecoverySummary(
            recoveredParts = recoveredParts,
            truncatedParts = truncatedParts,
            corruptParts = corruptParts,
            orphanParts = orphanParts,
            interruptedLectures = interruptedLectures,
            remuxedLectures = remuxed,
        )
    }

    companion object {
        private const val TAG = "LectureCompanion"
    }
}

data class RecoverySummary(
    val recoveredParts: Int = 0,
    val truncatedParts: Int = 0,
    val corruptParts: Int = 0,
    val orphanParts: Int = 0,
    val interruptedLectures: Int = 0,
    val remuxedLectures: Int = 0,
) {
    val foundAnything: Boolean
        get() = recoveredParts > 0 || corruptParts > 0 || orphanParts > 0 || interruptedLectures > 0
}
