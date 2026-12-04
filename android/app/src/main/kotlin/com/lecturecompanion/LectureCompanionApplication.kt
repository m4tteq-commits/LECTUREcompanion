package com.lecturecompanion

import android.app.Application
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.sync.SyncScheduler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch

class LectureCompanionApplication : Application() {

    lateinit var container: AppContainer
        private set

    private val applicationScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    override fun onCreate() {
        super.onCreate()
        container = AppContainer(this)
        // Recovery must finish before a new recording can start; the UI observes
        // AppContainer.recoveryState and keeps the record action disabled.
        applicationScope.launch {
            container.recoverIfNeeded()
            val settings = container.settings.load()
            SyncScheduler.reschedule(this@LectureCompanionApplication, settings)
            if (!settings.offlineOnly &&
                settings.automaticSync &&
                container.deviceTokens.token() != null
            ) {
                SyncScheduler.enqueueNow(this@LectureCompanionApplication, settings)
            }
        }
    }
}
