package com.lecturecompanion.core.data.recovery

import android.content.Context
import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import com.lecturecompanion.core.data.audio.AdtsToM4aRemuxer
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.data.repository.LectureRepository
import com.lecturecompanion.core.domain.Adts
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.SegmentState
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

@RunWith(AndroidJUnit4::class)
class RecoveryIntegrationTest {

    private val context: Context = ApplicationProvider.getApplicationContext()
    private lateinit var database: LectureCompanionDatabase
    private lateinit var files: RecordingFiles
    private lateinit var lectures: LectureRepository

    @Before
    fun setUp() {
        database = Room.inMemoryDatabaseBuilder(context, LectureCompanionDatabase::class.java)
            .allowMainThreadQueries()
            .build()
        files = RecordingFiles(context)
        files.rootDir.deleteRecursively()
        lectures = LectureRepository(database.lectureDao(), files)
    }

    @After
    fun tearDown() {
        database.close()
        files.rootDir.deleteRecursively()
    }

    @Test
    fun interruptedPartIsTruncatedPromotedAndMarkedInterrupted() = runBlocking {
        val lecture = lectures.createRecording(null, "Întrerupt", now = 100)
        val part = files.segmentPartFile(lecture.id, 0)
        part.parentFile?.mkdirs()
        val payload = ByteArray(200) { 3 }
        val frame = Adts.header(payload.size) + payload
        part.writeBytes(frame + frame + frame.copyOfRange(0, 40))

        val summary = RecordingRecovery(database, files, AdtsToM4aRemuxer()).recover()

        assertTrue(summary.recoveredParts >= 1)
        assertFalse(part.exists())
        val completed = files.segmentFile(lecture.id, 0)
        assertTrue(completed.isFile)
        assertEquals(frame.size.toLong() * 2, completed.length())

        val stored = lectures.findById(lecture.id)
        assertEquals(LectureState.INTERRUPTED, stored?.state)
        assertTrue(stored?.interrupted == true)
        assertEquals(42L, stored?.durationMs)

        val segment = database.recordingSegmentDao().findByLecture(lecture.id).single()
        assertEquals(SegmentState.RECOVERED.name, segment.state)
        assertTrue(segment.sha256?.length == 64)
        assertTrue(files.playbackFile(lecture.id).isFile)
    }

    @Test
    fun emptyPartIsDeletedWithoutInventingAudio() = runBlocking {
        val lecture = lectures.createRecording(null, "Gol", now = 200)
        val part = files.segmentPartFile(lecture.id, 0)
        part.parentFile?.mkdirs()
        part.writeBytes(ByteArray(0))

        val summary = RecordingRecovery(database, files, AdtsToM4aRemuxer()).recover()

        assertFalse(part.exists())
        assertEquals(0, summary.recoveredParts)
        assertTrue(database.recordingSegmentDao().findByLecture(lecture.id).isEmpty())
        assertEquals(LectureState.INTERRUPTED, lectures.findById(lecture.id)?.state)
    }

    @Test
    fun completedSegmentWithoutMetadataIsReconciled() = runBlocking {
        val lecture = lectures.createRecording(null, "Fără metadate", now = 300)
        val file = files.segmentFile(lecture.id, 0)
        file.parentFile?.mkdirs()
        val payload = ByteArray(100) { 5 }
        file.writeBytes(Adts.header(payload.size) + payload + Adts.header(payload.size) + payload)

        RecordingRecovery(database, files, AdtsToM4aRemuxer()).recover()

        val segment = database.recordingSegmentDao().findByLecture(lecture.id).single()
        assertEquals(SegmentState.RECOVERED.name, segment.state)
        assertEquals(file.length(), segment.sizeBytes)
        assertEquals(42L, segment.endMs)
    }
}
