package com.lecturecompanion.core.data.db

import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/**
 * Validates the exported Room schemas without an Android runtime.
 * Room 2.8 writes `schemas/<database class>/<version>.json` when KSP runs,
 * so this test fails loudly if schema export is accidentally disabled.
 */
class SchemaExportTest {

    private val schemaDir = File("schemas/com.lecturecompanion.core.data.db.LectureCompanionDatabase")

    @Test
    fun `version 3 schema is exported with capture and sync tables`() {
        val schemaFile = File(schemaDir, "3.json")
        assertTrue("Missing ${schemaFile.absolutePath}; is room.schemaLocation set?", schemaFile.isFile)

        val json = schemaFile.readText()
        assertTrue("schema must declare version 3", json.contains("\"version\": 3"))

        listOf(
            "courses",
            "lectures",
            "notes",
            "bookmarks",
            "recording_segments",
            "sync_outbox",
            "sync_conflicts",
            "sync_meta",
            "blob_uploads",
        ).forEach { table ->
            assertTrue("schema is missing table $table", json.contains("\"tableName\": \"$table\""))
        }
    }

    @Test
    fun `version 3 keeps capture columns and adds sync bookkeeping`() {
        val json = File(schemaDir, "3.json").readText()
        listOf(
            "professor",
            "semester",
            "photo_path",
            "playback_path",
            "interrupted",
            "kind",
            "type",
            "state",
            "rev",
            "synced_rev",
            "trash_path",
            "deleted_at",
            "updated_at",
            "op_id",
            "base_rev",
            "local_rev",
            "next_attempt_at",
            "upload_id",
            "offset",
            "local_payload",
            "server_payload",
            "server_deleted",
        ).forEach { column ->
            assertTrue("schema is missing column $column", json.contains("\"columnName\": \"$column\""))
        }
    }

    @Test
    fun `version 1 and 2 schemas are kept as migration sources`() {
        listOf("1", "2").forEach { version ->
            val schemaFile = File(schemaDir, "$version.json")
            assertTrue("Missing ${schemaFile.absolutePath}", schemaFile.isFile)
            assertTrue(schemaFile.readText().contains("\"version\": $version"))
        }
    }
}
