package com.lecturecompanion.core.data.db

import android.content.Context
import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.data.repository.BookmarkRepository
import com.lecturecompanion.core.data.repository.CourseRepository
import com.lecturecompanion.core.data.repository.LectureRepository
import com.lecturecompanion.core.data.repository.NoteRepository
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.NoteKind
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class RoomPersistenceTest {

    private lateinit var database: LectureCompanionDatabase
    private lateinit var courses: CourseRepository
    private lateinit var lectures: LectureRepository
    private lateinit var notes: NoteRepository
    private lateinit var bookmarks: BookmarkRepository
    private lateinit var files: RecordingFiles

    @Before
    fun setUp() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        database = Room.inMemoryDatabaseBuilder(context, LectureCompanionDatabase::class.java)
            .allowMainThreadQueries()
            .build()
        courses = CourseRepository(database.courseDao())
        files = RecordingFiles(context)
        lectures = LectureRepository(database.lectureDao(), files)
        notes = NoteRepository(database.noteDao())
        bookmarks = BookmarkRepository(database.bookmarkDao())
    }

    @After
    fun tearDown() {
        database.close()
    }

    @Test
    fun courseLectureNotesAndBookmarksSurviveRoundtrip() = runBlocking {
        val course = courses.create(title = "Analiză matematică", code = "AM1")
        val lecture = lectures.createRecording(
            courseId = course.id,
            title = "Serii Taylor",
            now = 1_000,
        )
        notes.add(lecture.id, "Formula generală", timestampMs = 42_000, now = 1_100)
        notes.add(lecture.id, "De recitit", timestampMs = null, kind = NoteKind.FINAL, now = 1_200)
        bookmarks.add(lecture.id, BookmarkType.EXAM, timestampMs = 90_000, now = 1_300)

        val storedCourse = courses.observeAll().first().single()
        val storedLecture = lectures.observeById(lecture.id).first()
        val storedNotes = notes.observeByLecture(lecture.id).first()
        val storedBookmarks = bookmarks.observeByLecture(lecture.id).first()

        assertEquals("Analiză matematică", storedCourse.title)
        assertEquals(course.id, storedLecture?.courseId)
        assertEquals(LectureState.RECORDING, storedLecture?.state)
        assertEquals(2, storedNotes.size)
        assertEquals("De recitit", storedNotes.first { it.kind == NoteKind.FINAL }.body)
        assertEquals(42_000L, storedNotes.first { it.kind == NoteKind.QUICK }.timestampMs)
        assertEquals(BookmarkType.EXAM, storedBookmarks.single().type)
        assertEquals(90_000L, storedBookmarks.single().timestampMs)
    }

    @Test
    fun summariesCountOnlyLiveNotesAndBookmarks() = runBlocking {
        val lecture = lectures.createRecording(courseId = null, title = "Curs", now = 2_000)
        val note = notes.add(lecture.id, "notă", 1_000, now = 2_100)!!
        notes.add(lecture.id, "", 2_000, now = 2_200)
        bookmarks.add(lecture.id, BookmarkType.IMPORTANT, 3_000, now = 2_300)
        notes.delete(note.id, now = 2_400)

        val summary = lectures.observeSummaries().first().single()
        assertEquals(0, summary.noteCount)
        assertEquals(1, summary.bookmarkCount)
    }

    @Test
    fun deletingCourseDetachesLecturesWithoutDeletingThem() = runBlocking {
        val course = courses.create(title = "Fizică")
        val lecture = lectures.createRecording(course.id, "Mecanică", now = 3_000)

        courses.delete(course.id, now = 3_100)

        assertTrue(courses.observeAll().first().isEmpty())
        assertNull(lectures.findById(lecture.id)?.courseId)
    }

    @Test
    fun softDeletedLectureDisappearsFromLibrary() = runBlocking {
        val lecture = lectures.createRecording(null, "Temporar", now = 4_000)
        lectures.delete(lecture.id, now = 4_100)

        assertTrue(lectures.observeAll().first().isEmpty())
    }

    @Test
    fun softDeletedLectureMovesAudioToTrashAndRestoresIt() = runBlocking {
        val lecture = lectures.createRecording(null, "Restaurare", now = 5_000)
        val audio = files.playbackFile(lecture.id)
        audio.parentFile?.mkdirs()
        audio.writeBytes(byteArrayOf(1, 2, 3, 4))

        lectures.delete(lecture.id, now = 5_100)

        assertTrue(lectures.observeAll().first().isEmpty())
        assertTrue(lectures.observeTrash().first().any { it.id == lecture.id })
        assertTrue(!audio.exists())

        assertTrue(lectures.restore(lecture.id, now = 5_200))

        assertEquals("Restaurare", lectures.findById(lecture.id)?.title)
        assertTrue(lectures.observeTrash().first().none { it.id == lecture.id })
        assertTrue(audio.isFile)
        assertEquals(4, audio.length())

        files.deleteLectureFiles(lecture.id)
    }
}
