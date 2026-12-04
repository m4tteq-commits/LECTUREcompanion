package com.lecturecompanion.sync

import android.content.Context
import androidx.work.BackoffPolicy
import androidx.work.Constraints
import androidx.work.CoroutineWorker
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.ExistingWorkPolicy
import androidx.work.NetworkType
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import com.lecturecompanion.LectureCompanionApplication
import com.lecturecompanion.core.data.sync.SyncEngine
import com.lecturecompanion.core.domain.AppSettings
import java.util.concurrent.TimeUnit

/**
 * Background sync. Recording never waits for this worker: it only reads the
 * local outbox/blob queues and leaves them untouched when the server is down.
 */
class SyncWorker(
    appContext: Context,
    params: WorkerParameters,
) : CoroutineWorker(appContext, params) {

    override suspend fun doWork(): Result {
        val application = applicationContext as? LectureCompanionApplication
            ?: return Result.failure()
        val report = application.container.syncEngine.syncNow(manual = false)
        return when (report.status) {
            SyncEngine.STATUS_OFFLINE,
            SyncEngine.STATUS_ERROR ->
                if (runAttemptCount < 5) Result.retry() else Result.failure()
            else -> Result.success()
        }
    }
}

object SyncScheduler {
    private const val PERIODIC_NAME = "lecturecompanion-sync-periodic"
    private const val ONE_TIME_NAME = "lecturecompanion-sync-now"

    fun reschedule(context: Context, settings: AppSettings) {
        val workManager = WorkManager.getInstance(context)
        workManager.cancelUniqueWork(PERIODIC_NAME)
        if (settings.offlineOnly || !settings.automaticSync) {
            return
        }

        val request = PeriodicWorkRequestBuilder<SyncWorker>(15, TimeUnit.MINUTES)
            .setConstraints(constraints(settings))
            .setBackoffCriteria(BackoffPolicy.EXPONENTIAL, 15, TimeUnit.MINUTES)
            .build()
        workManager.enqueueUniquePeriodicWork(
            PERIODIC_NAME,
            ExistingPeriodicWorkPolicy.UPDATE,
            request,
        )
    }

    fun enqueueNow(context: Context, settings: AppSettings) {
        val request = OneTimeWorkRequestBuilder<SyncWorker>()
            .setConstraints(constraints(settings))
            .build()
        WorkManager.getInstance(context).enqueueUniqueWork(
            ONE_TIME_NAME,
            ExistingWorkPolicy.KEEP,
            request,
        )
    }

    private fun constraints(settings: AppSettings): Constraints =
        Constraints.Builder()
            .setRequiredNetworkType(
                if (settings.syncOnWifiOnly) NetworkType.UNMETERED else NetworkType.CONNECTED,
            )
            .build()
}
