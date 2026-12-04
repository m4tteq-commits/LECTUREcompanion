package com.lecturecompanion.core.domain

/**
 * Minimal ADTS (Audio Data Transport Stream) implementation.
 *
 * Each AAC frame carries its own 7-byte (or 9-byte with CRC) header, so a file
 * cut short by a crash stays decodable up to the last complete frame. This is
 * the reason the recorder writes ADTS instead of MP4.
 */
data class AdtsFrameInfo(
    val offset: Int,
    val frameLength: Int,
    val headerLength: Int,
    val sampleRate: Int,
    val channels: Int,
    val profile: Int,
    val rawDataBlocks: Int,
) {
    val payloadOffset: Int get() = offset + headerLength
    val payloadLength: Int get() = frameLength - headerLength
    val endOffset: Int get() = offset + frameLength
    val samples: Int get() = SAMPLES_PER_FRAME * (rawDataBlocks + 1)

    companion object {
        const val SAMPLES_PER_FRAME = 1024
    }
}

data class AdtsScan(
    val frames: List<AdtsFrameInfo>,
    val completeBytes: Int,
    val truncatedTail: Boolean,
) {
    val frameCount: Int get() = frames.size
    val sampleRate: Int get() = frames.firstOrNull()?.sampleRate ?: Adts.DEFAULT_SAMPLE_RATE
    val durationMs: Long
        get() {
            if (frames.isEmpty()) return 0
            val samples = frames.sumOf { it.samples.toLong() }
            return samples * 1000L / sampleRate
        }
}

object Adts {
    const val DEFAULT_SAMPLE_RATE = 48_000
    const val DEFAULT_CHANNELS = 1
    const val AAC_LC_OBJECT_TYPE = 2
    const val HEADER_SIZE = 7
    const val MAX_FRAME_LENGTH = 0x1FFF

    private val sampleRates = intArrayOf(
        96_000, 88_200, 64_000, 48_000, 44_100, 32_000, 24_000,
        22_050, 16_000, 12_000, 11_025, 8_000, 7_350,
    )

    fun samplingFrequencyIndex(sampleRate: Int): Int? =
        sampleRates.indexOf(sampleRate).takeIf { it >= 0 }

    fun sampleRateForIndex(index: Int): Int? = sampleRates.getOrNull(index)

    fun audioSpecificConfig(
        sampleRate: Int = DEFAULT_SAMPLE_RATE,
        channels: Int = DEFAULT_CHANNELS,
        profile: Int = AAC_LC_OBJECT_TYPE,
    ): ByteArray {
        val frequencyIndex = samplingFrequencyIndex(sampleRate)
            ?: error("Unsupported AAC sample rate: $sampleRate")
        val value = ((profile and 0x1F) shl 11) or
            ((frequencyIndex and 0x0F) shl 7) or
            ((channels and 0x0F) shl 3)
        return byteArrayOf((value shr 8).toByte(), value.toByte())
    }

    fun header(
        payloadSize: Int,
        sampleRate: Int = DEFAULT_SAMPLE_RATE,
        channels: Int = DEFAULT_CHANNELS,
        profile: Int = AAC_LC_OBJECT_TYPE,
        rawDataBlocks: Int = 0,
    ): ByteArray {
        val frequencyIndex = samplingFrequencyIndex(sampleRate)
            ?: error("Unsupported AAC sample rate: $sampleRate")
        val frameLength = HEADER_SIZE + payloadSize
        require(payloadSize > 0) { "AAC payload must not be empty" }
        require(frameLength <= MAX_FRAME_LENGTH) { "AAC frame too large: $frameLength" }
        require(channels in 1..7) { "Unsupported channel count: $channels" }
        require(profile in 1..4) { "Unsupported AAC object type: $profile" }
        require(rawDataBlocks in 0..3) { "Unsupported raw data block count: $rawDataBlocks" }

        val header = ByteArray(HEADER_SIZE)
        header[0] = 0xFF.toByte()
        // syncword 0xFFF, MPEG-4 (ID=0), layer 00, protection_absent=1
        header[1] = 0xF1.toByte()
        header[2] = (
            ((profile - 1) and 0x03) shl 6 or
                ((frequencyIndex and 0x0F) shl 2) or
                ((channels shr 2) and 0x01)
            ).toByte()
        header[3] = (
            ((channels and 0x03) shl 6) or
                ((frameLength shr 11) and 0x03)
            ).toByte()
        header[4] = ((frameLength shr 3) and 0xFF).toByte()
        // buffer_fullness = 0x7FF (VBR) and blocks in the low two bits
        header[5] = (((frameLength and 0x07) shl 5) or 0x1F).toByte()
        header[6] = (0xFC or (rawDataBlocks and 0x03)).toByte()
        return header
    }

    /**
     * Parses a frame header without requiring the whole payload to be buffered.
     * [available] is the number of valid bytes starting at [offset].
     */
    fun parseHeader(bytes: ByteArray, offset: Int, available: Int = bytes.size - offset): AdtsFrameInfo? {
        if (offset < 0 || available < HEADER_SIZE || offset + available > bytes.size) return null
        val b0 = bytes[offset].toInt() and 0xFF
        val b1 = bytes[offset + 1].toInt() and 0xFF
        if (b0 != 0xFF || (b1 and 0xF0) != 0xF0) return null
        if (((b1 shr 1) and 0x03) != 0) return null

        val protectionAbsent = (b1 and 0x01) == 1
        val headerLength = if (protectionAbsent) HEADER_SIZE else 9
        if (available < headerLength) return null

        val b2 = bytes[offset + 2].toInt() and 0xFF
        val b3 = bytes[offset + 3].toInt() and 0xFF
        val b4 = bytes[offset + 4].toInt() and 0xFF
        val b5 = bytes[offset + 5].toInt() and 0xFF
        val b6 = bytes[offset + 6].toInt() and 0xFF

        val profile = ((b2 shr 6) and 0x03) + 1
        val frequencyIndex = (b2 shr 2) and 0x0F
        val sampleRate = sampleRateForIndex(frequencyIndex) ?: return null
        val channels = ((b2 and 0x01) shl 2) or ((b3 shr 6) and 0x03)
        if (channels == 0) return null
        val frameLength = ((b3 and 0x03) shl 11) or (b4 shl 3) or ((b5 shr 5) and 0x07)
        if (frameLength < headerLength) return null

        return AdtsFrameInfo(
            offset = offset,
            frameLength = frameLength,
            headerLength = headerLength,
            sampleRate = sampleRate,
            channels = channels,
            profile = profile,
            rawDataBlocks = b6 and 0x03,
        )
    }

    /**
     * Parses one frame at [offset]. Returns null when the header is invalid or
     * the frame is not fully available inside [limit].
     */
    fun parseFrame(bytes: ByteArray, offset: Int, limit: Int = bytes.size): AdtsFrameInfo? {
        if (offset < 0 || limit > bytes.size || limit - offset < HEADER_SIZE) return null
        val frame = parseHeader(bytes, offset, limit - offset) ?: return null
        if (offset + frame.frameLength > limit) return null
        return frame
    }

    fun scan(bytes: ByteArray, limit: Int = bytes.size): AdtsScan {
        val frames = ArrayList<AdtsFrameInfo>()
        var offset = 0
        var truncated = false
        while (offset < limit) {
            val frame = parseFrame(bytes, offset, limit)
            if (frame == null) {
                truncated = true
                break
            }
            frames += frame
            offset = frame.endOffset
        }
        return AdtsScan(frames = frames, completeBytes = offset, truncatedTail = truncated)
    }

    fun durationMsForFrames(
        frames: Int,
        sampleRate: Int = DEFAULT_SAMPLE_RATE,
    ): Long = frames.toLong() * AdtsFrameInfo.SAMPLES_PER_FRAME * 1000L / sampleRate
}
