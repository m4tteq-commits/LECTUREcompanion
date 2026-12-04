package com.lecturecompanion.core.data.files

import android.content.Context
import android.net.Uri
import android.os.StatFs
import com.lecturecompanion.core.domain.SegmentNaming
import java.io.File
import java.io.FileOutputStream
import java.security.MessageDigest

/**
 * Single owner of the on-disk layout.
 *
 * Everything stays inside the app's private `filesDir`, so the recorder needs no
 * storage permission and Android's scoped storage rules are respected. The
 * "custom storage path" setting from Phase 1 is intentionally not used for
 * capture yet: writing to arbitrary paths would require SAF grants and would
 * make crash recovery depend on a removable volume.
 */
class RecordingFiles(context: Context) {

    private val appContext = context.applicationContext
    val rootDir: File = File(appContext.filesDir, "recordings")
    val trashDir: File = File(appContext.filesDir, "trash")

    fun lectureDir(lectureId: String): File = File(rootDir, safeId(lectureId))

    fun ensureLectureDir(lectureId: String): File = lectureDir(lectureId).apply { mkdirs() }

    fun segmentPartFile(lectureId: String, index: Int): File =
        File(lectureDir(lectureId), SegmentNaming.partName(index))

    fun segmentFile(lectureId: String, index: Int): File =
        File(lectureDir(lectureId), SegmentNaming.fileName(index))

    fun audioFile(lectureId: String, fileName: String): File =
        File(lectureDir(lectureId), File(fileName).name)

    fun playbackFile(lectureId: String): File =
        File(lectureDir(lectureId), PLAYBACK_NAME)

    fun playbackPartFile(lectureId: String): File =
        File(lectureDir(lectureId), "$PLAYBACK_NAME.part")

    /**
     * Separate `.part` name for downloads so an interrupted download can never
     * clobber a remux in progress (`lecture.m4a.part`).
     */
    fun downloadPartFile(lectureId: String): File =
        File(lectureDir(lectureId), "$PLAYBACK_NAME.download.part")

    fun photoFile(lectureId: String, extension: String): File =
        File(lectureDir(lectureId), "photo-${System.currentTimeMillis()}.$extension")

    fun completedSegments(lectureId: String): List<File> =
        lectureDir(lectureId).listFiles()
            ?.filter { it.isFile && it.name.endsWith(".aac") }
            ?.sortedBy { SegmentNaming.indexOf(it.name) ?: Int.MAX_VALUE }
            .orEmpty()

    /** All `.part` files anywhere under `recordings/`, oldest first. */
    fun pendingParts(): List<File> =
        rootDir.listFiles().orEmpty()
            .filter { it.isDirectory }
            .flatMap { dir -> dir.listFiles().orEmpty().filter { it.isFile && it.name.endsWith(".part") } }
            .sortedBy { it.absolutePath }

    fun deleteLectureFiles(lectureId: String) {
        lectureDir(lectureId).deleteRecursively()
    }

    /**
     * Moves a lecture directory to the local trash. The metadata row keeps the
     * path so the user can restore both the note and the audio. Nothing is
     * removed automatically; a permanent purge requires an explicit action.
     */
    fun moveLectureToTrash(lectureId: String, now: Long): String? {
        val source = lectureDir(lectureId)
        if (!source.isDirectory) return null
        trashDir.mkdirs()
        val target = File(trashDir, "${safeId(lectureId)}-$now")
        if (target.exists()) target.deleteRecursively()
        return if (source.renameTo(target)) target.absolutePath else null
    }

    /** Moves the trashed directory back, or reports whether audio was found. */
    fun restoreLectureFromTrash(lectureId: String, trashPath: String?): Boolean {
        val target = lectureDir(lectureId)
        if (target.isDirectory) return true

        val source = trashPath
            ?.let(::File)
            ?.takeIf { it.isDirectory }
            ?: trashDir.listFiles()
                ?.filter { it.isDirectory && it.name.startsWith("${safeId(lectureId)}-") }
                ?.maxByOrNull { it.lastModified() }

        if (source == null) return false
        target.parentFile?.mkdirs()
        return source.renameTo(target)
    }

    fun trashEntries(): List<File> =
        trashDir.listFiles().orEmpty().filter { it.isDirectory }.sortedByDescending { it.lastModified() }

    fun storage(): StorageSnapshot {
        val stat = StatFs(appContext.filesDir.absolutePath)
        return StorageSnapshot(totalBytes = stat.totalBytes, freeBytes = stat.availableBytes)
    }

    fun sha256(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buffer = ByteArray(64 * 1024)
            while (true) {
                val read = input.read(buffer)
                if (read <= 0) break
                digest.update(buffer, 0, read)
            }
        }
        return digest.digest().joinToString("") { "%02x".format(it.toInt() and 0xFF) }
    }

    /**
     * Copies a photo chosen through the system Photo Picker into private app
     * storage. No READ_MEDIA_IMAGES permission is requested: the picker grants
     * access to exactly the URI the user selected.
     */
    fun importPhoto(lectureId: String, uri: Uri): File {
        val resolver = appContext.contentResolver
        val mime = resolver.getType(uri) ?: "image/jpeg"
        val extension = when (mime.lowercase()) {
            "image/png" -> "png"
            "image/webp" -> "webp"
            "image/heic", "image/heif" -> "heic"
            else -> "jpg"
        }
        ensureLectureDir(lectureId)
        val target = photoFile(lectureId, extension)
        resolver.openInputStream(uri).use { input ->
            requireNotNull(input) { "Cannot open selected photo" }
            FileOutputStream(target).use { output -> input.copyTo(output) }
        }
        return target
    }

    fun deletePhoto(path: String?) {
        if (path.isNullOrBlank()) return
        val file = File(path)
        if (file.parentFile?.canonicalPath?.startsWith(rootDir.canonicalPath) == true) {
            file.delete()
        }
    }

    private fun safeId(id: String): String {
        val cleaned = id.replace(Regex("[^A-Za-z0-9_-]"), "_")
        require(cleaned.isNotBlank()) { "Invalid lecture id" }
        return cleaned
    }

    companion object {
        const val PLAYBACK_NAME = "lecture.m4a"
    }
}

data class StorageSnapshot(val totalBytes: Long, val freeBytes: Long) {
    val usedBytes: Long get() = (totalBytes - freeBytes).coerceAtLeast(0)
}
