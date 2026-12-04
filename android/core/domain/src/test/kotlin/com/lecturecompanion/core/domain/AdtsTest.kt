package com.lecturecompanion.core.domain

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class AdtsTest {

    @Test
    fun `header roundtrips through the parser`() {
        val payload = ByteArray(381) { (it % 251).toByte() }
        val header = Adts.header(payloadSize = payload.size)
        val file = header + payload

        val frame = Adts.parseFrame(file, 0)
        assertNotNull(frame)
        requireNotNull(frame)
        assertEquals(381, frame.payloadLength)
        assertEquals(48_000, frame.sampleRate)
        assertEquals(1, frame.channels)
        assertEquals(2, frame.profile)
        assertEquals(7, frame.headerLength)
        assertEquals(388, frame.frameLength)
        assertArrayEquals(payload, file.copyOfRange(frame.payloadOffset, frame.endOffset))
    }

    @Test
    fun `audio specific config is AAC LC 48 kHz mono`() {
        val config = Adts.audioSpecificConfig()
        assertArrayEquals(byteArrayOf(0x11, 0x88.toByte()), config)
    }

    @Test
    fun `scan stops at an incomplete trailing frame`() {
        val payload = ByteArray(200)
        val frame = Adts.header(payload.size) + payload
        val bytes = frame + frame + frame.copyOfRange(0, 100)

        val scan = Adts.scan(bytes)

        assertEquals(2, scan.frameCount)
        assertEquals(frame.size * 2, scan.completeBytes)
        assertTrue(scan.truncatedTail)
    }

    @Test
    fun `scan accepts a clean file`() {
        val payload = ByteArray(128)
        val frame = Adts.header(payload.size) + payload
        val scan = Adts.scan(frame + frame)

        assertEquals(2, scan.frameCount)
        assertFalse(scan.truncatedTail)
        assertEquals(frame.size * 2, scan.completeBytes)
    }

    @Test
    fun `scan rejects garbage instead of inventing frames`() {
        val scan = Adts.scan(ByteArray(64) { 0x42 })
        assertEquals(0, scan.frameCount)
        assertEquals(0, scan.completeBytes)
        assertTrue(scan.truncatedTail)
    }

    @Test
    fun `invalid sync word is rejected`() {
        val header = Adts.header(100)
        header[0] = 0x00
        assertNull(Adts.parseFrame(header, 0))
    }

    @Test
    fun `duration uses 1024 samples per frame`() {
        assertEquals(0, Adts.durationMsForFrames(0))
        assertEquals(21, Adts.durationMsForFrames(1))
        assertEquals(1_280, Adts.durationMsForFrames(60))
        assertEquals(3_840_000, Adts.durationMsForFrames(180_000))
    }

    @Test
    fun `segment naming roundtrips`() {
        assertEquals("seg-0001.aac", SegmentNaming.fileName(1))
        assertEquals("seg-0001.aac.part", SegmentNaming.partName(1))
        assertEquals(42, SegmentNaming.indexOf("seg-0042.aac"))
        assertEquals(42, SegmentNaming.indexOf("seg-0042.aac.part"))
        assertNull(SegmentNaming.indexOf("recording.m4a"))
    }

    @Test
    fun `segment minutes are clamped to the supported range`() {
        assertEquals(5, StoragePolicy.clampSegmentMinutes(1))
        assertEquals(30, StoragePolicy.clampSegmentMinutes(99))
        assertEquals(10, StoragePolicy.clampSegmentMinutes(10))
    }

    @Test
    fun `storage policy requires two segments or 200 MB`() {
        val segmentMs = 10 * 60_000L
        assertEquals(7_200_000L, StoragePolicy.estimatedSegmentBytes(segmentMs))
        assertEquals(StoragePolicy.CRITICAL_FREE_BYTES, StoragePolicy.minimumFreeBytes(segmentMs))
        assertTrue(StoragePolicy.canStart(StoragePolicy.CRITICAL_FREE_BYTES, segmentMs))
        assertFalse(StoragePolicy.canStart(StoragePolicy.CRITICAL_FREE_BYTES - 1, segmentMs))
        assertTrue(StoragePolicy.shouldStop(10, segmentMs))
    }

    @Test
    fun `duration formatting covers short and long recordings`() {
        assertEquals("00:00", DurationFormat.elapsed(0))
        assertEquals("00:59", DurationFormat.elapsed(59_999))
        assertEquals("01:00", DurationFormat.elapsed(60_000))
        assertEquals("1:00:00", DurationFormat.elapsed(3_600_000))
        assertEquals("1 h 1 min", DurationFormat.human(61 * 60_000L))
    }
}
