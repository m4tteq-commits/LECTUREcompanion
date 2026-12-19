package com.lecturecompanion.screens

import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.pdf.PdfRenderer
import android.os.ParcelFileDescriptor
import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import com.lecturecompanion.core.data.db.StudyMaterialEntity
import com.lecturecompanion.core.data.sync.StudyMaterialFiles
import java.io.File
import java.text.DateFormat
import java.util.Date
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject

@Composable
internal fun StudyMaterialList(materials: List<StudyMaterialEntity>) {
    val context = LocalContext.current
    var selected by remember { mutableStateOf<StudyMaterialEntity?>(null) }
    materials.forEach { material ->
        val date = remember(material.createdAt) { DateFormat.getDateTimeInstance().format(Date(material.createdAt)) }
        OutlinedButton(
            onClick = { selected = material },
            enabled = material.ready,
            modifier = Modifier.fillMaxWidth(),
        ) {
            Text("${material.title} · $date${if (material.ready) "" else " · În așteptarea fișierului"}")
        }
    }
    val material = selected ?: return
    val kind = material.kind ?: return
    val sha = material.sha256 ?: return
    val file = remember(sha, kind) { StudyMaterialFiles.localFile(context, sha, kind) }
    AlertDialog(
        onDismissRequest = { selected = null },
        title = { Text(material.title.orEmpty()) },
        text = {
            if (kind == "pdf") PdfMaterial(file) else TextMaterial(file, kind)
        },
        confirmButton = { TextButton(onClick = { selected = null }) { Text("Închide") } },
    )
}

@Composable
private fun TextMaterial(file: File, kind: String) {
    val content by produceState<Result<List<String>>?>(null, file) {
        value = withContext(Dispatchers.IO) { runCatching { materialText(JSONObject(file.readText()), kind) } }
    }
    val result = content
    if (result == null) {
        Text("Se încarcă…")
    } else {
        val text = result.getOrElse { listOf("Materialul nu a putut fi deschis.") }
        LazyColumn(Modifier.heightIn(max = 480.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            items(text) { paragraph -> Text(paragraph) }
        }
    }
}

@Composable
internal fun PdfMaterial(file: File) {
    var index by remember(file) { mutableIntStateOf(0) }
    val result by produceState<Result<Pair<Bitmap, Int>>?>(null, file, index) {
        value = withContext(Dispatchers.IO) {
            runCatching {
                ParcelFileDescriptor.open(file, ParcelFileDescriptor.MODE_READ_ONLY).use { descriptor ->
                    PdfRenderer(descriptor).use { renderer ->
                        renderer.openPage(index).use { page ->
                            val scale = 1200f / maxOf(page.width, page.height)
                            val bitmap = Bitmap.createBitmap(
                                (page.width * scale).toInt().coerceAtLeast(1),
                                (page.height * scale).toInt().coerceAtLeast(1),
                                Bitmap.Config.ARGB_8888,
                            )
                            bitmap.eraseColor(Color.WHITE)
                            page.render(bitmap, null, null, PdfRenderer.Page.RENDER_MODE_FOR_DISPLAY)
                            bitmap to renderer.pageCount
                        }
                    }
                }
            }
        }
    }
    val page = result?.getOrNull()
    if (page == null) {
        Text(if (result == null) "Se încarcă…" else "PDF-ul nu a putut fi deschis.")
    } else {
        androidx.compose.foundation.layout.Column {
            Row(horizontalArrangement = Arrangement.SpaceBetween, modifier = Modifier.fillMaxWidth()) {
                TextButton(onClick = { index-- }, enabled = index > 0) { Text("Înapoi") }
                Text("${index + 1} / ${page.second}")
                TextButton(onClick = { index++ }, enabled = index + 1 < page.second) { Text("Înainte") }
            }
            Image(page.first.asImageBitmap(), "Pagina ${index + 1}", Modifier.fillMaxWidth().heightIn(max = 480.dp))
        }
    }
}

private fun materialText(root: JSONObject, kind: String): List<String> = buildList {
    when (kind) {
        "transcript" -> root.array("segments").forEach { entry ->
            val row = entry as JSONObject
            val start = row.optLong("startMs") / 1000
            val end = row.optLong("endMs") / 1000
            add("${time(start)} – ${time(end)}\n${row.text("textEdited").ifBlank { row.text("textRaw") }}")
        }
        "lesson" -> {
            val document = root.getJSONObject("document")
            add(document.text("title"))
            mapOf(
                "executiveSummary" to "Rezumat", "learningObjectives" to "Obiective", "chapters" to "Capitole",
                "keyPoints" to "Idei principale", "definitions" to "Definiții", "formulas" to "Formule",
                "examples" to "Exemple", "aiExamples" to "Exemple AI", "openQuestions" to "Întrebări deschise",
                "conclusions" to "Concluzii", "examNotes" to "Pentru examen", "glossary" to "Glosar",
                "uncertain" to "De verificat",
            ).forEach { (key, label) ->
                val entries = document.array(key)
                if (entries.isNotEmpty()) add(label)
                entries.forEach { entry -> add(if (entry is JSONObject) lessonEntry(entry) else entry.toString()) }
            }
        }
        "flashcard" -> {
            val card = root.getJSONObject("card")
            add(listOf(card.text("question"), card.text("answer"), origin(card.text("origin"))).joinToString("\n"))
        }
        "quiz" -> root.array("questions").forEach { entry ->
            val row = entry as JSONObject
            val options = row.text("optionsJson").takeIf { it.isNotBlank() }?.let(::JSONArray)
            add((listOf(row.text("prompt")) + options.values().map { it.toString() } +
                listOf("Răspuns: ${row.text("correctAnswer")}", row.text("explanation"), origin(row.text("origin"))))
                .filter(String::isNotBlank).joinToString("\n"))
        }
        "quiz_result" -> {
            val attempt = root.getJSONObject("attempt")
            add("Scor ${attempt.getDouble("score")} / ${attempt.getDouble("maxScore")}")
            root.array("answers").forEach { entry ->
                val row = entry as JSONObject
                val status = if (row.optBoolean("isCorrect")) "Corect" else "Incorect"
                add(listOf(row.text("answerText"), status, row.text("feedback")).filter(String::isNotBlank).joinToString("\n"))
            }
        }
    }
}

private fun lessonEntry(row: JSONObject): String = buildList {
    listOf("title", "text", "contentMd", "term", "definition", "expression", "reason").forEach { key ->
        row.text(key).takeIf(String::isNotBlank)?.let(::add)
    }
    val startMs = row.optLong("startMs", row.optLong("start_ms", -1))
    val endMs = row.optLong("endMs", row.optLong("end_ms", -1))
    if (startMs >= 0 && endMs >= startMs) add("${time(startMs / 1000)} – ${time(endMs / 1000)}")
    origin(row.text("origin")).takeIf(String::isNotBlank)?.let(::add)
}.joinToString("\n")

private fun origin(value: String): String = when (value) {
    "course" -> "Din curs"
    "ai" -> "Explicație AI"
    "verify" -> "De verificat"
    else -> ""
}

private fun time(seconds: Long): String = "${seconds / 60}:${(seconds % 60).toString().padStart(2, '0')}"

private fun snake(key: String) = key.replace(Regex("[A-Z]")) { "_${it.value.lowercase()}" }

private fun JSONObject.text(key: String): String = when {
    has(key) && !isNull(key) -> optString(key)
    has(snake(key)) && !isNull(snake(key)) -> optString(snake(key))
    else -> ""
}

private fun JSONObject.array(key: String): List<Any> = (optJSONArray(key) ?: optJSONArray(snake(key))).values()

private fun JSONArray?.values(): List<Any> = if (this == null) emptyList() else List(length()) { get(it) }
