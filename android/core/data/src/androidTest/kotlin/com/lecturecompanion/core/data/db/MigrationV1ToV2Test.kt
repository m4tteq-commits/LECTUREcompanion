package com.lecturecompanion.core.data.db

import android.content.Context
import android.database.sqlite.SQLiteDatabase
import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.NoteKind
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

/**
 * Real 1 -> 3 migration: creates the Phase 1 SQLite file by hand, opens it with
 * Room + MIGRATION_1_2 + MIGRATION_2_3 and verifies both schema defaults and
 * existing data.
 */
@RunWith(AndroidJUnit4::class)
class MigrationV1ToV3Test {

    private val context: Context = ApplicationProvider.getApplicationContext()
    private val dbName = "migration-test.db"
    private lateinit var database: LectureCompanionDatabase

    @Before
    fun createVersion1Database() {
        context.deleteDatabase(dbName)
        val file = context.getDatabasePath(dbName)
        file.parentFile?.mkdirs()
        SQLiteDatabase.openOrCreateDatabase(file, null).use { db ->
            db.execSQL(
                "CREATE TABLE IF NOT EXISTS `courses` (`id` TEXT NOT NULL, `title` TEXT NOT NULL, " +
                    "`code` TEXT, `color_argb` INTEGER, `created_at` INTEGER NOT NULL, " +
                    "`updated_at` INTEGER NOT NULL, `rev` INTEGER NOT NULL, `deleted_at` INTEGER, PRIMARY KEY(`id`))",
            )
            db.execSQL(
                "CREATE TABLE IF NOT EXISTS `lectures` (`id` TEXT NOT NULL, `course_id` TEXT, " +
                    "`title` TEXT NOT NULL, `recorded_at` INTEGER NOT NULL, `duration_ms` INTEGER NOT NULL, " +
                    "`state` TEXT NOT NULL, `created_at` INTEGER NOT NULL, `updated_at` INTEGER NOT NULL, " +
                    "`rev` INTEGER NOT NULL, `deleted_at` INTEGER, PRIMARY KEY(`id`), " +
                    "FOREIGN KEY(`course_id`) REFERENCES `courses`(`id`) ON UPDATE NO ACTION ON DELETE SET NULL )",
            )
            db.execSQL("CREATE INDEX IF NOT EXISTS `index_lectures_course_id` ON `lectures` (`course_id`)")
            db.execSQL("CREATE INDEX IF NOT EXISTS `index_lectures_recorded_at` ON `lectures` (`recorded_at`)")
            db.execSQL(
                "CREATE TABLE IF NOT EXISTS `notes` (`id` TEXT NOT NULL, `lecture_id` TEXT NOT NULL, " +
                    "`body` TEXT NOT NULL, `timestamp_ms` INTEGER, `created_at` INTEGER NOT NULL, " +
                    "`updated_at` INTEGER NOT NULL, `rev` INTEGER NOT NULL, `deleted_at` INTEGER, " +
                    "PRIMARY KEY(`id`), FOREIGN KEY(`lecture_id`) REFERENCES `lectures`(`id`) " +
                    "ON UPDATE NO ACTION ON DELETE CASCADE )",
            )
            db.execSQL("CREATE INDEX IF NOT EXISTS `index_notes_lecture_id` ON `notes` (`lecture_id`)")
            db.execSQL(
                "CREATE TABLE IF NOT EXISTS `bookmarks` (`id` TEXT NOT NULL, `lecture_id` TEXT NOT NULL, " +
                    "`label` TEXT NOT NULL, `timestamp_ms` INTEGER NOT NULL, `created_at` INTEGER NOT NULL, " +
                    "`updated_at` INTEGER NOT NULL, `rev` INTEGER NOT NULL, `deleted_at` INTEGER, " +
                    "PRIMARY KEY(`id`), FOREIGN KEY(`lecture_id`) REFERENCES `lectures`(`id`) " +
                    "ON UPDATE NO ACTION ON DELETE CASCADE )",
            )
            db.execSQL("CREATE INDEX IF NOT EXISTS `index_bookmarks_lecture_id` ON `bookmarks` (`lecture_id`)")
            db.execSQL(
                "CREATE TABLE IF NOT EXISTS `recording_segments` (`id` TEXT NOT NULL, `lecture_id` TEXT NOT NULL, " +
                    "`segment_index` INTEGER NOT NULL, `start_ms` INTEGER NOT NULL, `end_ms` INTEGER NOT NULL, " +
                    "`size_bytes` INTEGER NOT NULL, `sha256` TEXT, `file_name` TEXT NOT NULL, " +
                    "`created_at` INTEGER NOT NULL, PRIMARY KEY(`id`), " +
                    "FOREIGN KEY(`lecture_id`) REFERENCES `lectures`(`id`) ON UPDATE NO ACTION ON DELETE CASCADE )",
            )
            db.execSQL(
                "CREATE UNIQUE INDEX IF NOT EXISTS `index_recording_segments_lecture_id_segment_index` " +
                    "ON `recording_segments` (`lecture_id`, `segment_index`)",
            )
            db.execSQL("CREATE TABLE IF NOT EXISTS room_master_table (id INTEGER PRIMARY KEY,identity_hash TEXT)")
            db.execSQL(
                "INSERT OR REPLACE INTO room_master_table (id,identity_hash) " +
                    "VALUES(42, 'b9c449c5a97bebab353acce701a7f1ae')",
            )
            db.execSQL(
                "INSERT INTO courses (id,title,code,color_argb,created_at,updated_at,rev,deleted_at) " +
                    "VALUES ('c1','Matematică','M1',NULL,1,1,1,NULL)",
            )
            db.execSQL(
                "INSERT INTO lectures (id,course_id,title,recorded_at,duration_ms,state,created_at,updated_at,rev,deleted_at) " +
                    "VALUES ('l1','c1','Curs vechi',10,5000,'RECORDED',10,10,1,NULL)",
            )
            db.execSQL(
                "INSERT INTO notes (id,lecture_id,body,timestamp_ms,created_at,updated_at,rev,deleted_at) " +
                    "VALUES ('n1','l1','Notă din faza 1',1000,10,10,1,NULL)",
            )
            db.execSQL(
                "INSERT INTO bookmarks (id,lecture_id,label,timestamp_ms,created_at,updated_at,rev,deleted_at) " +
                    "VALUES ('b1','l1','Marcaj vechi',2000,10,10,1,NULL)",
            )
            db.execSQL(
                "INSERT INTO recording_segments (id,lecture_id,segment_index,start_ms,end_ms,size_bytes,sha256,file_name,created_at) " +
                    "VALUES ('s1','l1',0,0,5000,12345,'oldhash','seg-0000.aac',10)",
            )
            db.execSQL("PRAGMA user_version = 1")
        }
    }

    @After
    fun tearDown() {
        if (::database.isInitialized) database.close()
        context.deleteDatabase(dbName)
    }

    @Test
    fun migrationKeepsDataAndAppliesDefaults() = runBlocking {
        database = Room.databaseBuilder(context, LectureCompanionDatabase::class.java, dbName)
            .addMigrations(MIGRATION_1_2, MIGRATION_2_3, MIGRATION_3_4)
            .allowMainThreadQueries()
            .build()

        val lecture = database.lectureDao().findById("l1")
        assertEquals("Curs vechi", lecture?.title)
        assertEquals(LectureState.RECORDED.name, lecture?.state)
        assertEquals(false, lecture?.interrupted)
        assertEquals(null, lecture?.syncedRev)
        assertEquals(null, lecture?.trashPath)

        val note = database.noteDao().observeByLecture("l1").first().single()
        assertEquals("Notă din faza 1", note.body)
        assertEquals(NoteKind.QUICK.name, note.kind)

        val bookmark = database.bookmarkDao().observeByLecture("l1").first().single()
        assertEquals(BookmarkType.FREE_NOTE.name, bookmark.type)

        val segment = database.recordingSegmentDao().findByLecture("l1").single()
        assertEquals("seg-0000.aac", segment.fileName)
        assertEquals("FINALIZED", segment.state)
        assertTrue(segment.sizeBytes == 12_345L)
        assertEquals(1L, segment.rev)
        assertEquals(null, segment.syncedRev)

        val course = database.courseDao().findById("c1")
        assertEquals("Matematică", course?.title)
        assertEquals(null, course?.professor)
        assertEquals(null, course?.syncedRev)

        assertTrue(database.syncOutboxDao().all().isEmpty())
        assertTrue(database.syncConflictDao().all().isEmpty())
        assertTrue(database.blobUploadDao().all().isEmpty())
        database.syncMetaDao().put("probe", "ok")
        assertEquals("ok", database.syncMetaDao().get("probe"))
    }
}
