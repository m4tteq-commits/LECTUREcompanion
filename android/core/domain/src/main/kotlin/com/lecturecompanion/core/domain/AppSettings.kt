package com.lecturecompanion.core.domain

/** AI quality profile approved in Phase 0. */
enum class AiProfile {
    EFFICIENT,
    BALANCED,
    QUALITY,
}

/** UI language; the app ships Romanian first and keeps the switch for later. */
enum class AppLanguage(val tag: String) {
    ROMANIAN("ro"),
    ENGLISH("en"),
}

/**
 * Editable application configuration. Defaults must stay empty/neutral:
 * no server address, no credentials, no machine-specific paths.
 */
data class AppSettings(
    val serverUrl: String = "",
    val serverPort: Int = 18443,
    val language: AppLanguage = AppLanguage.ROMANIAN,
    val storagePath: String = "",
    val aiProfile: AiProfile = AiProfile.BALANCED,
    val offlineOnly: Boolean = true,
    val syncOnWifiOnly: Boolean = true,
    val automaticSync: Boolean = true,
    /** Optional CA SPKI SHA-256 (hex) used for certificate pinning. */
    val tlsPinSha256: String = "",
    val documentServerReadableContent: Boolean = true,
    val segmentMinutes: Int = StoragePolicy.DEFAULT_SEGMENT_MINUTES,
)

/** Result of validating a user-entered server address. */
sealed interface ServerAddressResult {
    data class Valid(val baseUrl: String, val host: String, val port: Int, val secure: Boolean) : ServerAddressResult
    data class Invalid(val reason: String) : ServerAddressResult
}

object ServerAddress {
    private val hostPattern = Regex("^[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?$")

    /**
     * Accepts `host`, `host:port`, `https://host[:port][/path]` and
     * `http://host[:port][/path]`. Plain HTTP is accepted only as an explicit
     * development choice and is reported through [ServerAddressResult.Valid.secure].
     */
    fun parse(raw: String): ServerAddressResult {
        val input = raw.trim()
        if (input.isEmpty()) return ServerAddressResult.Invalid("Adresa serverului este goală.")

        val withScheme = if (input.startsWith("http://") || input.startsWith("https://")) {
            input
        } else {
            "https://$input"
        }

        val secure = withScheme.startsWith("https://")
        val withoutScheme = withScheme.substringAfter("://")
        val authority = withoutScheme.substringBefore('/')
        if (authority.isEmpty()) return ServerAddressResult.Invalid("Lipsește numele serverului.")

        val host = authority.substringBeforeLast(':', authority)
        val portText = if (authority.contains(':')) authority.substringAfterLast(':') else ""
        val port = when {
            portText.isEmpty() -> if (secure) 443 else 80
            else -> portText.toIntOrNull()
                ?: return ServerAddressResult.Invalid("Portul nu este un număr valid.")
        }

        if (port !in 1..65535) return ServerAddressResult.Invalid("Portul trebuie să fie între 1 și 65535.")
        if (!hostPattern.matches(host)) return ServerAddressResult.Invalid("Numele serverului nu este valid.")
        if (host == "0.0.0.0") return ServerAddressResult.Invalid("Adresa 0.0.0.0 nu este o adresă de server.")

        val scheme = if (secure) "https" else "http"
        val defaultPort = if (secure) 443 else 80
        val portPart = if (port == defaultPort) "" else ":$port"
        return ServerAddressResult.Valid(
            baseUrl = "$scheme://$host$portPart",
            host = host,
            port = port,
            secure = secure,
        )
    }
}
