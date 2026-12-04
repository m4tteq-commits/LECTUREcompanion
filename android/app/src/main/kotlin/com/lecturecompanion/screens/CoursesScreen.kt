package com.lecturecompanion.screens

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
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
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.lecturecompanion.R
import com.lecturecompanion.core.data.RecoveryState
import com.lecturecompanion.core.designsystem.EmptyState
import com.lecturecompanion.core.designsystem.Spacing
import com.lecturecompanion.core.domain.Course
import com.lecturecompanion.viewmodel.CourseMessage
import com.lecturecompanion.viewmodel.CoursesViewModel

@Composable
fun CoursesScreen(viewModel: CoursesViewModel, onBack: () -> Unit) {
    val courses by viewModel.courses.collectAsStateWithLifecycle()
    var editing by remember { mutableStateOf<Course?>(null) }
    var showEditor by remember { mutableStateOf(false) }
    var deleting by remember { mutableStateOf<Course?>(null) }
    var showDeletedMessage by remember { mutableStateOf(false) }
    val courseMessage = viewModel.message

    LaunchedEffect(courseMessage) {
        if (courseMessage == CourseMessage.DELETED) {
            showDeletedMessage = true
            viewModel.clearMessage()
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(Spacing.md.dp),
        verticalArrangement = Arrangement.spacedBy(Spacing.md.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            IconButton(onClick = onBack) {
                Icon(
                    Icons.AutoMirrored.Filled.ArrowBack,
                    contentDescription = stringResource(R.string.capture_close),
                )
            }
            Text(
                text = stringResource(R.string.courses_title),
                style = MaterialTheme.typography.headlineMedium,
                modifier = Modifier.weight(1f),
            )
            IconButton(
                onClick = {
                    editing = null
                    showEditor = true
                },
            ) {
                Icon(Icons.Filled.Add, contentDescription = stringResource(R.string.courses_add))
            }
        }
        Text(
            text = stringResource(R.string.courses_subtitle),
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
        )
        if (showDeletedMessage) {
            Text(
                text = stringResource(R.string.courses_deleted),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.primary,
            )
        }

        if (courses.isEmpty()) {
            EmptyState(
                title = stringResource(R.string.courses_title),
                message = stringResource(R.string.courses_empty),
                actionLabel = stringResource(R.string.courses_add),
                onAction = {
                    editing = null
                    showEditor = true
                },
            )
        }
        courses.forEach { course ->
            OutlinedCard {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(Spacing.md.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text(text = course.title, style = MaterialTheme.typography.titleMedium)
                        val details = listOfNotNull(
                            course.code?.takeIf { it.isNotBlank() },
                            course.professor?.takeIf { it.isNotBlank() },
                            course.semester?.takeIf { it.isNotBlank() },
                        )
                        if (details.isNotEmpty()) {
                            Text(
                                text = details.joinToString(" • "),
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                            )
                        }
                    }
                    IconButton(
                        onClick = {
                            editing = course
                            showEditor = true
                        },
                    ) {
                        Icon(Icons.Filled.Edit, contentDescription = stringResource(R.string.courses_edit))
                    }
                    IconButton(onClick = { deleting = course }) {
                        Icon(Icons.Filled.Delete, contentDescription = stringResource(R.string.capture_delete))
                    }
                }
            }
        }
    }

    if (showEditor) {
        CourseEditorDialog(
            initial = editing,
            onDismiss = { showEditor = false },
            onSave = { title, code, professor, semester ->
                val initial = editing
                if (initial == null) {
                    viewModel.create(title, code, professor, semester) {
                        showEditor = false
                    }
                } else {
                    viewModel.update(initial.id, title, code, professor, semester) {
                        showEditor = false
                    }
                }
            },
            nameRequired = viewModel.nameRequired,
        )
    }

    deleting?.let { course ->
        AlertDialog(
            onDismissRequest = { deleting = null },
            title = { Text(stringResource(R.string.courses_delete_confirm_title)) },
            text = { Text(stringResource(R.string.courses_delete_confirm_body)) },
            confirmButton = {
                TextButton(
                    onClick = {
                        viewModel.delete(course.id)
                        deleting = null
                        showDeletedMessage = true
                    },
                ) {
                    Text(
                        text = stringResource(R.string.lecture_delete_confirm),
                        color = MaterialTheme.colorScheme.error,
                    )
                }
            },
            dismissButton = {
                TextButton(onClick = { deleting = null }) {
                    Text(stringResource(R.string.capture_cancel))
                }
            },
        )
    }
}

@Composable
private fun CourseEditorDialog(
    initial: Course?,
    onDismiss: () -> Unit,
    onSave: (String, String, String, String) -> Unit,
    nameRequired: Boolean,
) {
    var title by remember(initial) { mutableStateOf(initial?.title.orEmpty()) }
    var code by remember(initial) { mutableStateOf(initial?.code.orEmpty()) }
    var professor by remember(initial) { mutableStateOf(initial?.professor.orEmpty()) }
    var semester by remember(initial) { mutableStateOf(initial?.semester.orEmpty()) }

    AlertDialog(
        onDismissRequest = onDismiss,
        title = {
            Text(
                stringResource(
                    if (initial == null) R.string.courses_add else R.string.courses_edit,
                ),
            )
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(Spacing.sm.dp)) {
                OutlinedTextField(
                    value = title,
                    onValueChange = { title = it.take(80) },
                    label = { Text(stringResource(R.string.courses_name)) },
                    singleLine = true,
                    isError = nameRequired && title.isBlank(),
                )
                OutlinedTextField(
                    value = code,
                    onValueChange = { code = it.take(40) },
                    label = { Text(stringResource(R.string.courses_code)) },
                    singleLine = true,
                )
                OutlinedTextField(
                    value = professor,
                    onValueChange = { professor = it.take(80) },
                    label = { Text(stringResource(R.string.courses_professor)) },
                    singleLine = true,
                )
                OutlinedTextField(
                    value = semester,
                    onValueChange = { semester = it.take(40) },
                    label = { Text(stringResource(R.string.courses_semester)) },
                    singleLine = true,
                )
                if (nameRequired && title.isBlank()) {
                    Text(
                        text = stringResource(R.string.courses_required),
                        color = MaterialTheme.colorScheme.error,
                        style = MaterialTheme.typography.bodySmall,
                    )
                }
            }
        },
        confirmButton = {
            Button(onClick = { onSave(title, code, professor, semester) }) {
                Text(stringResource(R.string.capture_save))
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text(stringResource(R.string.capture_cancel)) }
        },
    )
}
