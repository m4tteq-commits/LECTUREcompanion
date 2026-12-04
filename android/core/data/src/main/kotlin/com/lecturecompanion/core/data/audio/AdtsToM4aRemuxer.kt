package com.lecturecompanion.core.data.audio

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaMuxer
import com.lecturecompanion.core.domain.Adts
import com.lecturecompanion.core.domain.AdtsFrameInfo
import java.io.File
import java.io.RandomAccessFile
import java.nio.ByteBuffer

/**
 * Lossless ADTS -> M4A remux. Frames are copied verbatim; no decoding or
 * re-encoding happens. The ADTS files remain the archive of record.
 */
class AdtsToM4aRemuxer {

    data class Result(
        val success: Boolean,
        val frameCount: Int,
        val durationMs: Long,
        val error: String? = null,
    )

    fun remux(segments: List<File>, output: File): Result {
        val sources = segments.filter { it.isFile && it.length() > 0 }
        if (sources.isEmpty()) {
            return Result(false, 0, 0, "No audio segments")
        }
        val first = AdtsFileScanner.firstFrameInfo(sources.first())
            ?: return Result(false, 0, 0, "Invalid ADTS header")
        val sampleRate = first.sampleRate
        val channels = first.channels
        val profile = first.profile

        output.parentFile?.mkdirs()
        val part = File(output.parentFile, output.name + ".part")
        part.delete()
        var muxer: MediaMuxer? = null
        var track = -1
        var started = false
        var frameIndex = 0L
        val payload = ByteBuffer.allocate(Adts.MAX_FRAME_LENGTH)
        val bufferInfo = MediaCodec.BufferInfo()

        try {
            muxer = MediaMuxer(part.absolutePath, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4)
            val format = MediaFormat.createAudioFormat(
                MediaFormat.MIMETYPE_AUDIO_AAC,
                sampleRate,
                channels,
            ).apply {
                setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC)
                setInteger(MediaFormat.KEY_BIT_RATE, 96_000)
                setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, Adts.MAX_FRAME_LENGTH)
                setByteBuffer(
                    "csd-0",
                    ByteBuffer.wrap(Adts.audioSpecificConfig(sampleRate, channels, profile)),
                )
            }
            track = muxer.addTrack(format)
            muxer.start()
            started = true

            val header = ByteArray(9)
            for (source in sources) {
                RandomAccessFile(source, "r").use { raf ->
                    var position = 0L
                    val length = raf.length()
                    while (position < length) {
                        val remaining = length - position
                        if (remaining < Adts.HEADER_SIZE) break
                        raf.seek(position)
                        val read = raf.read(header, 0, minOf(header.size.toLong(), remaining).toInt())
                        if (read < Adts.HEADER_SIZE) break
                        val info: AdtsFrameInfo = Adts.parseHeader(header, 0, read) ?: break
                        if (position + info.frameLength > length) break
                        if (info.sampleRate != sampleRate || info.channels != channels) {
                            throw IllegalStateException("Segments use different audio formats")
                        }
                        val payloadSize = info.payloadLength
                        if (payloadSize <= 0 || payloadSize > payload.capacity()) break

                        raf.seek(info.payloadOffset.toLong() + position - info.offset)
                        payload.clear()
                        val bytes = ByteArray(payloadSize)
                        raf.readFully(bytes)
                        payload.put(bytes)
                        payload.flip()

                        val presentationTimeUs =
                            frameIndex * AdtsFrameInfo.SAMPLES_PER_FRAME * 1_000_000L / sampleRate
                        bufferInfo.set(0, payloadSize, presentationTimeUs, 0)
                        muxer.writeSampleData(track, payload, bufferInfo)

                        frameIndex++
                        position += info.frameLength
                    }
                }
            }

            if (frameIndex == 0L) {
                throw IllegalStateException("No complete AAC frames")
            }
            muxer.stop()
            started = false
            muxer.release()
            muxer = null

            output.delete()
            if (!part.renameTo(output)) {
                throw IllegalStateException("Cannot move M4A into place")
            }
        } catch (error: Exception) {
            runCatching {
                if (started) muxer?.stop()
            }
            runCatching { muxer?.release() }
            part.delete()
            return Result(
                success = false,
                frameCount = frameIndex.toInt(),
                durationMs = Adts.durationMsForFrames(frameIndex.toInt(), sampleRate),
                error = error.javaClass.simpleName + ": " + (error.message ?: ""),
            )
        }

        return Result(
            success = true,
            frameCount = frameIndex.toInt(),
            durationMs = Adts.durationMsForFrames(frameIndex.toInt(), sampleRate),
        )
    }
}
