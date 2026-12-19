package com.lecturecompanion.screens

import androidx.compose.material3.MaterialTheme
import androidx.compose.ui.test.*
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.test.platform.app.InstrumentationRegistry
import com.lecturecompanion.core.data.AppContainer
import org.json.JSONObject
import org.junit.Assume.assumeTrue
import org.junit.Rule
import org.junit.Test
import java.io.File

class StudioSyncUiTest {
    @get:Rule val compose = createComposeRule()

    @Test
    fun opensVerifiedDocumentAndSendsAnEdit() {
        val instrumentation = InstrumentationRegistry.getInstrumentation()
        val context = instrumentation.targetContext
        val fixture = File(context.filesDir, "studio-ui-test.json")
        assumeTrue("Requires the isolated Studio HTTPS fixture", fixture.exists())
        val config = JSONObject(fixture.readText())
        val container = AppContainer(context)
        container.settings.save(container.settings.load().copy(
            serverUrl = "https://127.0.0.1",
            serverPort = config.getInt("port"),
            tlsPinSha256 = config.getString("pin"),
            offlineOnly = false,
            automaticSync = false,
        ))
        container.deviceTokens.saveToken(config.getString("token"))
        compose.setContent { MaterialTheme { StudioDocuments("lecture", container.syncEngine) } }
        compose.onNodeWithText("Documente AI Studio").performClick()
        val title = "Document AI Studio · " + config.getString("id").take(8)
        compose.waitUntil(20_000) { compose.onAllNodesWithText(title).fetchSemanticsNodes().isNotEmpty() }
        compose.onNodeWithText(title).performClick()
        val version = "Versiunea " + config.getInt("revision")
        compose.waitUntil(20_000) { compose.onAllNodesWithText(version).fetchSemanticsNodes().isNotEmpty() }
        compose.onNodeWithText(version).assertExists()
        if (config.optBoolean("rich")) {
            verifyRichDocument(container)
            return
        }
        if (config.optBoolean("reopen")) return

        compose.waitUntil(20_000) { compose.onAllNodes(hasScrollAction()).fetchSemanticsNodes().isNotEmpty() }
        val list = compose.onAllNodes(hasScrollAction())[0]
        list.performScrollToNode(hasSetTextAction())
        compose.onAllNodes(hasSetTextAction())[0].performTextReplacement("Titlu verificat în emulator")
        list.performScrollToNode(hasText("Sincronizează editarea"))
        compose.onNodeWithText("Sincronizează editarea").performClick()
        compose.waitUntil(20_000) { compose.onAllNodesWithText("Sincronizează editarea").fetchSemanticsNodes().isEmpty() }
        list.performScrollToIndex(0)
        compose.onNodeWithText("Versiunea 2").assertExists()
    }

    private fun verifyRichDocument(container: AppContainer) {
        compose.waitUntil(20_000) { compose.onAllNodesWithText("Aprobat").fetchSemanticsNodes().isNotEmpty() }
        val list = compose.onAllNodes(hasScrollAction())[0]
        fun see(text: String) {
            list.performScrollToNode(hasText(text))
            compose.onNodeWithText(text).assertExists()
        }
        see("Versiunea 3 · Conflict")
        see("Capitolul al doilea")
        compose.onNodeWithText("Capitolul al doilea").performClick()
        see("Ec = mv²/2")
        see("Citări · S1")
        see("Tabel de viteze")
        see("Intrare → Rezultat crește")
        see("Avertisment de control")
        val settings = container.settings.load()
        container.settings.save(settings.copy(serverPort = 1))
        see("Descarcă PDF aprobat")
        compose.onNodeWithText("Descarcă PDF aprobat").performClick()
        list.performScrollToIndex(0)
        compose.waitUntil(20_000) {
            compose.onAllNodesWithText("Sincronizarea nu a reușit.", substring = true).fetchSemanticsNodes().isNotEmpty()
        }
        container.settings.save(settings)
        see("Descarcă PDF aprobat")
        compose.onNodeWithText("Descarcă PDF aprobat").performClick()
        compose.waitUntil(20_000) {
            runCatching { list.performScrollToNode(hasContentDescription("Pagina 1")) }.isSuccess
        }
        compose.onNodeWithContentDescription("Pagina 1").assertExists()
        see("Versiunea 1")
        compose.onNodeWithText("Versiunea 1").performClick()
        compose.waitUntil(20_000) { compose.onAllNodesWithText("Blocat").fetchSemanticsNodes().isNotEmpty() }
        compose.onNodeWithText("Descarcă PDF aprobat").assertDoesNotExist()
        see("Versiunea 3 · Conflict")
        compose.onNodeWithText("Versiunea 3 · Conflict").performClick()
        compose.waitUntil(20_000) { compose.onAllNodesWithText("De verificat").fetchSemanticsNodes().isNotEmpty() }
        see("Alege explicit această versiune")
        compose.onNodeWithText("Alege explicit această versiune").performClick()
        compose.waitUntil(20_000) { compose.onAllNodesWithText("Alege explicit această versiune").fetchSemanticsNodes().isEmpty() }
        see("Versiunea 4")
        see("De verificat")
        compose.onNodeWithText("Descarcă PDF aprobat").assertDoesNotExist()
    }
}
