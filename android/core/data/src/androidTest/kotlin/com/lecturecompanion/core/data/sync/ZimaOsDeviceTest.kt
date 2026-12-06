package com.lecturecompanion.core.data.sync

import android.content.Context
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaMetadataRetriever
import android.media.MediaMuxer
import android.graphics.pdf.PdfRenderer
import android.os.Build
import android.os.Bundle
import android.os.ParcelFileDescriptor
import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.lecturecompanion.core.data.db.BlobUploadEntity
import com.lecturecompanion.core.data.db.BookmarkEntity
import com.lecturecompanion.core.data.db.CourseEntity
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.db.LectureEntity
import com.lecturecompanion.core.data.db.MIGRATION_1_2
import com.lecturecompanion.core.data.db.MIGRATION_2_3
import com.lecturecompanion.core.data.db.MIGRATION_3_4
import com.lecturecompanion.core.data.db.MIGRATION_4_5
import com.lecturecompanion.core.data.db.NoteEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.data.settings.SettingsRepository
import com.lecturecompanion.core.domain.AppSettings
import com.lecturecompanion.core.domain.UuidV7
import java.io.File
import java.security.KeyStore
import java.util.UUID
import kotlin.math.PI
import kotlin.math.sin
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import org.json.JSONObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assume
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

/**
 * Real ZimaOS end-to-end run on a physical device.
 *
 * Configured entirely through instrumentation arguments, so no host, port or
 * pin is compiled into production code:
 *
 *   -e lc.server https://<host>:<port>
 *   -e lc.pin    <CA SPKI SHA-256, hex>
 *   -e lc.code   <one-time pairing code created by the admin>
 *
 * The pairing approval is performed outside the test (admin API/SSH) while the
 * test polls; the test can never approve itself.
 */
@RunWith(AndroidJUnit4::class)
class ZimaOsDeviceTest {

    private val args = InstrumentationRegistry.getArguments()
    private val server = args.getString("lc.server").orEmpty()
    private val pin = args.getString("lc.pin").orEmpty()
    private val code = args.getString("lc.code").orEmpty()
    private val serverPort = server.substringAfterLast(':').trimEnd('/').toIntOrNull() ?: 18443

    private lateinit var context: Context
    private lateinit var database: LectureCompanionDatabase
    private lateinit var files: RecordingFiles
    private lateinit var settings: MutableSettings
    private lateinit var tokens: DeviceTokenStore
    private lateinit var engine: SyncEngine
    private lateinit var dbName: String
    private var now = System.currentTimeMillis()
    private val lectureIds = mutableListOf<String>()
    private val extraDbNames = mutableListOf<String>()

    @Before
    fun setUp() {
        // Skipped during the regular emulator suite; the ZimaOS run passes
        // these values explicitly with -e.
        Assume.assumeTrue("missing -e lc.server", server.startsWith("https://"))
        Assume.assumeTrue("missing -e lc.pin", pin.length == 64)
        Assume.assumeTrue("missing -e lc.code", code.isNotBlank())
        context = ApplicationProvider.getApplicationContext()
        grantLocalNetworkAccess()
        dbName = "zima-${UUID.randomUUID()}.db"
        extraDbNames += dbName
        database = buildDatabase(dbName)
        files = RecordingFiles(context)
        settings = MutableSettings(
            AppSettings(
                serverUrl = server,
                serverPort = serverPort,
                offlineOnly = false,
                syncOnWifiOnly = false,
                automaticSync = true,
                tlsPinSha256 = pin,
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
    }

    @After
    fun tearDown() {
        if (!this::tokens.isInitialized) return
        tokens.clearToken()
        tokens.clearPairingSecret()
        database.close()
        extraDbNames.forEach { context.deleteDatabase(it) }
        lectureIds.forEach { files.deleteLectureFiles(it) }
    }

    @Test
    fun fullFlow() = runBlocking {
        val suffix = UUID.randomUUID().toString().take(8)
        val courseId = UuidV7.generate(now)
        val lectureId = UuidV7.generate(now + 1)
        val noteId = UuidV7.generate(now + 2)
        val offlineNoteId = UuidV7.generate(now + 3)
        val verifyWindows = args.getString("lc.windowsRoundTrip") == "1"
        val verifyStudy = args.getString("lc.studyMaterials") == "1"
        lectureIds += lectureId

        // ---- 1. Pairing requires an explicit external approval -------------
        val pending = engine.pair(server, code, "Xiaomi 14 $suffix")
        assertTrue("pairing did not start: $pending", pending is PairingReport.Pending)
        assertNull("token must not exist before approval", tokens.token())

        var paired: PairingReport? = null
        for (attempt in 1..180) {
            paired = engine.checkPairing()
            if (paired is PairingReport.Paired) break
            delay(1_000)
        }
        assertTrue("pairing was not approved: $paired", paired is PairingReport.Paired)
        val token = tokens.token()
        assertNotNull("device token missing after approval", token)
        assertTrue(token!!.length >= 32)

        val prefs = context.getSharedPreferences("lecturecompanion_secure", Context.MODE_PRIVATE)
        val stored = prefs.getString("device_token", null)
        assertNotNull(stored)
        assertTrue("token stored in plaintext", stored != token)
        val keyStore = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        assertTrue(keyStore.containsAlias("lecturecompanion_device_credentials"))

        // ---- 2. TLS with the CA pin; a wrong pin is rejected ---------------
        val api = HttpSyncApi()
        val status = api.status(server, token, pin)
        assertTrue(status.latestChangeSeq >= 0)

        var wrongPinRejected = false
        try {
            api.status(server, token, "00".repeat(32))
        } catch (error: Exception) {
            wrongPinRejected = true
        }
        assertTrue("a wrong certificate pin was accepted", wrongPinRejected)

        // ---- 3. Push a note over TLS --------------------------------------
        database.courseDao().upsert(
            CourseEntity(
                id = courseId,
                title = "ZimaOS $suffix",
                code = "Z3",
                colorArgb = null,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        val audioFile = files.playbackFile(lectureId)
        audioFile.parentFile?.mkdirs()
        val audioBytes = writeM4a(audioFile, durationMs = 2_000)
        val audioSha = sha256Hex(audioBytes)
        database.lectureDao().upsert(
            LectureEntity(
                id = lectureId,
                courseId = courseId,
                title = "Lecție ZimaOS $suffix",
                recordedAt = now,
                durationMs = 2_000,
                state = "RECORDED",
                playbackPath = audioFile.absolutePath,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        database.noteDao().upsert(
            NoteEntity(
                id = noteId,
                lectureId = lectureId,
                body = "Notă sincronizată cu ZimaOS",
                timestampMs = 500,
                kind = "QUICK",
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )

        if (verifyWindows) {
            database.bookmarkDao().upsert(BookmarkEntity(
                id = UuidV7.generate(now + 4), lectureId = lectureId, label = "LC080 Android bookmark",
                timestampMs = 750, createdAt = now, updatedAt = now,
            ))
        }
        val firstSync = engine.syncNow(manual = true)
        assertEquals("first sync failed: ${firstSync.message}", SyncEngine.STATUS_SUCCESS, firstSync.status)
        assertTrue("no metadata pushed", firstSync.pushed >= 1)
        assertEquals("audio was not uploaded", 1, firstSync.uploaded)
        assertNotNull(database.noteDao().findAnyById(noteId)?.syncedRev)
        assertEquals(BlobUploadEntity.STATE_COMPLETED, database.blobUploadDao().find(audioSha)?.state)

        val afterPush = api.changes(server, token, 0, 500, pin)
        assertTrue(afterPush.changes.any { it.entityId == noteId })
        val lectureChange = afterPush.changes.last { it.entityType == "lecture" && it.entityId == lectureId }
        val lecturePayload = JSONObject(lectureChange.payloadJson!!)
        assertEquals(audioSha, lecturePayload.getString("audio_sha256"))
        assertEquals(audioBytes.size.toLong(), lecturePayload.getLong("audio_size_bytes"))

        // ---- 4. Offline queue + retry -------------------------------------
        database.noteDao().upsert(
            NoteEntity(
                id = offlineNoteId,
                lectureId = lectureId,
                body = "Notă creată offline",
                timestampMs = 900,
                kind = "QUICK",
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        val goodUrl = settings.value.serverUrl
        settings.value = settings.value.copy(serverUrl = "http://127.0.0.1:9", serverPort = 9)
        val offline = engine.syncNow(manual = true)
        assertEquals(SyncEngine.STATUS_OFFLINE, offline.status)
        assertNotNull("offline note was lost locally", database.noteDao().findAnyById(offlineNoteId))
        assertNull(database.noteDao().findAnyById(offlineNoteId)?.syncedRev)

        settings.value = settings.value.copy(serverUrl = goodUrl, serverPort = serverPort)
        now += 10 * 60_000
        val retried = engine.syncNow(manual = true)
        assertEquals("retry failed: ${retried.message}", SyncEngine.STATUS_SUCCESS, retried.status)
        assertNotNull(database.noteDao().findAnyById(offlineNoteId)?.syncedRev)
        val afterRetry = api.changes(server, token, 0, 500, pin)
        assertTrue(afterRetry.changes.any { it.entityId == offlineNoteId })

        // ---- 5. Conflict: another client edits first, then local edit ------
        val synced = database.lectureDao().findAnyById(lectureId)!!
        database.lectureDao().rename(lectureId, "Conflict local", now)
        val serverEdit = synced.copy(title = "Conflict server", updatedAt = now)
        val serverOp = PushOpDto(
            opId = UuidV7.generate(now + 10),
            entityType = "lecture",
            entityId = lectureId,
            op = "upsert",
            baseRev = synced.syncedRev!!,
            payloadJson = SyncPayloads.lecture(serverEdit, database.blobUploadDao().findByEntity("lecture", lectureId)),
        )
        val otherResult = api.push(server, token, listOf(serverOp), UUID.randomUUID().toString(), pin)
        assertEquals("server edit rejected: ${otherResult.results}", "applied", otherResult.results.single().status)

        val conflicted = engine.syncNow(manual = true)
        assertEquals(SyncEngine.STATUS_SUCCESS, conflicted.status)
        assertTrue("no conflict recorded", conflicted.conflicts >= 1)
        assertNotNull(database.syncConflictDao().find("lecture", lectureId))

        assertTrue(engine.resolveConflict("lecture", lectureId, keepLocal = true))
        now += 1_000
        val resolved = engine.syncNow(manual = true)
        assertEquals("conflict resolution failed: ${resolved.message}", SyncEngine.STATUS_SUCCESS, resolved.status)
        val finalChanges = api.changes(server, token, 0, 500, pin)
        val finalLecture = finalChanges.changes.last { it.entityType == "lecture" && it.entityId == lectureId }
        assertEquals("Conflict local", JSONObject(finalLecture.payloadJson!!).getString("title"))

        // ---- 6. Download on a clean database, verify SHA and playback ------
        assertTrue(audioFile.delete())
        val downloadDbName = "zima-dl-${UUID.randomUUID()}.db"
        extraDbNames += downloadDbName
        val downloadDb = buildDatabase(downloadDbName)
        val downloadEngine = SyncEngine(
            context = context,
            database = downloadDb,
            settings = settings,
            files = files,
            tokens = tokens,
            api = HttpSyncApi(),
            clock = { now },
        )
        val downloaded = downloadEngine.syncNow(manual = true)
        assertEquals("download sync failed: ${downloaded.message}", SyncEngine.STATUS_SUCCESS, downloaded.status)
        assertTrue("audio was not downloaded", downloaded.downloaded >= 1)

        val remoteLecture = downloadDb.lectureDao().findAnyById(lectureId)!!
        val downloadedFile = File(remoteLecture.playbackPath!!)
        assertTrue("downloaded file missing", downloadedFile.isFile)
        assertEquals(audioSha, files.sha256(downloadedFile))
        assertEquals(audioBytes.size.toLong(), downloadedFile.length())
        assertFalse("partial download left behind", files.downloadPartFile(lectureId).exists())

        val retriever = MediaMetadataRetriever()
        try {
            retriever.setDataSource(downloadedFile.absolutePath)
            val duration = retriever.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)
                ?.toLongOrNull() ?: 0
            assertTrue("downloaded audio is not playable (duration=$duration)", duration > 500)
        } finally {
            retriever.release()
        }
        if (verifyWindows) {
            InstrumentationRegistry.getInstrumentation().sendStatus(2, Bundle().apply {
                putString("lc.fixture", "$lectureId $audioSha ${audioBytes.size}")
            })
            try {
                var windowsChanges = false
                for (attempt in 1..90) {
                    now += 2_000
                    val pull = downloadEngine.syncNow(manual = true)
                    assertEquals(SyncEngine.STATUS_SUCCESS, pull.status)
                    val windowsBookmark = downloadDb.bookmarkDao().observeByLecture(lectureId).first()
                        .any { it.label.startsWith("Verificat pe Windows 11 ") && it.timestampMs == 1_500L }
                    val windowsNote = downloadDb.noteDao().observeByLecture(lectureId).first()
                        .any { it.body == "LC080 Windows note" && it.timestampMs == 1_250L }
                    val materials = downloadDb.studyMaterialDao().observe(lectureId).first()
                    val transcript = materials.firstOrNull { it.kind == "transcript" && it.ready }
                    val studyReady = !verifyStudy || materials.size == 6 && materials.all { it.ready } &&
                        transcript != null && JSONObject(StudyMaterialFiles.localFile(context, transcript.sha256!!, "transcript").readText())
                            .getJSONArray("segments").getJSONObject(0).optString("textEdited") == "Transcriere revizuită offline"
                    windowsChanges = windowsBookmark && windowsNote && studyReady
                    if (windowsChanges) break
                    delay(2_000)
                }
                assertTrue("Windows bookmark and note did not reach the Android Room database", windowsChanges)
                if (verifyStudy) {
                    val materials = downloadDb.studyMaterialDao().observe(lectureId).first().associateBy { it.kind }
                    for ((kind, material) in materials) {
                        val file = StudyMaterialFiles.localFile(context, material.sha256!!, kind!!)
                        assertEquals(material.sha256, files.sha256(file))
                        assertEquals(material.sizeBytes, file.length())
                        if (kind == "pdf") {
                            PdfRenderer(ParcelFileDescriptor.open(file, ParcelFileDescriptor.MODE_READ_ONLY)).use { pdf ->
                                assertEquals(1, pdf.pageCount)
                            }
                        } else {
                            val content = JSONObject(file.readText())
                            when (kind) {
                                "transcript" -> assertEquals(1250L, content.getJSONArray("segments").getJSONObject(0).getLong("startMs"))
                                "lesson" -> assertEquals(lectureId, content.getJSONObject("document").getJSONArray("keyPoints")
                                    .getJSONObject(0).getJSONArray("sourceSegmentIds").getString(0))
                                "flashcard" -> assertEquals("Proveniența", content.getJSONObject("card").getString("answer"))
                                "quiz" -> assertEquals("Windows", content.getJSONArray("questions").getJSONObject(0).getString("correctAnswer"))
                                "quiz_result" -> assertEquals("Windows", content.getJSONArray("answers").getJSONObject(0).getString("answerText"))
                            }
                        }
                        InstrumentationRegistry.getInstrumentation().sendStatus(2, Bundle().apply {
                            putString("lc.study", "ANDROID_STUDY $kind ${material.sha256} ${file.length()}")
                        })
                    }
                    InstrumentationRegistry.getInstrumentation().sendStatus(2, Bundle().apply {
                        putString("lc.study", "STUDY_MATERIALS_CONFIRMED_IN_ROOM_AND_FILES")
                    })
                }
                InstrumentationRegistry.getInstrumentation().sendStatus(2, Bundle().apply {
                    putString("lc.windowsRoundTrip", "WINDOWS_NOTE_AND_BOOKMARK_CONFIRMED_IN_ROOM")
                })
            } finally {
                downloadDb.close()
            }
        } else {
            downloadDb.close()
        }

        // ---- 7. Revocation: the old token must be rejected -----------------
        val revokedToken = tokens.token()
        assertTrue(engine.unpair())
        assertNull(tokens.token())

        var revokedRejected = false
        try {
            api.status(server, revokedToken!!, pin)
        } catch (error: ApiException) {
            revokedRejected = error.status == 401
        } catch (error: Exception) {
            revokedRejected = true
        }
        assertTrue("revoked token still had access", revokedRejected)
    }

    @Test
    fun unknownCertificateIsRejected() = runBlocking {
        val result = engine.pair(server, code, "Xiaomi 14 wrong pin")
        assertTrue(
            "an unknown certificate was not rejected: $result",
            result is PairingReport.Failed && result.message.contains("Certificate pin mismatch"),
        )
        assertNull(tokens.token())
    }

    @Test
    fun adminRevocation() = runBlocking {
        val token = pairAndWait("Xiaomi 14 admin-revoke")

        var rejected = false
        for (attempt in 1..120) {
            try {
                HttpSyncApi().status(server, token, pin)
                delay(2_000)
            } catch (error: ApiException) {
                if (error.status == 401) {
                    rejected = true
                    break
                }
                throw error
            }
        }
        assertTrue("token was still accepted after admin revocation", rejected)
    }

    @Test
    fun rangeResumeAndStorageGuard() = runBlocking {
        val token = pairAndWait("Xiaomi 14 edge cases")
        val api = HttpSyncApi()
        val suffix = UUID.randomUUID().toString().take(8)

        // 1. A real blob served by ZimaOS supports a partial Range request.
        val lectureId = UuidV7.generate(now + 100)
        lectureIds += lectureId
        val bytes = ByteArray(200_000) { index -> ((index * 11) and 0xFF).toByte() }
        val audio = files.playbackFile(lectureId)
        audio.parentFile?.mkdirs()
        audio.writeBytes(bytes)
        val sha = sha256Hex(bytes)
        database.lectureDao().upsert(
            LectureEntity(
                id = lectureId,
                courseId = null,
                title = "Range $suffix",
                recordedAt = now,
                durationMs = 1_000,
                state = "RECORDED",
                playbackPath = audio.absolutePath,
                createdAt = now,
                updatedAt = now,
                rev = 1,
            ),
        )
        val upload = engine.syncNow(manual = true)
        assertEquals("upload failed: ${upload.message}", SyncEngine.STATUS_SUCCESS, upload.status)
        assertEquals(1, upload.uploaded)

        val rangeFile = File(files.lectureDir(lectureId), "range-probe.bin")
        val range = api.downloadBlob(server, token, sha, rangeFile, 100_000, pin)
        assertTrue("server ignored Range", range.resumed)
        assertEquals(bytes.size.toLong(), range.totalBytes)
        assertEquals((bytes.size - 100_000).toLong(), range.bytesWritten)
        assertEquals(sha256Hex(bytes.copyOfRange(100_000, bytes.size)), files.sha256(rangeFile))
        rangeFile.delete()

        // 2. Interrupted download resumes from the partial file.
        assertTrue(audio.delete())
        val downloadDbName = "zima-edge-${UUID.randomUUID()}.db"
        extraDbNames += downloadDbName
        val downloadDb = buildDatabase(downloadDbName)
        val partial = files.downloadPartFile(lectureId)
        partial.parentFile?.mkdirs()
        partial.writeBytes(bytes.copyOfRange(0, 80_000))
        val downloadEngine = SyncEngine(
            context = context,
            database = downloadDb,
            settings = settings,
            files = files,
            tokens = tokens,
            api = HttpSyncApi(),
            clock = { now },
        )
        val resumed = downloadEngine.syncNow(manual = true)
        assertEquals("resume failed: ${resumed.message}", SyncEngine.STATUS_SUCCESS, resumed.status)
        assertEquals(sha, files.sha256(files.playbackFile(lectureId)))
        assertFalse(files.downloadPartFile(lectureId).exists())
        downloadDb.close()

        // 3. A blob larger than the free space is refused before any bytes are
        //    written, and the real lecture is still downloaded.
        val fakeId = UuidV7.generate(now + 200)
        val fakeSha = "ab".repeat(32)
        val fake = LectureEntity(
            id = fakeId,
            courseId = null,
            title = "Prea mare $suffix",
            recordedAt = now + 1_000_000,
            durationMs = 0,
            state = "RECORDED",
            audioSha256 = fakeSha,
            audioSizeBytes = 10_000_000_000_000,
            createdAt = now,
            updatedAt = now,
            rev = 1,
        )
        val pushed = api.push(
            server,
            token,
            listOf(
                PushOpDto(
                    opId = UuidV7.generate(now + 201),
                    entityType = "lecture",
                    entityId = fakeId,
                    op = "upsert",
                    baseRev = 0,
                    payloadJson = SyncPayloads.lecture(fake, null),
                ),
            ),
            UUID.randomUUID().toString(),
            pin,
        )
        val fakeRev = pushed.results.single().rev!!

        val guardDbName = "zima-guard-${UUID.randomUUID()}.db"
        extraDbNames += guardDbName
        val guardDb = buildDatabase(guardDbName)
        val guardEngine = SyncEngine(
            context = context,
            database = guardDb,
            settings = settings,
            files = files,
            tokens = tokens,
            api = HttpSyncApi(),
            clock = { now },
        )
        val guarded = guardEngine.syncNow(manual = true)
        assertEquals(SyncEngine.STATUS_SUCCESS, guarded.status)
        assertTrue(
            "space guard did not trigger: ${guarded.message}",
            guarded.message?.contains("Spațiu liber insuficient") == true,
        )
        assertFalse(files.downloadPartFile(fakeId).exists())
        assertEquals(sha, files.sha256(files.playbackFile(lectureId)))
        guardDb.close()

        api.push(
            server,
            token,
            listOf(
                PushOpDto(
                    opId = UuidV7.generate(now + 202),
                    entityType = "lecture",
                    entityId = fakeId,
                    op = "delete",
                    baseRev = fakeRev,
                    payloadJson = null,
                ),
            ),
            UUID.randomUUID().toString(),
            pin,
        )
        assertTrue(engine.unpair())
    }

    private suspend fun pairAndWait(deviceName: String): String {
        val report = engine.pair(server, code, "$deviceName ${UUID.randomUUID().toString().take(8)}")
        assertTrue("pairing did not start: $report", report is PairingReport.Pending)
        assertNull(tokens.token())
        var paired: PairingReport? = null
        for (attempt in 1..180) {
            paired = engine.checkPairing()
            if (paired is PairingReport.Paired) break
            delay(1_000)
        }
        assertTrue("pairing was not approved: $paired", paired is PairingReport.Paired)
        return tokens.token()!!
    }

    private fun buildDatabase(name: String): LectureCompanionDatabase =
        Room.databaseBuilder(context, LectureCompanionDatabase::class.java, name)
            .addMigrations(MIGRATION_1_2, MIGRATION_2_3, MIGRATION_3_4, MIGRATION_4_5)
            .allowMainThreadQueries()
            .build()

    private fun grantLocalNetworkAccess() {
        if (Build.VERSION.SDK_INT < 37) return
        val instrumentation = InstrumentationRegistry.getInstrumentation()
        instrumentation.uiAutomation.grantRuntimePermission(
            instrumentation.targetContext.packageName,
            "android.permission.ACCESS_LOCAL_NETWORK",
        )
    }

    private fun sha256Hex(bytes: ByteArray): String =
        java.security.MessageDigest.getInstance("SHA-256").digest(bytes)
            .joinToString("") { "%02x".format(it.toInt() and 0xFF) }

    /**
     * Encodes two seconds of a 440 Hz tone as AAC inside an MP4 container. This
     * produces a genuinely playable M4A without shipping a binary fixture and
     * without relying on the device's music library.
     */
    private fun writeM4a(file: File, durationMs: Int): ByteArray {
        val sampleRate = 44_100
        val format = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, sampleRate, 1).apply {
            setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC)
            setInteger(MediaFormat.KEY_BIT_RATE, 64_000)
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 16_384)
        }
        val codec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC)
        codec.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
        codec.start()
        val muxer = MediaMuxer(file.absolutePath, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4)

        val totalSamples = sampleRate * durationMs / 1_000
        var sampleIndex = 0
        var presentationUs = 0L
        var track = -1
        var muxerStarted = false
        var inputDone = false
        var outputDone = false
        val pcm = ByteArray(2_048)
        val info = MediaCodec.BufferInfo()

        try {
            while (!outputDone) {
                if (!inputDone) {
                    val inputIndex = codec.dequeueInputBuffer(10_000)
                    if (inputIndex >= 0) {
                        val buffer = codec.getInputBuffer(inputIndex)!!
                        buffer.clear()
                        val remaining = totalSamples - sampleIndex
                        if (remaining <= 0) {
                            codec.queueInputBuffer(
                                inputIndex,
                                0,
                                0,
                                presentationUs,
                                MediaCodec.BUFFER_FLAG_END_OF_STREAM,
                            )
                            inputDone = true
                        } else {
                            val count = minOf(pcm.size / 2, remaining)
                            for (index in 0 until count) {
                                val time = (sampleIndex + index).toDouble() / sampleRate
                                val sample = (sin(2 * PI * 440.0 * time) * 12_000).toInt()
                                pcm[index * 2] = (sample and 0xFF).toByte()
                                pcm[index * 2 + 1] = ((sample shr 8) and 0xFF).toByte()
                            }
                            buffer.put(pcm, 0, count * 2)
                            codec.queueInputBuffer(inputIndex, 0, count * 2, presentationUs, 0)
                            presentationUs += count * 1_000_000L / sampleRate
                            sampleIndex += count
                        }
                    }
                }

                when (val outputIndex = codec.dequeueOutputBuffer(info, 10_000)) {
                    MediaCodec.INFO_OUTPUT_FORMAT_CHANGED -> {
                        track = muxer.addTrack(codec.outputFormat)
                        muxer.start()
                        muxerStarted = true
                    }
                    MediaCodec.INFO_TRY_AGAIN_LATER -> Unit
                    else -> if (outputIndex >= 0) {
                        val buffer = codec.getOutputBuffer(outputIndex)!!
                        if (info.size > 0 && (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0) {
                            buffer.position(info.offset)
                            buffer.limit(info.offset + info.size)
                            muxer.writeSampleData(track, buffer, info)
                        }
                        codec.releaseOutputBuffer(outputIndex, false)
                        if (info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM != 0) {
                            outputDone = true
                        }
                    }
                }
            }
        } finally {
            codec.stop()
            codec.release()
            if (muxerStarted) muxer.stop()
            muxer.release()
        }
        return file.readBytes()
    }

    private class MutableSettings(var value: AppSettings) : SettingsRepository {
        override fun load(): AppSettings = value
        override fun save(settings: AppSettings) {
            value = settings
        }
    }
}
