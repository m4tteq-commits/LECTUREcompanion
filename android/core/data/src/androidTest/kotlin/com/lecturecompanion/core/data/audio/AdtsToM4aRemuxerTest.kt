package com.lecturecompanion.core.data.audio

import android.media.MediaExtractor
import android.media.MediaFormat
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

/**
 * Structural remux test: two ADTS segments must become one M4A with the same
 * number of AAC access units. It does not decode audio; lossless PCM comparison
 * belongs to the real-device test plan.
 */
@RunWith(AndroidJUnit4::class)
class AdtsToM4aRemuxerTest {

    private val context = ApplicationProvider.getApplicationContext<android.content.Context>()
    private val dir = File(context.cacheDir, "remux-test-${System.nanoTime()}")

    @After
    fun tearDown() {
        dir.deleteRecursively()
    }

    @Test
    fun twoAdtsSegmentsBecomeOnePlayableM4aTrack() {
        dir.mkdirs()
        val first = segment(index = 0, startMs = 0, frames = 50)
        val second = segment(index = 1, startMs = 1_066, frames = 50)
        val output = File(dir, "lecture.m4a")

        val result = AdtsToM4aRemuxer().remux(listOf(first, second), output)

        assertTrue(result.error ?: "ok", result.success)
        assertEquals(100, result.frameCount)
        assertTrue(output.isFile && output.length() > 0)

        val extractor = MediaExtractor()
        try {
            extractor.setDataSource(output.absolutePath)
            var audioTrack = -1
            for (index in 0 until extractor.trackCount) {
                val format = extractor.getTrackFormat(index)
                if (format.getString(MediaFormat.KEY_MIME)?.startsWith("audio/") == true) {
                    audioTrack = index
                    assertEquals(48_000, format.getInteger(MediaFormat.KEY_SAMPLE_RATE))
                    assertEquals(1, format.getInteger(MediaFormat.KEY_CHANNEL_COUNT))
                }
            }
            assertTrue("M4A must contain an audio track", audioTrack >= 0)
            extractor.selectTrack(audioTrack)
            val buffer = java.nio.ByteBuffer.allocate(8 * 1024)
            var samples = 0
            while (extractor.readSampleData(buffer, 0) >= 0) {
                samples++
                extractor.advance()
            }
            assertEquals(100, samples)
        } finally {
            extractor.release()
        }
    }

    private fun segment(index: Int, startMs: Long, frames: Int): File {
        val part = File(dir, "seg-%04d.aac.part".format(index))
        val finalFile = File(dir, "seg-%04d.aac".format(index))
        val writer = AdtsSegmentWriter(
            partFile = part,
            finalFile = finalFile,
            index = index,
            startMs = startMs,
        )
        repeat(frames) { frame ->
            writer.append(ByteArray(180 + (frame % 40)) { offset -> ((frame + offset) % 251).toByte() })
        }
        writer.finalize()
        assertNotNull(finalFile)
        return finalFile
    }
}
