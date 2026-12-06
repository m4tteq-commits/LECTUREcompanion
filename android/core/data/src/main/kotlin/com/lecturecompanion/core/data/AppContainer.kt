package com.lecturecompanion.core.data

import android.content.Context
import com.lecturecompanion.core.data.audio.AdtsToM4aRemuxer
import com.lecturecompanion.core.data.db.LectureCompanionDatabase
import com.lecturecompanion.core.data.files.RecordingFiles
import com.lecturecompanion.core.data.recovery.RecoverySummary
import com.lecturecompanion.core.data.recovery.RecordingRecovery
import com.lecturecompanion.core.data.repository.BookmarkRepository
import com.lecturecompanion.core.data.repository.CourseRepository
import com.lecturecompanion.core.data.repository.LectureRepository
import com.lecturecompanion.core.data.repository.NoteRepository
import com.lecturecompanion.core.data.repository.RecordingRepository
import com.lecturecompanion.core.data.settings.PrefsSettingsRepository
import com.lecturecompanion.core.data.settings.SettingsRepository
import com.lecturecompanion.core.data.sync.DeviceTokenStore
import com.lecturecompanion.core.data.sync.HttpSyncApi
import com.lecturecompanion.core.data.sync.SyncApi
import com.lecturecompanion.core.data.sync.SyncEngine
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.util.concurrent.atomic.AtomicBoolean

/**
 * Manual dependency container shared by the Activity, the recording service and
 * the process-wide capture state. A DI framework can replace it later without
 * changing the UI contracts.
 */
class AppContainer(context: Context) {
    val appContext: Context = context.applicationContext

    val database: LectureCompanionDatabase by lazy { LectureCompanionDatabase.build(appContext) }

    fun observeStudyMaterials(lectureId: String) = database.studyMaterialDao().observe(lectureId)

    val settings: SettingsRepository by lazy { PrefsSettingsRepository(appContext) }

    val files: RecordingFiles by lazy { RecordingFiles(appContext) }

    val remuxer: AdtsToM4aRemuxer by lazy { AdtsToM4aRemuxer() }

    val courseRepository: CourseRepository by lazy { CourseRepository(database.courseDao()) }

    val lectureRepository: LectureRepository by lazy {
        LectureRepository(database.lectureDao(), files)
    }

    val noteRepository: NoteRepository by lazy { NoteRepository(database.noteDao()) }

    val bookmarkRepository: BookmarkRepository by lazy {
        BookmarkRepository(database.bookmarkDao())
    }

    val recordingRepository: RecordingRepository by lazy {
        RecordingRepository(database, files, remuxer)
    }

    val deviceTokens: DeviceTokenStore by lazy { DeviceTokenStore(appContext) }

    val syncApi: SyncApi by lazy { HttpSyncApi() }

    val syncEngine: SyncEngine by lazy {
        SyncEngine(appContext, database, settings, files, deviceTokens, syncApi)
    }

    private val recovery: RecordingRecovery by lazy {
        RecordingRecovery(database, files, remuxer)
    }

    private val recoveryStarted = AtomicBoolean(false)
    private val _recoveryState = MutableStateFlow<RecoveryState>(RecoveryState.Pending)
    val recoveryState: StateFlow<RecoveryState> = _recoveryState.asStateFlow()

    /**
     * Runs at most once per process. Callers (application startup) must complete
     * this before a new recording starts, otherwise recovery could truncate the
     * file that the recorder is writing.
     */
    suspend fun recoverIfNeeded(): RecoverySummary? {
        if (!recoveryStarted.compareAndSet(false, true)) return null
        _recoveryState.value = RecoveryState.Running
        return try {
            val summary = recovery.recover()
            _recoveryState.value = RecoveryState.Done(summary)
            summary
        } catch (error: Exception) {
            _recoveryState.value = RecoveryState.Failed(error.javaClass.simpleName)
            null
        }
    }
}

sealed interface RecoveryState {
    data object Pending : RecoveryState
    data object Running : RecoveryState
    data class Done(val summary: RecoverySummary) : RecoveryState
    data class Failed(val errorClass: String) : RecoveryState
}
