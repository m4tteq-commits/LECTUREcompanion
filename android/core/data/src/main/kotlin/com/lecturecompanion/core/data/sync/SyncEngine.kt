package com.lecturecompanion.core.data.sync

import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import androidx.room.withTransaction
import com.lecturecompanion.core.data.db.BlobUploadEntity
import com.lecturecompanion.core.data.db.BookmarkEntity
import com.lecturecompanion.core.data.db.CourseEntity
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.db.LectureEntity
import com.lecturecompanion.core.data.db.NoteEntity
import com.lecturecompanion.core.data.db.RecordingSegmentEntity
import com.lecturecompanion.core.data.db.SyncConflictEntity
import com.lecturecompanion.core.data.db.SyncOutboxEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.data.settings.SettingsRepository
import com.lecturecompanion.core.domain.AppSettings
import com.lecturecompanion.core.domain.ServerAddress
import com.lecturecompanion.core.domain.ServerAddressResult
import com.lecturecompanion.core.domain.UuidV7
import java.io.File
import java.io.IOException
import java.io.RandomAccessFile
import kotlin.math.min
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.withContext
import org.json.JSONObject

data class SyncOverview(
    val paired: Boolean,
    val deviceId: String?,
    val deviceName: String?,
    val scopes: List<String>,
    val pairingPending: Boolean,
    val pairingExpiresAt: Long?,
    val pendingOps: Int,
    val rejectedOps: Int,
    val pendingBlobs: Int,
    val pendingDownloads: Int,
    val conflicts: Int,
    val lastSyncAt: Long?,
    val lastStatus: String,
    val lastError: String?,
    val cursor: Long,
)

data class SyncReport(
    val status: String,
    val message: String? = null,
    val pushed: Int = 0,
    val uploaded: Int = 0,
    val downloaded: Int = 0,
    val pulled: Int = 0,
    val pendingOps: Int = 0,
    val pendingBlobs: Int = 0,
    val conflicts: Int = 0,
) {
    val ok: Boolean get() = status == SyncEngine.STATUS_SUCCESS
}

class InsufficientStorageException(message: String) : Exception(message)

sealed interface PairingReport {
    data class Pending(val pairingId: String, val expiresAt: Long?) : PairingReport
    data class Paired(val deviceId: String, val scopes: List<String>) : PairingReport
    data class Failed(val code: String?, val message: String) : PairingReport
}

/**
 * Offline-first sync engine.
 *
 * Local repositories remain the only writers of user data. This engine scans
 * rows whose local `rev` differs from `synced_rev`, pushes them in parent-first
 * order, uploads immutable audio blobs in resumable chunks, and finally applies
 * the server change feed. A failed network call never rolls back a recording:
 * it leaves the outbox and blob queues intact for the next attempt.
 */
class SyncEngine(
    private val context: Context,
    private val database: LectureCompanionDatabase,
    private val settings: SettingsRepository,
    private val files: RecordingFiles,
    private val tokens: TokenStore,
    private val api: SyncApi = HttpSyncApi(),
    private val clock: () -> Long = System::currentTimeMillis,
) {
    private val courseDao = database.courseDao()
    private val lectureDao = database.lectureDao()
    private val noteDao = database.noteDao()
    private val bookmarkDao = database.bookmarkDao()
    private val segmentDao = database.recordingSegmentDao()
    private val outbox = database.syncOutboxDao()
    private val conflictDao = database.syncConflictDao()
    private val metaDao = database.syncMetaDao()
    private val blobDao = database.blobUploadDao()
    private val materials = StudyMaterialSync(context, database.studyMaterialDao(), files, api)

    private val tokenPresent = MutableStateFlow(tokens.token() != null)
    private val running = MutableStateFlow(false)

    val conflicts: Flow<List<SyncConflictEntity>> = conflictDao.observeAll()

    private data class Counts(
        val pendingOps: Int,
        val rejectedOps: Int,
        val pendingBlobs: Int,
        val conflicts: Int,
        val pendingMaterials: Int,
    )

    private val countsFlow = combine(
        outbox.observePendingCount(),
        outbox.observeRejectedCount(),
        blobDao.observePendingCount(),
        conflictDao.observeCount(),
        database.studyMaterialDao().observePendingCount(),
    ) { pending, rejected, blobs, conflicts, pendingMaterials ->
        Counts(pending, rejected, blobs, conflicts, pendingMaterials)
    }

    val overview: Flow<SyncOverview> = combine(
        countsFlow,
        metaDao.observeAll(),
        tokenPresent,
        running,
        lectureDao.observePendingDownloads(),
    ) { counts, metaRows, hasToken, isRunning, pendingDownloads ->
        val meta = metaRows.associate { it.key to it.value }
        SyncOverview(
            paired = hasToken,
            deviceId = meta[KEY_DEVICE_ID],
            deviceName = meta[KEY_DEVICE_NAME],
            scopes = meta[KEY_SCOPES]
                ?.split(',')
                ?.filter { it.isNotBlank() }
                .orEmpty(),
            pairingPending = !hasToken && meta[KEY_PAIRING_ID] != null,
            pairingExpiresAt = meta[KEY_PAIRING_EXPIRES]?.toLongOrNull(),
            pendingOps = counts.pendingOps,
            rejectedOps = counts.rejectedOps,
            pendingBlobs = counts.pendingBlobs,
            pendingDownloads = pendingDownloads + counts.pendingMaterials,
            conflicts = counts.conflicts,
            lastSyncAt = meta[KEY_LAST_SYNC_AT]?.toLongOrNull(),
            lastStatus = if (isRunning) STATUS_RUNNING else (meta[KEY_LAST_STATUS] ?: STATUS_IDLE),
            lastError = meta[KEY_LAST_ERROR]?.takeIf { it.isNotBlank() },
            cursor = meta[KEY_CURSOR]?.toLongOrNull() ?: 0L,
        )
    }

    suspend fun pair(
        serverUrl: String,
        code: String,
        deviceName: String,
    ): PairingReport = withContext(Dispatchers.IO) {
        val settingsNow = settings.load()
        val base = normalizeBaseUrl(serverUrl, settingsNow)
            ?: return@withContext PairingReport.Failed(
                null,
                "Adresa serverului nu este validă.",
            )
        val cleanCode = code.trim()
        if (cleanCode.length < 6) {
            return@withContext PairingReport.Failed(null, "Codul de asociere este prea scurt.")
        }

        try {
            val response = api.redeem(
                baseUrl = base,
                code = cleanCode,
                deviceName = deviceName.ifBlank { android.os.Build.MODEL ?: "Android" },
                appVersion = appVersion(),
                pin = pin(settingsNow),
            )
            tokens.savePairingSecret(response.pairingSecret)
            metaDao.put(KEY_PAIRING_ID, response.pairingId)
            metaDao.put(
                KEY_PAIRING_EXPIRES,
                (SyncTime.parse(response.expiresAt) ?: (clock() + 10 * 60_000)).toString(),
            )
            metaDao.put(KEY_DEVICE_NAME, deviceName.ifBlank { android.os.Build.MODEL ?: "Android" })
            metaDao.put(KEY_LAST_STATUS, STATUS_PENDING_APPROVAL)
            metaDao.put(KEY_LAST_ERROR, "")
            PairingReport.Pending(
                pairingId = response.pairingId,
                expiresAt = metaDao.get(KEY_PAIRING_EXPIRES)?.toLongOrNull(),
            )
        } catch (error: ApiException) {
            PairingReport.Failed(error.code, error.detail ?: error.message ?: "HTTP ${error.status}")
        } catch (error: NetworkException) {
            PairingReport.Failed(null, error.message ?: "Serverul nu răspunde.")
        }
    }

    suspend fun checkPairing(): PairingReport = withContext(Dispatchers.IO) {
        val pairingId = metaDao.get(KEY_PAIRING_ID)
        val secret = tokens.pairingSecret()
        if (pairingId.isNullOrBlank() || secret.isNullOrBlank()) {
            return@withContext PairingReport.Failed(
                null,
                "Nu există o asociere în așteptare.",
            )
        }

        val settingsNow = settings.load()
        val base = baseUrl(settingsNow)
            ?: return@withContext PairingReport.Failed(null, "Serverul nu este configurat.")

        try {
            val response = api.issueToken(base, pairingId, secret, pin(settingsNow))
            if (response.status == "pending_approval" || response.token == null) {
                metaDao.put(KEY_LAST_STATUS, STATUS_PENDING_APPROVAL)
                return@withContext PairingReport.Pending(
                    pairingId,
                    metaDao.get(KEY_PAIRING_EXPIRES)?.toLongOrNull(),
                )
            }

            tokens.saveToken(response.token)
            tokens.clearPairingSecret()
            tokenPresent.value = true
            metaDao.put(KEY_DEVICE_ID, response.deviceId.orEmpty())
            metaDao.put(KEY_SCOPES, response.scopes.joinToString(","))
            metaDao.delete(KEY_PAIRING_ID)
            metaDao.delete(KEY_PAIRING_EXPIRES)
            metaDao.put(KEY_LAST_STATUS, STATUS_IDLE)
            metaDao.put(KEY_LAST_ERROR, "")
            PairingReport.Paired(response.deviceId.orEmpty(), response.scopes)
        } catch (error: ApiException) {
            if (error.code in setOf("pairing.denied", "pairing.expired", "pairing.used")) {
                clearPairingState()
            }
            PairingReport.Failed(error.code, error.detail ?: error.message ?: "HTTP ${error.status}")
        } catch (error: NetworkException) {
            PairingReport.Failed(null, error.message ?: "Serverul nu răspunde.")
        }
    }

    suspend fun syncNow(manual: Boolean = false): SyncReport = withContext(Dispatchers.IO) {
        val settingsNow = settings.load()
        if (settingsNow.offlineOnly) {
            return@withContext report(STATUS_DISABLED, "Sincronizarea este dezactivată (doar offline).")
        }

        val base = baseUrl(settingsNow)
            ?: return@withContext report(STATUS_NOT_CONFIGURED, "Setează adresa serverului.")
        val token = tokens.token()
            ?: return@withContext report(STATUS_NOT_PAIRED, "Dispozitivul nu este asociat.")
        if (!manual && !settingsNow.automaticSync) {
            return@withContext report(STATUS_DISABLED, "Sincronizarea automată este oprită.")
        }

        if (settingsNow.syncOnWifiOnly && !isOnWifi()) {
            metaDao.put(KEY_LAST_STATUS, STATUS_WAITING_FOR_WIFI)
            return@withContext report(STATUS_WAITING_FOR_WIFI, "Așteaptă o rețea Wi-Fi.")
        }

        running.value = true
        metaDao.put(KEY_LAST_STATUS, STATUS_RUNNING)
        metaDao.put(KEY_LAST_ERROR, "")
        try {
            materializeMetadata()
            materializeBlobs()
            val pushed = pushOutbox(base, token, pin(settingsNow))
            val uploaded = uploadBlobs(base, token, pin(settingsNow))
            val pulled = pullChanges(base, token, pin(settingsNow))
            val downloaded = downloadBlobs(base, token, pin(settingsNow)) +
                materials.download(base, token, pin(settingsNow))
            val downloadNote = metaDao.get(KEY_LAST_ERROR)?.takeIf { it.isNotBlank() }
            val finishedAt = clock()
            metaDao.put(KEY_LAST_SYNC_AT, finishedAt.toString())
            metaDao.put(KEY_LAST_STATUS, STATUS_SUCCESS)
            metaDao.put(KEY_LAST_ERROR, downloadNote ?: "")
            report(
                STATUS_SUCCESS,
                message = downloadNote,
                pushed = pushed,
                uploaded = uploaded,
                downloaded = downloaded,
                pulled = pulled,
            )
        } catch (error: NetworkException) {
            val message = error.message ?: "Serverul nu răspunde."
            metaDao.put(KEY_LAST_STATUS, STATUS_OFFLINE)
            metaDao.put(KEY_LAST_ERROR, message)
            report(STATUS_OFFLINE, message)
        } catch (error: ApiException) {
            val message = error.detail ?: error.code ?: "HTTP ${error.status}"
            metaDao.put(KEY_LAST_STATUS, STATUS_ERROR)
            metaDao.put(KEY_LAST_ERROR, message)
            report(STATUS_ERROR, message)
        } catch (error: Exception) {
            val message = error.message ?: error.javaClass.simpleName
            metaDao.put(KEY_LAST_STATUS, STATUS_ERROR)
            metaDao.put(KEY_LAST_ERROR, message)
            report(STATUS_ERROR, message)
        } finally {
            running.value = false
        }
    }

    suspend fun resolveConflict(
        entityType: String,
        entityId: String,
        keepLocal: Boolean,
    ): Boolean = withContext(Dispatchers.IO) {
        val conflict = conflictDao.find(entityType, entityId) ?: return@withContext false
        if (keepLocal) {
            val local = loadEntity(entityType, entityId)
            if (local == null) {
                conflictDao.delete(entityType, entityId)
                outbox.deleteByEntity(entityType, entityId)
                return@withContext true
            }

            val op = if (isDeleted(local)) OP_DELETE else OP_UPSERT
            val currentRev = localRev(local)
            val existing = outbox.find(entityType, entityId)
            if (existing != null) {
                outbox.requeue(existing.opId, conflict.serverRev, currentRev, op)
            } else {
                outbox.upsert(
                    SyncOutboxEntity(
                        opId = UuidV7.generate(clock()),
                        entityType = entityType,
                        entityId = entityId,
                        op = op,
                        baseRev = conflict.serverRev,
                        localRev = currentRev,
                        createdAt = clock(),
                        state = SyncOutboxEntity.STATE_PENDING,
                    ),
                )
            }
        } else {
            if (conflict.serverDeleted) {
                applyDelete(
                    entityType,
                    ChangeDto(
                        changeSeq = 0,
                        entityType = entityType,
                        entityId = entityId,
                        op = "delete",
                        rev = conflict.serverRev,
                        deleted = true,
                        payloadJson = null,
                    ),
                )
            } else if (conflict.serverPayload != null) {
                applyUpsert(
                    entityType,
                    ChangeDto(
                        changeSeq = 0,
                        entityType = entityType,
                        entityId = entityId,
                        op = "upsert",
                        rev = conflict.serverRev,
                        deleted = false,
                        payloadJson = conflict.serverPayload,
                    ),
                )
            }

            outbox.deleteByEntity(entityType, entityId)
        }

        conflictDao.delete(entityType, entityId)
        true
    }

    suspend fun unpair(): Boolean = withContext(Dispatchers.IO) {
        val settingsNow = settings.load()
        val base = baseUrl(settingsNow)
        val token = tokens.token()
        if (base != null && token != null) {
            runCatching { api.revokeSelf(base, token, pin(settingsNow)) }
        }

        tokens.clearToken()
        tokens.clearPairingSecret()
        tokenPresent.value = false
        listOf(
            KEY_DEVICE_ID,
            KEY_DEVICE_NAME,
            KEY_SCOPES,
            KEY_PAIRING_ID,
            KEY_PAIRING_EXPIRES,
            KEY_CURSOR,
            KEY_LAST_SYNC_AT,
            KEY_LAST_ERROR,
        ).forEach { metaDao.delete(it) }
        metaDao.put(KEY_LAST_STATUS, STATUS_IDLE)
        true
    }

    suspend fun rotateToken(): Result<Unit> = withContext(Dispatchers.IO) {
        val settingsNow = settings.load()
        val base = baseUrl(settingsNow)
            ?: return@withContext Result.failure(IllegalStateException("Server neconfigurat."))
        val token = tokens.token()
            ?: return@withContext Result.failure(IllegalStateException("Dispozitiv neasociat."))
        runCatching {
            val response = api.rotateToken(base, token, pin(settingsNow))
            val newToken = response.token
                ?: error("Serverul nu a returnat un token nou.")
            tokens.saveToken(newToken)
            Unit
        }
    }

    suspend fun testConnection(): Result<String> = withContext(Dispatchers.IO) {
        val settingsNow = settings.load()
        val base = baseUrl(settingsNow)
            ?: return@withContext Result.failure(IllegalStateException("Server neconfigurat."))
        runCatching { api.testConnection(base, pin(settingsNow)) }
    }

    suspend fun studioRequest(path: String, edit: JSONObject? = null): String {
        val current = settings.load()
        check(!current.offlineOnly)
        return (api as HttpSyncApi).studioRequest(checkNotNull(baseUrl(current)), checkNotNull(tokens.token()), pin(current), path, edit)
    }

    suspend fun studioUpload(id: String, packet: JSONObject): String {
        val current = settings.load()
        check(!current.offlineOnly)
        return (api as HttpSyncApi).studioUpload(checkNotNull(baseUrl(current)), checkNotNull(tokens.token()), pin(current), id, packet)
    }

    suspend fun studioPdf(path: String): ByteArray {
        val current = settings.load()
        check(!current.offlineOnly)
        return (api as HttpSyncApi).studioPdf(checkNotNull(baseUrl(current)), checkNotNull(tokens.token()), pin(current), path)
    }

    // ------------------------------------------------------------------
    // Outbox materialisation
    // ------------------------------------------------------------------

    private data class Dirty(
        val type: String,
        val id: String,
        val rev: Long,
        val syncedRev: Long?,
        val deleted: Boolean,
    )

    private suspend fun materializeMetadata() {
        database.withTransaction {
            enqueueAll(courseDao.dirtyForSync().map {
                Dirty("course", it.id, it.rev, it.syncedRev, it.deletedAt != null)
            })
            enqueueAll(lectureDao.dirtyForSync().map {
                Dirty("lecture", it.id, it.rev, it.syncedRev, it.deletedAt != null)
            })
            enqueueAll(noteDao.dirtyForSync().map {
                Dirty("note", it.id, it.rev, it.syncedRev, it.deletedAt != null)
            })
            enqueueAll(bookmarkDao.dirtyForSync().map {
                Dirty("bookmark", it.id, it.rev, it.syncedRev, it.deletedAt != null)
            })
            enqueueAll(segmentDao.dirtyForSync().map {
                Dirty("recording_segment", it.id, it.rev, it.syncedRev, it.deletedAt != null)
            })
        }
    }

    private suspend fun enqueueAll(rows: List<Dirty>) {
        for (row in rows) {
            enqueue(row)
        }
    }

    private suspend fun enqueue(row: Dirty) {
        if (conflictDao.find(row.type, row.id) != null) {
            return
        }

        val existing = outbox.find(row.type, row.id)
        val op = if (row.deleted) OP_DELETE else OP_UPSERT
        if (existing == null) {
            outbox.upsert(
                SyncOutboxEntity(
                    opId = UuidV7.generate(clock()),
                    entityType = row.type,
                    entityId = row.id,
                    op = op,
                    baseRev = row.syncedRev ?: 0,
                    localRev = row.rev,
                    createdAt = clock(),
                    state = SyncOutboxEntity.STATE_PENDING,
                ),
            )
            return
        }

        when (existing.state) {
            SyncOutboxEntity.STATE_PENDING ->
                outbox.upsert(existing.copy(op = op, localRev = row.rev))
            SyncOutboxEntity.STATE_REJECTED -> {
                if (row.rev > existing.localRev) {
                    // A new local edit may fix the rejected payload: retry it.
                    outbox.upsert(
                        existing.copy(
                            op = op,
                            baseRev = row.syncedRev ?: existing.baseRev,
                            localRev = row.rev,
                            state = SyncOutboxEntity.STATE_PENDING,
                            attempts = 0,
                            nextAttemptAt = 0,
                            lastError = null,
                        ),
                    )
                }
            }
            // IN_FLIGHT and CONFLICT are left alone.
        }
    }

    private suspend fun materializeBlobs() {
        for (lecture in lectureDao.findAllWithPlayback()) {
            val path = lecture.playbackPath ?: continue
            val file = File(path)
            if (!file.isFile) continue
            if (blobDao.findByEntity("lecture", lecture.id) != null) continue

            val sha = files.sha256(file)
            if (blobDao.find(sha) != null) continue
            val now = clock()
            blobDao.upsert(
                BlobUploadEntity(
                    sha256 = sha,
                    entityType = "lecture",
                    entityId = lecture.id,
                    filePath = file.absolutePath,
                    fileName = file.name,
                    mimeType = "audio/mp4",
                    sizeBytes = file.length(),
                    state = BlobUploadEntity.STATE_PENDING,
                    createdAt = now,
                    updatedAt = now,
                ),
            )
        }
    }

    // ------------------------------------------------------------------
    // Push
    // ------------------------------------------------------------------

    private suspend fun pushOutbox(base: String, token: String, pin: String?): Int {
        var pushed = 0
        var rounds = 0
        while (rounds < MAX_PUSH_ROUNDS) {
            rounds += 1
            val rows = outbox.ready(clock(), MAX_OPS_PER_BATCH)
            if (rows.isEmpty()) break

            val ops = mutableListOf<PushOpDto>()
            val rowsByOp = mutableMapOf<String, SyncOutboxEntity>()
            for (row in rows) {
                val payload = if (row.op == OP_DELETE) {
                    null
                } else {
                    payloadFor(row.entityType, row.entityId)
                }

                if (row.op != OP_DELETE && payload == null) {
                    outbox.updateState(
                        row.opId,
                        SyncOutboxEntity.STATE_REJECTED,
                        row.attempts + 1,
                        Long.MAX_VALUE,
                        "Entitatea nu mai există local.",
                    )
                    continue
                }

                outbox.updateState(
                    row.opId,
                    SyncOutboxEntity.STATE_IN_FLIGHT,
                    row.attempts + 1,
                    0,
                    null,
                )
                ops += PushOpDto(
                    opId = row.opId,
                    entityType = row.entityType,
                    entityId = row.entityId,
                    op = row.op,
                    baseRev = row.baseRev,
                    payloadJson = payload,
                )
                rowsByOp[row.opId] = row
            }

            if (ops.isEmpty()) continue

            try {
                val response = api.push(
                    baseUrl = base,
                    token = token,
                    ops = ops,
                    idempotencyKey = UuidV7.generate(clock()),
                    pin = pin,
                )
                applyPushResults(response, rowsByOp)
                pushed += ops.size
            } catch (error: NetworkException) {
                ops.forEach { op ->
                    rowsByOp[op.opId]?.let { row ->
                        outbox.updateState(
                            row.opId,
                            SyncOutboxEntity.STATE_PENDING,
                            row.attempts + 1,
                            clock() + backoffMs(row.attempts + 1),
                            error.message,
                        )
                    }
                }
                throw error
            } catch (error: ApiException) {
                if (error.retryable) {
                    ops.forEach { op ->
                        rowsByOp[op.opId]?.let { row ->
                            outbox.updateState(
                                row.opId,
                                SyncOutboxEntity.STATE_PENDING,
                                row.attempts + 1,
                                clock() + backoffMs(row.attempts + 1),
                                error.detail ?: error.code,
                            )
                        }
                    }
                    throw error
                }

                ops.forEach { op ->
                    outbox.updateState(
                        op.opId,
                        SyncOutboxEntity.STATE_REJECTED,
                        (rowsByOp[op.opId]?.attempts ?: 0) + 1,
                        Long.MAX_VALUE,
                        error.detail ?: error.code ?: "Cerere respinsă.",
                    )
                }
                throw error
            }
        }
        return pushed
    }

    private suspend fun applyPushResults(
        response: PushResponseDto,
        rowsByOp: Map<String, SyncOutboxEntity>,
    ) {
        for ((opId, row) in rowsByOp) {
            val result = response.results.firstOrNull { it.opId == opId }
            if (result == null) {
                markPending(row, "Răspuns incomplet de la server.")
                continue
            }

            when (result.status) {
                "applied", "duplicate" -> {
                    markSynced(
                        entityType = row.entityType,
                        entityId = row.entityId,
                        serverRev = result.rev ?: 0,
                        localRevSnapshot = row.localRev,
                    )
                    outbox.delete(opId)
                }
                "conflict" -> {
                    val localPayload = payloadFor(row.entityType, row.entityId) ?: ""
                    conflictDao.upsert(
                        SyncConflictEntity(
                            entityType = row.entityType,
                            entityId = row.entityId,
                            localPayload = localPayload,
                            serverPayload = result.currentJson,
                            serverRev = result.rev ?: 0,
                            serverDeleted = result.currentDeleted,
                            createdAt = clock(),
                        ),
                    )
                    outbox.updateState(
                        opId,
                        SyncOutboxEntity.STATE_CONFLICT,
                        row.attempts + 1,
                        0,
                        result.detail,
                    )
                }
                "rejected" -> outbox.updateState(
                    opId,
                    SyncOutboxEntity.STATE_REJECTED,
                    row.attempts + 1,
                    Long.MAX_VALUE,
                    result.detail ?: "Operație respinsă.",
                )
                else -> markPending(row, result.detail ?: "Status necunoscut: ${result.status}")
            }
        }
    }

    private suspend fun markPending(row: SyncOutboxEntity, error: String?) {
        outbox.updateState(
            row.opId,
            SyncOutboxEntity.STATE_PENDING,
            row.attempts + 1,
            clock() + backoffMs(row.attempts + 1),
            error,
        )
    }

    private suspend fun markSynced(
        entityType: String,
        entityId: String,
        serverRev: Long,
        localRevSnapshot: Long,
    ) {
        when (entityType) {
            "course" -> courseDao.markSynced(entityId, serverRev, localRevSnapshot)
            "lecture" -> lectureDao.markSynced(entityId, serverRev, localRevSnapshot)
            "note" -> noteDao.markSynced(entityId, serverRev, localRevSnapshot)
            "bookmark" -> bookmarkDao.markSynced(entityId, serverRev, localRevSnapshot)
            "recording_segment" ->
                segmentDao.markSynced(entityId, serverRev, localRevSnapshot)
        }
    }

    // ------------------------------------------------------------------
    // Blob upload
    // ------------------------------------------------------------------

    private suspend fun uploadBlobs(base: String, token: String, pin: String?): Int {
        var uploaded = 0
        var rounds = 0
        while (rounds < MAX_UPLOAD_ROUNDS) {
            rounds += 1
            val rows = blobDao.ready(clock(), 4)
            if (rows.isEmpty()) break

            for (row in rows) {
                try {
                    if (uploadOne(row, base, token, pin)) {
                        uploaded += 1
                    }
                } catch (error: NetworkException) {
                    // Keep the upload id and offset: the next attempt resumes.
                    blobDao.markPending(
                        row.sha256,
                        row.attempts + 1,
                        clock() + backoffMs(row.attempts + 1),
                        error.message,
                        clock(),
                    )
                    throw error
                } catch (error: ApiException) {
                    if (error.retryable) {
                        blobDao.markPending(
                            row.sha256,
                            row.attempts + 1,
                            clock() + backoffMs(row.attempts + 1),
                            error.detail ?: error.code,
                            clock(),
                        )
                        throw error
                    }

                    blobDao.updateState(
                        row.sha256,
                        BlobUploadEntity.STATE_FAILED,
                        error.detail ?: error.code ?: "Upload respins.",
                        clock(),
                    )
                }
            }
        }
        return uploaded
    }

    private suspend fun uploadOne(
        row: BlobUploadEntity,
        base: String,
        token: String,
        pin: String?,
    ): Boolean {
        val lecture = lectureDao.findAnyById(row.entityId)
        if (lecture == null || lecture.deletedAt != null) {
            blobDao.delete(row.sha256)
            return false
        }

        val file = File(row.filePath)
        if (!file.isFile) {
            blobDao.updateState(
                row.sha256,
                BlobUploadEntity.STATE_FAILED,
                "Fișierul audio nu mai există local.",
                clock(),
            )
            return false
        }

        var uploadId = row.uploadId
        var offset = row.offset
        val attempts = row.attempts
        if (uploadId == null) {
            when (val created = api.createUpload(
                baseUrl = base,
                token = token,
                sha256 = row.sha256,
                sizeBytes = row.sizeBytes,
                mimeType = row.mimeType,
                filename = row.fileName,
                pin = pin,
            )) {
                UploadCreateResult.AlreadyPresent -> {
                    blobDao.updateProgress(
                        row.sha256,
                        null,
                        row.sizeBytes,
                        BlobUploadEntity.STATE_COMPLETED,
                        attempts,
                        0,
                        null,
                        clock(),
                    )
                    return true
                }
                is UploadCreateResult.Session -> {
                    uploadId = created.session.uploadId
                    offset = created.session.offset.coerceIn(0, row.sizeBytes)
                    blobDao.updateProgress(
                        row.sha256,
                        uploadId,
                        offset,
                        BlobUploadEntity.STATE_UPLOADING,
                        attempts,
                        0,
                        null,
                        clock(),
                    )
                }
            }
        }

        val activeUploadId: String = uploadId

        if (offset < row.sizeBytes) {
            RandomAccessFile(file, "r").use { access ->
                while (offset < row.sizeBytes) {
                    val length = min(CHUNK_BYTES, row.sizeBytes - offset).toInt()
                    val bytes = ByteArray(length)
                    access.seek(offset)
                    access.readFully(bytes)
                    try {
                        val newOffset = api.uploadChunk(
                            baseUrl = base,
                            token = token,
                            uploadId = activeUploadId,
                            offset = offset,
                            bytes = bytes,
                            pin = pin,
                        )
                        if (newOffset <= offset) {
                            throw ApiException(
                                "blob.offset_stalled",
                                "Serverul nu a avansat offset-ul.",
                                409,
                                "",
                            )
                        }
                        offset = newOffset.coerceAtMost(row.sizeBytes)
                        blobDao.updateProgress(
                            row.sha256,
                            activeUploadId,
                            offset,
                            BlobUploadEntity.STATE_UPLOADING,
                            attempts,
                            0,
                            null,
                            clock(),
                        )
                    } catch (error: OffsetMismatchException) {
                        offset = error.expectedOffset.coerceIn(0, row.sizeBytes)
                        blobDao.updateProgress(
                            row.sha256,
                            activeUploadId,
                            offset,
                            BlobUploadEntity.STATE_UPLOADING,
                            attempts,
                            0,
                            null,
                            clock(),
                        )
                    } catch (error: ApiException) {
                        if (error.code == "blob.upload_expired" ||
                            error.code == "blob.upload_not_found"
                        ) {
                            blobDao.updateProgress(
                                row.sha256,
                                null,
                                0,
                                BlobUploadEntity.STATE_PENDING,
                                attempts + 1,
                                clock() + backoffMs(attempts + 1),
                                error.detail ?: error.code,
                                clock(),
                            )
                            return false
                        }
                        throw error
                    }
                }
            }
        }

        return completeUpload(row, activeUploadId, base, token, pin)
    }

    private suspend fun completeUpload(
        row: BlobUploadEntity,
        uploadId: String,
        base: String,
        token: String,
        pin: String?,
    ): Boolean {
        return try {
            val result = api.completeUpload(base, token, uploadId, pin)
            if (result.verified) {
                blobDao.updateProgress(
                    row.sha256,
                    uploadId,
                    row.sizeBytes,
                    BlobUploadEntity.STATE_COMPLETED,
                    row.attempts,
                    0,
                    null,
                    clock(),
                )
                true
            } else {
                blobDao.updateState(
                    row.sha256,
                    BlobUploadEntity.STATE_FAILED,
                    "Checksum-ul nu a fost verificat.",
                    clock(),
                )
                false
            }
        } catch (error: ApiException) {
            if (error.code == "blob.checksum_mismatch") {
                val tries = row.attempts + 1
                val failed = tries >= MAX_CHECKSUM_ATTEMPTS
                blobDao.updateProgress(
                    row.sha256,
                    null,
                    0,
                    if (failed) BlobUploadEntity.STATE_FAILED else BlobUploadEntity.STATE_PENDING,
                    tries,
                    if (failed) Long.MAX_VALUE else clock() + backoffMs(tries),
                    error.detail ?: error.code,
                    clock(),
                )
                false
            } else {
                throw error
            }
        }
    }

    // ------------------------------------------------------------------
    // Download
    // ------------------------------------------------------------------

    /**
     * Downloads audio for lectures that arrived from the server.
     *
     * A `.download.part` file is the resume cursor: its length is sent as the
     * `Range` offset on the next attempt. The blob is only moved into the
     * playback path after its SHA-256 matches the server-declared id, so a
     * partially written or corrupted file is never played. Nothing is deleted
     * from the server and a failed download leaves the lecture intact locally.
     */
    private suspend fun downloadBlobs(base: String, token: String, pin: String?): Int {
        var downloaded = 0
        var rounds = 0
        while (rounds < MAX_DOWNLOAD_ROUNDS) {
            rounds += 1
            val pending = lectureDao.findPendingDownloads(DOWNLOAD_BATCH)
            if (pending.isEmpty()) break

            var progressed = false
            for (lecture in pending) {
                val sha = lecture.audioSha256 ?: continue
                val expected = lecture.audioSizeBytes ?: 0L
                val target = files.playbackFile(lecture.id)
                val part = files.downloadPartFile(lecture.id)
                try {
                    if (downloadOne(lecture, sha, expected, target, part, base, token, pin)) {
                        downloaded += 1
                        progressed = true
                    }
                } catch (error: NetworkException) {
                    // Keep the part file: the next sync resumes from its length.
                    throw error
                } catch (error: ApiException) {
                    if (error.retryable) throw error
                    part.delete()
                    metaDao.put(downloadErrorKey(lecture.id), error.detail ?: error.code ?: "descărcare respinsă")
                } catch (error: InsufficientStorageException) {
                    metaDao.put(KEY_LAST_ERROR, error.message ?: "Spațiu insuficient pentru audio.")
                    return downloaded
                }
            }

            if (!progressed) break
        }
        return downloaded
    }

    private suspend fun downloadOne(
        lecture: LectureEntity,
        sha: String,
        expected: Long,
        target: File,
        part: File,
        base: String,
        token: String,
        pin: String?,
    ): Boolean {
        var offset = if (part.isFile) part.length() else 0L
        if (expected > 0 && offset > expected) {
            part.delete()
            offset = 0
        }

        val remaining = if (expected > 0) (expected - offset).coerceAtLeast(0) else expected
        val free = files.storage().freeBytes
        if (free < remaining + MIN_FREE_MARGIN) {
            throw InsufficientStorageException(
                "Spațiu liber insuficient: necesar ${remaining + MIN_FREE_MARGIN} bytes, disponibil $free.",
            )
        }

        if (expected <= 0 || offset < expected) {
            val result = api.downloadBlob(
                baseUrl = base,
                token = token,
                sha256 = sha,
                targetFile = part,
                offset = offset,
                pin = pin,
            )
            if (expected > 0 && result.totalBytes > 0 && result.totalBytes != expected) {
                part.delete()
                throw ApiException(
                    "blob.size_mismatch",
                    "Serverul a declarat ${result.totalBytes} bytes, așteptat $expected.",
                    422,
                    "",
                )
            }
            offset = if (part.isFile) part.length() else 0L
            if (expected > 0 && offset != expected) {
                // Connection ended early without an exception; keep the part.
                return false
            }
        }

        val actual = files.sha256(part)
        if (!actual.equals(sha, ignoreCase = true)) {
            part.delete()
            val attempts = (metaDao.get(downloadChecksumKey(lecture.id))?.toIntOrNull() ?: 0) + 1
            metaDao.put(downloadChecksumKey(lecture.id), attempts.toString())
            metaDao.put(
                downloadErrorKey(lecture.id),
                if (attempts >= MAX_CHECKSUM_ATTEMPTS) {
                    "Checksum audio greșit după $attempts încercări."
                } else {
                    "Checksum audio greșit; se reia descărcarea."
                },
            )
            return false
        }

        if (target.exists() && !target.delete()) {
            throw IOException("Nu pot înlocui fișierul audio existent.")
        }
        target.parentFile?.mkdirs()
        if (!part.renameTo(target)) {
            part.copyTo(target, overwrite = true)
            part.delete()
        }
        lectureDao.attachAudio(
            id = lecture.id,
            playbackPath = target.absolutePath,
            sha256 = sha,
            sizeBytes = if (expected > 0) expected else target.length(),
        )
        metaDao.delete(downloadErrorKey(lecture.id))
        metaDao.delete(downloadChecksumKey(lecture.id))
        return true
    }

    private fun downloadErrorKey(lectureId: String): String = "download_error_$lectureId"

    private fun downloadChecksumKey(lectureId: String): String = "download_attempts_$lectureId"

    // ------------------------------------------------------------------
    // Pull
    // ------------------------------------------------------------------

    private suspend fun pullChanges(base: String, token: String, pin: String?): Int {
        var cursor = metaDao.get(KEY_CURSOR)?.toLongOrNull() ?: 0L
        var applied = 0
        var pages = 0
        while (pages < MAX_PULL_PAGES) {
            pages += 1
            val page = api.changes(base, token, cursor, 200, pin)
            if (page.changes.isEmpty()) {
                cursor = maxOf(cursor, page.nextSince)
                metaDao.put(KEY_CURSOR, cursor.toString())
                break
            }

            database.withTransaction {
                val ordered = page.changes.sortedWith(
                    compareBy({ typePriority(it.entityType) }, { it.changeSeq }),
                )
                ordered.forEach { change -> applyChange(change) }
                metaDao.put(KEY_CURSOR, page.nextSince.toString())
            }
            applied += page.changes.size
            cursor = page.nextSince
            if (!page.hasMore) break
        }
        return applied
    }

    private suspend fun applyChange(change: ChangeDto) {
        val type = change.entityType.lowercase()
        if (type == "study_material") {
            materials.applyChange(change)
            return
        }
        if (type !in SUPPORTED_TYPES) return

        val conflict = conflictDao.find(type, change.entityId)
        if (conflict != null) return

        val knownRev = localSyncedRev(type, change.entityId)
        if (knownRev != null && knownRev >= change.rev) {
            // A replay of an acknowledged revision must not discard newer offline work.
            return
        }

        val pending = outbox.find(type, change.entityId)
        if (pending != null) {
            if (pending.state == SyncOutboxEntity.STATE_REJECTED) {
                return
            }

            val localPayload = payloadFor(type, change.entityId) ?: ""
            conflictDao.upsert(
                SyncConflictEntity(
                    entityType = type,
                    entityId = change.entityId,
                    localPayload = localPayload,
                    serverPayload = change.payloadJson,
                    serverRev = change.rev,
                    serverDeleted = change.deleted,
                    createdAt = clock(),
                ),
            )
            if (pending.state == SyncOutboxEntity.STATE_PENDING ||
                pending.state == SyncOutboxEntity.STATE_IN_FLIGHT
            ) {
                outbox.updateState(
                    pending.opId,
                    SyncOutboxEntity.STATE_CONFLICT,
                    pending.attempts,
                    0,
                    "Entitatea a fost modificată și pe server.",
                )
            }
            return
        }

        if (change.deleted) {
            applyDelete(type, change)
        } else if (change.payloadJson != null) {
            applyUpsert(type, change)
        }
    }

    private suspend fun applyUpsert(type: String, change: ChangeDto) {
        val payload = change.payloadJson ?: return
        val json = runCatching { JSONObject(payload) }.getOrNull() ?: return

        when (type) {
            "course" -> {
                val existing = courseDao.findAnyById(change.entityId)
                val knownRev = existing?.syncedRev
                if (knownRev != null && knownRev >= change.rev) return
                courseDao.upsert(
                    SyncPayloads.courseFromJson(json, change.entityId, change.rev),
                )
            }
            "lecture" -> {
                val existing = lectureDao.findAnyById(change.entityId)
                val knownRev = existing?.syncedRev
                if (knownRev != null && knownRev >= change.rev) return
                var entity = SyncPayloads.lectureFromJson(
                    json,
                    change.entityId,
                    change.rev,
                    existing,
                )
                val courseId = entity.courseId
                if (courseId != null && courseDao.findAnyById(courseId) == null) {
                    entity = entity.copy(courseId = null)
                }
                lectureDao.upsert(entity)
            }
            "note" -> {
                val existing = noteDao.findAnyById(change.entityId)
                val knownRev = existing?.syncedRev
                if (knownRev != null && knownRev >= change.rev) return
                val entity = SyncPayloads.noteFromJson(
                    json,
                    change.entityId,
                    change.rev,
                    existing,
                )
                if (lectureDao.findAnyById(entity.lectureId) == null) return
                noteDao.upsert(entity)
            }
            "bookmark" -> {
                val existing = bookmarkDao.findAnyById(change.entityId)
                val knownRev = existing?.syncedRev
                if (knownRev != null && knownRev >= change.rev) return
                val entity = SyncPayloads.bookmarkFromJson(
                    json,
                    change.entityId,
                    change.rev,
                    existing,
                )
                if (lectureDao.findAnyById(entity.lectureId) == null) return
                bookmarkDao.upsert(entity)
            }
            "recording_segment" -> {
                val existing = segmentDao.findAnyById(change.entityId)
                val knownRev = existing?.syncedRev
                if (knownRev != null && knownRev >= change.rev) return
                val entity = SyncPayloads.segmentFromJson(
                    json,
                    change.entityId,
                    change.rev,
                    existing,
                )
                if (lectureDao.findAnyById(entity.lectureId) == null) return
                segmentDao.upsert(entity)
            }
        }
    }

    private suspend fun applyDelete(type: String, change: ChangeDto) {
        val now = clock()
        when (type) {
            "course" -> {
                val existing = courseDao.findAnyById(change.entityId) ?: return
                if (alreadyApplied(existing.syncedRev, change.rev)) return
                courseDao.upsert(
                    existing.copy(
                        deletedAt = now,
                        rev = change.rev,
                        syncedRev = change.rev,
                    ),
                )
            }
            "lecture" -> {
                val existing = lectureDao.findAnyById(change.entityId) ?: return
                if (alreadyApplied(existing.syncedRev, change.rev)) return
                val trashPath = files.moveLectureToTrash(change.entityId, now)
                lectureDao.upsert(
                    existing.copy(
                        deletedAt = now,
                        rev = change.rev,
                        syncedRev = change.rev,
                        trashPath = trashPath ?: existing.trashPath,
                    ),
                )
            }
            "note" -> {
                val existing = noteDao.findAnyById(change.entityId) ?: return
                if (alreadyApplied(existing.syncedRev, change.rev)) return
                noteDao.upsert(
                    existing.copy(
                        deletedAt = now,
                        rev = change.rev,
                        syncedRev = change.rev,
                    ),
                )
            }
            "bookmark" -> {
                val existing = bookmarkDao.findAnyById(change.entityId) ?: return
                if (alreadyApplied(existing.syncedRev, change.rev)) return
                bookmarkDao.upsert(
                    existing.copy(
                        deletedAt = now,
                        rev = change.rev,
                        syncedRev = change.rev,
                    ),
                )
            }
            "recording_segment" -> {
                val existing = segmentDao.findAnyById(change.entityId) ?: return
                if (alreadyApplied(existing.syncedRev, change.rev)) return
                segmentDao.upsert(
                    existing.copy(
                        deletedAt = now,
                        rev = change.rev,
                        syncedRev = change.rev,
                    ),
                )
            }
        }
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private suspend fun payloadFor(type: String, id: String): String? = when (type) {
        "course" -> courseDao.findAnyById(id)?.let(SyncPayloads::course)
        "lecture" -> lectureDao.findAnyById(id)?.let { lecture ->
            SyncPayloads.lecture(lecture, audioFor(lecture))
        }
        "note" -> noteDao.findAnyById(id)?.let(SyncPayloads::note)
        "bookmark" -> bookmarkDao.findAnyById(id)?.let(SyncPayloads::bookmark)
        "recording_segment" -> segmentDao.findAnyById(id)?.let(SyncPayloads::segment)
        else -> null
    }

    private suspend fun audioFor(lecture: LectureEntity): BlobUploadEntity? {
        blobDao.findByEntity("lecture", lecture.id)?.let { return it }
        val path = lecture.playbackPath ?: return null
        return blobDao.all().firstOrNull { it.filePath == path }
    }

    private suspend fun loadEntity(type: String, id: String): Any? = when (type) {
        "course" -> courseDao.findAnyById(id)
        "lecture" -> lectureDao.findAnyById(id)
        "note" -> noteDao.findAnyById(id)
        "bookmark" -> bookmarkDao.findAnyById(id)
        "recording_segment" -> segmentDao.findAnyById(id)
        else -> null
    }

    private fun isDeleted(entity: Any): Boolean = when (entity) {
        is CourseEntity -> entity.deletedAt != null
        is LectureEntity -> entity.deletedAt != null
        is NoteEntity -> entity.deletedAt != null
        is BookmarkEntity -> entity.deletedAt != null
        is RecordingSegmentEntity -> entity.deletedAt != null
        else -> false
    }

    private fun localRev(entity: Any): Long = when (entity) {
        is CourseEntity -> entity.rev
        is LectureEntity -> entity.rev
        is NoteEntity -> entity.rev
        is BookmarkEntity -> entity.rev
        is RecordingSegmentEntity -> entity.rev
        else -> 0
    }

    private suspend fun localSyncedRev(type: String, id: String): Long? = when (type) {
        "course" -> courseDao.findAnyById(id)?.syncedRev
        "lecture" -> lectureDao.findAnyById(id)?.syncedRev
        "note" -> noteDao.findAnyById(id)?.syncedRev
        "bookmark" -> bookmarkDao.findAnyById(id)?.syncedRev
        "recording_segment" -> segmentDao.findAnyById(id)?.syncedRev
        else -> null
    }

    private fun alreadyApplied(syncedRev: Long?, changeRev: Long): Boolean =
        syncedRev != null && syncedRev >= changeRev

    private fun typePriority(type: String): Int = when (type.lowercase()) {
        "course" -> 0
        "lecture" -> 1
        "note" -> 2
        "bookmark" -> 3
        "recording_segment" -> 4
        else -> 5
    }

    private fun normalizeBaseUrl(serverUrl: String, settingsNow: AppSettings): String? {
        val raw = serverUrl.trim().ifBlank { settingsNow.serverUrl }
        if (raw.isBlank()) return null
        return when (val parsed = ServerAddress.parse(raw)) {
            is ServerAddressResult.Invalid -> null
            is ServerAddressResult.Valid -> {
                val defaultPort = if (parsed.secure) 443 else 80
                if (parsed.port == defaultPort && settingsNow.serverPort != defaultPort) {
                    "${parsed.baseUrl}:${settingsNow.serverPort}"
                } else {
                    parsed.baseUrl
                }
            }
        }
    }

    private fun baseUrl(settingsNow: AppSettings): String? =
        normalizeBaseUrl(settingsNow.serverUrl, settingsNow)

    private fun pin(settingsNow: AppSettings): String? =
        settingsNow.tlsPinSha256.takeIf { it.isNotBlank() }

    private fun appVersion(): String = runCatching {
        val info = context.packageManager.getPackageInfo(context.packageName, 0)
        info.versionName ?: "0.3.0"
    }.getOrDefault("0.3.0")

    private fun isOnWifi(): Boolean {
        val manager = context.getSystemService(Context.CONNECTIVITY_SERVICE) as? ConnectivityManager
            ?: return false
        val network = manager.activeNetwork ?: return false
        val capabilities = manager.getNetworkCapabilities(network) ?: return false
        return capabilities.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)
    }

    private suspend fun clearPairingState() {
        tokens.clearPairingSecret()
        metaDao.delete(KEY_PAIRING_ID)
        metaDao.delete(KEY_PAIRING_EXPIRES)
        metaDao.put(KEY_LAST_STATUS, STATUS_IDLE)
    }

    private suspend fun report(
        status: String,
        message: String? = null,
        pushed: Int = 0,
        uploaded: Int = 0,
        downloaded: Int = 0,
        pulled: Int = 0,
    ): SyncReport {
        val pending = outbox.all().count {
            it.state == SyncOutboxEntity.STATE_PENDING ||
                it.state == SyncOutboxEntity.STATE_IN_FLIGHT
        }
        val blobs = blobDao.all().count { it.state != BlobUploadEntity.STATE_COMPLETED }
        val conflicts = conflictDao.all().size
        return SyncReport(
            status = status,
            message = message,
            pushed = pushed,
            uploaded = uploaded,
            downloaded = downloaded,
            pulled = pulled,
            pendingOps = pending,
            pendingBlobs = blobs,
            conflicts = conflicts,
        )
    }

    private fun backoffMs(attempts: Int): Long {
        val exponent = attempts.coerceIn(1, 8)
        return min(MAX_BACKOFF_MS, 1_000L * (1L shl exponent))
    }

    companion object {
        const val STATUS_IDLE = "IDLE"
        const val STATUS_RUNNING = "RUNNING"
        const val STATUS_SUCCESS = "SUCCESS"
        const val STATUS_OFFLINE = "OFFLINE"
        const val STATUS_ERROR = "ERROR"
        const val STATUS_DISABLED = "DISABLED"
        const val STATUS_NOT_CONFIGURED = "NOT_CONFIGURED"
        const val STATUS_NOT_PAIRED = "NOT_PAIRED"
        const val STATUS_WAITING_FOR_WIFI = "WAITING_FOR_WIFI"
        const val STATUS_PENDING_APPROVAL = "PENDING_APPROVAL"

        const val OP_UPSERT = "upsert"
        const val OP_DELETE = "delete"

        const val KEY_DEVICE_ID = "device_id"
        const val KEY_DEVICE_NAME = "device_name"
        const val KEY_SCOPES = "scopes"
        const val KEY_PAIRING_ID = "pairing_id"
        const val KEY_PAIRING_EXPIRES = "pairing_expires_at"
        const val KEY_CURSOR = "last_change_seq"
        const val KEY_LAST_SYNC_AT = "last_sync_at"
        const val KEY_LAST_STATUS = "last_status"
        const val KEY_LAST_ERROR = "last_error"

        private val SUPPORTED_TYPES = setOf(
            "course",
            "lecture",
            "note",
            "bookmark",
            "recording_segment",
        )

        private const val MAX_OPS_PER_BATCH = 100
        private const val MAX_PUSH_ROUNDS = 20
        private const val MAX_UPLOAD_ROUNDS = 200
        private const val MAX_DOWNLOAD_ROUNDS = 50
        private const val DOWNLOAD_BATCH = 4
        private const val MIN_FREE_MARGIN = 16L * 1024 * 1024
        private const val MAX_PULL_PAGES = 50
        private const val MAX_CHECKSUM_ATTEMPTS = 5
        private const val MAX_BACKOFF_MS = 5 * 60_000L
        private const val CHUNK_BYTES = 8 * 1024 * 1024L
    }
}
