package com.lecturecompanion.core.data.settings

import com.lecturecompanion.core.domain.AiProfile
import com.lecturecompanion.core.domain.AppLanguage
import com.lecturecompanion.core.domain.AppSettings
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SettingsCodecTest {

    @Test
    fun `defaults are offline-first and free of server values`() {
        val defaults = SettingsCodec.decode(emptyMap())
        assertEquals("", defaults.serverUrl)
        assertEquals(18443, defaults.serverPort)
        assertTrue(defaults.offlineOnly)
        assertTrue(defaults.syncOnWifiOnly)
        assertEquals(AppLanguage.ROMANIAN, defaults.language)
        assertEquals(AiProfile.BALANCED, defaults.aiProfile)
    }

    @Test
    fun `roundtrip preserves every field`() {
        val original = AppSettings(
            serverUrl = "https://192.168.1.134:18443",
            serverPort = 18443,
            language = AppLanguage.ENGLISH,
            storagePath = "D:/LectureCompanion",
            aiProfile = AiProfile.QUALITY,
            offlineOnly = false,
            syncOnWifiOnly = false,
            documentServerReadableContent = true,
            segmentMinutes = 15,
        )
        val decoded = SettingsCodec.decode(SettingsCodec.encode(original))
        assertEquals(original, decoded)
    }

    @Test
    fun `invalid stored values fall back to defaults`() {
        val decoded = SettingsCodec.decode(
            mapOf(
                SettingsCodec.KEY_SERVER_PORT to "99999",
                SettingsCodec.KEY_LANGUAGE to "KLINGON",
                SettingsCodec.KEY_AI_PROFILE to "TURBO",
                SettingsCodec.KEY_OFFLINE_ONLY to "maybe",
            ),
        )
        assertEquals(18443, decoded.serverPort)
        assertEquals(AppLanguage.ROMANIAN, decoded.language)
        assertEquals(AiProfile.BALANCED, decoded.aiProfile)
        assertTrue(decoded.offlineOnly)
    }

    @Test
    fun `explicit false values are preserved`() {
        val decoded = SettingsCodec.decode(
            mapOf(
                SettingsCodec.KEY_OFFLINE_ONLY to "false",
                SettingsCodec.KEY_WIFI_ONLY to "false",
            ),
        )
        assertFalse(decoded.offlineOnly)
        assertFalse(decoded.syncOnWifiOnly)
    }

    @Test
    fun `segment length is clamped to the supported range`() {
        assertEquals(
            5,
            SettingsCodec.decode(mapOf(SettingsCodec.KEY_SEGMENT_MINUTES to "1")).segmentMinutes,
        )
        assertEquals(
            30,
            SettingsCodec.decode(mapOf(SettingsCodec.KEY_SEGMENT_MINUTES to "120")).segmentMinutes,
        )
        assertEquals(
            10,
            SettingsCodec.decode(mapOf(SettingsCodec.KEY_SEGMENT_MINUTES to "not-a-number")).segmentMinutes,
        )
    }
}
