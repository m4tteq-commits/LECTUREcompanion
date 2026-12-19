package com.lecturecompanion.core.data.sync

import com.lecturecompanion.core.data.db.CourseEntity
import com.lecturecompanion.core.data.db.LectureEntity
import com.lecturecompanion.core.data.db.NoteEntity
import com.lecturecompanion.core.data.db.StudyMaterialEntity
import org.json.JSONObject
import org.junit.Assert.assertFalse
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SyncPayloadsTest {

    @Test
    fun `timestamps roundtrip as ISO UTC with milliseconds`() {
        val millis = 1_763_978_400_123L
        val iso = SyncTime.iso(millis)
        assertTrue(iso.endsWith(".123Z"))
        assertEquals(millis, SyncTime.parse(iso))
        assertEquals(millis, SyncTime.parse("2025-11-24T10:00:00.123+00:00"))
        assertNull(SyncTime.parse(null))
    }

    @Test
    fun `course payload is snake case and applies back`() {
        val course = CourseEntity(
            id = "course-1",
            title = "Analiză matematică",
            code = "AM1",
            professor = "Prof. X",
            semester = "S1",
            colorArgb = 0xFF112233,
            createdAt = 1_000,
            updatedAt = 2_000,
            rev = 3,
            syncedRev = 2,
        )

        val json = JSONObject(SyncPayloads.course(course))
        assertEquals("course-1", json.getString("id"))
        assertEquals("Analiză matematică", json.getString("title"))
        assertEquals(1, json.getInt("schema_version"))
        assertEquals("user", json.getString("origin"))
        assertTrue(json.isNull("deleted_at"))

        val applied = SyncPayloads.courseFromJson(json, course.id, serverRev = 4)
        assertEquals(course.title, applied.title)
        assertEquals(course.code, applied.code)
        assertEquals(course.professor, applied.professor)
        assertEquals(course.colorArgb, applied.colorArgb)
        assertEquals(4L, applied.rev)
        assertEquals(4L, applied.syncedRev)
    }

    @Test
    fun `note payload maps body and enum`() {
        val note = NoteEntity(
            id = "note-1",
            lectureId = "lecture-1",
            body = "De verificat formula",
            timestampMs = 42_000,
            kind = "QUICK",
            createdAt = 1_000,
            updatedAt = 2_000,
            rev = 2,
            syncedRev = 1,
        )

        val json = JSONObject(SyncPayloads.note(note))
        assertEquals("quick", json.getString("kind"))
        assertEquals("De verificat formula", json.getString("body"))
        assertEquals("De verificat formula", json.getString("text"))

        val applied = SyncPayloads.noteFromJson(json, note.id, serverRev = 3, existing = null)
        assertEquals(note.body, applied.body)
        assertEquals("QUICK", applied.kind)
        assertEquals(note.timestampMs, applied.timestampMs)
        assertEquals(3L, applied.syncedRev)
    }

    @Test
    fun `lecture payload includes audio metadata and preserves local paths`() {
        val lecture = LectureEntity(
            id = "lecture-1",
            courseId = "course-1",
            title = "Serii Taylor",
            recordedAt = 10_000,
            durationMs = 60_000,
            state = "RECORDED",
            photoPath = "/local/photo.jpg",
            playbackPath = "/local/lecture.m4a",
            interrupted = false,
            createdAt = 10_000,
            updatedAt = 20_000,
            rev = 2,
            syncedRev = 1,
        )

        val json = JSONObject(SyncPayloads.lecture(lecture, audio = null))
        assertEquals("recorded", json.getString("state"))
        assertTrue(json.isNull("audio_sha256"))

        val applied = SyncPayloads.lectureFromJson(
            json,
            lecture.id,
            serverRev = 3,
            existing = lecture,
        )
        assertEquals(lecture.title, applied.title)
        assertEquals(lecture.playbackPath, applied.playbackPath)
        assertEquals(lecture.photoPath, applied.photoPath)
        assertEquals("RECORDED", applied.state)
        assertEquals(3L, applied.syncedRev)
    }

    @Test
    fun `TLS pin accepts prefix and separators`() {
        assertEquals(
            "ab12cd34",
            TlsPinning.normalize("SHA256:AB:12:CD:34"),
        )
        assertEquals("ab12", TlsPinning.normalize(" ab12 "))
    }

    @Test
    fun `study material stays pending when manifest size changes`() {
        val sha = "a".repeat(64)
        val previous = StudyMaterialEntity(
            id = "material-1",
            lectureId = "lecture-1",
            kind = "transcript",
            title = "Transcriere",
            createdAt = 1_000,
            sha256 = sha,
            sizeBytes = 100,
            rev = 1,
            deleted = false,
            ready = true,
        )
        val payload = JSONObject()
            .put("lectureId", "lecture-1")
            .put("kind", "transcript")
            .put("title", "Transcriere")
            .put("createdAt", 1_000)
            .put("sha256", sha)
            .put("sizeBytes", 200)
        val change = ChangeDto(1, "study_material", "material-1", "upsert", 2, false, payload.toString())

        val updated = StudyMaterialFiles.read(change, previous)

        assertFalse(updated.ready)
        assertEquals(200L, updated.sizeBytes)
    }
}
