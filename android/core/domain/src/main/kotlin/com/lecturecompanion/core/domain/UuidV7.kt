package com.lecturecompanion.core.domain

import java.security.SecureRandom
import java.time.Instant

/**
 * Generates UUIDv7 identifiers: time-ordered, so they sort naturally in the
 * database while staying globally unique and non-guessable enough for sync.
 *
 * Layout (RFC 9562):
 *  - 48 bits: Unix epoch milliseconds
 *  - 4 bits: version (7)
 *  - 12 bits: random (a)
 *  - 2 bits: variant (10)
 *  - 62 bits: random (b)
 */
object UuidV7 {
    private val random = SecureRandom()

    fun generate(nowMillis: Long = Instant.now().toEpochMilli()): String {
        val bytes = ByteArray(16)
        random.nextBytes(bytes)

        bytes[0] = (nowMillis ushr 40).toByte()
        bytes[1] = (nowMillis ushr 32).toByte()
        bytes[2] = (nowMillis ushr 24).toByte()
        bytes[3] = (nowMillis ushr 16).toByte()
        bytes[4] = (nowMillis ushr 8).toByte()
        bytes[5] = nowMillis.toByte()

        bytes[6] = ((bytes[6].toInt() and 0x0F) or 0x70).toByte()
        bytes[8] = ((bytes[8].toInt() and 0x3F) or 0x80).toByte()

        return buildString(36) {
            for (i in bytes.indices) {
                if (i == 4 || i == 6 || i == 8 || i == 10) append('-')
                append(HEX[(bytes[i].toInt() shr 4) and 0x0F])
                append(HEX[bytes[i].toInt() and 0x0F])
            }
        }
    }

    private val HEX = "0123456789abcdef".toCharArray()
}
