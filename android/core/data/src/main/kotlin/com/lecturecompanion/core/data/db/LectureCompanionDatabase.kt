package com.lecturecompanion.core.data.db

import android.content.Context
import androidx.room.Database
import androidx.room.Room
import androidx.room.RoomDatabase

@Database(
    entities = [
        CourseEntity::class,
        LectureEntity::class,
        NoteEntity::class,
        BookmarkEntity::class,
        RecordingSegmentEntity::class,
        SyncOutboxEntity::class,
        SyncConflictEntity::class,
        SyncMetaEntity::class,
        BlobUploadEntity::class,
        StudyMaterialEntity::class,
    ],
    version = 5,
    exportSchema = true,
)
abstract class LectureCompanionDatabase : RoomDatabase() {
    abstract fun courseDao(): CourseDao
    abstract fun lectureDao(): LectureDao
    abstract fun noteDao(): NoteDao
    abstract fun bookmarkDao(): BookmarkDao
    abstract fun recordingSegmentDao(): RecordingSegmentDao
    abstract fun syncOutboxDao(): SyncOutboxDao
    abstract fun syncConflictDao(): SyncConflictDao
    abstract fun syncMetaDao(): SyncMetaDao
    abstract fun blobUploadDao(): BlobUploadDao
    abstract fun studyMaterialDao(): StudyMaterialDao

    companion object {
        const val NAME = "lecturecompanion.db"

        fun build(context: Context): LectureCompanionDatabase =
            Room.databaseBuilder(context, LectureCompanionDatabase::class.java, NAME)
                // Migrations are mandatory from version 2 onwards. Destructive
                // migration is intentionally NOT enabled: local notes must survive.
                .addMigrations(MIGRATION_1_2, MIGRATION_2_3, MIGRATION_3_4, MIGRATION_4_5)
                .build()
    }
}
