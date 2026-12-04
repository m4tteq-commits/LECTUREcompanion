package com.lecturecompanion.viewmodel

import android.content.Context
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import com.lecturecompanion.capture.CaptureStore
import com.lecturecompanion.capture.RecordingService
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.core.domain.Bookmark
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.Lecture
import com.lecturecompanion.core.domain.Note
import com.lecturecompanion.core.domain.NoteKind
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class RecordingViewModel(
    private val container: AppContainer,
    val lectureId: String,
) : ViewModel() {

    val capture = CaptureStore.state

    val lecture: StateFlow<Lecture?> = container.lectureRepository.observeById(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), null)

    val notes: StateFlow<List<Note>> = container.noteRepository.observeByLecture(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val bookmarks: StateFlow<List<Bookmark>> = container.bookmarkRepository.observeByLecture(lectureId)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    var noteDraft by mutableStateOf("")
        private set
    var feedback by mutableStateOf<RecordingFeedback?>(null)
        private set

    fun updateNoteDraft(value: String) {
        noteDraft = value.take(2_000)
    }

    fun addQuickNote() {
        val body = noteDraft.trim()
        if (body.isEmpty()) {
            feedback = RecordingFeedback.NoteEmpty
            return
        }
        val timestamp = capture.value.elapsedMs
        noteDraft = ""
        viewModelScope.launch {
            container.noteRepository.add(
                lectureId = lectureId,
                body = body,
                timestampMs = timestamp,
                kind = NoteKind.QUICK,
            )
            feedback = RecordingFeedback.NoteAdded(timestamp)
        }
    }

    fun addBookmark(type: BookmarkType) {
        val timestamp = capture.value.elapsedMs
        viewModelScope.launch {
            container.bookmarkRepository.add(
                lectureId = lectureId,
                type = type,
                timestampMs = timestamp,
            )
            feedback = RecordingFeedback.BookmarkAdded(type, timestamp)
        }
    }

    fun pause(context: Context) = RecordingService.pause(context)

    fun resume(context: Context) = RecordingService.resume(context)

    fun stop(context: Context) = RecordingService.stop(context)

    fun clearFeedback() {
        feedback = null
    }

    companion object {
        fun factory(container: AppContainer, lectureId: String): ViewModelProvider.Factory =
            viewModelFactory {
                initializer { RecordingViewModel(container, lectureId) }
            }
    }
}

sealed interface RecordingFeedback {
    data class NoteAdded(val timestampMs: Long) : RecordingFeedback
    data class BookmarkAdded(val type: BookmarkType, val timestampMs: Long) : RecordingFeedback
    data object NoteEmpty : RecordingFeedback
}
