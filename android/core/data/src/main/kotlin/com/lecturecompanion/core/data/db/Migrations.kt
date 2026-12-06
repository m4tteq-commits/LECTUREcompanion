package com.lecturecompanion.core.data.db

import androidx.room.migration.Migration
import androidx.sqlite.db.SupportSQLiteDatabase

/**
 * Additive migration from the Phase 1 foundation to the Phase 2 capture model.
 *
 * Defaults are explicit so existing rows remain valid without a destructive
 * rebuild: notes from Phase 1 become QUICK, bookmarks become FREE_NOTE and any
 * legacy segment is considered finalized.
 */
val MIGRATION_1_2 = object : Migration(1, 2) {
    override fun migrate(db: SupportSQLiteDatabase) {
        db.execSQL("ALTER TABLE courses ADD COLUMN professor TEXT")
        db.execSQL("ALTER TABLE courses ADD COLUMN semester TEXT")
        db.execSQL("ALTER TABLE lectures ADD COLUMN photo_path TEXT")
        db.execSQL("ALTER TABLE lectures ADD COLUMN playback_path TEXT")
        db.execSQL("ALTER TABLE lectures ADD COLUMN interrupted INTEGER NOT NULL DEFAULT 0")
        db.execSQL("ALTER TABLE notes ADD COLUMN kind TEXT NOT NULL DEFAULT 'QUICK'")
        db.execSQL("ALTER TABLE bookmarks ADD COLUMN type TEXT NOT NULL DEFAULT 'FREE_NOTE'")
        db.execSQL("ALTER TABLE recording_segments ADD COLUMN state TEXT NOT NULL DEFAULT 'FINALIZED'")
    }
}

/**
 * Phase 3 sync bookkeeping. No existing row is rewritten: `synced_rev` is NULL
 * for every old row, which deliberately marks it for the first push. The audio
 * directory is only moved to a local trash by the delete flow, never removed by
 * this migration.
 */
val MIGRATION_2_3 = object : Migration(2, 3) {
    override fun migrate(db: SupportSQLiteDatabase) {
        db.execSQL("ALTER TABLE courses ADD COLUMN synced_rev INTEGER")
        db.execSQL("ALTER TABLE lectures ADD COLUMN synced_rev INTEGER")
        db.execSQL("ALTER TABLE lectures ADD COLUMN trash_path TEXT")
        db.execSQL("ALTER TABLE notes ADD COLUMN synced_rev INTEGER")
        db.execSQL("ALTER TABLE bookmarks ADD COLUMN synced_rev INTEGER")
        db.execSQL("ALTER TABLE recording_segments ADD COLUMN rev INTEGER NOT NULL DEFAULT 1")
        db.execSQL("ALTER TABLE recording_segments ADD COLUMN synced_rev INTEGER")
        db.execSQL("ALTER TABLE recording_segments ADD COLUMN deleted_at INTEGER")

        db.execSQL(
            "CREATE TABLE IF NOT EXISTS sync_meta (" +
                "`key` TEXT NOT NULL, `value` TEXT NOT NULL, PRIMARY KEY(`key`))",
        )

        db.execSQL(
            "CREATE TABLE IF NOT EXISTS sync_outbox (" +
                "`op_id` TEXT NOT NULL, `entity_type` TEXT NOT NULL, `entity_id` TEXT NOT NULL, " +
                "`op` TEXT NOT NULL, `base_rev` INTEGER NOT NULL, `local_rev` INTEGER NOT NULL, " +
                "`created_at` INTEGER NOT NULL, `state` TEXT NOT NULL, `attempts` INTEGER NOT NULL, " +
                "`next_attempt_at` INTEGER NOT NULL, `last_error` TEXT, PRIMARY KEY(`op_id`))",
        )
        db.execSQL(
            "CREATE UNIQUE INDEX IF NOT EXISTS `index_sync_outbox_entity_type_entity_id` " +
                "ON `sync_outbox` (`entity_type`, `entity_id`)",
        )
        db.execSQL(
            "CREATE INDEX IF NOT EXISTS `index_sync_outbox_state` ON `sync_outbox` (`state`)",
        )

        db.execSQL(
            "CREATE TABLE IF NOT EXISTS sync_conflicts (" +
                "`entity_type` TEXT NOT NULL, `entity_id` TEXT NOT NULL, " +
                "`local_payload` TEXT NOT NULL, `server_payload` TEXT, " +
                "`server_rev` INTEGER NOT NULL, " +
                "`server_deleted` INTEGER NOT NULL DEFAULT 0, `created_at` INTEGER NOT NULL, " +
                "PRIMARY KEY(`entity_type`, `entity_id`))",
        )

        db.execSQL(
            "CREATE TABLE IF NOT EXISTS blob_uploads (" +
                "`sha256` TEXT NOT NULL, `entity_type` TEXT NOT NULL, `entity_id` TEXT NOT NULL, " +
                "`file_path` TEXT NOT NULL, `file_name` TEXT NOT NULL, `mime_type` TEXT NOT NULL, " +
                "`size_bytes` INTEGER NOT NULL, `upload_id` TEXT, `offset` INTEGER NOT NULL, " +
                "`state` TEXT NOT NULL, `attempts` INTEGER NOT NULL, " +
                "`next_attempt_at` INTEGER NOT NULL, `last_error` TEXT, " +
                "`created_at` INTEGER NOT NULL, `updated_at` INTEGER NOT NULL, PRIMARY KEY(`sha256`))",
        )
        db.execSQL(
            "CREATE INDEX IF NOT EXISTS `index_blob_uploads_state` ON `blob_uploads` (`state`)",
        )
        db.execSQL(
            "CREATE INDEX IF NOT EXISTS `index_blob_uploads_entity_type_entity_id` " +
                "ON `blob_uploads` (`entity_type`, `entity_id`)",
        )
    }
}

/**
 * Phase 3 download bookkeeping.
 *
 * Remote lectures carry the content-addressed audio id in the sync payload, but
 * until now the client had nowhere to keep it. These nullable columns are
 * additive: existing recordings keep a NULL `audio_sha256` and are still
 * uploaded from their local `blob_uploads` row.
 */
val MIGRATION_3_4 = object : Migration(3, 4) {
    override fun migrate(db: SupportSQLiteDatabase) {
        db.execSQL("ALTER TABLE lectures ADD COLUMN audio_sha256 TEXT")
        db.execSQL("ALTER TABLE lectures ADD COLUMN audio_size_bytes INTEGER")
        db.execSQL("ALTER TABLE lectures ADD COLUMN audio_mime_type TEXT")
    }
}

val MIGRATION_4_5 = object : Migration(4, 5) {
    override fun migrate(db: SupportSQLiteDatabase) {
        db.execSQL(
            "CREATE TABLE study_material_sync (id TEXT NOT NULL PRIMARY KEY, lectureId TEXT, kind TEXT, " +
                "title TEXT, createdAt INTEGER NOT NULL, sha256 TEXT, sizeBytes INTEGER NOT NULL, " +
                "rev INTEGER NOT NULL, deleted INTEGER NOT NULL, ready INTEGER NOT NULL)",
        )
        db.execSQL("CREATE INDEX index_study_material_sync_lectureId ON study_material_sync (lectureId)")
        db.execSQL("DELETE FROM sync_meta WHERE key = 'last_change_seq'")
    }
}
