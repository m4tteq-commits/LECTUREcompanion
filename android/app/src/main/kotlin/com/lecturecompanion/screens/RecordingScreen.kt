package com.lecturecompanion.screens

import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material3.AssistChip
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.lecturecompanion.R
import com.lecturecompanion.capture.CaptureState
import com.lecturecompanion.core.designsystem.InfoCard
import com.lecturecompanion.core.designsystem.SectionHeader
import com.lecturecompanion.core.designsystem.Spacing
import com.lecturecompanion.core.designsystem.StatusPill
import com.lecturecompanion.core.domain.Bookmark
import com.lecturecompanion.core.domain.BookmarkType
import com.lecturecompanion.core.domain.DurationFormat
import com.lecturecompanion.core.domain.Note
import com.lecturecompanion.core.domain.PauseReason
import com.lecturecompanion.core.domain.RecorderState
import com.lecturecompanion.ui.formatDate
import com.lecturecompanion.ui.labelRes
import com.lecturecompanion.ui.messageRes
import com.lecturecompanion.viewmodel.RecordingFeedback
import com.lecturecompanion.viewmodel.RecordingViewModel

@Composable
fun RecordingScreen(
    viewModel: RecordingViewModel,
    onOpenLecture: (String) -> Unit,
    onBack: () -> Unit,
) {
    val context = LocalContext.current
    val capture by viewModel.capture.collectAsStateWithLifecycle()
    val lecture by viewModel.lecture.collectAsStateWithLifecycle()
    val notes by viewModel.notes.collectAsStateWithLifecycle()
    val bookmarks by viewModel.bookmarks.collectAsStateWithLifecycle()
    val feedback = viewModel.feedback

    val thisIsActiveSession = capture.lectureId == viewModel.lectureId
    val canEdit = thisIsActiveSession &&
        (capture.phase == RecorderState.RECORDING || capture.phase == RecorderState.PAUSED)

    LaunchedEffect(capture.phase, capture.lectureId) {
        if (capture.phase == RecorderState.READY && capture.lectureId == viewModel.lectureId) {
            onOpenLecture(viewModel.lectureId)
        }
    }

    LaunchedEffect(feedback) {
        if (feedback != null) {
            kotlinx.coroutines.delay(4_000)
            viewModel.clearFeedback()
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = Spacing.md.dp),
        verticalArrangement = Arrangement.spacedBy(Spacing.md.dp),
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(top = Spacing.sm.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            IconButton(onClick = onBack) {
                Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = stringResource(R.string.capture_close))
            }
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = lecture?.title ?: stringResource(R.string.recording_title),
                    style = MaterialTheme.typography.titleLarge,
                )
                lecture?.let {
                    Text(
                        text = formatDate(it.recordedAt),
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
            PhaseBadge(phase = capture.phase)
        }

        if (!thisIsActiveSession && !capture.active) {
            InfoCard(
                title = stringResource(R.string.recording_not_active),
                body = stringResource(R.string.lecture_interrupted_warning),
            )
            OutlinedButton(
                onClick = { onOpenLecture(viewModel.lectureId) },
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(stringResource(R.string.recording_open_lecture))
            }
            return@Column
        }

        OutlinedCard(modifier = Modifier.fillMaxWidth()) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(Spacing.lg.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
            ) {
                Row(
                    horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    if (capture.phase == RecorderState.RECORDING) {
                        RecordingPulse()
                    }
                    Text(
                        text = DurationFormat.elapsed(capture.elapsedMs),
                        style = MaterialTheme.typography.displayLarge,
                        fontWeight = FontWeight.SemiBold,
                        textAlign = TextAlign.Center,
                    )
                }
                Text(
                    text = when (capture.phase) {
                        RecorderState.PREPARING -> stringResource(R.string.recording_status_preparing)
                        RecorderState.RECORDING -> stringResource(R.string.recording_waveform_hint)
                        RecorderState.PAUSED -> stringResource(R.string.recording_status_paused)
                        RecorderState.FINALIZING -> stringResource(R.string.recording_finalizing_body)
                        RecorderState.READY -> stringResource(R.string.recording_ready_redirect)
                        RecorderState.ERROR -> stringResource(R.string.recording_status_error)
                        RecorderState.IDLE -> stringResource(R.string.recording_not_active)
                    },
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    textAlign = TextAlign.Center,
                )
                Text(
                    text = stringResource(R.string.recording_segment_count, capture.segmentCount),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
        }

        val pauseReason = capture.pauseReason
        if (capture.phase == RecorderState.PAUSED && pauseReason != null) {
            if (pauseReason == PauseReason.AUDIO_FOCUS_LOST) {
                InfoCard(
                    title = stringResource(R.string.recording_status_paused),
                    body = stringResource(R.string.recording_paused_focus),
                )
            } else if (pauseReason == PauseReason.RECORDING_SILENCED) {
                InfoCard(
                    title = stringResource(R.string.recording_status_paused),
                    body = stringResource(R.string.recording_paused_silenced),
                )
            }
        }

        if (capture.error != null) {
            OutlinedCard {
                Column(
                    modifier = Modifier.padding(Spacing.md.dp),
                    verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                ) {
                    Text(
                        text = stringResource(capture.error!!.messageRes()),
                        color = MaterialTheme.colorScheme.error,
                        style = MaterialTheme.typography.bodyMedium,
                    )
                    OutlinedButton(
                        onClick = { onOpenLecture(viewModel.lectureId) },
                        modifier = Modifier.fillMaxWidth(),
                    ) {
                        Text(stringResource(R.string.recording_open_lecture))
                    }
                }
            }
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(Spacing.md.dp),
        ) {
            if (capture.phase == RecorderState.RECORDING) {
                OutlinedButton(
                    onClick = { viewModel.pause(context) },
                    modifier = Modifier
                        .weight(1f)
                        .height(60.dp),
                ) {
                    Text(stringResource(R.string.recording_pause))
                }
            } else if (capture.phase == RecorderState.PAUSED) {
                Button(
                    onClick = { viewModel.resume(context) },
                    modifier = Modifier
                        .weight(1f)
                        .height(60.dp),
                ) {
                    Text(stringResource(R.string.recording_resume))
                }
            } else if (capture.phase == RecorderState.PREPARING) {
                OutlinedButton(
                    onClick = {},
                    enabled = false,
                    modifier = Modifier
                        .weight(1f)
                        .height(60.dp),
                ) {
                    CircularProgressIndicator(modifier = Modifier.size(22.dp), strokeWidth = 2.dp)
                }
            } else {
                Spacer(Modifier.weight(1f))
            }

            Button(
                onClick = { viewModel.stop(context) },
                enabled = capture.phase == RecorderState.RECORDING || capture.phase == RecorderState.PAUSED,
                colors = ButtonDefaults.buttonColors(
                    containerColor = MaterialTheme.colorScheme.error,
                    contentColor = MaterialTheme.colorScheme.onError,
                ),
                modifier = Modifier
                    .weight(1f)
                    .height(60.dp),
            ) {
                Icon(
                    painter = painterResource(R.drawable.ic_stop),
                    contentDescription = null,
                    modifier = Modifier.size(20.dp),
                )
                Spacer(Modifier.width(Spacing.xs.dp))
                Text(stringResource(R.string.recording_stop))
            }
        }

        if (capture.phase == RecorderState.FINALIZING) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.Center,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                CircularProgressIndicator(modifier = Modifier.size(22.dp), strokeWidth = 2.dp)
                Spacer(Modifier.width(Spacing.sm.dp))
                Text(stringResource(R.string.recording_finalizing_body), style = MaterialTheme.typography.bodySmall)
            }
        }

        SectionHeader(
            title = stringResource(R.string.recording_quick_note),
            subtitle = stringResource(R.string.recording_quick_note_hint),
        )
        OutlinedTextField(
            value = viewModel.noteDraft,
            onValueChange = viewModel::updateNoteDraft,
            placeholder = { Text(stringResource(R.string.recording_quick_note_hint)) },
            minLines = 2,
            enabled = canEdit,
            modifier = Modifier.fillMaxWidth(),
        )
        Button(
            onClick = viewModel::addQuickNote,
            enabled = canEdit,
            modifier = Modifier.fillMaxWidth(),
        ) {
            Icon(Icons.Filled.Add, contentDescription = null, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(Spacing.xs.dp))
            Text(stringResource(R.string.recording_add_note))
        }

        val feedbackText = feedback?.let { item ->
            when (item) {
                is RecordingFeedback.NoteAdded -> stringResource(
                    R.string.recording_note_added,
                    DurationFormat.elapsed(item.timestampMs),
                )
                is RecordingFeedback.BookmarkAdded -> stringResource(
                    R.string.recording_bookmark_added,
                    stringResource(item.type.labelRes()),
                    DurationFormat.elapsed(item.timestampMs),
                )
                RecordingFeedback.NoteEmpty -> stringResource(R.string.recording_note_empty)
            }
        }
        if (feedbackText != null) {
            Text(
                text = feedbackText,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.primary,
            )
        }

        SectionHeader(title = stringResource(R.string.recording_bookmark_types))
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        ) {
            BookmarkType.entries.forEach { type ->
                AssistChip(
                    onClick = { viewModel.addBookmark(type) },
                    enabled = canEdit,
                    label = { Text(stringResource(type.labelRes())) },
                )
            }
        }

        SectionHeader(title = stringResource(R.string.recording_timeline))
        if (notes.isEmpty() && bookmarks.isEmpty()) {
            Text(
                text = stringResource(R.string.recording_no_notes),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        val timeline = buildList {
            notes.forEach { add(TimelineItem.NoteItem(it)) }
            bookmarks.forEach { add(TimelineItem.BookmarkItem(it)) }
        }.sortedBy { item ->
            when (item) {
                is TimelineItem.NoteItem -> item.note.timestampMs ?: Long.MAX_VALUE
                is TimelineItem.BookmarkItem -> item.bookmark.timestampMs
            }
        }
        timeline.forEach { item ->
            when (item) {
                is TimelineItem.NoteItem -> TimelineNote(item.note)
                is TimelineItem.BookmarkItem -> TimelineBookmark(item.bookmark)
            }
        }

        Text(
            text = stringResource(R.string.capture_consent_note),
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.padding(bottom = Spacing.lg.dp),
        )
    }
}

@Composable
private fun PhaseBadge(phase: RecorderState) {
    val label = when (phase) {
        RecorderState.PREPARING -> stringResource(R.string.recording_status_preparing)
        RecorderState.RECORDING -> stringResource(R.string.recording_status_recording)
        RecorderState.PAUSED -> stringResource(R.string.recording_status_paused)
        RecorderState.FINALIZING -> stringResource(R.string.recording_status_finalizing)
        RecorderState.READY -> stringResource(R.string.recording_status_ready)
        RecorderState.ERROR -> stringResource(R.string.recording_status_error)
        RecorderState.IDLE -> stringResource(R.string.recording_status_ready)
    }
    StatusPill(text = label)
}

@Composable
private fun RecordingPulse() {
    val transition = rememberInfiniteTransition(label = "recording-pulse")
    val alpha by transition.animateFloat(
        initialValue = 1f,
        targetValue = 0.25f,
        animationSpec = infiniteRepeatable(tween(700), RepeatMode.Reverse),
        label = "recording-alpha",
    )
    val description = stringResource(R.string.recording_mic_active)
    Box(
        modifier = Modifier
            .size(14.dp)
            .alpha(alpha)
            .background(Color(0xFFD32F2F), CircleShape)
            .semantics { contentDescription = description },
    )
}

@Composable
private fun TimelineNote(note: Note) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .padding(vertical = Spacing.xs.dp),
        horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        verticalAlignment = Alignment.Top,
    ) {
        StatusPill(text = note.timestampMs?.let { DurationFormat.elapsed(it) } ?: "—")
        Text(
            text = note.body,
            style = MaterialTheme.typography.bodyMedium,
            modifier = Modifier.weight(1f),
        )
    }
}

@Composable
private fun TimelineBookmark(bookmark: Bookmark) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .padding(vertical = Spacing.xs.dp),
        horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        StatusPill(text = DurationFormat.elapsed(bookmark.timestampMs))
        Text(
            text = stringResource(bookmark.type.labelRes()),
            style = MaterialTheme.typography.bodyMedium,
            modifier = Modifier.weight(1f),
        )
    }
}

private sealed interface TimelineItem {
    data class NoteItem(val note: Note) : TimelineItem
    data class BookmarkItem(val bookmark: Bookmark) : TimelineItem
}
