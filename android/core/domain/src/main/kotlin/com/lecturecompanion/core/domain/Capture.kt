package com.lecturecompanion.core.domain

/**
 * Lifecycle of the local recorder. Kept deliberately small and free of Android
 * types so the transitions can be unit-tested on the JVM. The Android service
 * owns the hardware; this class only owns the state.
 */
enum class RecorderState {
    IDLE,
    PREPARING,
    RECORDING,
    PAUSED,
    FINALIZING,
    READY,
    ERROR,
}

/** User-facing failure categories; the UI maps these to Romanian messages. */
enum class RecordingError {
    PERMISSION_DENIED,
    MICROPHONE_BUSY,
    OUT_OF_SPACE,
    AUDIO_FOCUS_LOST,
    RECORDING_SILENCED,
    CODEC_ERROR,
    IO_ERROR,
    SERVICE_START_FAILED,
}

/** Why recording was paused automatically. */
enum class PauseReason {
    USER,
    AUDIO_FOCUS_LOST,
    RECORDING_SILENCED,
}

data class RecorderSnapshot(
    val state: RecorderState = RecorderState.IDLE,
    val elapsedMs: Long = 0,
    val error: RecordingError? = null,
    val pauseReason: PauseReason? = null,
)

/**
 * Deterministic state machine. Time is injected by the caller so pause/resume
 * behaviour can be verified without sleeping in tests.
 */
class RecorderStateMachine(initial: RecorderSnapshot = RecorderSnapshot()) {

    var snapshot: RecorderSnapshot = initial
        private set

    private var accumulatedMs: Long = initial.elapsedMs.coerceAtLeast(0)
    private var resumedAtMs: Long = 0

    fun elapsedMs(nowMs: Long): Long = when (snapshot.state) {
        RecorderState.RECORDING ->
            accumulatedMs + (nowMs - resumedAtMs).coerceAtLeast(0)
        else -> accumulatedMs
    }

    fun start(nowMs: Long) {
        accumulatedMs = 0
        resumedAtMs = nowMs
        snapshot = RecorderSnapshot(state = RecorderState.PREPARING)
    }

    fun prepared(nowMs: Long) {
        if (snapshot.state != RecorderState.PREPARING) return
        accumulatedMs = 0
        resumedAtMs = nowMs
        snapshot = RecorderSnapshot(state = RecorderState.RECORDING)
    }

    fun pause(nowMs: Long, reason: PauseReason = PauseReason.USER) {
        if (snapshot.state != RecorderState.RECORDING) return
        accumulatedMs = elapsedMs(nowMs)
        snapshot = RecorderSnapshot(
            state = RecorderState.PAUSED,
            elapsedMs = accumulatedMs,
            pauseReason = reason,
        )
    }

    fun resume(nowMs: Long) {
        if (snapshot.state != RecorderState.PAUSED) return
        resumedAtMs = nowMs
        snapshot = RecorderSnapshot(state = RecorderState.RECORDING, elapsedMs = accumulatedMs)
    }

    fun stop(nowMs: Long) {
        when (snapshot.state) {
            RecorderState.RECORDING -> accumulatedMs = elapsedMs(nowMs)
            RecorderState.PAUSED, RecorderState.PREPARING -> Unit
            else -> return
        }
        snapshot = RecorderSnapshot(state = RecorderState.FINALIZING, elapsedMs = accumulatedMs)
    }

    fun finalized(nowMs: Long) {
        if (snapshot.state != RecorderState.FINALIZING) return
        accumulatedMs = elapsedMs(nowMs)
        snapshot = RecorderSnapshot(state = RecorderState.READY, elapsedMs = accumulatedMs)
    }

    fun fail(error: RecordingError, nowMs: Long) {
        accumulatedMs = elapsedMs(nowMs)
        snapshot = RecorderSnapshot(
            state = RecorderState.ERROR,
            elapsedMs = accumulatedMs,
            error = error,
        )
    }

    fun reset() {
        accumulatedMs = 0
        resumedAtMs = 0
        snapshot = RecorderSnapshot()
    }
}

/**
 * Disk-space rules. The original audio is never deleted to make room, so the
 * recorder simply refuses to start or stops cleanly when space runs out.
 */
object StoragePolicy {
    const val DEFAULT_SEGMENT_MINUTES = 10
    const val MIN_SEGMENT_MINUTES = 5
    const val MAX_SEGMENT_MINUTES = 30
    const val CRITICAL_FREE_BYTES = 200L * 1024L * 1024L
    const val DEFAULT_BITRATE_BPS = 96_000

    fun clampSegmentMinutes(minutes: Int): Int =
        minutes.coerceIn(MIN_SEGMENT_MINUTES, MAX_SEGMENT_MINUTES)

    fun estimatedSegmentBytes(
        segmentMs: Long,
        bitrateBps: Int = DEFAULT_BITRATE_BPS,
    ): Long = (bitrateBps.toLong() / 8L) * (segmentMs / 1000L)

    /** Start requires a reserve of two segments and never less than 200 MB. */
    fun minimumFreeBytes(
        segmentMs: Long,
        bitrateBps: Int = DEFAULT_BITRATE_BPS,
    ): Long = maxOf(CRITICAL_FREE_BYTES, 2L * estimatedSegmentBytes(segmentMs, bitrateBps))

    fun canStart(
        freeBytes: Long,
        segmentMs: Long,
        bitrateBps: Int = DEFAULT_BITRATE_BPS,
    ): Boolean = freeBytes >= minimumFreeBytes(segmentMs, bitrateBps)

    fun shouldStop(
        freeBytes: Long,
        segmentMs: Long,
        bitrateBps: Int = DEFAULT_BITRATE_BPS,
    ): Boolean = freeBytes < minimumFreeBytes(segmentMs, bitrateBps)
}

/** Pure formatting used by the timer and post-lecture screen. */
object DurationFormat {
    fun elapsed(ms: Long): String {
        val totalSeconds = (ms.coerceAtLeast(0) / 1000L)
        val hours = totalSeconds / 3600L
        val minutes = (totalSeconds % 3600L) / 60L
        val seconds = totalSeconds % 60L
        return if (hours > 0) {
            "%d:%02d:%02d".format(hours, minutes, seconds)
        } else {
            "%02d:%02d".format(minutes, seconds)
        }
    }

    fun human(ms: Long): String {
        val totalMinutes = ms.coerceAtLeast(0) / 60_000L
        return when {
            totalMinutes < 1L -> "${ms.coerceAtLeast(0) / 1000L} s"
            totalMinutes < 60L -> "$totalMinutes min"
            else -> "${totalMinutes / 60L} h ${totalMinutes % 60L} min"
        }
    }
}

/** Metadata for one segment after it has been flushed and checked. */
data class FinalizedSegment(
    val index: Int,
    val fileName: String,
    val startMs: Long,
    val endMs: Long,
    val sizeBytes: Long,
    val sha256: String,
) {
    val durationMs: Long get() = (endMs - startMs).coerceAtLeast(0)
}

/** Segment file naming is part of the recovery contract. */
object SegmentNaming {
    private val pattern = Regex("^seg-(\\d{4})\\.aac(\\.part)?$")

    fun fileName(index: Int): String = "seg-%04d.aac".format(index)

    fun partName(index: Int): String = "${fileName(index)}.part"

    fun indexOf(fileName: String): Int? =
        pattern.matchEntire(fileName)?.groupValues?.get(1)?.toIntOrNull()
}
