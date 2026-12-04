package com.lecturecompanion.viewmodel

import android.os.Build
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import com.lecturecompanion.R
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.core.data.db.SyncConflictEntity
import com.lecturecompanion.core.data.sync.PairingReport
import com.lecturecompanion.core.data.sync.SyncEngine
import com.lecturecompanion.core.data.sync.SyncOverview
import com.lecturecompanion.core.data.sync.SyncReport
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

class SyncViewModel(private val container: AppContainer) : ViewModel() {

    private val engine = container.syncEngine

    val overview: StateFlow<SyncOverview> = engine.overview.stateIn(
        scope = viewModelScope,
        started = SharingStarted.WhileSubscribed(5_000),
        initialValue = emptyOverview(),
    )

    val conflicts: StateFlow<List<SyncConflictEntity>> = engine.conflicts.stateIn(
        scope = viewModelScope,
        started = SharingStarted.WhileSubscribed(5_000),
        initialValue = emptyList(),
    )

    var busy by mutableStateOf(false)
        private set

    var message by mutableStateOf<String?>(null)
        private set

    var lastReport by mutableStateOf<SyncReport?>(null)
        private set

    var pairingCode by mutableStateOf("")
        private set

    var deviceName by mutableStateOf(Build.MODEL?.takeIf { it.isNotBlank() } ?: "Android")
        private set

    fun updatePairingCode(value: String) {
        pairingCode = value.uppercase().filter { it.isLetterOrDigit() || it == '-' }.take(9)
        message = null
    }

    fun updateDeviceName(value: String) {
        deviceName = value
        message = null
    }

    fun clearMessage() {
        message = null
    }

    fun startPairing() {
        if (busy) return
        val settings = container.settings.load()
        if (settings.serverUrl.isBlank()) {
            message = container.appContext.getString(R.string.sync_state_not_configured)
            return
        }

        busy = true
        viewModelScope.launch {
            when (val result = engine.pair(settings.serverUrl, pairingCode, deviceName)) {
                is PairingReport.Pending ->
                    message = container.appContext.getString(R.string.sync_pair_waiting)
                is PairingReport.Paired ->
                    message = container.appContext.getString(R.string.sync_pair_approved)
                is PairingReport.Failed ->
                    message = container.appContext.getString(
                        R.string.sync_pair_error,
                        result.message,
                    )
            }
            busy = false
        }
    }

    fun checkPairing() {
        if (busy) return
        busy = true
        viewModelScope.launch {
            when (val result = engine.checkPairing()) {
                is PairingReport.Pending ->
                    message = container.appContext.getString(R.string.sync_pair_waiting)
                is PairingReport.Paired ->
                    message = container.appContext.getString(R.string.sync_pair_approved)
                is PairingReport.Failed ->
                    message = container.appContext.getString(
                        R.string.sync_pair_error,
                        result.message,
                    )
            }
            busy = false
        }
    }

    fun syncNow() {
        if (busy) return
        busy = true
        viewModelScope.launch {
            val report = engine.syncNow(manual = true)
            lastReport = report
            message = report.message
            busy = false
        }
    }

    fun testConnection() {
        if (busy) return
        busy = true
        viewModelScope.launch {
            val result = engine.testConnection()
            message = result.fold(
                onSuccess = { container.appContext.getString(R.string.sync_test_ok) },
                onFailure = {
                    container.appContext.getString(
                        R.string.sync_test_fail,
                        it.message ?: it.javaClass.simpleName,
                    )
                },
            )
            busy = false
        }
    }

    fun resolveConflict(conflict: SyncConflictEntity, keepLocal: Boolean) {
        if (busy) return
        busy = true
        viewModelScope.launch {
            engine.resolveConflict(conflict.entityType, conflict.entityId, keepLocal)
            busy = false
        }
    }

    fun unpair() {
        if (busy) return
        busy = true
        viewModelScope.launch {
            engine.unpair()
            busy = false
        }
    }

    fun rotateToken() {
        if (busy) return
        busy = true
        viewModelScope.launch {
            val result = engine.rotateToken()
            message = result.exceptionOrNull()?.message
            busy = false
        }
    }

    companion object {
        fun factory(container: AppContainer): ViewModelProvider.Factory = viewModelFactory {
            initializer { SyncViewModel(container) }
        }

        private fun emptyOverview() = SyncOverview(
            paired = false,
            deviceId = null,
            deviceName = null,
            scopes = emptyList(),
            pairingPending = false,
            pairingExpiresAt = null,
            pendingOps = 0,
            rejectedOps = 0,
            pendingBlobs = 0,
            pendingDownloads = 0,
            conflicts = 0,
            lastSyncAt = null,
            lastStatus = SyncEngine.STATUS_IDLE,
            lastError = null,
            cursor = 0,
        )
    }
}
