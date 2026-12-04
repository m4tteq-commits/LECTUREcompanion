package com.lecturecompanion.core.data.db

import com.lecturecompanion.core.domain.Bookmark
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.Course
import com.lecturecompanion.core.domain.Lecture
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.Note
import com.lecturecompanion.core.domain.NoteKind
import com.lecturecompanion.core.domain.RecordingSegment
import com.lecturecompanion.core.domain.SegmentState

fun CourseEntity.toDomain(): Course = Course(
    id = id,
    title = title,
    code = code,
    professor = professor,
    semester = semester,
    colorArgb = colorArgb,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun Course.toEntity(): CourseEntity = CourseEntity(
    id = id,
    title = title,
    code = code,
    professor = professor,
    semester = semester,
    colorArgb = colorArgb,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun LectureEntity.toDomain(): Lecture = Lecture(
    id = id,
    courseId = courseId,
    title = title,
    recordedAt = recordedAt,
    durationMs = durationMs,
    state = LectureState.entries.firstOrNull { it.name == state } ?: LectureState.DRAFT,
    photoPath = photoPath,
    playbackPath = playbackPath,
    interrupted = interrupted,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun Lecture.toEntity(): LectureEntity = LectureEntity(
    id = id,
    courseId = courseId,
    title = title,
    recordedAt = recordedAt,
    durationMs = durationMs,
    state = state.name,
    photoPath = photoPath,
    playbackPath = playbackPath,
    interrupted = interrupted,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun NoteEntity.toDomain(): Note = Note(
    id = id,
    lectureId = lectureId,
    body = body,
    timestampMs = timestampMs,
    kind = NoteKind.entries.firstOrNull { it.name == kind } ?: NoteKind.QUICK,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun Note.toEntity(): NoteEntity = NoteEntity(
    id = id,
    lectureId = lectureId,
    body = body,
    timestampMs = timestampMs,
    kind = kind.name,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun BookmarkEntity.toDomain(): Bookmark = Bookmark(
    id = id,
    lectureId = lectureId,
    label = label,
    type = BookmarkType.fromStorage(type),
    timestampMs = timestampMs,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun Bookmark.toEntity(): BookmarkEntity = BookmarkEntity(
    id = id,
    lectureId = lectureId,
    label = label,
    type = type.name,
    timestampMs = timestampMs,
    createdAt = createdAt,
    updatedAt = updatedAt,
    rev = rev,
    deletedAt = deletedAt,
)

fun RecordingSegmentEntity.toDomain(): RecordingSegment = RecordingSegment(
    id = id,
    lectureId = lectureId,
    index = index,
    startMs = startMs,
    endMs = endMs,
    sizeBytes = sizeBytes,
    sha256 = sha256,
    fileName = fileName,
    state = SegmentState.entries.firstOrNull { it.name == state } ?: SegmentState.FINALIZED,
    createdAt = createdAt,
)

fun RecordingSegment.toEntity(): RecordingSegmentEntity = RecordingSegmentEntity(
    id = id,
    lectureId = lectureId,
    index = index,
    startMs = startMs,
    endMs = endMs,
    sizeBytes = sizeBytes,
    sha256 = sha256,
    fileName = fileName,
    state = state.name,
    createdAt = createdAt,
)
