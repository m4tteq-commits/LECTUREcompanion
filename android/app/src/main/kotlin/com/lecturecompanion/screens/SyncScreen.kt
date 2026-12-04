package com.lecturecompanion.screens

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.lecturecompanion.AppViewModel
import com.lecturecompanion.R
import com.lecturecompanion.core.data.sync.SyncEngine
import com.lecturecompanion.core.designsystem.SectionHeader
import com.lecturecompanion.core.designsystem.Spacing
import com.lecturecompanion.core.domain.ServerAddressResult
import com.lecturecompanion.viewmodel.SyncViewModel
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

@Composable
fun SyncScreen(
    appViewModel: AppViewModel,
    syncViewModel: SyncViewModel,
    onSaveServer: () -> Unit,
) {
    val settings = appViewModel.settings
    val overview by syncViewModel.overview.collectAsStateWithLifecycle()
    val conflicts by syncViewModel.conflicts.collectAsStateWithLifecycle()
    var unpairOpen by remember { mutableStateOf(false) }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(Spacing.md.dp),
        verticalArrangement = Arrangement.spacedBy(Spacing.md.dp),
    ) {
        Text(
            text = stringResource(R.string.sync_title),
            style = MaterialTheme.typography.headlineMedium,
        )
        Text(
            text = stringResource(R.string.sync_subtitle),
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )

        if (syncViewModel.busy) {
            LinearProgressIndicator(modifier = Modifier.fillMaxWidth())
        }

        syncViewModel.message?.let { message ->
            Card(modifier = Modifier.fillMaxWidth()) {
                Text(
                    text = message,
                    modifier = Modifier.padding(Spacing.md.dp),
                    style = MaterialTheme.typography.bodyMedium,
                )
            }
        }

        SectionHeader(title = stringResource(R.string.settings_server_section))
        OutlinedTextField(
            value = settings.serverUrl,
            onValueChange = appViewModel::updateServerUrl,
            label = { Text(stringResource(R.string.settings_server_url)) },
            placeholder = { Text(stringResource(R.string.settings_server_url_hint)) },
            singleLine = true,
            isError = appViewModel.serverValidation is ServerAddressResult.Invalid,
            supportingText = {
                when (val validation = appViewModel.serverValidation) {
                    is ServerAddressResult.Invalid -> Text(validation.reason)
                    is ServerAddressResult.Valid -> if (!validation.secure) {
                        Text(
                            text = stringResource(R.string.settings_server_insecure_warning),
                            color = MaterialTheme.colorScheme.error,
                        )
                    }
                    null -> Text(stringResource(R.string.settings_server_url_hint))
                }
            },
            modifier = Modifier.fillMaxWidth(),
        )
        OutlinedTextField(
            value = settings.serverPort.toString(),
            onValueChange = appViewModel::updateServerPort,
            label = { Text(stringResource(R.string.settings_server_port)) },
            singleLine = true,
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
            modifier = Modifier.fillMaxWidth(),
        )
        Row(horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
            OutlinedButton(
                onClick = {
                    appViewModel.save()
                    onSaveServer()
                },
            ) {
                Text(stringResource(R.string.sync_save_server))
            }
            OutlinedButton(
                onClick = syncViewModel::testConnection,
                enabled = !syncViewModel.busy,
            ) {
                Text(stringResource(R.string.sync_test_connection))
            }
        }

        HorizontalDivider()

        SectionHeader(title = stringResource(R.string.sync_state_label))
        Text(
            text = statusLabel(settings.offlineOnly, settings.serverUrl, overview.paired, overview.pairingPending, overview.lastStatus),
            style = MaterialTheme.typography.titleMedium,
        )
        if (overview.paired) {
            overview.deviceName?.let { name ->
                Text(stringResource(R.string.sync_device, name))
            }
            overview.deviceId?.let { id ->
                Text(
                    text = "ID: ${id.take(8)}…${id.takeLast(4)}",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            if (overview.scopes.isNotEmpty()) {
                Text(
                    text = stringResource(R.string.sync_scopes, overview.scopes.joinToString(", ")),
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
        }

        Text(
            text = stringResource(
                R.string.sync_last_sync,
                overview.lastSyncAt?.let(::formatTime)
                    ?: stringResource(R.string.sync_never),
            ),
            style = MaterialTheme.typography.bodyMedium,
        )
        Text(
            text = stringResource(R.string.sync_pending_ops, overview.pendingOps),
            style = MaterialTheme.typography.bodyMedium,
        )
        Text(
            text = stringResource(R.string.sync_pending_blobs, overview.pendingBlobs),
            style = MaterialTheme.typography.bodyMedium,
        )
        if (overview.pendingDownloads > 0) {
            Text(
                text = stringResource(R.string.sync_pending_downloads, overview.pendingDownloads),
                style = MaterialTheme.typography.bodyMedium,
            )
        }
        Text(
            text = stringResource(R.string.sync_conflicts, overview.conflicts),
            style = MaterialTheme.typography.bodyMedium,
        )
        if (overview.rejectedOps > 0) {
            Text(
                text = "${overview.rejectedOps} operații respinse",
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.error,
            )
        }
        overview.lastError?.let { error ->
            Text(
                text = error,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.error,
            )
        }

        if (!overview.paired) {
            HorizontalDivider()
            SectionHeader(title = stringResource(R.string.sync_pair_code))

            if (overview.pairingPending) {
                Text(
                    text = stringResource(R.string.sync_pair_waiting),
                    style = MaterialTheme.typography.bodyMedium,
                )
            }

            OutlinedTextField(
                value = syncViewModel.pairingCode,
                onValueChange = syncViewModel::updatePairingCode,
                label = { Text(stringResource(R.string.sync_pair_code)) },
                placeholder = { Text(stringResource(R.string.sync_pair_code_hint)) },
                singleLine = true,
                modifier = Modifier.fillMaxWidth(),
            )
            OutlinedTextField(
                value = syncViewModel.deviceName,
                onValueChange = syncViewModel::updateDeviceName,
                label = { Text(stringResource(R.string.sync_pair_device_name)) },
                singleLine = true,
                modifier = Modifier.fillMaxWidth(),
            )
            Button(
                onClick = syncViewModel::startPairing,
                enabled = !syncViewModel.busy,
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(stringResource(R.string.sync_pair_start))
            }
            if (overview.pairingPending) {
                OutlinedButton(
                    onClick = syncViewModel::checkPairing,
                    enabled = !syncViewModel.busy,
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text(stringResource(R.string.sync_pair_check))
                }
            }
        } else {
            HorizontalDivider()
            Button(
                onClick = syncViewModel::syncNow,
                enabled = !syncViewModel.busy && !settings.offlineOnly,
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(stringResource(R.string.sync_now))
            }
            OutlinedButton(
                onClick = syncViewModel::rotateToken,
                enabled = !syncViewModel.busy,
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(stringResource(R.string.sync_rotate))
            }
            OutlinedButton(
                onClick = { unpairOpen = true },
                enabled = !syncViewModel.busy,
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(stringResource(R.string.sync_unpair))
            }
        }

        if (conflicts.isNotEmpty()) {
            HorizontalDivider()
            SectionHeader(title = stringResource(R.string.sync_conflicts_title))
            conflicts.forEach { conflict ->
                Card(modifier = Modifier.fillMaxWidth()) {
                    Column(
                        modifier = Modifier.padding(Spacing.md.dp),
                        verticalArrangement = Arrangement.spacedBy(Spacing.xs.dp),
                    ) {
                        Text(
                            text = "${conflict.entityType}: ${conflict.entityId.take(8)}…",
                            style = MaterialTheme.typography.titleSmall,
                        )
                        Text(
                            text = if (conflict.serverDeleted) {
                                "Serverul a șters entitatea; local există o versiune modificată."
                            } else {
                                "Entitatea a fost modificată pe server în versiunea ${conflict.serverRev}."
                            },
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                        )
                        Row(horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
                            OutlinedButton(
                                onClick = { syncViewModel.resolveConflict(conflict, true) },
                                enabled = !syncViewModel.busy,
                            ) {
                                Text(stringResource(R.string.sync_conflict_keep_local))
                            }
                            Button(
                                onClick = { syncViewModel.resolveConflict(conflict, false) },
                                enabled = !syncViewModel.busy,
                            ) {
                                Text(stringResource(R.string.sync_conflict_use_server))
                            }
                        }
                    }
                }
            }
        }

        HorizontalDivider()
        Text(
            text = stringResource(R.string.sync_offline_note),
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
        Text(
            text = stringResource(R.string.sync_no_e2ee),
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
    }

    if (unpairOpen) {
        AlertDialog(
            onDismissRequest = { unpairOpen = false },
            title = { Text(stringResource(R.string.sync_unpair_confirm_title)) },
            text = { Text(stringResource(R.string.sync_unpair_confirm_body)) },
            confirmButton = {
                TextButton(
                    onClick = {
                        unpairOpen = false
                        syncViewModel.unpair()
                    },
                ) {
                    Text(
                        text = stringResource(R.string.sync_unpair_confirm),
                        color = MaterialTheme.colorScheme.error,
                    )
                }
            },
            dismissButton = {
                TextButton(onClick = { unpairOpen = false }) {
                    Text(stringResource(R.string.sync_cancel))
                }
            },
        )
    }
}

@Composable
private fun statusLabel(
    offlineOnly: Boolean,
    serverUrl: String,
    paired: Boolean,
    pairingPending: Boolean,
    lastStatus: String,
): String = when {
    offlineOnly -> stringResource(R.string.sync_state_disabled)
    serverUrl.isBlank() -> stringResource(R.string.sync_state_not_configured)
    !paired && pairingPending -> stringResource(R.string.sync_state_pending)
    !paired -> stringResource(R.string.sync_state_not_paired)
    lastStatus == SyncEngine.STATUS_RUNNING -> stringResource(R.string.sync_state_running)
    lastStatus == SyncEngine.STATUS_SUCCESS -> stringResource(R.string.sync_state_success)
    lastStatus == SyncEngine.STATUS_OFFLINE -> stringResource(R.string.sync_state_offline)
    lastStatus == SyncEngine.STATUS_WAITING_FOR_WIFI ->
        stringResource(R.string.sync_state_waiting_wifi)
    lastStatus == SyncEngine.STATUS_ERROR -> stringResource(R.string.sync_state_error)
    else -> stringResource(R.string.sync_state_paired)
}

private fun formatTime(millis: Long): String =
    SimpleDateFormat("dd MMM yyyy, HH:mm", Locale.getDefault()).format(Date(millis))
