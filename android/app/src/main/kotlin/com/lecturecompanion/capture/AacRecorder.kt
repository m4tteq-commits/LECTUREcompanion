package com.lecturecompanion.capture

import android.annotation.SuppressLint
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaRecorder
import com.lecturecompanion.core.data.audio.AdtsSampleClock
import com.lecturecompanion.core.data.audio.AdtsSegmentWriter
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.domain.Adts
import com.lecturecompanion.core.domain.FinalizedSegment
import com.lecturecompanion.core.domain.RecordingError
import java.io.IOException
import java.util.concurrent.CopyOnWriteArrayList
import kotlin.math.max

/**
 * Real microphone capture: AudioRecord PCM 16-bit mono 48 kHz -> MediaCodec
 * AAC-LC 96 kbps -> ADTS segments.
 *
 * Design constraints from ADR-0006:
 *  - each segment is an independent ADTS file, so a crash loses at most the
 *    current segment;
 *  - pause closes the microphone and the encoder, and resume opens a new
 *    segment, so paused time never appears in the audio timeline;
 *  - the encoder is flushed before every segment close; bytes still buffered
 *    inside AudioRecord/MediaCodec when the process dies cannot be recovered.
 */
class AacRecorder(
    private val lectureId: String,
    private val files: RecordingFiles,
    private val segmentDurationMs: Long,
    private val listener: Listener,
) {
    interface Listener {
        fun onStarted()
        fun onSegmentFinalized(segment: FinalizedSegment)
        fun onPaused(elapsedMs: Long)
        fun onResumed()
        fun onError(error: RecordingError)
        fun onStopped(elapsedMs: Long)
    }

    private class MicrophoneBusyException(message: String) : Exception(message)

    private val lock = Any()
    private val segments = CopyOnWriteArrayList<FinalizedSegment>()

    @Volatile private var running = false
    @Volatile private var pauseRequested = false
    @Volatile private var resumeRequested = false
    @Volatile private var paused = false
    @Volatile private var stopRequested = false
    @Volatile private var forcedError: RecordingError? = null
    @Volatile private var flushingEnd = false

    @Volatile private var accumulatedMs = 0L
    @Volatile private var currentFrames = 0
    @Volatile private var nextSegmentIndex = 0

    private var thread: Thread? = null
    private var audioRecord: AudioRecord? = null
    private var codec: MediaCodec? = null
    private var writer: AdtsSegmentWriter? = null
    private var sampleClock = AdtsSampleClock()
    private var fedSamples = 0L
    private var lastFlushAt = 0L
    private var pcmBuffer = ByteArray(0)

    val finalizedSegments: List<FinalizedSegment> get() = segments.toList()

    fun currentElapsedMs(): Long {
        val frames = currentFrames
        return accumulatedMs + Adts.durationMsForFrames(frames)
    }

    /** Opens the microphone synchronously so a busy mic is reported immediately. */
    fun start(): Boolean {
        synchronized(lock) {
            if (running) return false
            running = true
            stopRequested = false
            pauseRequested = false
            resumeRequested = false
            paused = false
            forcedError = null
            accumulatedMs = 0
            currentFrames = 0
            nextSegmentIndex = 0
            segments.clear()
            return try {
                openSession()
                listener.onStarted()
                thread = Thread({ loop() }, "lc-audio-capture").apply {
                    priority = Thread.MAX_PRIORITY
                    start()
                }
                true
            } catch (error: MicrophoneBusyException) {
                running = false
                releaseSession()
                listener.onError(RecordingError.MICROPHONE_BUSY)
                false
            } catch (error: SecurityException) {
                running = false
                releaseSession()
                listener.onError(RecordingError.PERMISSION_DENIED)
                false
            } catch (error: Exception) {
                running = false
                releaseSession()
                listener.onError(RecordingError.CODEC_ERROR)
                false
            }
        }
    }

    fun pause() {
        synchronized(lock) {
            if (!running) return
            if (paused) return
            if (pauseRequested) return
            pauseRequested = true
        }
    }

    fun resume() {
        synchronized(lock) {
            if (!running) return
            if (pauseRequested && !paused) {
                // The pause had not been processed yet; cancel it instead.
                pauseRequested = false
                return
            }
            resumeRequested = true
        }
    }

    fun stop() {
        synchronized(lock) {
            if (!running) return
            stopRequested = true
            running = false
            runCatching { audioRecord?.stop() }
        }
        thread?.let { worker ->
            runCatching { worker.join(15_000) }
        }
    }

    /** Stops because of an external condition (disk full, focus lost...). */
    fun abort(error: RecordingError) {
        synchronized(lock) {
            if (!running) return
            forcedError = error
            running = false
            stopRequested = true
            runCatching { audioRecord?.stop() }
        }
        thread?.let { worker ->
            runCatching { worker.join(15_000) }
        }
    }

    private fun loop() {
        var caught: RecordingError? = null
        try {
            while (true) {
                if (!running || stopRequested) break
                if (pauseRequested && !paused) {
                    endSession()
                    paused = true
                    pauseRequested = false
                    listener.onPaused(accumulatedMs)
                    continue
                }
                if (paused) {
                    if (resumeRequested) {
                        resumeRequested = false
                        openSession()
                        paused = false
                        listener.onResumed()
                    } else {
                        Thread.sleep(50)
                    }
                    continue
                }
                captureChunk()
            }
        } catch (error: SecurityException) {
            caught = RecordingError.PERMISSION_DENIED
        } catch (error: MicrophoneBusyException) {
            caught = RecordingError.MICROPHONE_BUSY
        } catch (error: IOException) {
            caught = RecordingError.IO_ERROR
        } catch (error: Exception) {
            caught = RecordingError.CODEC_ERROR
        } finally {
            val error = forcedError ?: caught
            endSession()
            running = false
            paused = false
            if (error != null) {
                listener.onError(error)
            } else {
                listener.onStopped(accumulatedMs)
            }
        }
    }

    /**
     * The caller ([RecordingService]) verifies RECORD_AUDIO before starting;
     * a revoked permission still surfaces here as [SecurityException], which is
     * mapped to [RecordingError.PERMISSION_DENIED].
     */
    @SuppressLint("MissingPermission")
    private fun openSession() {
        val minBuffer = AudioRecord.getMinBufferSize(
            SAMPLE_RATE,
            AudioFormat.CHANNEL_IN_MONO,
            AudioFormat.ENCODING_PCM_16BIT,
        )
        if (minBuffer <= 0) {
            throw MicrophoneBusyException("AudioRecord buffer size unavailable")
        }
        val bufferSize = max(minBuffer * 2, 16 * 1024)
        val record = AudioRecord(
            MediaRecorder.AudioSource.MIC,
            SAMPLE_RATE,
            AudioFormat.CHANNEL_IN_MONO,
            AudioFormat.ENCODING_PCM_16BIT,
            bufferSize,
        )
        if (record.state != AudioRecord.STATE_INITIALIZED) {
            record.release()
            throw MicrophoneBusyException("Microphone is not available")
        }
        try {
            record.startRecording()
        } catch (error: SecurityException) {
            record.release()
            throw error
        } catch (error: Exception) {
            record.release()
            throw MicrophoneBusyException("Microphone could not start")
        }
        if (record.recordingState != AudioRecord.RECORDSTATE_RECORDING) {
            record.release()
            throw MicrophoneBusyException("Microphone is used by another app")
        }

        val format = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, SAMPLE_RATE, CHANNELS)
        format.setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC)
        format.setInteger(MediaFormat.KEY_BIT_RATE, BITRATE)
        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, bufferSize)

        val encoder = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC)
        try {
            encoder.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
            encoder.start()
        } catch (error: Exception) {
            encoder.release()
            record.release()
            throw error
        }

        synchronized(lock) {
            audioRecord = record
            codec = encoder
            sampleClock = AdtsSampleClock(SAMPLE_RATE)
            fedSamples = 0
            lastFlushAt = System.currentTimeMillis()
            pcmBuffer = ByteArray(max(bufferSize, 4096))
            openWriter()
        }
    }

    private fun openWriter() {
        val index = nextSegmentIndex
        val part = files.segmentPartFile(lectureId, index)
        val finalFile = files.segmentFile(lectureId, index)
        part.delete()
        writer = AdtsSegmentWriter(
            partFile = part,
            finalFile = finalFile,
            index = index,
            startMs = accumulatedMs,
            sampleRate = SAMPLE_RATE,
            channels = CHANNELS,
        )
        currentFrames = 0
    }

    private fun captureChunk() {
        val record = audioRecord ?: throw IOException("AudioRecord is not open")
        val read = record.read(pcmBuffer, 0, pcmBuffer.size)
        when {
            read > 0 -> feedEncoder(read)
            read == AudioRecord.ERROR_DEAD_OBJECT ||
                read == AudioRecord.ERROR_INVALID_OPERATION ||
                read == AudioRecord.ERROR_BAD_VALUE -> throw IOException("AudioRecord read failed: $read")
            else -> Unit
        }
        drainEncoder()
        val now = System.currentTimeMillis()
        if (now - lastFlushAt >= FLUSH_INTERVAL_MS) {
            writer?.flushToDisk()
            lastFlushAt = now
        }
    }

    private fun feedEncoder(bytesRead: Int) {
        val encoder = codec ?: throw IOException("Encoder is not open")
        var offset = 0
        while (offset < bytesRead) {
            val inputIndex = encoder.dequeueInputBuffer(INPUT_TIMEOUT_US)
            if (inputIndex >= 0) {
                val input = encoder.getInputBuffer(inputIndex)
                    ?: throw IOException("Missing codec input buffer")
                input.clear()
                val chunk = minOf(input.remaining(), bytesRead - offset)
                input.put(pcmBuffer, offset, chunk)
                val ptsUs = fedSamples * 1_000_000L / SAMPLE_RATE
                encoder.queueInputBuffer(inputIndex, 0, chunk, ptsUs, 0)
                fedSamples += chunk / 2L
                offset += chunk
            } else if (inputIndex == MediaCodec.INFO_TRY_AGAIN_LATER) {
                drainEncoder()
                Thread.sleep(2)
            } else {
                throw IOException("Unexpected codec input index: $inputIndex")
            }
        }
    }

    private fun drainEncoder(endOfStream: Boolean = false) {
        val encoder = codec ?: return
        if (endOfStream) {
            flushingEnd = true
            val inputIndex = encoder.dequeueInputBuffer(10_000)
            if (inputIndex >= 0) {
                val ptsUs = fedSamples * 1_000_000L / SAMPLE_RATE
                encoder.queueInputBuffer(inputIndex, 0, 0, ptsUs, MediaCodec.BUFFER_FLAG_END_OF_STREAM)
            }
        }
        val deadline = System.currentTimeMillis() + if (endOfStream) EOS_TIMEOUT_MS else 0
        val info = MediaCodec.BufferInfo()
        try {
            while (true) {
                val outputIndex = encoder.dequeueOutputBuffer(info, if (endOfStream) 10_000 else 0)
                when {
                    outputIndex >= 0 -> {
                        val isConfig = info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG != 0
                        if (info.size > 0 && !isConfig) {
                            val buffer = encoder.getOutputBuffer(outputIndex)
                            if (buffer != null) {
                                buffer.position(info.offset)
                                buffer.limit(info.offset + info.size)
                                appendFrame(buffer)
                            }
                        }
                        val eos = info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM != 0
                        encoder.releaseOutputBuffer(outputIndex, false)
                        if (eos) return
                    }
                    outputIndex == MediaCodec.INFO_TRY_AGAIN_LATER -> {
                        if (!endOfStream) return
                        if (System.currentTimeMillis() > deadline) return
                    }
                    outputIndex == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED -> Unit
                    else -> return
                }
            }
        } finally {
            if (endOfStream) flushingEnd = false
        }
    }

    private fun appendFrame(buffer: java.nio.ByteBuffer) {
        val current = writer ?: return
        current.append(buffer)
        currentFrames++
        sampleClock.addFrames()
        if (!flushingEnd && Adts.durationMsForFrames(currentFrames, SAMPLE_RATE) >= segmentDurationMs) {
            rotateSegment()
        }
    }

    private fun rotateSegment() {
        closeWriter()
        if (running) openWriter()
    }

    private fun closeWriter() {
        val current = writer ?: return
        writer = null
        val segment = try {
            current.finalize()
        } catch (error: Exception) {
            current.abort()
            throw IOException("Cannot finalize segment", error)
        }
        currentFrames = 0
        if (segment.sizeBytes > 0) {
            accumulatedMs = segment.endMs
            nextSegmentIndex = segment.index + 1
            segments += segment
            listener.onSegmentFinalized(segment)
        }
    }

    private fun endSession() {
        val encoder = codec
        if (encoder != null) {
            runCatching { drainEncoder(endOfStream = true) }
        }
        runCatching { closeWriter() }
        releaseSession()
    }

    private fun releaseSession() {
        synchronized(lock) {
            runCatching { audioRecord?.stop() }
            runCatching { audioRecord?.release() }
            audioRecord = null
            runCatching { codec?.stop() }
            runCatching { codec?.release() }
            codec = null
        }
    }

    companion object {
        const val SAMPLE_RATE = 48_000
        const val CHANNELS = 1
        const val BITRATE = 96_000
        private const val INPUT_TIMEOUT_US = 10_000L
        private const val FLUSH_INTERVAL_MS = 2_000L
        private const val EOS_TIMEOUT_MS = 2_000L
    }
}
