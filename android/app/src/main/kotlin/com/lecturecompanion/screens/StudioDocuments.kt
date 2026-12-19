package com.lecturecompanion.screens

import android.net.Uri
import android.util.AtomicFile
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import com.lecturecompanion.core.data.sync.SyncEngine
import java.io.File
import java.security.MessageDigest
import java.util.UUID
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject

@Composable
internal fun StudioDocuments(lectureId: String, sync: SyncEngine) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var documents by remember(lectureId) { mutableStateOf<List<JSONObject>>(emptyList()) }
    var versions by remember { mutableStateOf<List<JSONObject>>(emptyList()) }
    var selected by remember { mutableStateOf<String?>(null) }
    var active by remember { mutableStateOf<JSONObject?>(null) }
    var base by remember { mutableStateOf<JSONObject?>(null) }
    var edits by remember { mutableStateOf<Map<String, String>>(emptyMap()) }
    var inherited by remember { mutableStateOf<Map<String, String>>(emptyMap()) }
    var reviewEdit by remember { mutableStateOf(false) }
    var chapter by remember { mutableStateOf("") }
    var pdf by remember { mutableStateOf<File?>(null) }
    var busy by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf("") }

    fun run(action: suspend () -> Unit) {
        busy = true
        error = ""
        scope.launch {
            try { action() }
            catch (e: CancellationException) { throw e }
            catch (e: Exception) { error = "Sincronizarea nu a reușit. Verifică accesul și conexiunea, apoi reîncearcă." }
            finally { busy = false }
        }
    }

    suspend fun history(id: String) {
        val all = versions.toMutableList()
        var cursor = all.lastOrNull()?.getInt("revision") ?: 0
        do {
            val page = objects(JSONArray(sync.studioRequest("$id/versions?after=$cursor")))
            all.addAll(page)
            if (page.isNotEmpty()) cursor = page.last().getInt("revision")
        } while (page.size == 100)
        versions = all
    }

    suspend fun open(id: String, header: JSONObject) {
        active = null
        base = null
        pdf = null
        edits = emptyMap()
        inherited = emptyMap()
        chapter = ""
        var key = header.getString("version_id")
        val changes = mutableMapOf<String, String>()
        while (true) {
            val response = JSONObject(sync.studioRequest("$id/versions/$key"))
            val payload = response.getString("payload")
            check(hash(payload.toByteArray(Charsets.UTF_8)) == response.getString("sha256"))
            val body = JSONObject(payload)
            check(body.getInt("contractVersion") == 1 && body.getString("documentId") == id)
            if (body.has("fields")) {
                base = body
                break
            }
            objects(body.getJSONArray("edits")).forEach { changes.putIfAbsent(it.getString("key"), it.getString("value")) }
            key = versions.single { it.getString("version_id") == key }.getString("parent_id")
        }
        inherited = changes.toMap()
        reviewEdit = key != header.getString("version_id")
        active = header
    }

    OutlinedButton(enabled = !busy, onClick = {
        run {
            documents = emptyList()
            documents = objects(JSONArray(sync.studioRequest("?lectureId=" + Uri.encode(lectureId))))
        }
    }) { Text("Documente AI Studio") }
    if (error.isNotEmpty()) Text(error)
    documents.forEach { item ->
        val id = item.getString("document_id")
        OutlinedButton(enabled = !busy, onClick = {
            run {
                selected = id
                versions = emptyList()
                history(id)
                versions.lastOrNull { !it.getBoolean("conflict") }?.let { open(id, it) }
            }
        }) { Text("Document AI Studio · " + id.take(8)) }
    }

    val id = selected ?: return
    val content = base
    val header = active
    val current = versions.lastOrNull { !it.getBoolean("conflict") }
    AlertDialog(
        onDismissRequest = { if (!busy) { selected = null; base = null; active = null; pdf = null } },
        title = { Text("Document AI Studio") },
        text = {
            LazyColumn(Modifier.heightIn(max = 510.dp)) {
                if (error.isNotEmpty()) item { Text(error) }
                for (version in versions.asReversed()) item {
                    TextButton(enabled = !busy, onClick = { run { open(id, version) } }) {
                        Text("Versiunea ${version.getInt("revision")}" + if (version.getBoolean("conflict")) " · Conflict" else "")
                    }
                }
                if (content != null && header != null) {
                    val wire = content.optJSONObject("document")?.optJSONObject("wire")
                    val sections = objects(wire?.optJSONArray("chapters"))
                    val status = when {
                        reviewEdit || edits.isNotEmpty() -> "De verificat"
                        content.optString("academicStatus") == "approved" -> "Aprobat"
                        content.optString("academicStatus") == "blocked" -> "Blocat"
                        content.optString("academicStatus") == "review" -> "De verificat"
                        else -> "Draft"
                    }
                    item { Text(status) }
                    sections.forEachIndexed { index, section -> item {
                        TextButton(onClick = { chapter = "chapters/$index/" }) { Text(section.optString("title")) }
                    } }
                    item { TextButton(onClick = { chapter = "" }) { Text("Toate secțiunile") } }
                    for (table in objects(wire?.optJSONArray("tables"))) item {
                        Text(table.optString("title"))
                        Text(strings(table.optJSONArray("columns")).joinToString("  |  "))
                        table.optJSONArray("rows")?.let { rows ->
                            for (i in 0 until rows.length()) Text(strings(rows.getJSONArray(i)).joinToString("  |  "))
                        }
                    }
                    for (diagram in objects(wire?.optJSONArray("diagrams"))) item {
                        Text(diagram.optString("title"))
                        Text(diagram.optString("altText"))
                        val nodes = objects(diagram.optJSONArray("nodes")).associate { it.optString("id") to it.optString("label") }
                        for (edge in objects(diagram.optJSONArray("edges"))) {
                            Text("${nodes[edge.optString("from")].orEmpty()} → ${nodes[edge.optString("to")].orEmpty()} ${edge.optString("label")}")
                        }
                    }
                    for (field in objects(content.optJSONArray("fields"))) {
                        val key = field.getString("key")
                        if (chapter.isNotEmpty() && !key.startsWith(chapter)) continue
                        item {
                            val changed = key in edits || key in inherited
                            Column {
                                Text(field.optString("section") + " · " + if (changed) "De verificat" else field.optString("origin"))
                                val aliases = strings(field.optJSONArray("sourceAliases"))
                                if (!changed && aliases.isNotEmpty()) Text("Citări · " + aliases.joinToString(", "))
                                OutlinedTextField(edits[key] ?: inherited[key] ?: field.getString("value"),
                                    { value -> edits = edits + (key to value) }, label = { Text(field.optString("label")) })
                            }
                        }
                    }
                    val sources = objects(content.optJSONObject("snapshot")?.optJSONArray("fragments"))
                    for (source in sources) item {
                        val reference = source.optJSONObject("reference")
                        Text("${source.optString("alias")} · ${reference?.optString("displayName").orEmpty()} · ${reference?.optJSONObject("locator")}")
                        Text(source.optString("text"))
                    }
                    for (finding in objects(content.optJSONObject("assessment")?.optJSONArray("findings"))) item {
                        Text("De verificat · " + finding.optString("reason"))
                    }
                    for (warning in strings(content.optJSONArray("warnings")) + strings(content.optJSONArray("generationWarnings"))) item {
                        Text(warning)
                    }
                    if (status == "Aprobat" && pdf != null) item { PdfMaterial(pdf!!) }
                    val pdfHash = header.optString("pdf_sha256")
                    if (status == "Aprobat" && pdfHash.length == 64) item {
                        TextButton(enabled = !busy, onClick = { run {
                            val bytes = sync.studioPdf("$id/versions/${header.getString("version_id")}/pdf")
                            check(hash(bytes) == pdfHash)
                            pdf = withContext(Dispatchers.IO) {
                                File(context.cacheDir, "$pdfHash.pdf").apply { writeBytes(bytes) }
                            }
                        } }) { Text("Descarcă PDF aprobat") }
                    }
                    val parent = header.getString("version_id")
                    val pending = AtomicFile(File(context.filesDir, "studio-$parent.json"))
                    val conflict = header.getBoolean("conflict")
                    if (edits.isNotEmpty() || pending.baseFile.exists() || conflict) item {
                        TextButton(enabled = !busy, onClick = { run {
                            val request = withContext(Dispatchers.IO) {
                                if (pending.baseFile.exists()) JSONObject(pending.readFully().toString(Charsets.UTF_8))
                                else {
                                    val values = JSONArray(edits.map { (key, value) -> JSONObject().put("key", key).put("value", value) })
                                    val body = JSONObject().put("contractVersion", 1).put("documentId", id).put("jobId", id)
                                        .put("courseId", content.getString("courseId")).put("lectureId", lectureId).put("edits", values)
                                    if (conflict) body.put("resolveAgainst", current?.getString("version_id"))
                                    val raw = body.toString()
                                    val packet = JSONObject().put("version_id", UUID.randomUUID().toString()).put("parent_id", parent)
                                        .put("sha256", hash(raw.toByteArray(Charsets.UTF_8))).put("payload", raw)
                                    val stream = pending.startWrite()
                                    try { stream.write(packet.toString().toByteArray(Charsets.UTF_8)); pending.finishWrite(stream) }
                                    catch (e: Exception) { pending.failWrite(stream); throw e }
                                    packet
                                }
                            }
                            val receipt = JSONObject(sync.studioUpload(id, request))
                            withContext(Dispatchers.IO) { pending.delete() }
                            history(id)
                            open(id, versions.single { it.getString("version_id") == receipt.getString("version_id") })
                        } }) { Text(if (conflict) "Alege explicit această versiune" else "Sincronizează editarea") }
                    }
                }
            }
        },
        confirmButton = { TextButton(enabled = !busy, onClick = { selected = null; base = null; active = null; pdf = null }) { Text("Închide") } },
    )
}

private fun objects(values: JSONArray?): List<JSONObject> = values?.let { array -> (0 until array.length()).map(array::getJSONObject) }.orEmpty()
private fun strings(values: JSONArray?): List<String> = values?.let { array -> (0 until array.length()).map(array::getString) }.orEmpty()
private fun hash(bytes: ByteArray): String = MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) }
