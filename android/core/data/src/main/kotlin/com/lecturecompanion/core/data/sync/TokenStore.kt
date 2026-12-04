package com.lecturecompanion.core.data.sync

/** Secure credential storage used by the sync engine (Keystore on Android). */
interface TokenStore {
    fun token(): String?
    fun saveToken(token: String)
    fun clearToken()
    fun pairingSecret(): String?
    fun savePairingSecret(secret: String)
    fun clearPairingSecret()
}
