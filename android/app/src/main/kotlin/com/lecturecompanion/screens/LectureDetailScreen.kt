package com.lecturecompanion.screens

import android.graphics.BitmapFactory
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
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
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.lecturecompanion.R
import com.lecturecompanion.capture.CaptureState
import com.lecturecompanion.core.designsystem.LoadingState
import com.lecturecompanion.core.designsystem.SectionHeader
import com.lecturecompanion.core.designsystem.Spacing
import com.lecturecompanion.core.designsystem.StatusPill
import com.lecturecompanion.core.domain.Bookmark
import com.lecturecompanion.core.domain.DurationFormat
import com.lecturecompanion.core.domain.Lecture
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.Note
import com.lecturecompanion.core.domain.NoteKind
import com.lecturecompanion.core.domain.RecordingSegment
import com.lecturecompanion.core.domain.SegmentState
import com.lecturecompanion.ui.formatDate
import com.lecturecompanion.ui.formatDateTime
import com.lecturecompanion.ui.formatFileSize
import com.lecturecompanion.ui.labelRes
import com.lecturecompanion.viewmodel.DetailMessage
import com.lecturecompanion.viewmodel.LectureDetailViewModel
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.io.File

@Composable
fun LectureDetailScreen(
    viewModel: LectureDetailViewModel,
    onBack: () -> Unit,
    onOpenRecording: (String) -> Unit,
) {
    val context = LocalContext.current
    val lecture by viewModel.lecture.collectAsStateWithLifecycle()
    val notes by viewModel.notes.collectAsStateWithLifecycle()
    val bookmarks by viewModel.bookmarks.collectAsStateWithLifecycle()
    val segments by viewModel.segments.collectAsStateWithLifecycle()
    val materials by viewModel.studyMaterials.collectAsStateWithLifecycle()
    val courses by viewModel.courses.collectAsStateWithLifecycle()
    val capture by viewModel.capture.collectAsStateWithLifecycle()

    var renameOpen by remember { mutableStateOf(false) }
    var renameText by remember { mutableStateOf("") }
    var moveOpen by remember { mutableStateOf(false) }
    var deleteOpen by remember { mutableStateOf(false) }
    val snackbar = remember { SnackbarHostState() }

    val messageText = viewModel.message?.let { message ->
        stringResource(
            when (message) {
                DetailMessage.FINAL_NOTE_SAVED -> R.string.lecture_final_note_saved
                DetailMessage.PHOTO_SAVED -> R.string.lecture_photo_saved
                DetailMessage.PHOTO_ERROR -> R.string.lecture_photo_error
                DetailMessage.RENAMED -> R.string.lecture_renamed
                DetailMessage.DELETED -> R.string.lecture_deleted
                DetailMessage.PLAYBACK_ERROR -> R.string.lecture_play_error
                DetailMessage.CAPTURE_ACTIVE -> R.string.lecture_delete_active
            },
        )
    }
    LaunchedEffect(viewModel.message, messageText) {
        if (messageText != null) {
            snackbar.showSnackbar(messageText)
            viewModel.clearMessage()
        }
    }

    val photoLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.PickVisualMedia(),
    ) { uri ->
        if (uri != null) viewModel.attachPhoto(uri)
    }

    Scaffold(snackbarHost = { SnackbarHost(snackbar) }) { padding ->
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding)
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
                    Icon(
                        Icons.AutoMirrored.Filled.ArrowBack,
                        contentDescription = stringResource(R.string.capture_close),
                    )
                }
                Text(
                    text = stringResource(R.string.lecture_detail_title),
                    style = MaterialTheme.typography.titleLarge,
                    modifier = Modifier.weight(1f),
                )
                lecture?.let { StatusPill(text = stringResource(it.state.labelRes())) }
            }

            val current = lecture
            if (current == null) {
                LoadingState(label = stringResource(R.string.lecture_loading))
                return@Column
            }

            HeaderCard(
                lecture = current,
                courseName = current.courseId?.let { id -> courses.firstOrNull { it.id == id }?.title },
                onEditTitle = {
                    renameText = current.title
                    renameOpen = true
                },
            )

            if (current.state == LectureState.INTERRUPTED || current.interrupted) {
                WarningCard(
                    title = stringResource(R.string.lecture_state_interrupted),
                    body = stringResource(R.string.lecture_interrupted_warning),
                )
            }

            LocalStatusCard(
                lecture = current,
                segments = segments,
                playbackError = capture.playbackError.takeIf { capture.lectureId == current.id },
            )

            PlaybackRow(
                hasPlayback = !current.playbackPath.isNullOrBlank(),
                isPlaying = viewModel.isPlaying,
                positionMs = viewModel.positionMs,
                durationMs = viewModel.durationMs,
                onToggle = viewModel::togglePlayback,
            )

            val photoPath = current.photoPath
            if (photoPath != null) {
                PhotoCard(path = photoPath)
            }

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
            ) {
                OutlinedButton(
                    onClick = { photoLauncher.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                    modifier = Modifier.weight(1f),
                ) {
                    Text(
                        stringResource(
                            if (current.photoPath == null) R.string.lecture_attach_photo
                            else R.string.lecture_replace_photo,
                        ),
                    )
                }
                OutlinedButton(
                    onClick = { moveOpen = true },
                    modifier = Modifier.weight(1f),
                ) {
                    Text(stringResource(R.string.lecture_move_course))
                }
            }

            val isActiveCapture = capture.active && capture.lectureId == current.id
            if (isActiveCapture) {
                Button(
                    onClick = { onOpenRecording(current.id) },
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text(stringResource(R.string.lecture_continue_recording))
                }
            }

            SectionHeader(title = stringResource(R.string.lecture_notes))
            if (notes.isEmpty()) {
                Text(
                    text = stringResource(R.string.lecture_no_notes),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            notes.forEach { note ->
                NoteRow(note = note, onDelete = { viewModel.deleteNote(note.id) })
            }

            OutlinedTextField(
                value = viewModel.finalNoteDraft,
                onValueChange = viewModel::updateFinalNote,
                label = { Text(stringResource(R.string.lecture_final_note)) },
                placeholder = { Text(stringResource(R.string.lecture_final_note_hint)) },
                minLines = 2,
                modifier = Modifier.fillMaxWidth(),
            )
            Button(
                onClick = viewModel::saveFinalNote,
                enabled = viewModel.finalNoteDraft.isNotBlank(),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(stringResource(R.string.lecture_save_final_note))
            }

            SectionHeader(title = stringResource(R.string.lecture_bookmarks))
            if (bookmarks.isEmpty()) {
                Text(
                    text = stringResource(R.string.lecture_no_bookmarks),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            bookmarks.forEach { bookmark ->
                BookmarkRow(bookmark = bookmark, onDelete = { viewModel.deleteBookmark(bookmark.id) })
            }

            if (materials.isNotEmpty()) {
                SectionHeader(title = "Materiale sincronizate")
                StudyMaterialList(materials)
            }
            StudioDocuments(viewModel.lectureId, viewModel.studioSync)

            SectionHeader(title = stringResource(R.string.lecture_segments))
            if (segments.isEmpty()) {
                Text(
                    text = stringResource(R.string.lecture_no_segments),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            segments.forEach { segment ->
                SegmentRow(segment = segment)
            }

            HorizontalDivider()

            if (!isActiveCapture) {
                OutlinedButton(
                    onClick = { deleteOpen = true },
                    colors = ButtonDefaults.outlinedButtonColors(contentColor = MaterialTheme.colorScheme.error),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Icon(Icons.Filled.Delete, contentDescription = null, modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(Spacing.xs.dp))
                    Text(stringResource(R.string.lecture_delete))
                }
            } else {
                Text(
                    text = stringResource(R.string.lecture_delete_active),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }

            Text(
                text = stringResource(R.string.lecture_offline_note),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(bottom = Spacing.xl.dp),
            )
        }
    }

    if (renameOpen) {
        AlertDialog(
            onDismissRequest = { renameOpen = false },
            title = { Text(stringResource(R.string.lecture_rename)) },
            text = {
                OutlinedTextField(
                    value = renameText,
                    onValueChange = { renameText = it.take(120) },
                    label = { Text(stringResource(R.string.lecture_rename_hint)) },
                    singleLine = true,
                )
            },
            confirmButton = {
                TextButton(
                    onClick = {
                        viewModel.rename(renameText)
                        renameOpen = false
                    },
                ) { Text(stringResource(R.string.capture_save)) }
            },
            dismissButton = {
                TextButton(onClick = { renameOpen = false }) {
                    Text(stringResource(R.string.capture_cancel))
                }
            },
        )
    }

    if (moveOpen) {
        AlertDialog(
            onDismissRequest = { moveOpen = false },
            title = { Text(stringResource(R.string.lecture_move_course)) },
            text = {
                Column {
                    CourseChoice(
                        label = stringResource(R.string.lecture_no_course),
                        selected = lecture?.courseId == null,
                        onClick = {
                            viewModel.moveToCourse(null)
                            moveOpen = false
                        },
                    )
                    courses.forEach { course ->
                        CourseChoice(
                            label = course.title,
                            selected = lecture?.courseId == course.id,
                            onClick = {
                                viewModel.moveToCourse(course.id)
                                moveOpen = false
                            },
                        )
                    }
                }
            },
            confirmButton = {
                TextButton(onClick = { moveOpen = false }) {
                    Text(stringResource(R.string.capture_close))
                }
            },
        )
    }

    if (deleteOpen) {
        AlertDialog(
            onDismissRequest = { deleteOpen = false },
            title = { Text(stringResource(R.string.lecture_delete_confirm_title)) },
            text = { Text(stringResource(R.string.lecture_delete_confirm_body)) },
            confirmButton = {
                TextButton(
                    onClick = {
                        deleteOpen = false
                        viewModel.delete(onDeleted = onBack)
                    },
                ) {
                    Text(
                        text = stringResource(R.string.lecture_delete_confirm),
                        color = MaterialTheme.colorScheme.error,
                    )
                }
            },
            dismissButton = {
                TextButton(onClick = { deleteOpen = false }) {
                    Text(stringResource(R.string.capture_cancel))
                }
            },
        )
    }
}

@Composable
private fun HeaderCard(lecture: Lecture, courseName: String?, onEditTitle: () -> Unit) {
    OutlinedCard {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(Spacing.md.dp),
            verticalArrangement = Arrangement.spacedBy(Spacing.xs.dp),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(
                    text = lecture.title,
                    style = MaterialTheme.typography.headlineSmall,
                    fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.weight(1f),
                )
                IconButton(onClick = onEditTitle) {
                    Icon(Icons.Filled.Edit, contentDescription = stringResource(R.string.lecture_rename))
                }
            }
            Text(
                text = stringResource(R.string.lecture_meta_course) + ": " +
                    (courseName ?: stringResource(R.string.lecture_no_course)),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Text(
                text = stringResource(R.string.lecture_meta_date) + ": " + formatDateTime(lecture.recordedAt),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Text(
                text = stringResource(R.string.lecture_meta_duration) + ": " +
                    DurationFormat.human(lecture.durationMs) + " (" + DurationFormat.elapsed(lecture.durationMs) + ")",
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

@Composable
private fun WarningCard(title: String, body: String) {
    OutlinedCard {
        Row(
            modifier = Modifier.padding(Spacing.md.dp),
            horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        ) {
            Icon(Icons.Filled.Warning, contentDescription = null, tint = MaterialTheme.colorScheme.error)
            Column(verticalArrangement = Arrangement.spacedBy(Spacing.xs.dp)) {
                Text(text = title, style = MaterialTheme.typography.titleSmall)
                Text(
                    text = body,
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
        }
    }
}

@Composable
private fun LocalStatusCard(
    lecture: Lecture,
    segments: List<RecordingSegment>,
    playbackError: String?,
) {
    OutlinedCard {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(Spacing.md.dp),
            verticalArrangement = Arrangement.spacedBy(Spacing.xs.dp),
        ) {
            Text(
                text = stringResource(R.string.lecture_local_status_title),
                style = MaterialTheme.typography.titleSmall,
            )
            Text(
                text = if (lecture.playbackPath != null) {
                    stringResource(R.string.lecture_local_m4a)
                } else {
                    stringResource(R.string.lecture_local_no_m4a)
                },
                style = MaterialTheme.typography.bodyMedium,
                color = if (lecture.playbackPath != null) {
                    MaterialTheme.colorScheme.onSurfaceVariant
                } else {
                    MaterialTheme.colorScheme.error
                },
            )
            Text(
                text = stringResource(R.string.lecture_segment_count_local, segments.size),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            if (playbackError != null) {
                Text(
                    text = stringResource(R.string.lecture_remux_error, playbackError),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.error,
                )
            }
        }
    }
}

@Composable
private fun PlaybackRow(
    hasPlayback: Boolean,
    isPlaying: Boolean,
    positionMs: Long,
    durationMs: Long,
    onToggle: () -> Unit,
) {
    Row(
        modifier = Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.spacedBy(Spacing.md.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Button(
            onClick = onToggle,
            enabled = hasPlayback,
            modifier = Modifier.weight(1f),
        ) {
            if (isPlaying) {
                Icon(
                    painter = painterResource(R.drawable.ic_stop),
                    contentDescription = null,
                    modifier = Modifier.size(18.dp),
                )
            } else {
                Icon(
                    imageVector = Icons.Filled.PlayArrow,
                    contentDescription = null,
                    modifier = Modifier.size(18.dp),
                )
            }
            Spacer(Modifier.width(Spacing.xs.dp))
            Text(
                stringResource(
                    if (isPlaying) R.string.lecture_play_stop else R.string.lecture_play,
                ),
            )
        }
        if (isPlaying) {
            Text(
                text = stringResource(
                    R.string.lecture_playing_at,
                    DurationFormat.elapsed(positionMs),
                    DurationFormat.elapsed(durationMs),
                ),
                style = MaterialTheme.typography.bodySmall,
            )
        }
    }
}

@Composable
private fun PhotoCard(path: String) {
    val bitmap by produceState<ImageBitmap?>(initialValue = null, path) {
        value = withContext(Dispatchers.IO) {
            val options = BitmapFactory.Options().apply { inSampleSize = 4 }
            BitmapFactory.decodeFile(path, options)?.asImageBitmap()
        }
    }
    OutlinedCard {
        Column(
            modifier = Modifier.padding(Spacing.md.dp),
            verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        ) {
            Text(
                text = stringResource(R.string.lecture_photo_attached),
                style = MaterialTheme.typography.titleSmall,
            )
            val image = bitmap
            if (image != null) {
                Image(
                    bitmap = image,
                    contentDescription = stringResource(R.string.lecture_photo_attached),
                    contentScale = ContentScale.Crop,
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(180.dp)
                        .clip(RoundedCornerShape(12.dp)),
                )
            } else {
                Text(
                    text = File(path).name,
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
        }
    }
}

@Composable
private fun NoteRow(note: Note, onDelete: () -> Unit) {
    OutlinedCard {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = Spacing.md.dp, vertical = Spacing.sm.dp),
            horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
            verticalAlignment = Alignment.Top,
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Row(horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
                    StatusPill(
                        text = note.timestampMs?.let { DurationFormat.elapsed(it) } ?: "—",
                    )
                    if (note.kind == NoteKind.FINAL) {
                        StatusPill(text = stringResource(R.string.note_kind_final))
                    }
                }
                Text(
                    text = note.body,
                    style = MaterialTheme.typography.bodyMedium,
                    modifier = Modifier.padding(top = Spacing.xs.dp),
                )
                Text(
                    text = formatDateTime(note.createdAt),
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            IconButton(onClick = onDelete) {
                Icon(Icons.Filled.Delete, contentDescription = stringResource(R.string.capture_delete))
            }
        }
    }
}

@Composable
private fun BookmarkRow(bookmark: Bookmark, onDelete: () -> Unit) {
    OutlinedCard {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = Spacing.md.dp, vertical = Spacing.sm.dp),
            horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            StatusPill(text = DurationFormat.elapsed(bookmark.timestampMs))
            Text(
                text = stringResource(bookmark.type.labelRes()),
                style = MaterialTheme.typography.bodyMedium,
                modifier = Modifier.weight(1f),
            )
            IconButton(onClick = onDelete) {
                Icon(Icons.Filled.Delete, contentDescription = stringResource(R.string.capture_delete))
            }
        }
    }
}

@Composable
private fun SegmentRow(segment: RecordingSegment) {
    val context = LocalContext.current
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .padding(vertical = Spacing.xs.dp),
        horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        StatusPill(text = "#${segment.index + 1}")
        Column(modifier = Modifier.weight(1f)) {
            Text(
                text = segment.fileName + " • " +
                    DurationFormat.human(segment.endMs - segment.startMs) + " • " +
                    formatFileSize(context = context, bytes = segment.sizeBytes),
                style = MaterialTheme.typography.bodySmall,
            )
            Text(
                text = "SHA-256 ${segment.sha256?.take(16) ?: "—"}…",
                style = MaterialTheme.typography.labelSmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        StatusPill(text = stringResource(segment.state.labelRes()))
    }
}

@Composable
private fun CourseChoice(label: String, selected: Boolean, onClick: () -> Unit) {
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(vertical = Spacing.xs.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        RadioButton(selected = selected, onClick = onClick)
        Text(text = label, style = MaterialTheme.typography.bodyMedium)
    }
}
