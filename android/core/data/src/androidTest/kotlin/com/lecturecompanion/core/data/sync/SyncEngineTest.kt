package com.lecturecompanion.core.data.sync

import android.content.Context
import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import com.lecturecompanion.core.data.db.BlobUploadEntity
import com.lecturecompanion.core.data.db.BookmarkEntity
import com.lecturecompanion.core.data.db.CourseEntity
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.db.LectureEntity
import com.lecturecompanion.core.data.db.NoteEntity
import com.lecturecompanion.core.data.db.RecordingSegmentEntity
import com.lecturecompanion.core.data.db.SyncOutboxEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.data.settings.SettingsRepository
import com.lecturecompanion.core.domain.AppSettings
import java.io.ByteArrayOutputStream
import java.io.File
import java.security.MessageDigest
import java.util.UUID
import kotlinx.coroutines.runBlocking
import org.json.JSONObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class SyncEngineTest {

    private lateinit var database: LectureCompanionDatabase
    private lateinit var files: RecordingFiles
    private lateinit var settings: FakeSettings
    private lateinit var tokens: FakeTokenStore
    private lateinit var api: FakeSyncApi
    private lateinit var engine: SyncEngine
    private var now = 1_000_000L
    private val lecturesToClean = mutableListOf<String>()

    @Before
    fun setUp() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        database = Room.inMemoryDatabaseBuilder(context, LectureCompanionDatabase::class.java)
            .allowMainThreadQueries()
            .build()
        files = RecordingFiles(context)
        settings = FakeSettings(
            AppSettings(
                serverUrl = "http://127.0.0.1:8080",
                serverPort = 8080,
                offlineOnly = false,
                syncOnWifiOnly = false,
                automaticSync = true,
            ),
        )
        tokens = FakeTokenStore("device-token")
        api = FakeSyncApi()
        engine = SyncEngine(
            context = context,
            database = database,
            settings = settings,
            files = files,
            tokens = tokens,
            api = api,
            clock = { now },
        )
    }

    @After
    fun tearDown() {
        database.close()
        lecturesToClean.forEach { files.deleteLectureFiles(it) }
    }

    @Test
    fun syncPushesMetadataAndResumesAudioUpload() = runBlocking {
        val lectureId = seedLectureWithAudio()
        val sha = files.sha256(files.playbackFile(lectureId))
        api.failAfterFirstChunk = true

        val first = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_OFFLINE, first.status)
        assertEquals(0, first.pendingOps)
        assertEquals(1, first.pendingBlobs)
        val pending = database.blobUploadDao().find(sha)
        assertNotNull(pending)
        assertEquals(8L * 1024 * 1024, pending!!.offset)
        assertNotNull(pending.uploadId)
        assertTrue(api.pushedOps.any { it.entityType == "course" })
        assertNotNull(database.courseDao().findAnyById("course-1")?.syncedRev)

        api.failAfterFirstChunk = false
        now += 10 * 60_000

        val second = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, second.status)
        assertEquals(0, second.pendingBlobs)
        val completed = database.blobUploadDao().find(sha)
        assertEquals(BlobUploadEntity.STATE_COMPLETED, completed?.state)
        assertEquals(true, api.uploads[sha]?.completed)
        assertNotNull(database.lectureDao().findAnyById(lectureId)?.syncedRev)

        val lectureOp = api.pushedOps.first { it.entityType == "lecture" }
        assertEquals(sha, JSONObject(lectureOp.payloadJson!!).getString("audio_sha256"))
    }

    @Test
    fun conflictKeepsBothVersionsAndKeepLocalRequeues() = runBlocking {
        database.courseDao().upsert(
            CourseEntity(
                id = "course-c",
                title = "Varianta locală",
                code = null,
                colorArgb = null,
                createdAt = now,
                updatedAt = now,
                rev = 2,
                syncedRev = 1,
            ),
        )
        api.conflictOnNextPush = true
        api.conflictRev = 5
        api.conflictJson = """{"id":"course-c","title":"Varianta server","rev":5}"""
        api.nextRev = 6

        val first = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, first.status)
        val conflict = database.syncConflictDao().find("course", "course-c")
        assertNotNull(conflict)
        assertTrue(conflict!!.localPayload.contains("Varianta locală"))
        assertTrue(conflict.serverPayload!!.contains("Varianta server"))
        assertEquals(
            SyncOutboxEntity.STATE_CONFLICT,
            database.syncOutboxDao().find("course", "course-c")?.state,
        )

        engine.resolveConflict("course", "course-c", keepLocal = true)

        val requeued = database.syncOutboxDao().find("course", "course-c")
        assertEquals(SyncOutboxEntity.STATE_PENDING, requeued?.state)
        assertEquals(5L, requeued?.baseRev)
        api.conflictOnNextPush = false
        now += 10 * 60_000

        val second = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, second.status)
        assertNull(database.syncConflictDao().find("course", "course-c"))
        assertEquals(6L, database.courseDao().findAnyById("course-c")?.syncedRev)
        assertEquals(5L, api.pushedOps.last { it.entityType == "course" }.baseRev)
    }

    @Test
    fun offlineKeepsLocalDataAndRetriesWhenServerReturns() = runBlocking {
        val lectureId = seedLectureWithAudio(uploadAudio = false)
        api.offline = true

        val first = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_OFFLINE, first.status)
        assertTrue(first.pendingOps > 0)
        assertNotNull(database.noteDao().findAnyById("note-1"))
        assertNotNull(database.syncOutboxDao().find("note", "note-1"))
        assertEquals(
            SyncEngine.STATUS_OFFLINE,
            database.syncMetaDao().get(SyncEngine.KEY_LAST_STATUS),
        )

        api.offline = false
        now += 10 * 60_000
        val second = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, second.status)
        assertTrue(database.syncOutboxDao().all().isEmpty())
        assertNotNull(database.noteDao().findAnyById("note-1")?.syncedRev)
        assertNotNull(database.lectureDao().findAnyById(lectureId)?.syncedRev)
    }

    @Test
    fun pullAppliesParentBeforeChildAndAdvancesCursor() = runBlocking {
        val courseJson =
            """{"id":"course-2","title":"Materie server","schema_version":1,"created_at":"2026-11-24T10:00:00.000Z","updated_at":"2026-11-24T10:00:00.000Z","rev":1}"""
        val lectureJson =
            """{"id":"lecture-2","course_id":"course-2","title":"Lecție server","recorded_at":"2026-11-24T10:00:00.000Z","state":"recorded","schema_version":1,"created_at":"2026-11-24T10:00:00.000Z","updated_at":"2026-11-24T10:00:00.000Z","rev":1}"""
        api.changesQueue += ChangesPage(
            nextSince = 2,
            hasMore = false,
            changes = listOf(
                ChangeDto(1, "course", "course-2", "upsert", 1, false, courseJson),
                ChangeDto(2, "lecture", "lecture-2", "upsert", 1, false, lectureJson),
            ),
        )

        val report = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, report.status)
        assertEquals("Materie server", database.courseDao().findAnyById("course-2")?.title)
        assertEquals("course-2", database.lectureDao().findAnyById("lecture-2")?.courseId)
        assertEquals(
            2L,
            database.syncMetaDao().get(SyncEngine.KEY_CURSOR)?.toLong(),
        )
    }

    @Test
    fun downloadsRemoteAudioAndVerifiesChecksum() = runBlocking {
        val bytes = ByteArray(200_000) { index -> ((index * 17) and 0xFF).toByte() }
        val sha = sha256Hex(bytes)
        api.blobs[sha] = bytes
        queueRemoteLecture(lectureId = "lecture-dl", sha = sha, size = bytes.size.toLong())

        val report = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, report.status)
        assertEquals(1, report.downloaded)
        val lecture = database.lectureDao().findAnyById("lecture-dl")!!
        val file = File(lecture.playbackPath!!)
        assertTrue(file.isFile)
        assertEquals(bytes.size.toLong(), file.length())
        assertEquals(sha, files.sha256(file))
        assertEquals(sha, lecture.audioSha256)
        assertTrue(!files.downloadPartFile("lecture-dl").exists())
        lecturesToClean += "lecture-dl"
    }

    @Test
    fun resumesDownloadFromPartialFileAtServerOffset() = runBlocking {
        val bytes = ByteArray(150_000) { index -> ((index * 7) and 0xFF).toByte() }
        val sha = sha256Hex(bytes)
        api.blobs[sha] = bytes
        queueRemoteLecture(lectureId = "lecture-resume", sha = sha, size = bytes.size.toLong())

        val part = files.downloadPartFile("lecture-resume")
        part.parentFile?.mkdirs()
        part.writeBytes(bytes.copyOfRange(0, 60_000))

        val report = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, report.status)
        assertEquals(1, report.downloaded)
        assertEquals(60_000L, api.lastDownloadOffset)
        assertEquals(sha, files.sha256(files.playbackFile("lecture-resume")))
        lecturesToClean += "lecture-resume"
    }

    @Test
    fun interruptedDownloadKeepsPartAndNextSyncResumes() = runBlocking {
        val bytes = ByteArray(120_000) { index -> ((index * 3) and 0xFF).toByte() }
        val sha = sha256Hex(bytes)
        api.blobs[sha] = bytes
        api.interruptDownloadAfter = 40_000
        queueRemoteLecture(lectureId = "lecture-cut", sha = sha, size = bytes.size.toLong())

        val first = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_OFFLINE, first.status)
        assertEquals(0, first.downloaded)
        assertNull(database.lectureDao().findAnyById("lecture-cut")?.playbackPath)
        assertEquals(40_000L, files.downloadPartFile("lecture-cut").length())

        now += 10 * 60_000
        val second = engine.syncNow(manual = true)

        assertEquals(SyncEngine.STATUS_SUCCESS, second.status)
        assertEquals(1, second.downloaded)
        assertEquals(40_000L, api.lastDownloadOffset)
        assertEquals(sha, files.sha256(files.playbackFile("lecture-cut")))
        lecturesToClean += "lecture-cut"
    }

    @Test
    fun corruptedDownloadIsNotAttachedAsPlayback() = runBlocking {
        val expected = ByteArray(80_000) { index -> ((index * 5) and 0xFF).toByte() }
        val sha = sha256Hex(expected)
        api.blobs[sha] = ByteArray(expected.size) { 0x42 }
        queueRemoteLecture(lectureId = "lecture-bad", sha = sha, size = expected.size.toLong())

        val report = engine.syncNow(manual = true)

        assertEquals(0, report.downloaded)
        assertNull(database.lectureDao().findAnyById("lecture-bad")?.playbackPath)
        assertTrue(!files.playbackFile("lecture-bad").exists())
        assertTrue(!files.downloadPartFile("lecture-bad").exists())
        lecturesToClean += "lecture-bad"
    }

    private suspend fun queueRemoteLecture(lectureId: String, sha: String, size: Long) {
        val payload =
            """{"id":"$lectureId","course_id":null,"title":"Lecție descărcată",""" +
                """"recorded_at":"2026-11-24T10:00:00.000Z","state":"recorded",""" +
                """"duration_ms":90000,"audio_sha256":"$sha","audio_size_bytes":$size,""" +
                """"audio_mime_type":"audio/mp4","schema_version":1,""" +
                """"created_at":"2026-11-24T10:00:00.000Z",""" +
                """"updated_at":"2026-11-24T10:00:00.000Z","rev":1}"""
        api.changesQueue += ChangesPage(
            nextSince = 1,
            hasMore = false,
            changes = listOf(
                ChangeDto(1, "lecture", lectureId, "upsert", 1, false, payload),
            ),
        )
    }

    private fun sha256Hex(bytes: ByteArray): String =
        MessageDigest.getInstance("SHA-256").digest(bytes)
            .joinToString("") { "%02x".format(it.toInt() and 0xFF) }

    private suspend fun seedLectureWithAudio(uploadAudio: Boolean = true): String {
        val lectureId = "lecture-1"
        database.courseDao().upsert(
            CourseEntity(
                id = "course-1",
                title = "Materie",
                code = "M1",
                colorArgb = null,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )

        val playback = files.playbackFile(lectureId)
        playback.parentFile?.mkdirs()
        if (uploadAudio) {
            val bytes = ByteArray(9 * 1024 * 1024) { index -> ((index * 31) and 0xFF).toByte() }
            playback.writeBytes(bytes)
        }

        database.lectureDao().upsert(
            LectureEntity(
                id = lectureId,
                courseId = "course-1",
                title = "Lecție",
                recordedAt = now,
                durationMs = 60_000,
                state = "RECORDED",
                playbackPath = if (uploadAudio) playback.absolutePath else null,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        database.noteDao().upsert(
            NoteEntity(
                id = "note-1",
                lectureId = lectureId,
                body = "Notă locală",
                timestampMs = 1_000,
                kind = "QUICK",
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        database.bookmarkDao().upsert(
            BookmarkEntity(
                id = "bookmark-1",
                lectureId = lectureId,
                label = "Important",
                type = "IMPORTANT",
                timestampMs = 2_000,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        database.recordingSegmentDao().upsert(
            RecordingSegmentEntity(
                id = "segment-1",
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
        lecturesToClean += lectureId
        return lectureId
    }
}

private class FakeSettings(var value: AppSettings) : SettingsRepository {
    override fun load(): AppSettings = value
    override fun save(settings: AppSettings) {
        value = settings
    }
}

private class FakeTokenStore(var tokenValue: String? = null) : TokenStore {
    private var secret: String? = null

    override fun token(): String? = tokenValue

    override fun saveToken(token: String) {
        tokenValue = token
    }

    override fun clearToken() {
        tokenValue = null
    }

    override fun pairingSecret(): String? = secret

    override fun savePairingSecret(secret: String) {
        this.secret = secret
    }

    override fun clearPairingSecret() {
        secret = null
    }
}

private class UploadState(val uploadId: String, val sha256: String, val expectedSize: Long) {
    var offset: Long = 0
    val bytes = ByteArrayOutputStream()
    var completed: Boolean = false
}

private class FakeSyncApi : SyncApi {
    var offline = false
    var conflictOnNextPush = false
    var conflictRev = 0L
    var conflictJson: String? = null
    var failAfterFirstChunk = false
    var nextRev = 1L
    var sequence = 1L

    val pushedOps = mutableListOf<PushOpDto>()
    val uploads = mutableMapOf<String, UploadState>()
    val changesQueue = ArrayDeque<ChangesPage>()

    val blobs = mutableMapOf<String, ByteArray>()
    var lastDownloadOffset: Long? = null
    var interruptDownloadAfter: Long? = null

    override suspend fun downloadBlob(
        baseUrl: String,
        token: String,
        sha256: String,
        targetFile: File,
        offset: Long,
        pin: String?,
    ): DownloadResult {
        if (offline) throw NetworkException("server offline")
        lastDownloadOffset = offset
        val data = blobs[sha256] ?: throw ApiException("blob.not_found", "missing", 404, "")
        if (offset > data.size) throw ApiException("blob.range_invalid", "bad range", 416, "")
        val interrupt = interruptDownloadAfter
        interruptDownloadAfter = null
        val end = if (interrupt != null) {
            (offset + interrupt).coerceAtMost(data.size.toLong())
        } else {
            data.size.toLong()
        }
        targetFile.parentFile?.mkdirs()
        targetFile.appendBytes(data.copyOfRange(offset.toInt(), end.toInt()))
        if (interrupt != null && end < data.size) {
            throw NetworkException("connection reset during download")
        }
        return DownloadResult(
            bytesWritten = end - offset,
            totalBytes = data.size.toLong(),
            resumed = offset > 0,
        )
    }

    override suspend fun redeem(
        baseUrl: String,
        code: String,
        deviceName: String,
        appVersion: String,
        pin: String?,
    ): RedeemResponse = error("not used")

    override suspend fun issueToken(
        baseUrl: String,
        pairingId: String,
        pairingSecret: String,
        pin: String?,
    ): TokenResponse = error("not used")

    override suspend fun testConnection(baseUrl: String, pin: String?): String = "ok"

    override suspend fun status(baseUrl: String, token: String, pin: String?): SyncStatusDto =
        SyncStatusDto(
            protocolVersion = 1,
            latestChangeSeq = sequence,
            maxChunkBytes = 8L * 1024 * 1024,
            maxPushOps = 500,
            maxBlobBytes = 4L * 1024 * 1024 * 1024,
            blobFreeBytes = 0,
            blobUsedBytes = 0,
        )

    override suspend fun push(
        baseUrl: String,
        token: String,
        ops: List<PushOpDto>,
        idempotencyKey: String,
        pin: String?,
    ): PushResponseDto {
        if (offline) throw NetworkException("server offline")
        val results = ops.map { op ->
            if (conflictOnNextPush) {
                conflictOnNextPush = false
                PushResultDto(
                    opId = op.opId,
                    status = "conflict",
                    rev = conflictRev,
                    changeSeq = null,
                    currentJson = conflictJson,
                    detail = "base_rev conflict",
                    currentDeleted = false,
                )
            } else {
                pushedOps += op
                val rev = nextRev++
                val seq = sequence++
                PushResultDto(
                    opId = op.opId,
                    status = "applied",
                    rev = rev,
                    changeSeq = seq,
                    currentJson = null,
                    detail = null,
                    currentDeleted = false,
                )
            }
        }
        return PushResponseDto(serverTime = null, results = results)
    }

    override suspend fun changes(
        baseUrl: String,
        token: String,
        since: Long,
        limit: Int,
        pin: String?,
    ): ChangesPage {
        if (offline) throw NetworkException("server offline")
        return if (changesQueue.isEmpty()) {
            ChangesPage(nextSince = since, hasMore = false, changes = emptyList())
        } else {
            changesQueue.removeFirst()
        }
    }

    override suspend fun createUpload(
        baseUrl: String,
        token: String,
        sha256: String,
        sizeBytes: Long,
        mimeType: String,
        filename: String,
        pin: String?,
    ): UploadCreateResult {
        if (offline) throw NetworkException("server offline")
        val existing = uploads[sha256]
        if (existing != null) {
            return UploadCreateResult.Session(
                UploadSessionDto(
                    uploadId = existing.uploadId,
                    offset = existing.offset,
                    chunkSize = 8L * 1024 * 1024,
                    expiresAt = null,
                ),
            )
        }

        val state = UploadState(UUID.randomUUID().toString(), sha256, sizeBytes)
        uploads[sha256] = state
        return UploadCreateResult.Session(
            UploadSessionDto(
                uploadId = state.uploadId,
                offset = 0,
                chunkSize = 8L * 1024 * 1024,
                expiresAt = null,
            ),
        )
    }

    override suspend fun uploadChunk(
        baseUrl: String,
        token: String,
        uploadId: String,
        offset: Long,
        bytes: ByteArray,
        pin: String?,
    ): Long {
        if (offline) throw NetworkException("server offline")
        val state = uploads.values.firstOrNull { it.uploadId == uploadId }
            ?: throw ApiException("blob.upload_not_found", "missing", 404, "")
        if (state.offset != offset) {
            throw OffsetMismatchException(state.offset)
        }
        if (failAfterFirstChunk && state.offset >= 8L * 1024 * 1024) {
            throw NetworkException("connection reset after first chunk")
        }

        state.bytes.write(bytes)
        state.offset += bytes.size
        return state.offset
    }

    override suspend fun completeUpload(
        baseUrl: String,
        token: String,
        uploadId: String,
        pin: String?,
    ): BlobCompleteDto {
        if (offline) throw NetworkException("server offline")
        val state = uploads.values.firstOrNull { it.uploadId == uploadId }
            ?: throw ApiException("blob.upload_not_found", "missing", 404, "")
        val actual = MessageDigest.getInstance("SHA-256").digest(state.bytes.toByteArray())
            .joinToString("") { "%02x".format(it.toInt() and 0xFF) }
        if (actual != state.sha256 || state.offset != state.expectedSize) {
            throw ApiException("blob.checksum_mismatch", "checksum", 422, "")
        }
        state.completed = true
        return BlobCompleteDto(state.sha256, true, state.offset)
    }

    override suspend fun revokeSelf(baseUrl: String, token: String, pin: String?) {
        if (offline) throw NetworkException("server offline")
    }

    override suspend fun rotateToken(
        baseUrl: String,
        token: String,
        pin: String?,
    ): TokenResponse = TokenResponse(
        status = null,
        deviceId = "device",
        token = "new-token",
        scopes = listOf("sync:read"),
        serverTime = null,
    )
}
