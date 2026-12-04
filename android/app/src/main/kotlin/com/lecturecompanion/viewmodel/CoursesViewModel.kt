package com.lecturecompanion.viewmodel

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.core.domain.Course
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class CoursesViewModel(private val container: AppContainer) : ViewModel() {

    val courses: StateFlow<List<Course>> = container.courseRepository.observeAll()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    var nameRequired by mutableStateOf(false)
        private set
    var message by mutableStateOf<CourseMessage?>(null)
        private set

    fun create(
        title: String,
        code: String,
        professor: String,
        semester: String,
        onSaved: () -> Unit,
    ) {
        nameRequired = title.isBlank()
        if (nameRequired) return
        viewModelScope.launch {
            runCatching {
                container.courseRepository.create(
                    title = title,
                    code = code,
                    professor = professor,
                    semester = semester,
                )
            }
            onSaved()
        }
    }

    fun update(
        id: String,
        title: String,
        code: String,
        professor: String,
        semester: String,
        onSaved: () -> Unit,
    ) {
        nameRequired = title.isBlank()
        if (nameRequired) return
        viewModelScope.launch {
            runCatching {
                container.courseRepository.update(
                    id = id,
                    title = title,
                    code = code,
                    professor = professor,
                    semester = semester,
                    colorArgb = null,
                )
            }
            onSaved()
        }
    }

    fun delete(id: String) {
        viewModelScope.launch {
            container.courseRepository.delete(id)
            message = CourseMessage.DELETED
        }
    }

    fun clearMessage() {
        message = null
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory = viewModelFactory {
            initializer { CoursesViewModel(container) }
        }
    }
}

enum class CourseMessage {
    DELETED,
}
