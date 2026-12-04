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
import com.lecturecompanion.core.domain.Lecture
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class TrashViewModel(private val container: AppContainer) : ViewModel() {

    val lectures: StateFlow<List<Lecture>> = container.lectureRepository.observeTrash()
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), emptyList())

    var message by mutableStateOf<String?>(null)
        private set

    fun restore(id: String) {
        viewModelScope.launch {
            container.lectureRepository.restore(id)
            message = "Lecția a fost restaurată."
        }
    }

    fun clearMessage() {
        message = null
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory = viewModelFactory {
            initializer { TrashViewModel(container) }
        }
    }
}
