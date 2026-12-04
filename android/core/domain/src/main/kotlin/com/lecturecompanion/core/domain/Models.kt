package com.lecturecompanion.core.domain

/** Lifecycle of a lecture from capture to published notes. */
enum class LectureState {
    DRAFT,
    RECORDING,
    RECORDED,
    TRANSCRIBED,
    READY,
    ARCHIVED,
    INTERRUPTED,
}

/** Distinguishes in-class quick notes from the post-lecture closing remark. */
enum class NoteKind {
    QUICK,
    FINAL,
}

/** Bookmark categories required by the Phase 2 specification. */
enum class BookmarkType {
    IMPORTANT,
    QUESTION,
    UNCLEAR,
    EXAM,
    HOMEWORK,
    FREE_NOTE,
    ;

    companion object {
        fun fromStorage(value: String?): BookmarkType =
            entries.firstOrNull { it.name == value } ?: FREE_NOTE
    }
}

/** State of one ADTS segment on disk. */
enum class SegmentState {
    PARTIAL,
    FINALIZED,
    RECOVERED,
    CORRUPT,
}

/** A course groups lectures and notes; purely local metadata in Phase 2. */
data class Course(
    val id: String,
    val title: String,
    val code: String? = null,
    val professor: String? = null,
    val semester: String? = null,
    val colorArgb: Long? = null,
    val createdAt: Long,
    val updatedAt: Long,
    val rev: Long = 1,
    val deletedAt: Long? = null,
)

data class Lecture(
    val id: String,
    val courseId: String?,
    val title: String,
    val recordedAt: Long,
    val durationMs: Long = 0,
    val state: LectureState = LectureState.DRAFT,
    val photoPath: String? = null,
    val playbackPath: String? = null,
    val interrupted: Boolean = false,
    val createdAt: Long,
    val updatedAt: Long,
    val rev: Long = 1,
    val deletedAt: Long? = null,
)

data class Note(
    val id: String,
    val lectureId: String,
    val body: String,
    val timestampMs: Long?,
    val kind: NoteKind = NoteKind.QUICK,
    val createdAt: Long,
    val updatedAt: Long,
    val rev: Long = 1,
    val deletedAt: Long? = null,
)

data class Bookmark(
    val id: String,
    val lectureId: String,
    val label: String,
    val type: BookmarkType,
    val timestampMs: Long,
    val createdAt: Long,
    val updatedAt: Long,
    val rev: Long = 1,
    val deletedAt: Long? = null,
)

data class RecordingSegment(
    val id: String,
    val lectureId: String,
    val index: Int,
    val startMs: Long,
    val endMs: Long,
    val sizeBytes: Long,
    val sha256: String?,
    val fileName: String,
    val state: SegmentState = SegmentState.FINALIZED,
    val createdAt: Long,
)

/** Lecture plus counts used by the library without extra queries in the UI. */
data class LectureSummary(
    val lecture: Lecture,
    val noteCount: Int,
    val bookmarkCount: Int,
)
