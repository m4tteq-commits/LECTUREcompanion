package com.lecturecompanion.core.data.audio

import com.lecturecompanion.core.domain.Adts
import com.lecturecompanion.core.domain.AdtsFrameInfo
import java.io.File
import java.io.RandomAccessFile

/**
 * Streaming ADTS scanner used by crash recovery.
 *
 * It walks frame headers without loading the file, finds the end of the last
 * complete frame and truncates the trailing partial frame. Only bytes that were
 * actually written to disk can be recovered; anything still inside AudioRecord
 * or MediaCodec buffers when the process died is lost by definition.
 */
object AdtsFileScanner {

    data class Result(
        val frameCount: Int,
        val sampleRate: Int,
        val durationMs: Long,
        val completeBytes: Long,
        val originalBytes: Long,
        val truncated: Boolean,
    )

    fun scanAndTruncate(file: File): Result {
        val originalBytes = file.length()
        if (originalBytes == 0L) {
            return Result(0, Adts.DEFAULT_SAMPLE_RATE, 0, 0, 0, false)
        }
        var frames = 0
        var sampleRate = Adts.DEFAULT_SAMPLE_RATE
        var position = 0L
        val header = ByteArray(9)

        RandomAccessFile(file, "rw").use { raf ->
            val length = raf.length()
            while (position < length) {
                val remaining = length - position
                if (remaining < Adts.HEADER_SIZE) break
                raf.seek(position)
                val toRead = minOf(header.size.toLong(), remaining).toInt()
                val read = raf.read(header, 0, toRead)
                if (read < Adts.HEADER_SIZE) break
                val info = Adts.parseHeader(header, 0, read) ?: break
                if (position + info.frameLength > length) break
                if (frames == 0) sampleRate = info.sampleRate
                position += info.frameLength
                frames++
            }
            if (position < length) {
                raf.setLength(position)
            }
        }

        return Result(
            frameCount = frames,
            sampleRate = sampleRate,
            durationMs = Adts.durationMsForFrames(frames, sampleRate),
            completeBytes = position,
            originalBytes = originalBytes,
            truncated = position < originalBytes,
        )
    }

    fun firstFrameInfo(file: File): AdtsFrameInfo? {
        if (file.length() < Adts.HEADER_SIZE) return null
        val header = ByteArray(9)
        RandomAccessFile(file, "r").use { raf ->
            val read = raf.read(header, 0, header.size)
            return Adts.parseHeader(header, 0, read)
        }
    }
}
