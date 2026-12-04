package com.lecturecompanion.core.data.sync

import android.content.Context
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class DeviceTokenStoreTest {

    private lateinit var context: Context
    private lateinit var preferences: android.content.SharedPreferences
    private lateinit var store: DeviceTokenStore

    @Before
    fun setUp() {
        context = ApplicationProvider.getApplicationContext()
        preferences = context.getSharedPreferences("lecturecompanion_secure", Context.MODE_PRIVATE)
        preferences.edit().clear().commit()
        store = DeviceTokenStore(context)
    }

    @After
    fun tearDown() {
        preferences.edit().clear().commit()
    }

    @Test
    fun credentialsAreEncryptedAndSurviveStoreRecreation() {
        val token = "device-token-with-sensitive-value"
        val pairingSecret = "temporary-pairing-secret"

        store.saveToken(token)
        store.savePairingSecret(pairingSecret)

        val storedToken = preferences.getString("device_token", null)
        val storedPairingSecret = preferences.getString("pairing_secret", null)
        assertTrue(storedToken != null && storedToken != token)
        assertTrue(storedPairingSecret != null && storedPairingSecret != pairingSecret)

        val reopened = DeviceTokenStore(context)
        assertEquals(token, reopened.token())
        assertEquals(pairingSecret, reopened.pairingSecret())
    }

    @Test
    fun clearingOneCredentialPreservesTheOther() {
        store.saveToken("token-before-rotation")
        store.savePairingSecret("pending-pairing-secret")

        store.saveToken("rotated-device-token")
        store.clearToken()

        assertNull(store.token())
        assertEquals("pending-pairing-secret", store.pairingSecret())

        store.clearPairingSecret()
        assertNull(store.pairingSecret())
        assertNull(DeviceTokenStore(context).token())
    }

    @Test
    fun unreadableStoredCiphertextReturnsNoCredential() {
        store.savePairingSecret("still-readable-secret")
        preferences.edit().putString("device_token", "not-valid-base64").commit()

        assertNull(store.token())
        assertEquals("still-readable-secret", store.pairingSecret())
    }
}
