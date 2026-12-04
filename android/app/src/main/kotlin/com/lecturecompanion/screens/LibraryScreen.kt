package com.lecturecompanion.screens

import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedCard
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.lecturecompanion.R
import com.lecturecompanion.core.designsystem.EmptyState
import com.lecturecompanion.core.designsystem.Spacing
import com.lecturecompanion.core.designsystem.StatusPill
import com.lecturecompanion.core.domain.DurationFormat
import com.lecturecompanion.core.domain.LectureSummary
import com.lecturecompanion.ui.formatDateTime
import com.lecturecompanion.ui.labelRes
import com.lecturecompanion.viewmodel.LibraryViewModel

@Composable
fun LibraryScreen(
    viewModel: LibraryViewModel,
    onOpenLecture: (String) -> Unit,
    onRecord: () -> Unit,
    onOpenTrash: () -> Unit,
) {
    val courses by viewModel.courses.collectAsStateWithLifecycle()
    val summaries by viewModel.summaries.collectAsStateWithLifecycle()
    val filtered by viewModel.filtered.collectAsStateWithLifecycle()
    val query by viewModel.query.collectAsStateWithLifecycle()
    val courseFilterId by viewModel.courseFilterId.collectAsStateWithLifecycle()
    val courseNames = courses.associate { it.id to it.title }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = Spacing.md.dp),
        verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
    ) {
        item {
            Column(
                modifier = Modifier.padding(top = Spacing.md.dp),
                verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Text(
                        text = stringResource(R.string.nav_library),
                        style = MaterialTheme.typography.headlineMedium,
                    )
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        StatusPill(text = stringResource(R.string.capture_offline_badge))
                        TextButton(onClick = onOpenTrash) {
                            Text(stringResource(R.string.trash_open))
                        }
                    }
                }
                Text(
                    text = stringResource(R.string.library_subtitle),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                OutlinedTextField(
                    value = query,
                    onValueChange = viewModel::updateQuery,
                    leadingIcon = { Icon(Icons.Filled.Search, contentDescription = null) },
                    placeholder = { Text(stringResource(R.string.library_search_hint)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(Spacing.sm.dp),
                ) {
                    FilterChip(
                        selected = courseFilterId == null,
                        onClick = { viewModel.setCourseFilter(null) },
                        label = { Text(stringResource(R.string.library_filter_all)) },
                    )
                    courses.forEach { course ->
                        FilterChip(
                            selected = courseFilterId == course.id,
                            onClick = { viewModel.setCourseFilter(course.id) },
                            label = { Text(course.title) },
                        )
                    }
                }
            }
        }

        if (summaries.isEmpty()) {
            item {
                EmptyState(
                    title = stringResource(R.string.library_empty_title),
                    message = stringResource(R.string.library_empty_body_new),
                    actionLabel = stringResource(R.string.library_record_action),
                    onAction = onRecord,
                )
            }
        } else if (filtered.isEmpty()) {
            item {
                EmptyState(
                    title = stringResource(R.string.library_no_results),
                    message = stringResource(R.string.library_search_hint),
                )
            }
        } else {
            items(filtered, key = { it.lecture.id }) { summary ->
                LibraryRow(
                    summary = summary,
                    courseName = summary.lecture.courseId?.let { courseNames[it] },
                    onClick = { onOpenLecture(summary.lecture.id) },
                )
            }
        }

        item { Column(modifier = Modifier.padding(bottom = Spacing.lg.dp)) {} }
    }
}

@Composable
private fun LibraryRow(
    summary: LectureSummary,
    courseName: String?,
    onClick: () -> Unit,
) {
    val lecture = summary.lecture
    OutlinedCard(
        modifier = Modifier
            .fillMaxWidth()
            .clickable(onClick = onClick),
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(Spacing.md.dp),
            verticalArrangement = Arrangement.spacedBy(Spacing.xs.dp),
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text(
                    text = lecture.title,
                    style = MaterialTheme.typography.titleMedium,
                    modifier = Modifier.weight(1f),
                )
                StatusPill(text = stringResource(lecture.state.labelRes()))
            }
            Text(
                text = listOfNotNull(
                    courseName ?: stringResource(R.string.home_no_course),
                    formatDateTime(lecture.recordedAt),
                    DurationFormat.human(lecture.durationMs),
                ).joinToString(" • "),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Text(
                text = pluralStringResource(R.plurals.library_note_count, summary.noteCount, summary.noteCount) +
                    " • " +
                    pluralStringResource(
                        R.plurals.library_bookmark_count,
                        summary.bookmarkCount,
                        summary.bookmarkCount,
                    ),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}
