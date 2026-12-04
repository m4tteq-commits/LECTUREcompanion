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
import com.lecturecompanion.core.data.files.StorageSnapshot
import com.lecturecompanion.core.domain.Course
import com.lecturecompanion.core.domain.Lecture
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.RecordingError
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch
import java.time.LocalDateTime
import java.time.format.DateTimeFormatter
import java.util.Locale

class HomeViewModel(private val container: AppContainer) : ViewModel() {

    val courses: StateFlow<List<Course>> = container.courseRepository.observeAll()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val recentLectures: StateFlow<List<Lecture>> = container.lectureRepository.observeRecent(5)
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val capture = CaptureStore.state
    val recovery = container.recoveryState

    private val _storage = MutableStateFlow(container.files.storage())
    val storage: StateFlow<StorageSnapshot> = _storage.asStateFlow()

    var selectedCourseId by mutableStateOf<String?>(null)
        private set
    var title by mutableStateOf("")
        private set
    var starting by mutableStateOf(false)
        private set
    var startError by mutableStateOf<RecordingError?>(null)
        private set
    var notificationsDenied by mutableStateOf(false)
        private set
    var recoveryDismissed by mutableStateOf(false)
        private set

    fun selectCourse(id: String?) {
        selectedCourseId = id
    }

    fun updateTitle(value: String) {
        title = value.take(120)
    }

    fun onNotificationsPermissionResult(denied: Boolean) {
        notificationsDenied = denied
    }

    fun refreshStorage() {
        _storage.value = container.files.storage()
    }

    fun clearError() {
        startError = null
    }

    fun dismissRecovery() {
        recoveryDismissed = true
    }

    fun startRecording(
        context: Context,
        segmentMinutes: Int,
        onStarted: (String) -> Unit,
        onFailure: (RecordingError) -> Unit,
    ) {
        if (starting || CaptureStore.state.value.active) return
        startError = null
        starting = true
        viewModelScope.launch {
            var lectureId: String? = null
            try {
                val lecture = container.lectureRepository.createRecording(
                    courseId = selectedCourseId,
                    title = title.ifBlank { defaultTitle() },
                )
                lectureId = lecture.id
                RecordingService.start(context, lecture.id, segmentMinutes)
                starting = false
                title = ""
                refreshStorage()
                onStarted(lecture.id)
            } catch (error: Exception) {
                starting = false
                lectureId?.let { id ->
                    runCatching {
                        container.lectureRepository.updateState(id, LectureState.INTERRUPTED)
                    }
                }
                startError = RecordingError.SERVICE_START_FAILED
                onFailure(RecordingError.SERVICE_START_FAILED)
            }
        }
    }

    private fun defaultTitle(): String {
        val stamp = LocalDateTime.now().format(DateTimeFormatter.ofPattern("dd.MM.yyyy HH:mm", Locale.forLanguageTag("ro")))
        return "Curs $stamp"
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory = viewModelFactory {
            initializer { HomeViewModel(container) }
        }
    }
}
