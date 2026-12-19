package com.lecturecompanion.core.data.sync

import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.HttpsURLConnection
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocketFactory
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

data class RedeemResponse(
    val pairingId: String,
    val pairingSecret: String,
    val status: String,
    val expiresAt: String?,
)

data class TokenResponse(
    val status: String?,
    val deviceId: String?,
    val token: String?,
    val scopes: List<String>,
    val serverTime: String?,
)

data class SyncStatusDto(
    val protocolVersion: Int,
    val latestChangeSeq: Long,
    val maxChunkBytes: Long,
    val maxPushOps: Int,
    val maxBlobBytes: Long,
    val blobFreeBytes: Long,
    val blobUsedBytes: Long,
)

data class PushOpDto(
    val opId: String,
    val entityType: String,
    val entityId: String,
    val op: String,
    val baseRev: Long,
    val payloadJson: String?,
)

data class PushResultDto(
    val opId: String,
    val status: String,
    val rev: Long?,
    val changeSeq: Long?,
    val currentJson: String?,
    val detail: String?,
    val currentDeleted: Boolean,
)

data class PushResponseDto(
    val serverTime: String?,
    val results: List<PushResultDto>,
)

data class ChangeDto(
    val changeSeq: Long,
    val entityType: String,
    val entityId: String,
    val op: String,
    val rev: Long,
    val deleted: Boolean,
    val payloadJson: String?,
)

data class ChangesPage(
    val nextSince: Long,
    val hasMore: Boolean,
    val changes: List<ChangeDto>,
)

data class UploadSessionDto(
    val uploadId: String,
    val offset: Long,
    val chunkSize: Long,
    val expiresAt: String?,
)

data class BlobCompleteDto(
    val blobId: String,
    val verified: Boolean,
    val sizeBytes: Long,
)

sealed interface UploadCreateResult {
    data class Session(val session: UploadSessionDto) : UploadCreateResult
    data object AlreadyPresent : UploadCreateResult
}

class ApiException(
    val code: String?,
    val detail: String?,
    val status: Int,
    val body: String,
) : Exception(detail ?: code ?: "HTTP $status") {
    val retryable: Boolean get() = status >= 500 || status == 429
}

class NetworkException(message: String, cause: Throwable? = null) : Exception(message, cause)

class OffsetMismatchException(val expectedOffset: Long) : Exception("offset mismatch: $expectedOffset")

/**
 * Outcome of one resumable download attempt.
 *
 * `bytesWritten` counts only the bytes appended in this attempt.
 * `totalBytes` is the full blob size from `Content-Range`/`Content-Length`.
 */
data class DownloadResult(
    val bytesWritten: Long,
    val totalBytes: Long,
    val resumed: Boolean,
)

interface SyncApi {
    suspend fun redeem(
        baseUrl: String,
        code: String,
        deviceName: String,
        appVersion: String,
        pin: String?,
    ): RedeemResponse

    suspend fun issueToken(
        baseUrl: String,
        pairingId: String,
        pairingSecret: String,
        pin: String?,
    ): TokenResponse

    suspend fun testConnection(baseUrl: String, pin: String?): String

    suspend fun status(baseUrl: String, token: String, pin: String?): SyncStatusDto

    suspend fun push(
        baseUrl: String,
        token: String,
        ops: List<PushOpDto>,
        idempotencyKey: String,
        pin: String?,
    ): PushResponseDto

    suspend fun changes(
        baseUrl: String,
        token: String,
        since: Long,
        limit: Int,
        pin: String?,
    ): ChangesPage

    suspend fun createUpload(
        baseUrl: String,
        token: String,
        sha256: String,
        sizeBytes: Long,
        mimeType: String,
        filename: String,
        pin: String?,
    ): UploadCreateResult

    suspend fun uploadChunk(
        baseUrl: String,
        token: String,
        uploadId: String,
        offset: Long,
        bytes: ByteArray,
        pin: String?,
    ): Long

    suspend fun completeUpload(
        baseUrl: String,
        token: String,
        uploadId: String,
        pin: String?,
    ): BlobCompleteDto

    /**
     * Downloads a blob into [targetFile], resuming at [offset] with an HTTP
     * `Range` request. The caller is responsible for verifying SHA-256 and
     * size; this method only guarantees the bytes were written to disk and
     * reports the server's declared total size.
     */
    suspend fun downloadBlob(
        baseUrl: String,
        token: String,
        sha256: String,
        targetFile: File,
        offset: Long,
        pin: String?,
    ): DownloadResult

    suspend fun revokeSelf(baseUrl: String, token: String, pin: String?)

    suspend fun rotateToken(baseUrl: String, token: String, pin: String?): TokenResponse
}

/**
 * Minimal HTTP client built on HttpURLConnection: no extra runtime dependency,
 * explicit timeouts, no redirects, and a typed error for every server problem.
 */
class HttpSyncApi : SyncApi {
    internal suspend fun studioUpload(base: String, token: String, pin: String?, id: String, packet: JSONObject): String =
        withContext(Dispatchers.IO) {
            require(base.startsWith("https://", ignoreCase = true))
            val transfer = java.util.UUID.fromString(packet.getString("version_id"))
            val path = "$base/api/v1/ai/documents/$id/edit/transfers/$transfer"
            val bytes = packet.toString().toByteArray(Charsets.UTF_8)
            val hash = MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) }
            val session = executeJson("PUT", path, JSONObject().put("length", bytes.size).put("sha256", hash), token, pin)
            val chunk = session.getInt("chunk_bytes")
            var offset = session.getInt("offset")
            check(offset in 0..bytes.size && chunk > 0)
            while (offset < bytes.size) {
                val next = offset + minOf(chunk, bytes.size - offset)
                val receipt = executeBytes("PUT", "$path/chunks/$offset", bytes.copyOfRange(offset, next), token, pin, emptyMap())
                check(receipt.getInt("offset") == next)
                offset = next
            }
            executeText("POST", "$path/complete", null, token, pin)
        }
    internal suspend fun studioRequest(base: String, token: String, pin: String?, path: String, edit: JSONObject? = null): String =
        withContext(Dispatchers.IO) {
            require(base.startsWith("https://", ignoreCase = true))
            executeText(if (edit == null) "GET" else "PUT", "$base/api/v1/ai/documents/$path", edit?.toString(), token, pin)
        }

    internal suspend fun studioPdf(base: String, token: String, pin: String?, path: String): ByteArray =
        withContext(Dispatchers.IO) {
            require(base.startsWith("https://", ignoreCase = true))
            withConnection("GET", "$base/api/v1/ai/documents/$path", token, pin, emptyMap()) { connection ->
                val status = connection.responseCode
                if (status !in 200..299) throw problem(status, readBody(connection, status))
                connection.inputStream.use { input ->
                    val output = java.io.ByteArrayOutputStream()
                    val buffer = ByteArray(65536)
                    while (true) {
                        val read = input.read(buffer)
                        if (read < 0) break
                        check(output.size() + read <= 12_000_000)
                        output.write(buffer, 0, read)
                    }
                    output.toByteArray()
                }
            }
        }

    override suspend fun redeem(
        baseUrl: String,
        code: String,
        deviceName: String,
        appVersion: String,
        pin: String?,
    ): RedeemResponse = withContext(Dispatchers.IO) {
        val body = JSONObject()
            .put("code", code)
            .put(
                "device",
                JSONObject()
                    .put("name", deviceName)
                    .put("platform", "android")
                    .put("app_version", appVersion),
            )
        val json = executeJson(
            method = "POST",
            url = "$baseUrl/api/v1/pairing/redeem",
            body = body,
            token = null,
            pin = pin,
        )
        RedeemResponse(
            pairingId = json.getString("pairing_id"),
            pairingSecret = json.getString("pairing_secret"),
            status = json.optString("status", "pending_approval"),
            expiresAt = json.optStringOrNull("expires_at"),
        )
    }

    override suspend fun issueToken(
        baseUrl: String,
        pairingId: String,
        pairingSecret: String,
        pin: String?,
    ): TokenResponse = withContext(Dispatchers.IO) {
        val json = executeJson(
            method = "POST",
            url = "$baseUrl/api/v1/pairing/$pairingId/token",
            body = null,
            token = null,
            pin = pin,
            headers = mapOf("X-Pairing-Secret" to pairingSecret),
        )
        TokenResponse(
            status = json.optStringOrNull("status"),
            deviceId = json.optStringOrNull("device_id"),
            token = json.optStringOrNull("token"),
            scopes = json.optJSONArray("scopes").toStringList(),
            serverTime = json.optStringOrNull("server_time"),
        )
    }

    override suspend fun testConnection(baseUrl: String, pin: String?): String =
        withContext(Dispatchers.IO) {
            executeText("GET", "$baseUrl/healthz", null, null, pin)
        }

    override suspend fun status(baseUrl: String, token: String, pin: String?): SyncStatusDto =
        withContext(Dispatchers.IO) {
            val json = executeJson("GET", "$baseUrl/api/v1/sync/status", null, token, pin)
            val limits = json.optJSONObject("limits")
            val storage = json.optJSONObject("blob_storage")
            SyncStatusDto(
                protocolVersion = json.optInt("protocol_version", 1),
                latestChangeSeq = json.optLong("latest_change_seq", 0),
                maxChunkBytes = limits?.optLong("max_chunk_bytes", 8L * 1024 * 1024) ?: (8L * 1024 * 1024),
                maxPushOps = limits?.optInt("max_push_ops", 500) ?: 500,
                maxBlobBytes = limits?.optLong("max_blob_bytes", 4L * 1024 * 1024 * 1024)
                    ?: (4L * 1024 * 1024 * 1024),
                blobFreeBytes = storage?.optLong("free_bytes", 0) ?: 0,
                blobUsedBytes = storage?.optLong("used_bytes", 0) ?: 0,
            )
        }

    override suspend fun push(
        baseUrl: String,
        token: String,
        ops: List<PushOpDto>,
        idempotencyKey: String,
        pin: String?,
    ): PushResponseDto = withContext(Dispatchers.IO) {
        val array = JSONArray()
        ops.forEach { op ->
            val item = JSONObject()
                .put("op_id", op.opId)
                .put("entity_type", op.entityType)
                .put("entity_id", op.entityId)
                .put("op", op.op)
                .put("base_rev", op.baseRev)
            if (op.payloadJson != null) {
                item.put("payload", JSONObject(op.payloadJson))
            }
            array.put(item)
        }

        val body = JSONObject()
            .put("batch_id", ops.firstOrNull()?.opId ?: idempotencyKey)
            .put("client_time", SyncTime.iso(System.currentTimeMillis()))
            .put("ops", array)

        val json = executeJson(
            method = "POST",
            url = "$baseUrl/api/v1/sync/push",
            body = body,
            token = token,
            pin = pin,
            headers = mapOf("Idempotency-Key" to idempotencyKey),
        )
        val results = mutableListOf<PushResultDto>()
        val resultsArray = json.optJSONArray("results") ?: JSONArray()
        for (i in 0 until resultsArray.length()) {
            val item = resultsArray.getJSONObject(i)
            results += PushResultDto(
                opId = item.optString("op_id"),
                status = item.optString("status"),
                rev = item.optLongOrNull("rev"),
                changeSeq = item.optLongOrNull("change_seq"),
                currentJson = if (item.has("current") && !item.isNull("current")) {
                    item.get("current").toString()
                } else {
                    null
                },
                detail = item.optStringOrNull("detail"),
                currentDeleted = item.optBoolean("current_deleted", false),
            )
        }
        PushResponseDto(json.optStringOrNull("server_time"), results)
    }

    override suspend fun changes(
        baseUrl: String,
        token: String,
        since: Long,
        limit: Int,
        pin: String?,
    ): ChangesPage = withContext(Dispatchers.IO) {
        val json = executeJson(
            "GET",
            "$baseUrl/api/v1/sync/changes?since=$since&limit=$limit&include_deleted=true",
            null,
            token,
            pin,
        )
        val changes = mutableListOf<ChangeDto>()
        val array = json.optJSONArray("changes") ?: JSONArray()
        for (i in 0 until array.length()) {
            val item = array.getJSONObject(i)
            changes += ChangeDto(
                changeSeq = item.optLong("change_seq"),
                entityType = item.optString("entity_type"),
                entityId = item.optString("entity_id"),
                op = item.optString("op", "upsert"),
                rev = item.optLong("rev"),
                deleted = item.optBoolean("deleted", false),
                payloadJson = if (item.has("payload") && !item.isNull("payload")) {
                    item.get("payload").toString()
                } else {
                    null
                },
            )
        }
        ChangesPage(
            nextSince = json.optLong("next_since", since),
            hasMore = json.optBoolean("has_more", false),
            changes = changes,
        )
    }

    override suspend fun createUpload(
        baseUrl: String,
        token: String,
        sha256: String,
        sizeBytes: Long,
        mimeType: String,
        filename: String,
        pin: String?,
    ): UploadCreateResult = withContext(Dispatchers.IO) {
        val body = JSONObject()
            .put("sha256", sha256)
            .put("size_bytes", sizeBytes)
            .put("mime_type", mimeType)
            .put("filename", filename)
        val response = executeJsonResponse(
            method = "POST",
            url = "$baseUrl/api/v1/blobs/uploads",
            body = body,
            token = token,
            pin = pin,
        )
        if (response.second.optString("status") == "already_present") {
            UploadCreateResult.AlreadyPresent
        } else {
            UploadCreateResult.Session(
                UploadSessionDto(
                    uploadId = response.second.getString("upload_id"),
                    offset = response.second.optLong("offset", 0),
                    chunkSize = response.second.optLong("chunk_size", 8L * 1024 * 1024),
                    expiresAt = response.second.optStringOrNull("expires_at"),
                ),
            )
        }
    }

    override suspend fun uploadChunk(
        baseUrl: String,
        token: String,
        uploadId: String,
        offset: Long,
        bytes: ByteArray,
        pin: String?,
    ): Long = withContext(Dispatchers.IO) {
        try {
            val json = executeBytes(
                method = "PATCH",
                url = "$baseUrl/api/v1/blobs/uploads/$uploadId",
                bytes = bytes,
                token = token,
                pin = pin,
                headers = mapOf("Upload-Offset" to offset.toString()),
            )
            json.optLong("offset", offset + bytes.size)
        } catch (error: ApiException) {
            if (error.code == "blob.offset_mismatch") {
                val expected = runCatching {
                    JSONObject(error.body).optLong("expected_offset")
                }.getOrDefault(-1L)
                if (expected >= 0) throw OffsetMismatchException(expected)
            }
            throw error
        }
    }

    override suspend fun completeUpload(
        baseUrl: String,
        token: String,
        uploadId: String,
        pin: String?,
    ): BlobCompleteDto = withContext(Dispatchers.IO) {
        val json = executeJson(
            "POST",
            "$baseUrl/api/v1/blobs/uploads/$uploadId/complete",
            null,
            token,
            pin,
        )
        BlobCompleteDto(
            blobId = json.optString("blob_id"),
            verified = json.optBoolean("verified", false),
            sizeBytes = json.optLong("size_bytes", 0),
        )
    }

    override suspend fun downloadBlob(
        baseUrl: String,
        token: String,
        sha256: String,
        targetFile: File,
        offset: Long,
        pin: String?,
    ): DownloadResult = withContext(Dispatchers.IO) {
        val headers = buildMap {
            put("Accept", "application/octet-stream")
            if (offset > 0) put("Range", "bytes=$offset-")
        }
        try {
            withConnection(
                method = "GET",
                url = "$baseUrl/api/v1/blobs/$sha256",
                token = token,
                pin = pin,
                headers = headers,
            ) { connection ->
                val status = connection.responseCode
                if (status !in 200..299) {
                    throw problem(status, readBody(connection, status))
                }

                // 200 means the server ignored the Range header, so the file
                // must be rewritten from zero instead of appended.
                val append = status == 206 && offset > 0
                val start = if (append) offset else 0L
                val total = parseTotalBytes(connection, start)
                val declared = total ?: (connection.contentLengthLong + start)

                targetFile.parentFile?.mkdirs()
                var written = 0L
                FileOutputStream(targetFile, append).use { output ->
                    connection.inputStream.use { input ->
                        val buffer = ByteArray(64 * 1024)
                        while (true) {
                            val read = input.read(buffer)
                            if (read <= 0) break
                            output.write(buffer, 0, read)
                            written += read
                        }
                    }
                    output.flush()
                }

                DownloadResult(bytesWritten = written, totalBytes = declared, resumed = append)
            }
        } catch (error: IOException) {
            throw NetworkException(error.message ?: "descărcare întreruptă", error)
        }
    }

    private fun parseTotalBytes(connection: HttpURLConnection, start: Long): Long? {
        val contentRange = connection.getHeaderField("Content-Range")
        if (contentRange != null) {
            val total = contentRange.substringAfterLast('/', "").trim()
            total.toLongOrNull()?.let { return it }
        }
        val length = connection.contentLengthLong
        return if (length >= 0) length + start else null
    }

    override suspend fun revokeSelf(baseUrl: String, token: String, pin: String?) =
        withContext(Dispatchers.IO) {
            executeText(
                "POST",
                "$baseUrl/api/v1/devices/self/revoke",
                null,
                token,
                pin,
            )
            Unit
        }

    override suspend fun rotateToken(
        baseUrl: String,
        token: String,
        pin: String?,
    ): TokenResponse = withContext(Dispatchers.IO) {
        val json = executeJson(
            "POST",
            "$baseUrl/api/v1/devices/self/token/rotate",
            null,
            token,
            pin,
        )
        TokenResponse(
            status = null,
            deviceId = json.optStringOrNull("device_id"),
            token = json.optStringOrNull("token"),
            scopes = json.optJSONArray("scopes").toStringList(),
            serverTime = json.optStringOrNull("server_time"),
        )
    }

    private fun executeJson(
        method: String,
        url: String,
        body: JSONObject?,
        token: String?,
        pin: String?,
        headers: Map<String, String> = emptyMap(),
    ): JSONObject = executeJsonResponse(method, url, body, token, pin, headers).second

    private fun executeJsonResponse(
        method: String,
        url: String,
        body: JSONObject?,
        token: String?,
        pin: String?,
        headers: Map<String, String> = emptyMap(),
    ): Pair<Int, JSONObject> = withConnection(method, url, token, pin, headers) { connection ->
        if (body != null) {
            writeBody(connection, body.toString().toByteArray(Charsets.UTF_8), "application/json; charset=utf-8")
        }
        val status = connection.responseCode
        val text = readBody(connection, status)
        if (status !in 200..299) {
            throw problem(status, text)
        }
        Pair(status, if (text.isBlank()) JSONObject() else JSONObject(text))
    }

    private fun executeBytes(
        method: String,
        url: String,
        bytes: ByteArray,
        token: String?,
        pin: String?,
        headers: Map<String, String>,
    ): JSONObject = withConnection(method, url, token, pin, headers) { connection ->
        writeBody(connection, bytes, "application/octet-stream")
        val status = connection.responseCode
        val text = readBody(connection, status)
        if (status !in 200..299) {
            throw problem(status, text)
        }
        if (text.isBlank()) JSONObject() else JSONObject(text)
    }

    private fun executeText(
        method: String,
        url: String,
        body: String?,
        token: String?,
        pin: String?,
        headers: Map<String, String> = emptyMap(),
    ): String = withConnection(method, url, token, pin, headers) { connection ->
        if (body != null) {
            writeBody(connection, body.toByteArray(Charsets.UTF_8), "application/json; charset=utf-8")
        }
        val status = connection.responseCode
        val text = readBody(connection, status)
        if (status !in 200..299) {
            throw problem(status, text)
        }
        text
    }

    private fun <T> withConnection(
        method: String,
        url: String,
        token: String?,
        pin: String?,
        headers: Map<String, String>,
        block: (HttpURLConnection) -> T,
    ): T {
        val connection = try {
            (URL(url).openConnection() as HttpURLConnection).apply {
                requestMethod = method
                connectTimeout = 15_000
                readTimeout = 60_000
                instanceFollowRedirects = false
                setRequestProperty("Accept", "application/json")
                setRequestProperty("X-Protocol-Version", "1")
                if (token != null) {
                    setRequestProperty("Authorization", "Bearer $token")
                }
                headers.forEach { (name, value) -> setRequestProperty(name, value) }
                if (this is HttpsURLConnection && !pin.isNullOrBlank()) {
                    sslSocketFactory = TlsPinning.socketFactory(pin)
                }
            }
        } catch (error: IOException) {
            throw NetworkException(error.message ?: "network error", error)
        }

        try {
            return block(connection)
        } catch (error: ApiException) {
            throw error
        } catch (error: IOException) {
            throw NetworkException(error.message ?: "network error", error)
        } finally {
            connection.disconnect()
        }
    }

    private fun writeBody(connection: HttpURLConnection, bytes: ByteArray, contentType: String) {
        connection.doOutput = true
        connection.setRequestProperty("Content-Type", contentType)
        connection.setFixedLengthStreamingMode(bytes.size)
        connection.outputStream.use { it.write(bytes) }
    }

    private fun readBody(connection: HttpURLConnection, status: Int): String {
        val stream = if (status in 200..299) connection.inputStream else connection.errorStream
        return stream?.bufferedReader(Charsets.UTF_8)?.use { it.readText() }.orEmpty()
    }

    private fun problem(status: Int, body: String): ApiException {
        val json = runCatching { JSONObject(body) }.getOrNull()
        val code = json?.optStringOrNull("code")
        val detail = json?.optStringOrNull("detail")
            ?: json?.optStringOrNull("title")
            ?: body.take(300).ifBlank { "HTTP $status" }
        return ApiException(code, detail, status, body)
    }
}

internal object TlsPinning {
    fun normalize(pin: String): String =
        pin.trim()
            .lowercase()
            .removePrefix("sha256:")
            .replace(":", "")
            .replace(" ", "")

    fun socketFactory(pin: String): SSLSocketFactory {
        val expected = normalize(pin)
        val trustManager = object : X509TrustManager {
            override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = Unit

            override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
                if (chain.isNullOrEmpty()) {
                    throw CertificateException("Empty certificate chain")
                }

                chain.forEach { certificate -> certificate.checkValidity() }
                for (index in 0 until chain.size - 1) {
                    runCatching { chain[index].verify(chain[index + 1].publicKey) }
                        .getOrElse { throw CertificateException("Invalid certificate chain") }
                }

                // Caddy may present the leaf and the CA, or only the leaf. The
                // pin is accepted when it matches any presented certificate, so
                // both a CA pin and a leaf pin can be used. See docs/SECURITY.md.
                val matches = chain.any { certificate ->
                    sha256Hex(certificate.publicKey.encoded) == expected
                }
                if (!matches) {
                    throw CertificateException("Certificate pin mismatch")
                }
            }

            override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
        }

        val context = SSLContext.getInstance("TLS")
        context.init(null, arrayOf<TrustManager>(trustManager), SecureRandom())
        return context.socketFactory
    }

    private fun sha256Hex(value: ByteArray): String {
        val digest = MessageDigest.getInstance("SHA-256").digest(value)
        return digest.joinToString("") { "%02x".format(it.toInt() and 0xFF) }
    }
}


