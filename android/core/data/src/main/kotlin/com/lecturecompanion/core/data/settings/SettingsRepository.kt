package com.lecturecompanion.core.data.settings

import android.content.Context
import com.lecturecompanion.core.domain.AiProfile
import com.lecturecompanion.core.domain.AppLanguage
import com.lecturecompanion.core.domain.AppSettings
import com.lecturecompanion.core.domain.StoragePolicy

/**
 * Pure mapping between [AppSettings] and a string map.
 *
 * Kept free of Android types so it can be unit-tested on the JVM. This store is
 * for preferences only: device tokens and private keys belong in the Android
 * Keystore, never here.
 */
object SettingsCodec {
    const val KEY_SERVER_URL = "server_url"
    const val KEY_SERVER_PORT = "server_port"
    const val KEY_LANGUAGE = "language"
    const val KEY_STORAGE_PATH = "storage_path"
    const val KEY_AI_PROFILE = "ai_profile"
    const val KEY_OFFLINE_ONLY = "offline_only"
    const val KEY_WIFI_ONLY = "sync_on_wifi_only"
    const val KEY_AUTOMATIC_SYNC = "automatic_sync"
    const val KEY_TLS_PIN = "tls_ca_spki_sha256"
    const val KEY_DISCLOSURE_ACCEPTED = "server_readable_disclosure_accepted"
    const val KEY_SEGMENT_MINUTES = "recording_segment_minutes"

    fun encode(settings: AppSettings): Map<String, String> = mapOf(
        KEY_SERVER_URL to settings.serverUrl,
        KEY_SERVER_PORT to settings.serverPort.toString(),
        KEY_LANGUAGE to settings.language.name,
        KEY_STORAGE_PATH to settings.storagePath,
        KEY_AI_PROFILE to settings.aiProfile.name,
        KEY_OFFLINE_ONLY to settings.offlineOnly.toString(),
        KEY_WIFI_ONLY to settings.syncOnWifiOnly.toString(),
        KEY_AUTOMATIC_SYNC to settings.automaticSync.toString(),
        KEY_TLS_PIN to settings.tlsPinSha256,
        KEY_DISCLOSURE_ACCEPTED to settings.documentServerReadableContent.toString(),
        KEY_SEGMENT_MINUTES to settings.segmentMinutes.toString(),
    )

    fun decode(values: Map<String, String?>): AppSettings {
        val defaults = AppSettings()
        return AppSettings(
            serverUrl = values[KEY_SERVER_URL] ?: defaults.serverUrl,
            serverPort = values[KEY_SERVER_PORT]?.toIntOrNull()?.takeIf { it in 1..65535 }
                ?: defaults.serverPort,
            language = values[KEY_LANGUAGE]?.let { name ->
                AppLanguage.entries.firstOrNull { it.name == name }
            } ?: defaults.language,
            storagePath = values[KEY_STORAGE_PATH] ?: defaults.storagePath,
            aiProfile = values[KEY_AI_PROFILE]?.let { name ->
                AiProfile.entries.firstOrNull { it.name == name }
            } ?: defaults.aiProfile,
            offlineOnly = values[KEY_OFFLINE_ONLY]?.toBooleanStrictOrNull() ?: defaults.offlineOnly,
            syncOnWifiOnly = values[KEY_WIFI_ONLY]?.toBooleanStrictOrNull() ?: defaults.syncOnWifiOnly,
            automaticSync = values[KEY_AUTOMATIC_SYNC]?.toBooleanStrictOrNull() ?: defaults.automaticSync,
            tlsPinSha256 = values[KEY_TLS_PIN]?.trim()?.lowercase() ?: defaults.tlsPinSha256,
            documentServerReadableContent = values[KEY_DISCLOSURE_ACCEPTED]?.toBooleanStrictOrNull()
                ?: defaults.documentServerReadableContent,
            segmentMinutes = values[KEY_SEGMENT_MINUTES]?.toIntOrNull()?.let(StoragePolicy::clampSegmentMinutes)
                ?: defaults.segmentMinutes,
        )
    }
}

interface SettingsRepository {
    fun load(): AppSettings
    fun save(settings: AppSettings)
}

class PrefsSettingsRepository(context: Context) : SettingsRepository {
    private val prefs = context.applicationContext
        .getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    override fun load(): AppSettings {
        val keys = listOf(
            SettingsCodec.KEY_SERVER_URL,
            SettingsCodec.KEY_SERVER_PORT,
            SettingsCodec.KEY_LANGUAGE,
            SettingsCodec.KEY_STORAGE_PATH,
            SettingsCodec.KEY_AI_PROFILE,
            SettingsCodec.KEY_OFFLINE_ONLY,
            SettingsCodec.KEY_WIFI_ONLY,
            SettingsCodec.KEY_AUTOMATIC_SYNC,
            SettingsCodec.KEY_TLS_PIN,
            SettingsCodec.KEY_DISCLOSURE_ACCEPTED,
            SettingsCodec.KEY_SEGMENT_MINUTES,
        )
        return SettingsCodec.decode(keys.associateWith { prefs.getString(it, null) })
    }

    override fun save(settings: AppSettings) {
        prefs.edit().apply {
            SettingsCodec.encode(settings).forEach { (key, value) -> putString(key, value) }
        }.apply()
    }

    private companion object {
        const val PREFS_NAME = "lecturecompanion_settings"
    }
}
