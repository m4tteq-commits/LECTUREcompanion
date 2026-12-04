package com.lecturecompanion.core.data.audio

import com.lecturecompanion.core.domain.Adts
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files
import java.security.MessageDigest

class AdtsSegmentWriterTest {

    private val dir: File = Files.createTempDirectory("lc-adts-test").toFile()

    @After
    fun tearDown() {
        dir.deleteRecursively()
    }

    @Test
    fun `writer produces a finalized playable ADTS file with checksum`() {
        val part = File(dir, "seg-0001.aac.part")
        val finalFile = File(dir, "seg-0001.aac")
        val payload = ByteArray(321) { (it % 251).toByte() }
        val writer = AdtsSegmentWriter(
            partFile = part,
            finalFile = finalFile,
            index = 1,
            startMs = 4_000,
            sampleRate = 48_000,
            channels = 1,
        )
        repeat(100) { writer.append(payload) }
        writer.flushToDisk()
        val segment = writer.finalize()

        assertFalse(part.exists())
        assertTrue(finalFile.isFile)
        assertEquals(1, segment.index)
        assertEquals(4_000, segment.startMs)
        assertEquals(4_000 + 2_133, segment.endMs)
        assertTrue(segment.sizeBytes > 0)
        assertEquals(sha256(finalFile), segment.sha256)

        val scan = AdtsFileScanner.scanAndTruncate(finalFile)
        assertEquals(100, scan.frameCount)
        assertFalse(scan.truncated)
        assertEquals(segment.sizeBytes, scan.completeBytes)
    }

    @Test
    fun `scanner truncates an interrupted trailing frame`() {
        val file = File(dir, "seg-0002.aac.part")
        val payload = ByteArray(200) { 7 }
        val frame = Adts.header(payload.size) + payload
        file.writeBytes(frame + frame + frame.copyOfRange(0, 50))

        val result = AdtsFileScanner.scanAndTruncate(file)

        assertEquals(2, result.frameCount)
        assertTrue(result.truncated)
        assertEquals((frame.size * 2).toLong(), file.length())
        assertEquals(result.completeBytes, file.length())
    }

    @Test
    fun `scanner deletes nothing but reports an empty file`() {
        val file = File(dir, "seg-0003.aac.part")
        file.writeBytes(ByteArray(0))
        val result = AdtsFileScanner.scanAndTruncate(file)
        assertEquals(0, result.frameCount)
        assertEquals(0L, result.completeBytes)
    }

    @Test
    fun `abort removes the partial file`() {
        val part = File(dir, "seg-0004.aac.part")
        val writer = AdtsSegmentWriter(part, File(dir, "seg-0004.aac"), 4, 0)
        writer.append(ByteArray(64))
        writer.abort()
        assertFalse(part.exists())
    }

    private fun sha256(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buffer = ByteArray(8 * 1024)
            while (true) {
                val read = input.read(buffer)
                if (read <= 0) break
                digest.update(buffer, 0, read)
            }
        }
        return digest.digest().joinToString("") { "%02x".format(it.toInt() and 0xFF) }
    }
}
