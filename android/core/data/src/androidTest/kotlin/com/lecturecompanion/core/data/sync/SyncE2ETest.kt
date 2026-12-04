package com.lecturecompanion.core.data.sync

import android.content.Context
import android.os.Build
import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.lecturecompanion.core.data.db.BookmarkEntity
import com.lecturecompanion.core.data.db.CourseEntity
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.db.LectureEntity
import com.lecturecompanion.core.data.db.MIGRATION_1_2
import com.lecturecompanion.core.data.db.MIGRATION_2_3
import com.lecturecompanion.core.data.db.MIGRATION_3_4
import com.lecturecompanion.core.data.db.NoteEntity
import com.lecturecompanion.core.data.db.RecordingSegmentEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.data.settings.SettingsRepository
import com.lecturecompanion.core.domain.AppSettings
import com.lecturecompanion.core.domain.UuidV7
import java.net.HttpURLConnection
import java.net.URL
import java.util.UUID
import kotlinx.coroutines.runBlocking
import org.json.JSONObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

/**
 * Real end-to-end transfer against the local API on the emulator host.
 *
 * Start the server with scripts/run-phase3-e2e.ps1 (or the equivalent env
 * variables). The test uses the real HttpSyncApi, the real Keystore token store
 * and a file-backed Room database; only settings are kept in memory.
 *
 * 10.0.2.2 is the emulator's alias for the host loopback, not a production
 * address. The address is supplied here as test configuration.
 */
@RunWith(AndroidJUnit4::class)
class SyncE2ETest {

    private lateinit var context: Context
    private lateinit var database: LectureCompanionDatabase
    private lateinit var files: RecordingFiles
    private lateinit var settings: MutableSettings
    private lateinit var tokens: DeviceTokenStore
    private lateinit var engine: SyncEngine
    private var now = System.currentTimeMillis()
    private lateinit var dbName: String
    private val lectureIds = mutableListOf<String>()

    @Before
    fun setUp() = runBlocking {
        context = ApplicationProvider.getApplicationContext()
        grantLocalNetworkAccess()
        dbName = "e2e-${UUID.randomUUID()}.db"
        database = Room.databaseBuilder(context, LectureCompanionDatabase::class.java, dbName)
            .addMigrations(MIGRATION_1_2, MIGRATION_2_3, MIGRATION_3_4)
            .allowMainThreadQueries()
            .build()
        files = RecordingFiles(context)
        settings = MutableSettings(
            AppSettings(
                serverUrl = BASE_URL,
                serverPort = 5199,
                offlineOnly = false,
                syncOnWifiOnly = false,
                automaticSync = true,
            ),
        )
        tokens = DeviceTokenStore(context)
        tokens.clearToken()
        tokens.clearPairingSecret()
        engine = SyncEngine(
            context = context,
            database = database,
            settings = settings,
            files = files,
            tokens = tokens,
            api = HttpSyncApi(),
            clock = { now },
        )
        healthCheck()
    }

    @After
    fun tearDown() = runBlocking {
        runCatching { engine.unpair() }
        tokens.clearToken()
        tokens.clearPairingSecret()
        database.close()
        context.deleteDatabase(dbName)
        lectureIds.forEach { files.deleteLectureFiles(it) }
    }

    @Test
    fun realUploadThenOfflineQueueThenRetry() = runBlocking {
        val courseId = UuidV7.generate(now)
        val lectureId = UuidV7.generate(now)
        val noteId = UuidV7.generate(now)
        val bookmarkId = UuidV7.generate(now)
        val segmentId = UuidV7.generate(now)
        lectureIds += lectureId
        val suffix = UUID.randomUUID().toString().take(8)

        database.courseDao().upsert(
            CourseEntity(
                id = courseId,
                title = "E2E $suffix",
                code = "E2E",
                colorArgb = null,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        val playback = files.playbackFile(lectureId)
        playback.parentFile?.mkdirs()
        val audioBytes = ByteArray(2 * 1024 * 1024) { index -> ((index * 17) and 0xFF).toByte() }
        playback.writeBytes(audioBytes)
        val audioSha = files.sha256(playback)

        database.lectureDao().upsert(
            LectureEntity(
                id = lectureId,
                courseId = courseId,
                title = "Lecție E2E $suffix",
                recordedAt = now,
                durationMs = 60_000,
                state = "RECORDED",
                playbackPath = playback.absolutePath,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        database.noteDao().upsert(
            NoteEntity(
                id = noteId,
                lectureId = lectureId,
                body = "Notă E2E $suffix",
                timestampMs = 12_000,
                kind = "QUICK",
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        database.bookmarkDao().upsert(
            BookmarkEntity(
                id = bookmarkId,
                lectureId = lectureId,
                label = "Bookmark E2E",
                type = "EXAM",
                timestampMs = 13_000,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        database.recordingSegmentDao().upsert(
            RecordingSegmentEntity(
                id = segmentId,
                lectureId = lectureId,
                index = 0,
                startMs = 0,
                endMs = 60_000,
                sizeBytes = 1_000,
                sha256 = "0".repeat(64),
                fileName = "seg-0000.aac",
                state = "FINALIZED",
                createdAt = now,
            ),
        )

        pairDevice()

        val report = engine.syncNow(manual = true)
        assertEquals("sync failed: ${report.message}", SyncEngine.STATUS_SUCCESS, report.status)
        assertEquals(0, report.pendingOps)
        assertEquals(0, report.pendingBlobs)

        val deviceToken = tokens.token()
        assertNotNull(deviceToken)
        val changes = deviceGet(
            "/api/v1/sync/changes?since=0&limit=500",
            deviceToken!!,
        )
        val changesArray = changes.getJSONArray("changes")
        val entityIds = mutableSetOf<String>()
        val entityTypes = mutableSetOf<String>()
        var lecturePayload: JSONObject? = null
        for (index in 0 until changesArray.length()) {
            val change = changesArray.getJSONObject(index)
            entityIds += change.getString("entity_id")
            entityTypes += change.getString("entity_type")
            if (change.getString("entity_id") == lectureId &&
                !change.isNull("payload")
            ) {
                lecturePayload = change.getJSONObject("payload")
            }
        }

        assertTrue("course missing on server", courseId in entityIds)
        assertTrue("lecture missing on server", lectureId in entityIds)
        assertTrue("note missing on server", noteId in entityIds)
        assertTrue("bookmark missing on server", bookmarkId in entityIds)
        assertTrue("segment missing on server", segmentId in entityIds)
        assertTrue(entityTypes.containsAll(listOf("course", "lecture", "note", "bookmark", "recording_segment")))
        assertEquals(audioSha, lecturePayload?.optString("audio_sha256"))

        val meta = deviceGet("/api/v1/blobs/$audioSha/meta", deviceToken)
        assertEquals(2 * 1024 * 1024L, meta.getLong("size_bytes"))

        // Real offline behavior: an unused host port makes the API unreachable.
        settings.value = settings.value.copy(serverUrl = "http://10.0.2.2:59999")
        val offlineNoteId = UuidV7.generate(now)
        database.noteDao().upsert(
            NoteEntity(
                id = offlineNoteId,
                lectureId = lectureId,
                body = "Notă offline $suffix",
                timestampMs = 14_000,
                kind = "QUICK",
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )

        val offline = engine.syncNow(manual = true)
        assertEquals(SyncEngine.STATUS_OFFLINE, offline.status)
        assertNotNull(database.noteDao().findAnyById(offlineNoteId))
        assertTrue(offline.pendingOps > 0)

        settings.value = settings.value.copy(serverUrl = BASE_URL)
        now += 10 * 60_000
        val retry = engine.syncNow(manual = true)
        assertEquals("retry failed: ${retry.message}", SyncEngine.STATUS_SUCCESS, retry.status)

        val after = deviceGet("/api/v1/sync/changes?since=0&limit=500", deviceToken)
        val afterArray = after.getJSONArray("changes")
        var offlineNoteFound = false
        for (index in 0 until afterArray.length()) {
            if (afterArray.getJSONObject(index).getString("entity_id") == offlineNoteId) {
                offlineNoteFound = true
            }
        }
        assertTrue("offline note was not uploaded after retry", offlineNoteFound)
        assertNotNull(database.noteDao().findAnyById(offlineNoteId)?.syncedRev)
    }

    private suspend fun pairDevice() {
        val created = adminPost(
            "/api/v1/admin/pairing-codes",
            JSONObject()
                .put("label", "Emulator E2E")
                .put("expires_in_seconds", 600),
        )
        val pairingId = created.getString("pairing_id")
        val code = created.getString("code")

        val pending = engine.pair(BASE_URL, code, "Emulator E2E")
        assertTrue("pairing did not reach pending: $pending", pending is PairingReport.Pending)

        adminPost(
            "/api/v1/admin/pairing-codes/$pairingId/approve",
            JSONObject().put(
                "scopes",
                org.json.JSONArray(
                    listOf("sync:read", "sync:write", "blob:read", "blob:write"),
                ),
            ),
        )

        val paired = engine.checkPairing()
        assertTrue("pairing not approved: $paired", paired is PairingReport.Paired)
    }

    /**
     * The instrumentation APK inherits the library's compileSdk (37) rather than
     * the app's targetSdk (36), so Android 17's local-network gate applies.
     * Without this grant, TCP connections to 10.0.2.2 time out.
     */
    private fun grantLocalNetworkAccess() {
        if (Build.VERSION.SDK_INT < 37) return
        val instrumentation = InstrumentationRegistry.getInstrumentation()
        instrumentation.uiAutomation.grantRuntimePermission(
            instrumentation.targetContext.packageName,
            "android.permission.ACCESS_LOCAL_NETWORK",
        )
    }

    private fun healthCheck() {
        val response = http("GET", "$BASE_URL/healthz", null, null)
        assertEquals("server not running at $BASE_URL: ${response.second}", 200, response.first)
    }

    private fun adminPost(path: String, body: JSONObject): JSONObject {
        val response = http("POST", "$BASE_URL$path", body, ADMIN_TOKEN)
        assertTrue("admin $path failed: ${response.first} ${response.second}", response.first in 200..299)
        return if (response.second.isBlank()) JSONObject() else JSONObject(response.second)
    }

    private fun deviceGet(path: String, token: String): JSONObject {
        val response = http("GET", "$BASE_URL$path", null, token)
        assertEquals("GET $path failed: ${response.second}", 200, response.first)
        return JSONObject(response.second)
    }

    private fun http(
        method: String,
        url: String,
        body: JSONObject?,
        token: String?,
    ): Pair<Int, String> {
        val connection = URL(url).openConnection() as HttpURLConnection
        connection.requestMethod = method
        connection.connectTimeout = 15_000
        connection.readTimeout = 30_000
        connection.setRequestProperty("X-Protocol-Version", "1")
        if (token != null) {
            connection.setRequestProperty("Authorization", "Bearer $token")
        }
        if (body != null) {
            connection.doOutput = true
            connection.setRequestProperty("Content-Type", "application/json")
            connection.outputStream.use { it.write(body.toString().toByteArray()) }
        }
        val status = connection.responseCode
        val text = (if (status in 200..299) connection.inputStream else connection.errorStream)
            ?.bufferedReader()
            ?.use { it.readText() }
            .orEmpty()
        connection.disconnect()
        return status to text
    }

    private class MutableSettings(var value: AppSettings) : SettingsRepository {
        override fun load(): AppSettings = value
        override fun save(settings: AppSettings) {
            value = settings
        }
    }

    private companion object {
        const val BASE_URL = "http://10.0.2.2:5199"
        const val ADMIN_TOKEN = "e2e-admin-token-0123456789abcdef"
    }
}
