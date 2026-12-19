package com.lecturecompanion.viewmodel

import android.media.MediaPlayer
import android.net.Uri
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import com.lecturecompanion.capture.CaptureStore
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.core.domain.Bookmark
import com.lecturecompanion.core.domain.Course
import com.lecturecompanion.core.domain.Lecture
import com.lecturecompanion.core.domain.Note
import com.lecturecompanion.core.domain.NoteKind
import com.lecturecompanion.core.domain.RecordingSegment
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

class LectureDetailViewModel(
    private val container: AppContainer,
    val lectureId: String,
) : ViewModel() {

    val lecture: StateFlow<Lecture?> = container.lectureRepository.observeById(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), null)

    val notes: StateFlow<List<Note>> = container.noteRepository.observeByLecture(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val bookmarks: StateFlow<List<Bookmark>> = container.bookmarkRepository.observeByLecture(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val segments: StateFlow<List<RecordingSegment>> = container.recordingRepository.observeSegments(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val studyMaterials = container.observeStudyMaterials(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())
    val studioSync get() = container.syncEngine

    val courses: StateFlow<List<Course>> = container.courseRepository.observeAll()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val capture = CaptureStore.state

    var finalNoteDraft by mutableStateOf("")
        private set
    var message by mutableStateOf<DetailMessage?>(null)
        private set
    var isPlaying by mutableStateOf(false)
        private set
    var positionMs by mutableStateOf(0L)
        private set
    var durationMs by mutableStateOf(0L)
        private set

    private var player: MediaPlayer? = null
    private var pollJob: Job? = null

    fun updateFinalNote(value: String) {
        finalNoteDraft = value.take(4_000)
    }

    fun saveFinalNote() {
        val body = finalNoteDraft.trim()
        if (body.isEmpty()) return
        viewModelScope.launch {
            container.noteRepository.add(
                lectureId = lectureId,
                body = body,
                timestampMs = null,
                kind = NoteKind.FINAL,
            )
            finalNoteDraft = ""
            message = DetailMessage.FINAL_NOTE_SAVED
        }
    }

    fun rename(title: String) {
        if (title.isBlank()) return
        viewModelScope.launch {
            container.lectureRepository.rename(lectureId, title)
            message = DetailMessage.RENAMED
        }
    }

    fun moveToCourse(courseId: String?) {
        viewModelScope.launch {
            container.lectureRepository.moveToCourse(lectureId, courseId)
        }
    }

    fun attachPhoto(uri: Uri) {
        viewModelScope.launch {
            val result = runCatching { container.lectureRepository.attachPhoto(lectureId, uri) }.getOrNull()
            message = if (result != null) DetailMessage.PHOTO_SAVED else DetailMessage.PHOTO_ERROR
        }
    }

    fun deleteNote(id: String) {
        viewModelScope.launch { container.noteRepository.delete(id) }
    }

    fun deleteBookmark(id: String) {
        viewModelScope.launch { container.bookmarkRepository.delete(id) }
    }

    fun delete(onDeleted: () -> Unit) {
        val capture = CaptureStore.state.value
        if (capture.active && capture.lectureId == lectureId) {
            message = DetailMessage.CAPTURE_ACTIVE
            return
        }
        stopPlayback()
        viewModelScope.launch {
            container.lectureRepository.delete(lectureId)
            message = DetailMessage.DELETED
            onDeleted()
        }
    }

    fun togglePlayback() {
        if (isPlaying) {
            stopPlayback()
            return
        }
        val path = lecture.value?.playbackPath ?: run {
            message = DetailMessage.PLAYBACK_ERROR
            return
        }
        runCatching {
            val mediaPlayer = MediaPlayer()
            mediaPlayer.setDataSource(path)
            mediaPlayer.setOnPreparedListener { prepared ->
                prepared.start()
                isPlaying = true
                durationMs = prepared.duration.toLong().coerceAtLeast(0)
                startPolling()
            }
            mediaPlayer.setOnCompletionListener { stopPlayback() }
            mediaPlayer.setOnErrorListener { _, _, _ ->
                stopPlayback()
                message = DetailMessage.PLAYBACK_ERROR
                true
            }
            player = mediaPlayer
            mediaPlayer.prepareAsync()
        }.onFailure {
            stopPlayback()
            message = DetailMessage.PLAYBACK_ERROR
        }
    }

    private fun startPolling() {
        pollJob?.cancel()
        pollJob = viewModelScope.launch {
            while (isActive && isPlaying) {
                positionMs = player?.currentPosition?.toLong() ?: 0L
                delay(500)
            }
        }
    }

    private fun stopPlayback() {
        pollJob?.cancel()
        pollJob = null
        runCatching { player?.stop() }
        runCatching { player?.release() }
        player = null
        isPlaying = false
        positionMs = 0
    }

    fun clearMessage() {
        message = null
    }

    override fun onCleared() {
        stopPlayback()
    }

    companion object {
        fun factory(container: AppContainer, lectureId: String): ViewModelProvider.Factory =
            viewModelFactory {
                initializer { LectureDetailViewModel(container, lectureId) }
            }
    }
}

enum class DetailMessage {
    FINAL_NOTE_SAVED,
    PHOTO_SAVED,
    PHOTO_ERROR,
    RENAMED,
    DELETED,
    PLAYBACK_ERROR,
    CAPTURE_ACTIVE,
}
