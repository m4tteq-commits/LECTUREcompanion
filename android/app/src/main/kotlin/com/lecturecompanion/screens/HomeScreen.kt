package com.lecturecompanion.screens

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.provider.Settings
import android.text.format.Formatter
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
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
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.lecturecompanion.R
import com.lecturecompanion.core.data.RecoveryState
import com.lecturecompanion.core.designsystem.InfoCard
import com.lecturecompanion.core.designsystem.SectionHeader
import com.lecturecompanion.core.designsystem.Spacing
import com.lecturecompanion.core.designsystem.StatusPill
import com.lecturecompanion.core.domain.AppSettings
import com.lecturecompanion.core.domain.DurationFormat
import com.lecturecompanion.core.domain.Lecture
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.RecorderState
import com.lecturecompanion.core.domain.StoragePolicy
import com.lecturecompanion.ui.labelRes
import com.lecturecompanion.ui.messageRes
import com.lecturecompanion.viewmodel.HomeViewModel
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

@Composable
fun HomeScreen(
    viewModel: HomeViewModel,
    settings: AppSettings,
    onOpenRecording: (String) -> Unit,
    onOpenLecture: (String) -> Unit,
    onOpenLibrary: () -> Unit,
    onOpenCourses: () -> Unit,
    onOpenHyperOs: () -> Unit,
) {
    val context = LocalContext.current
    val courses by viewModel.courses.collectAsStateWithLifecycle()
    val recent by viewModel.recentLectures.collectAsStateWithLifecycle()
    val capture by viewModel.capture.collectAsStateWithLifecycle()
    val recovery by viewModel.recovery.collectAsStateWithLifecycle()
    val storage by viewModel.storage.collectAsStateWithLifecycle()

    var showPermissionRationale by remember { mutableStateOf(false) }
    var notificationWarningDismissed by remember { mutableStateOf(false) }

    val startRecording: () -> Unit = {
        viewModel.startRecording(
            context = context,
            segmentMinutes = settings.segmentMinutes,
            onStarted = onOpenRecording,
            onFailure = {},
        )
    }

    val notificationLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission(),
    ) { granted -> viewModel.onNotificationsPermissionResult(!granted) }

    val permissionLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions(),
    ) { result ->
        val mic = result[Manifest.permission.RECORD_AUDIO] == true
        val notifications = result[Manifest.permission.POST_NOTIFICATIONS] == true
        viewModel.onNotificationsPermissionResult(!notifications)
        if (mic) {
            startRecording()
        } else {
            showPermissionRationale = true
        }
    }

    val micGranted = ContextCompat.checkSelfPermission(
        context,
        Manifest.permission.RECORD_AUDIO,
    ) == PackageManager.PERMISSION_GRANTED
    val notificationGranted = ContextCompat.checkSelfPermission(
        context,
        Manifest.permission.POST_NOTIFICATIONS,
    ) == PackageManager.PERMISSION_GRANTED

    LaunchedEffect(Unit) {
        viewModel.refreshStorage()
    }
    LaunchedEffect(capture.phase) {
        if (capture.phase == RecorderState.READY || capture.phase == RecorderState.ERROR) {
            viewModel.refreshStorage()
        }
    }

    val recoveryInProgress = recovery is RecoveryState.Pending || recovery is RecoveryState.Running
    val canRecord = !recoveryInProgress && !viewModel.starting && !capture.active

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(Spacing.md.dp),
        verticalArrangement = Arrangement.spacedBy(Spacing.md.dp),
    ) {
        Text(
            text = stringResource(R.string.home_title),
            style = MaterialTheme.typography.headlineMedium,
        )
        Text(
            text = stringResource(R.string.home_subtitle_capture),
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )

        val activeLectureId = capture.lectureId
        if (activeLectureId != null && capture.phase != RecorderState.IDLE) {
            ActiveCaptureCard(
                phase = capture.phase,
                elapsedMs = capture.elapsedMs,
                errorRes = capture.error?.messageRes(),
                onOpen = {
                    if (capture.active) onOpenRecording(activeLectureId) else onOpenLecture(activeLectureId)
                },
            )
        }

        if (recoveryInProgress) {
            InfoCard(
                title = stringResource(R.string.home_recovery_wait),
                body = stringResource(R.string.capture_storage_checking),
            )
        }

        val done = recovery as? RecoveryState.Done
        if (done != null && done.summary.foundAnything && !viewModel.recoveryDismissed) {
            OutlinedCard {
                Column(
                    modifier = Modifier.padding(Spacing.md.dp),
                    verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                ) {
                    Text(
                        text = stringResource(R.string.home_recovery_title),
                        style = MaterialTheme.typography.titleMedium,
                    )
                    Text(
                        text = stringResource(
                            R.string.home_recovery_body,
                            done.summary.recoveredParts,
                            done.summary.interruptedLectures,
                        ),
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
                        OutlinedButton(onClick = onOpenLibrary) {
                            Text(stringResource(R.string.home_see_library))
                        }
                        TextButton(onClick = viewModel::dismissRecovery) {
                            Text(stringResource(R.string.home_dismiss))
                        }
                    }
                }
            }
        }

        val failed = recovery as? RecoveryState.Failed
        if (failed != null) {
            OutlinedCard {
                Column(
                    modifier = Modifier.padding(Spacing.md.dp),
                    verticalArrangement = Arrangement.spacedBy(Spacing.xs.dp),
                ) {
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Icon(Icons.Filled.Warning, contentDescription = null)
                        Text(
                            text = stringResource(R.string.home_recovery_failed),
                            style = MaterialTheme.typography.titleMedium,
                        )
                    }
                    Text(
                        text = stringResource(R.string.home_recovery_failed_body),
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
        }

        if (viewModel.startError != null) {
            ErrorCard(
                textRes = viewModel.startError!!.messageRes(),
                onDismiss = viewModel::clearError,
            )
        }

        if (viewModel.notificationsDenied && !notificationWarningDismissed) {
            OutlinedCard {
                Column(
                    modifier = Modifier.padding(Spacing.md.dp),
                    verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                ) {
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Icon(Icons.Filled.Info, contentDescription = null)
                        Text(
                            text = stringResource(R.string.home_notifications_denied),
                            style = MaterialTheme.typography.bodyMedium,
                        )
                    }
                    TextButton(onClick = { notificationWarningDismissed = true }) {
                        Text(stringResource(R.string.home_dismiss))
                    }
                }
            }
        }

        SectionHeader(
            title = stringResource(R.string.home_course),
            subtitle = stringResource(R.string.home_course_hint),
        )
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        ) {
            FilterChip(
                selected = viewModel.selectedCourseId == null,
                onClick = { viewModel.selectCourse(null) },
                label = { Text(stringResource(R.string.home_no_course)) },
            )
            courses.forEach { course ->
                FilterChip(
                    selected = viewModel.selectedCourseId == course.id,
                    onClick = { viewModel.selectCourse(course.id) },
                    label = { Text(course.title) },
                )
            }
        }

        OutlinedTextField(
            value = viewModel.title,
            onValueChange = viewModel::updateTitle,
            label = { Text(stringResource(R.string.home_title_hint)) },
            singleLine = true,
            modifier = Modifier.fillMaxWidth(),
        )

        Button(
            onClick = {
                if (!micGranted) {
                    if (notificationGranted) {
                        permissionLauncher.launch(arrayOf(Manifest.permission.RECORD_AUDIO))
                    } else {
                        permissionLauncher.launch(
                            arrayOf(
                                Manifest.permission.RECORD_AUDIO,
                                Manifest.permission.POST_NOTIFICATIONS,
                            ),
                        )
                    }
                } else {
                    if (!notificationGranted) {
                        notificationLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                    }
                    startRecording()
                }
            },
            enabled = canRecord,
            modifier = Modifier
                .fillMaxWidth()
                .height(76.dp),
        ) {
            if (viewModel.starting) {
                CircularProgressIndicator(
                    modifier = Modifier.height(24.dp),
                    color = MaterialTheme.colorScheme.onPrimary,
                    strokeWidth = 2.dp,
                )
            } else {
                Icon(
                    painter = painterResource(R.drawable.ic_mic),
                    contentDescription = null,
                    modifier = Modifier.size(26.dp),
                )
                Spacer(Modifier.width(Spacing.sm.dp))
                Text(
                    text = stringResource(R.string.home_record),
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                )
            }
        }

        Text(
            text = stringResource(R.string.capture_consent_note),
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )

        val minFree = StoragePolicy.minimumFreeBytes(settings.segmentMinutes * 60_000L)
        if (storage.freeBytes < minFree) {
            OutlinedCard {
                Row(
                    modifier = Modifier.padding(Spacing.md.dp),
                    horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Icon(Icons.Filled.Warning, contentDescription = null, tint = MaterialTheme.colorScheme.error)
                    Text(
                        text = stringResource(
                            R.string.capture_storage_low,
                            Formatter.formatShortFileSize(context, minFree),
                        ),
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.error,
                    )
                }
            }
        } else {
            Text(
                text = stringResource(
                    R.string.capture_storage_free,
                    Formatter.formatShortFileSize(context, storage.freeBytes),
                ),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        ) {
            OutlinedButton(onClick = onOpenCourses, modifier = Modifier.weight(1f)) {
                Text(stringResource(R.string.home_manage_courses))
            }
            OutlinedButton(onClick = onOpenHyperOs, modifier = Modifier.weight(1f)) {
                Text(stringResource(R.string.home_hyperos))
            }
        }

        SectionHeader(
            title = stringResource(R.string.home_recent),
            subtitle = stringResource(R.string.home_recent_hint),
        )
        if (recent.isEmpty()) {
            OutlinedCard {
                Text(
                    text = stringResource(R.string.library_empty_body_new),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    modifier = Modifier.padding(Spacing.md.dp),
                )
            }
        } else {
            recent.forEach { lecture ->
                RecentLectureRow(lecture = lecture, onClick = { onOpenLecture(lecture.id) })
            }
        }

        TextButton(onClick = onOpenLibrary, modifier = Modifier.fillMaxWidth()) {
            Text(stringResource(R.string.home_see_library))
        }
    }

    if (showPermissionRationale) {
        AlertDialog(
            onDismissRequest = { showPermissionRationale = false },
            title = { Text(stringResource(R.string.permission_mic_title)) },
            text = { Text(stringResource(R.string.permission_mic_body)) },
            confirmButton = {
                TextButton(
                    onClick = {
                        showPermissionRationale = false
                        val intent = Intent(
                            Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
                            Uri.fromParts("package", context.packageName, null),
                        )
                        context.startActivity(intent)
                    },
                ) { Text(stringResource(R.string.permission_open_settings)) }
            },
            dismissButton = {
                TextButton(onClick = { showPermissionRationale = false }) {
                    Text(stringResource(R.string.permission_cancel))
                }
            },
        )
    }
}

@Composable
private fun ActiveCaptureCard(
    phase: RecorderState,
    elapsedMs: Long,
    errorRes: Int?,
    onOpen: () -> Unit,
) {
    val title = when (phase) {
        RecorderState.PREPARING -> stringResource(R.string.recording_status_preparing)
        RecorderState.RECORDING -> stringResource(R.string.home_recording_active)
        RecorderState.PAUSED -> stringResource(R.string.recording_status_paused)
        RecorderState.FINALIZING -> stringResource(R.string.recording_status_finalizing)
        RecorderState.READY -> stringResource(R.string.recording_status_ready)
        RecorderState.ERROR -> stringResource(R.string.recording_status_error)
        RecorderState.IDLE -> stringResource(R.string.recording_status_ready)
    }
    OutlinedCard {
        Column(
            modifier = Modifier.padding(Spacing.md.dp),
            verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text(text = title, style = MaterialTheme.typography.titleMedium)
                if (phase == RecorderState.RECORDING) {
                    StatusPill(text = DurationFormat.elapsed(elapsedMs))
                } else {
                    Text(
                        text = DurationFormat.elapsed(elapsedMs),
                        style = MaterialTheme.typography.titleMedium,
                    )
                }
            }
            if (errorRes != null) {
                Text(
                    text = stringResource(errorRes),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.error,
                )
            }
            OutlinedButton(onClick = onOpen, modifier = Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.home_open_recording))
            }
        }
    }
}

@Composable
private fun RecentLectureRow(lecture: Lecture, onClick: () -> Unit) {
    val formatter = remember {
        DateTimeFormatter.ofPattern("dd MMM yyyy, HH:mm", Locale.forLanguageTag("ro"))
    }
    val date = remember(lecture.recordedAt) {
        Instant.ofEpochMilli(lecture.recordedAt).atZone(ZoneId.systemDefault()).format(formatter)
    }
    OutlinedCard(
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick),
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(Spacing.md.dp),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Text(text = lecture.title, style = MaterialTheme.typography.titleMedium)
                Text(
                    text = "$date • ${DurationFormat.human(lecture.durationMs)}",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            StatusPill(text = stringResource(lecture.state.labelRes()))
        }
    }
}

@Composable
private fun ErrorCard(textRes: Int, onDismiss: () -> Unit) {
    OutlinedCard {
        Column(
            modifier = Modifier.padding(Spacing.md.dp),
            verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
        ) {
            Text(
                text = stringResource(textRes),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.error,
            )
            TextButton(onClick = onDismiss) {
                Text(stringResource(R.string.home_dismiss))
            }
        }
    }
}
