package com.lecturecompanion.core.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.Instant

class UuidV7Test {

    @Test
    fun `generated id has uuid shape and version 7`() {
        val id = UuidV7.generate()
        assertEquals(36, id.length)
        assertEquals('7', id[14])
        assertTrue("variant nibble must be 8, 9, a or b", id[19] in listOf('8', '9', 'a', 'b'))
    }

    @Test
    fun `ids generated with increasing timestamps sort lexicographically`() {
        val base = Instant.parse("2026-11-24T10:00:00Z").toEpochMilli()
        val first = UuidV7.generate(base)
        val second = UuidV7.generate(base + 1000)
        assertTrue(first < second)
    }

    @Test
    fun `two ids generated in the same millisecond differ`() {
        val base = Instant.parse("2026-11-24T10:00:00Z").toEpochMilli()
        assertTrue(UuidV7.generate(base) != UuidV7.generate(base))
    }
}
