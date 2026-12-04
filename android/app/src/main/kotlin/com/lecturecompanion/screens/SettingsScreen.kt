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
import androidx.compose.material3.Button
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.lecturecompanion.AppViewModel
import com.lecturecompanion.R
import com.lecturecompanion.core.designsystem.SectionHeader
import com.lecturecompanion.core.designsystem.Spacing
import com.lecturecompanion.core.domain.AiProfile
import com.lecturecompanion.core.domain.AppLanguage
import com.lecturecompanion.core.domain.ServerAddressResult

@Composable
fun SettingsScreen(viewModel: AppViewModel, onSave: () -> Unit, onOpenHyperOs: () -> Unit) {
    val settings = viewModel.settings
    val context = LocalContext.current
    val freeBytes = remember {
        runCatching {
            android.os.StatFs(context.filesDir.absolutePath).availableBytes
        }.getOrDefault(0L)
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(Spacing.md.dp),
        verticalArrangement = Arrangement.spacedBy(Spacing.md.dp),
    ) {
        Text(
            text = stringResource(R.string.settings_title),
            style = MaterialTheme.typography.headlineMedium,
        )

        SectionHeader(title = stringResource(R.string.settings_server_section))

        OutlinedTextField(
            value = settings.serverUrl,
            onValueChange = viewModel::updateServerUrl,
            label = { Text(stringResource(R.string.settings_server_url)) },
            placeholder = { Text(stringResource(R.string.settings_server_url_hint)) },
            singleLine = true,
            isError = viewModel.serverValidation is ServerAddressResult.Invalid,
            supportingText = {
                when (val validation = viewModel.serverValidation) {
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
            onValueChange = viewModel::updateServerPort,
            label = { Text(stringResource(R.string.settings_server_port)) },
            singleLine = true,
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
            modifier = Modifier.fillMaxWidth(),
        )

        HorizontalDivider()

        SectionHeader(title = stringResource(R.string.settings_general_section))

        Text(text = stringResource(R.string.settings_language), style = MaterialTheme.typography.titleMedium)
        Row(horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
            AppLanguage.entries.forEach { language ->
                FilterChip(
                    selected = settings.language == language,
                    onClick = { viewModel.updateLanguage(language) },
                    label = {
                        Text(
                            when (language) {
                                AppLanguage.ROMANIAN -> "Română"
                                AppLanguage.ENGLISH -> "English"
                            },
                        )
                    },
                )
            }
        }

        OutlinedTextField(
            value = settings.storagePath,
            onValueChange = viewModel::updateStoragePath,
            label = { Text(stringResource(R.string.settings_storage_path)) },
            placeholder = { Text(stringResource(R.string.settings_storage_path_hint)) },
            supportingText = { Text(stringResource(R.string.settings_storage_capture_note)) },
            singleLine = true,
            modifier = Modifier.fillMaxWidth(),
        )

        Text(text = stringResource(R.string.settings_ai_profile), style = MaterialTheme.typography.titleMedium)
        Row(horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
            AiProfile.entries.forEach { profile ->
                FilterChip(
                    selected = settings.aiProfile == profile,
                    onClick = { viewModel.updateAiProfile(profile) },
                    label = {
                        Text(
                            when (profile) {
                                AiProfile.EFFICIENT -> stringResource(R.string.settings_profile_efficient)
                                AiProfile.BALANCED -> stringResource(R.string.settings_profile_balanced)
                                AiProfile.QUALITY -> stringResource(R.string.settings_profile_quality)
                            },
                        )
                    },
                )
            }
        }

        SwitchRow(
            label = stringResource(R.string.settings_offline_only),
            checked = settings.offlineOnly,
            onCheckedChange = viewModel::updateOfflineOnly,
        )
        SwitchRow(
            label = stringResource(R.string.settings_wifi_only),
            checked = settings.syncOnWifiOnly,
            onCheckedChange = viewModel::updateWifiOnly,
        )
        SwitchRow(
            label = stringResource(R.string.settings_automatic_sync),
            checked = settings.automaticSync,
            onCheckedChange = viewModel::updateAutomaticSync,
        )
        OutlinedTextField(
            value = settings.tlsPinSha256,
            onValueChange = viewModel::updateTlsPin,
            label = { Text(stringResource(R.string.settings_tls_pin)) },
            placeholder = { Text(stringResource(R.string.settings_tls_pin_hint)) },
            supportingText = { Text(stringResource(R.string.settings_tls_pin_help)) },
            singleLine = true,
            modifier = Modifier.fillMaxWidth(),
        )

        HorizontalDivider()

        SectionHeader(title = stringResource(R.string.settings_recording_section))
        Text(
            text = stringResource(R.string.settings_segment_length),
            style = MaterialTheme.typography.titleMedium,
        )
        Text(
            text = stringResource(R.string.settings_segment_length_hint),
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
        Row(horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
            listOf(5, 10, 15, 20, 30).forEach { minutes ->
                FilterChip(
                    selected = settings.segmentMinutes == minutes,
                    onClick = { viewModel.updateSegmentMinutes(minutes) },
                    label = { Text(stringResource(R.string.settings_minutes, minutes)) },
                )
            }
        }
        Text(
            text = stringResource(
                R.string.settings_storage_current,
                android.text.format.Formatter.formatShortFileSize(context, freeBytes),
            ),
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
        OutlinedButton(onClick = onOpenHyperOs, modifier = Modifier.fillMaxWidth()) {
            Text(stringResource(R.string.settings_hyperos))
        }

        HorizontalDivider()

        SectionHeader(title = stringResource(R.string.settings_privacy_section))
        Text(
            text = stringResource(R.string.settings_privacy_body),
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )

        Button(
            onClick = onSave,
            modifier = Modifier.fillMaxWidth(),
        ) {
            Text(stringResource(R.string.settings_save))
        }

        if (viewModel.savedMessageVisible) {
            Text(
                text = stringResource(R.string.settings_saved),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.primary,
            )
        }
    }
}

@Composable
private fun SwitchRow(label: String, checked: Boolean, onCheckedChange: (Boolean) -> Unit) {
    Row(
        modifier = Modifier.fillMaxWidth(),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(
            text = label,
            style = MaterialTheme.typography.bodyLarge,
            modifier = Modifier.weight(1f),
        )
        Switch(checked = checked, onCheckedChange = onCheckedChange)
    }
}
