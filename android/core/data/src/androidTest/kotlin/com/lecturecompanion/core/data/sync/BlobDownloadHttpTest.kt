package com.lecturecompanion.core.data.sync

import android.content.Context
import android.os.Build
import androidx.test.core.app.ApplicationProvider
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import java.io.File
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.UUID
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

/**
 * Real HTTP behaviour of [HttpSyncApi.downloadBlob] against a tiny TCP server
 * that deliberately closes the connection mid-body.
 *
 * The server lives on the emulator loopback, so no external host is involved.
 * It proves three things the fake API cannot: the bytes received before the
 * cut are flushed to the `.part` file, the second request carries an exact
 * `Range: bytes=<partial>-` header, and the resumed response is verified as a
 * complete 206 reply.
 */
@RunWith(AndroidJUnit4::class)
class BlobDownloadHttpTest {

    private lateinit var context: Context
    private lateinit var dir: File

    @Before
    fun setUp() {
        context = ApplicationProvider.getApplicationContext()
        grantLocalNetworkAccess()
        dir = File(context.cacheDir, "download-${UUID.randomUUID()}").apply { mkdirs() }
    }

    @After
    fun tearDown() {
        dir.deleteRecursively()
    }

    @Test
    fun interruptedDownloadIsKeptAndResumedWithRange() = runBlocking {
        val payload = ByteArray(300_000) { index -> ((index * 13) and 0xFF).toByte() }
        val cutAt = 120_000
        val server = RawBlobServer(payload, cutAt)
        server.start()
        try {
            val api = HttpSyncApi()
            val target = File(dir, "lecture.m4a.download.part")
            val base = "http://127.0.0.1:${server.port}"
            val sha = "a".repeat(64)

            var cutError: Throwable? = null
            var firstResult: DownloadResult? = null
            try {
                firstResult = api.downloadBlob(base, "test-token", sha, target, 0, null)
            } catch (error: NetworkException) {
                cutError = error
            }

            // Either the client surfaces the truncated body as a network error
            // or it returns the declared total; both paths must keep the bytes.
            assertTrue(
                "expected a network error or a short total, got $firstResult / $cutError",
                cutError != null || firstResult?.totalBytes == payload.size.toLong(),
            )
            val partial = target.length()
            assertTrue("partial file was not written: $partial", partial > 0)
            assertTrue("partial file should be shorter than the blob: $partial", partial < payload.size)

            val resumed = api.downloadBlob(base, "test-token", sha, target, partial, null)

            assertTrue(resumed.resumed)
            assertEquals(payload.size.toLong(), resumed.totalBytes)
            assertEquals(payload.size.toLong(), target.length())
            assertArrayEquals(payload, target.readBytes())
            assertEquals("bytes=$partial-", server.lastRange)
            assertNull(server.firstRange)
        } finally {
            server.close()
        }
    }

    private fun grantLocalNetworkAccess() {
        if (Build.VERSION.SDK_INT < 37) return
        val instrumentation = InstrumentationRegistry.getInstrumentation()
        instrumentation.uiAutomation.grantRuntimePermission(
            instrumentation.targetContext.packageName,
            "android.permission.ACCESS_LOCAL_NETWORK",
        )
    }
}

/**
 * Serves one truncated 200 response, then one 206 response for the remaining
 * bytes. Every byte is sent on a raw socket so the cut happens inside the HTTP
 * body, exactly like a Wi-Fi drop during a real download.
 */
private class RawBlobServer(
    private val payload: ByteArray,
    private val cutAt: Int,
) {
    private val socket = ServerSocket(0, 2, InetAddress.getByName("127.0.0.1"))
    private val thread = Thread(::serve, "raw-blob-server").apply { isDaemon = true }

    val port: Int get() = socket.localPort

    @Volatile
    var firstRange: String? = null
        private set

    @Volatile
    var lastRange: String? = null
        private set

    fun start() {
        thread.start()
    }

    fun close() {
        runCatching { socket.close() }
        runCatching { thread.join(3_000) }
    }

    private fun serve() {
        runCatching {
            socket.accept().use { client ->
                val headers = readHeaders(client)
                firstRange = headers["range"]
                val output = client.getOutputStream()
                output.write(
                    (
                        "HTTP/1.1 200 OK\r\n" +
                            "Content-Length: ${payload.size}\r\n" +
                            "Content-Type: application/octet-stream\r\n" +
                            "Connection: close\r\n\r\n"
                        ).toByteArray(),
                )
                output.write(payload, 0, cutAt)
                output.flush()
                // Orderly close: the client sees EOF before Content-Length.
            }

            socket.accept().use { client ->
                val headers = readHeaders(client)
                lastRange = headers["range"]
                val start = headers["range"]
                    ?.removePrefix("bytes=")
                    ?.substringBefore("-")
                    ?.toIntOrNull()
                    ?: 0
                val body = payload.copyOfRange(start, payload.size)
                val output = client.getOutputStream()
                output.write(
                    (
                        "HTTP/1.1 206 Partial Content\r\n" +
                            "Content-Length: ${body.size}\r\n" +
                            "Content-Range: bytes $start-${payload.size - 1}/${payload.size}\r\n" +
                            "Content-Type: application/octet-stream\r\n" +
                            "Connection: close\r\n\r\n"
                        ).toByteArray(),
                )
                output.write(body)
                output.flush()
            }
        }
    }

    private fun readHeaders(client: Socket): Map<String, String> {
        client.soTimeout = 15_000
        val input = client.getInputStream()
        val lines = mutableListOf<String>()
        val buffer = StringBuilder()
        while (true) {
            val byte = input.read()
            if (byte < 0) break
            if (byte == '\n'.code) {
                val line = buffer.toString().trimEnd('\r')
                buffer.clear()
                if (line.isEmpty()) break
                lines += line
            } else {
                buffer.append(byte.toChar())
            }
        }
        return lines.drop(1).mapNotNull { line ->
            val index = line.indexOf(':')
            if (index <= 0) null else line.substring(0, index).trim().lowercase() to
                line.substring(index + 1).trim()
        }.toMap()
    }
}
