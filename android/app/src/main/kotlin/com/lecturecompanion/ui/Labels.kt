package com.lecturecompanion.ui

import androidx.annotation.StringRes
import com.lecturecompanion.R
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.RecordingError
import com.lecturecompanion.core.domain.SegmentState

@StringRes
fun RecordingError.messageRes(): Int = when (this) {
    RecordingError.PERMISSION_DENIED -> R.string.recording_error_permission
    RecordingError.MICROPHONE_BUSY -> R.string.recording_error_mic_busy
    RecordingError.OUT_OF_SPACE -> R.string.recording_error_out_of_space
    RecordingError.AUDIO_FOCUS_LOST -> R.string.recording_error_focus
    RecordingError.RECORDING_SILENCED -> R.string.recording_error_silenced
    RecordingError.CODEC_ERROR -> R.string.recording_error_codec
    RecordingError.IO_ERROR -> R.string.recording_error_io
    RecordingError.SERVICE_START_FAILED -> R.string.recording_error_service
}

@StringRes
fun BookmarkType.labelRes(): Int = when (this) {
    BookmarkType.IMPORTANT -> R.string.bookmark_important
    BookmarkType.QUESTION -> R.string.bookmark_question
    BookmarkType.UNCLEAR -> R.string.bookmark_unclear
    BookmarkType.EXAM -> R.string.bookmark_exam
    BookmarkType.HOMEWORK -> R.string.bookmark_homework
    BookmarkType.FREE_NOTE -> R.string.bookmark_free_note
}

@StringRes
fun LectureState.labelRes(): Int = when (this) {
    LectureState.DRAFT -> R.string.lecture_state_draft
    LectureState.RECORDING -> R.string.lecture_state_recording
    LectureState.RECORDED -> R.string.lecture_state_recorded
    LectureState.TRANSCRIBED -> R.string.lecture_state_transcribed
    LectureState.READY -> R.string.lecture_state_ready
    LectureState.ARCHIVED -> R.string.lecture_state_archived
    LectureState.INTERRUPTED -> R.string.lecture_state_interrupted
}

@StringRes
fun SegmentState.labelRes(): Int = when (this) {
    SegmentState.PARTIAL -> R.string.segment_state_partial
    SegmentState.FINALIZED -> R.string.segment_state_finalized
    SegmentState.RECOVERED -> R.string.segment_state_recovered
    SegmentState.CORRUPT -> R.string.segment_state_corrupt
}
