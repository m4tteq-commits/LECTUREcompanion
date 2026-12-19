package com.lecturecompanion.core.data.sync

import android.content.Context
import com.lecturecompanion.core.data.db.StudyMaterialDao
import com.lecturecompanion.core.data.db.StudyMaterialEntity
import com.lecturecompanion.core.data.files.RecordingFiles
import java.io.File
import java.io.IOException
import org.json.JSONObject

object StudyMaterialFiles {
    private val shaPattern = Regex("[a-f0-9]{64}")
    private val kinds = setOf("transcript", "lesson", "flashcard", "quiz", "quiz_result", "pdf")

    fun localFile(context: Context, sha: String, kind: String): File {
        require(shaPattern.matches(sha) && kind in kinds)
        val suffix = if (kind == "pdf") ".pdf" else ".json"
        return File(context.filesDir, "study-sync/$sha$suffix")
    }

    internal fun read(change: ChangeDto, previous: StudyMaterialEntity?): StudyMaterialEntity {
        if (change.deleted) {
            return StudyMaterialEntity(change.entityId, previous?.lectureId, null, null, 0, null, 0, change.rev, true, false)
        }
        val json = JSONObject(requireNotNull(change.payloadJson))
        val lecture = json.getString("lectureId")
        val kind = json.getString("kind")
        val title = json.getString("title")
        val created = json.getLong("createdAt")
        val sha = json.getString("sha256")
        val size = json.getLong("sizeBytes")
        require(lecture.isNotBlank() && lecture.length <= 64 && kind in kinds)
        require(title.isNotBlank() && title.length <= 512 && created >= 0)
        require(shaPattern.matches(sha) && size in 1..2L * 1024 * 1024 * 1024)
        return StudyMaterialEntity(change.entityId, lecture, kind, title, created, sha, size, change.rev, false,
            previous?.ready == true &&
                previous.sha256 == sha &&
                previous.kind == kind &&
                previous.sizeBytes == size)
    }
}

internal class StudyMaterialSync(
    private val context: Context,
    private val dao: StudyMaterialDao,
    private val files: RecordingFiles,
    private val api: SyncApi,
) {
    suspend fun applyChange(change: ChangeDto) {
        val previous = dao.find(change.entityId)
        if (previous != null && previous.rev >= change.rev) return
        dao.upsert(StudyMaterialFiles.read(change, previous))
    }

    suspend fun download(base: String, token: String, pin: String?): Int {
        var downloaded = 0
        for (material in dao.pending()) {
            val sha = requireNotNull(material.sha256)
            val kind = requireNotNull(material.kind)
            val target = StudyMaterialFiles.localFile(context, sha, kind)
            if (target.isFile && target.length() == material.sizeBytes && files.sha256(target) == sha) {
                dao.setReady(material.id, material.rev)
                continue
            }
            target.parentFile?.mkdirs()
            val part = File(target.parentFile, "${target.name}.download.part")
            if (part.length() > material.sizeBytes) part.delete()
            val offset = part.length()
            if (files.storage().freeBytes < material.sizeBytes - offset + 16 * 1024 * 1024) {
                throw InsufficientStorageException("Spațiu insuficient pentru materialele de studiu.")
            }
            if (offset < material.sizeBytes) {
                try {
                    api.downloadBlob(base, token, sha, part, offset, pin)
                } catch (error: ApiException) {
                    if (error.status == 404) continue // The manifest may precede the blob upload.
                    throw error
                }
            }
            if (part.length() < material.sizeBytes) continue
            if (part.length() != material.sizeBytes || files.sha256(part) != sha) {
                part.delete()
                throw IOException("Verificarea SHA-256 a materialului de studiu a eșuat.")
            }
            if (!part.renameTo(target)) throw IOException("Materialul de studiu nu a putut fi salvat.")
            dao.setReady(material.id, material.rev)
            downloaded++
        }
        return downloaded
    }
}
