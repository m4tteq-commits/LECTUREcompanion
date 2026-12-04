package com.lecturecompanion.capture

import com.lecturecompanion.core.domain.PauseReason
import com.lecturecompanion.core.domain.RecorderState
import com.lecturecompanion.core.domain.RecordingError
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

/**
 * Process-wide capture state. The service writes it and every screen reads it,
 * so navigating away from the recording screen never loses the timer or the
 * finalization result. It is intentionally not persisted: after a process death
 * the Room row + recovery scan are the source of truth.
 */
object CaptureStore {
    private val _state = MutableStateFlow(CaptureState())
    val state: StateFlow<CaptureState> = _state.asStateFlow()

    fun update(transform: (CaptureState) -> CaptureState) {
        _state.update(transform)
    }

    fun reset() {
        _state.value = CaptureState()
    }
}

data class CaptureState(
    val phase: RecorderState = RecorderState.IDLE,
    val lectureId: String? = null,
    val elapsedMs: Long = 0,
    val segmentCount: Int = 0,
    val pauseReason: PauseReason? = null,
    val error: RecordingError? = null,
    val playbackReady: Boolean? = null,
    val playbackError: String? = null,
) {
    val active: Boolean
        get() = phase == RecorderState.PREPARING ||
            phase == RecorderState.RECORDING ||
            phase == RecorderState.PAUSED ||
            phase == RecorderState.FINALIZING
}
