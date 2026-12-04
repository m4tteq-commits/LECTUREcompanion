package com.lecturecompanion

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import com.lecturecompanion.core.data.settings.SettingsRepository
import com.lecturecompanion.core.domain.AiProfile
import com.lecturecompanion.core.domain.AppLanguage
import com.lecturecompanion.core.domain.AppSettings
import com.lecturecompanion.core.domain.ServerAddress
import com.lecturecompanion.core.domain.ServerAddressResult
import com.lecturecompanion.core.domain.StoragePolicy
import com.lecturecompanion.logging.AppLog

class AppViewModel(private val settingsRepository: SettingsRepository) : ViewModel() {

    var settings by mutableStateOf(settingsRepository.load())
        private set

    var serverValidation by mutableStateOf<ServerAddressResult?>(null)
        private set

    var savedMessageVisible by mutableStateOf(false)
        private set

    fun updateServerUrl(value: String) {
        settings = settings.copy(serverUrl = value)
        serverValidation = null
        savedMessageVisible = false
    }

    fun updateServerPort(value: String) {
        val port = value.filter { it.isDigit() }.take(5).toIntOrNull() ?: settings.serverPort
        settings = settings.copy(serverPort = port)
        serverValidation = null
        savedMessageVisible = false
    }

    fun updateLanguage(language: AppLanguage) {
        settings = settings.copy(language = language)
        savedMessageVisible = false
    }

    fun updateStoragePath(value: String) {
        settings = settings.copy(storagePath = value)
        savedMessageVisible = false
    }

    fun updateAiProfile(profile: AiProfile) {
        settings = settings.copy(aiProfile = profile)
        savedMessageVisible = false
    }

    fun updateOfflineOnly(value: Boolean) {
        settings = settings.copy(offlineOnly = value)
        savedMessageVisible = false
    }

    fun updateWifiOnly(value: Boolean) {
        settings = settings.copy(syncOnWifiOnly = value)
        savedMessageVisible = false
    }

    fun updateAutomaticSync(value: Boolean) {
        settings = settings.copy(automaticSync = value)
        savedMessageVisible = false
    }

    fun updateTlsPin(value: String) {
        settings = settings.copy(tlsPinSha256 = value.trim().lowercase())
        savedMessageVisible = false
    }

    fun updateSegmentMinutes(value: Int) {
        settings = settings.copy(segmentMinutes = StoragePolicy.clampSegmentMinutes(value))
        savedMessageVisible = false
    }

    fun save() {
        val rawUrl = settings.serverUrl.trim()
        if (rawUrl.isNotEmpty()) {
            when (val parsed = ServerAddress.parse(rawUrl)) {
                is ServerAddressResult.Invalid -> {
                    serverValidation = parsed
                    savedMessageVisible = false
                    return
                }
                is ServerAddressResult.Valid -> {
                    serverValidation = parsed
                    settings = settings.copy(serverUrl = parsed.baseUrl, serverPort = parsed.port)
                }
            }
        } else {
            serverValidation = null
        }

        settingsRepository.save(settings)
        savedMessageVisible = true
        AppLog.event("settings_saved")
    }

    companion object {
        fun factory(settingsRepository: SettingsRepository): ViewModelProvider.Factory = viewModelFactory {
            initializer { AppViewModel(settingsRepository) }
        }
    }
}
