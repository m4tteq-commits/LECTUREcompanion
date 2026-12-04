package com.lecturecompanion.viewmodel

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.core.domain.Course
import com.lecturecompanion.core.domain.LectureSummary
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn

class LibraryViewModel(container: AppContainer) : ViewModel() {

    val summaries: StateFlow<List<LectureSummary>> = container.lectureRepository.observeSummaries()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    val courses: StateFlow<List<Course>> = container.courseRepository.observeAll()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    private val queryFlow = MutableStateFlow("")
    private val courseFilterFlow = MutableStateFlow<String?>(null)

    val query: StateFlow<String> = queryFlow.asStateFlow()
    val courseFilterId: StateFlow<String?> = courseFilterFlow.asStateFlow()

    /**
     * Derived in a flow rather than in the composable: reading a StateFlow's
     * `.value` from screen code can run before the first Room emission and leave
     * a stale empty list on screen.
     */
    val filtered: StateFlow<List<LectureSummary>> = combine(
        summaries,
        courses,
        queryFlow,
        courseFilterFlow,
    ) { all, courseList, rawQuery, filterId ->
        val normalized = rawQuery.trim().lowercase()
        val courseNames = courseList.associate { it.id to it.title.lowercase() }
        all.filter { summary ->
            val lecture = summary.lecture
            val matchesCourse = filterId == null || lecture.courseId == filterId
            val matchesQuery = normalized.isEmpty() ||
                lecture.title.lowercase().contains(normalized) ||
                (lecture.courseId?.let { courseNames[it] }?.contains(normalized) == true)
            matchesCourse && matchesQuery
        }
    }.stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    fun updateQuery(value: String) {
        queryFlow.value = value
    }

    fun setCourseFilter(id: String?) {
        courseFilterFlow.value = id
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory = viewModelFactory {
            initializer { LibraryViewModel(container) }
        }
    }
}
