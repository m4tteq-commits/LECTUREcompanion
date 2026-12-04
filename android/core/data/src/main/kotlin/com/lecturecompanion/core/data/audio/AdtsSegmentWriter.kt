package com.lecturecompanion.core.data.audio

import com.lecturecompanion.core.domain.Adts
import com.lecturecompanion.core.domain.AdtsFrameInfo
import com.lecturecompanion.core.domain.FinalizedSegment
import com.lecturecompanion.core.domain.SegmentNaming
import java.io.BufferedOutputStream
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.nio.ByteBuffer
import java.security.MessageDigest

/**
 * Writes ADTS frames to `seg-NNNN.aac.part` and atomically promotes the file to
 * `.aac` once it is flushed. The SHA-256 is computed while finalizing so a
 * large segment is never loaded into memory.
 */
class AdtsSegmentWriter(
    private val partFile: File,
    private val finalFile: File,
    private val index: Int,
    private val startMs: Long,
    private val sampleRate: Int = Adts.DEFAULT_SAMPLE_RATE,
    private val channels: Int = Adts.DEFAULT_CHANNELS,
) {

    private val fileStream: FileOutputStream = FileOutputStream(partFile)
    private val output = BufferedOutputStream(fileStream, 64 * 1024)
    private var frames = 0
    private var closed = false

    val frameCount: Int get() = frames

    @Throws(IOException::class)
    fun append(payload: ByteArray, offset: Int = 0, length: Int = payload.size) {
        check(!closed) { "Segment writer is closed" }
        require(length > 0) { "Empty AAC frame" }
        val header = Adts.header(length, sampleRate, channels)
        output.write(header)
        output.write(payload, offset, length)
        frames++
    }

    @Throws(IOException::class)
    fun append(buffer: ByteBuffer) {
        val length = buffer.remaining()
        if (length <= 0) return
        val bytes = ByteArray(length)
        buffer.get(bytes)
        append(bytes, 0, length)
    }

    /** Forces bytes to the filesystem; called periodically while recording. */
    @Throws(IOException::class)
    fun flushToDisk() {
        if (closed) return
        output.flush()
        fileStream.fd.sync()
    }

    @Throws(IOException::class)
    fun finalize(): FinalizedSegment {
        check(!closed) { "Segment writer already finalized" }
        try {
            output.flush()
            fileStream.fd.sync()
        } finally {
            output.close()
            closed = true
        }
        if (frames == 0) {
            finalFile.delete()
            partFile.delete()
            return FinalizedSegment(
                index = index,
                fileName = SegmentNaming.fileName(index),
                startMs = startMs,
                endMs = startMs,
                sizeBytes = 0,
                sha256 = EMPTY_SHA256,
            )
        }
        finalFile.delete()
        if (!partFile.renameTo(finalFile)) {
            throw IOException("Cannot rename ${partFile.name} to ${finalFile.name}")
        }
        val size = finalFile.length()
        val sha = sha256(finalFile)
        return FinalizedSegment(
            index = index,
            fileName = SegmentNaming.fileName(index),
            startMs = startMs,
            endMs = startMs + Adts.durationMsForFrames(frames, sampleRate),
            sizeBytes = size,
            sha256 = sha,
        )
    }

    fun abort() {
        if (!closed) {
            runCatching { output.close() }
            closed = true
        }
        partFile.delete()
    }

    private fun sha256(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buffer = ByteArray(64 * 1024)
            while (true) {
                val read = input.read(buffer)
                if (read <= 0) break
                digest.update(buffer, 0, read)
            }
        }
        return digest.digest().joinToString("") { "%02x".format(it.toInt() and 0xFF) }
    }

    private companion object {
        val EMPTY_SHA256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
    }
}

/** Tracks the sample count of one segment without relying on wall-clock time. */
class AdtsSampleClock(private val sampleRate: Int = Adts.DEFAULT_SAMPLE_RATE) {
    var frameCount: Int = 0
        private set

    val elapsedMs: Long
        get() = Adts.durationMsForFrames(frameCount, sampleRate)

    fun addFrames(count: Int = 1) {
        frameCount += count
    }

    fun reset() {
        frameCount = 0
    }

    companion object {
        const val SAMPLES_PER_FRAME = AdtsFrameInfo.SAMPLES_PER_FRAME
    }
}
