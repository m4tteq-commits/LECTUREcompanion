package com.lecturecompanion.capture

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.media.AudioAttributes
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.media.AudioRecordingConfiguration
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import androidx.core.app.NotificationCompat
import androidx.core.content.ContextCompat
import com.lecturecompanion.LectureCompanionApplication
import com.lecturecompanion.MainActivity
import com.lecturecompanion.R
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.core.data.repository.FinalizeOutcome
import com.lecturecompanion.core.domain.DurationFormat
import com.lecturecompanion.core.domain.FinalizedSegment
import com.lecturecompanion.core.domain.LectureState
import com.lecturecompanion.core.domain.PauseReason
import com.lecturecompanion.core.domain.RecorderState
import com.lecturecompanion.core.domain.RecordingError
import com.lecturecompanion.core.domain.StoragePolicy
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicBoolean

/**
 * Foreground microphone service.
 *
 * Legal/behavioural constraints honoured here:
 *  - started only from a visible Activity (Android 14 while-in-use rule);
 *  - `startForeground` is called immediately, with the microphone type;
 *  - the notification is ongoing and exposes Pause/Resume/Stop;
 *  - START_NOT_STICKY: after a kill we do not invent a new recording, we recover
 *    the bytes already written to disk;
 *  - a partial WakeLock is held only while the microphone is writing.
 */
class RecordingService : Service(), AacRecorder.Listener {

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private lateinit var container: AppContainer

    private var recorder: AacRecorder? = null
    private var lectureId: String? = null
    private var lectureTitle: String = ""
    private var segmentMillis: Long = StoragePolicy.DEFAULT_SEGMENT_MINUTES * 60_000L
    private var pauseReason: PauseReason = PauseReason.USER
    private var timerJob: Job? = null
    private var wakeLock: PowerManager.WakeLock? = null
    private var audioManager: AudioManager? = null
    private var audioFocusRequest: AudioFocusRequest? = null
    private var silencingCallbackRegistered = false
    private val segments = CopyOnWriteArrayList<FinalizedSegment>()
    private val finished = AtomicBoolean(false)
    private val storageFailureHandled = AtomicBoolean(false)

    private val focusListener = AudioManager.OnAudioFocusChangeListener { change ->
        when (change) {
            AudioManager.AUDIOFOCUS_LOSS,
            AudioManager.AUDIOFOCUS_LOSS_TRANSIENT -> pauseFor(PauseReason.AUDIO_FOCUS_LOST)
        }
    }

    private val silencingCallback = object : AudioManager.AudioRecordingCallback() {
        override fun onRecordingConfigChanged(configs: MutableList<AudioRecordingConfiguration>) {
            if (configs.any { it.isClientSilenced }) {
                pauseFor(PauseReason.RECORDING_SILENCED)
            }
        }
    }

    override fun onCreate() {
        super.onCreate()
        container = (application as LectureCompanionApplication).container
        createNotificationChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_START -> {
                if (recorder != null || finished.get()) return START_NOT_STICKY
                val id = intent.getStringExtra(EXTRA_LECTURE_ID)
                if (id.isNullOrBlank()) {
                    stopSelf()
                    return START_NOT_STICKY
                }
                lectureId = id
                segmentMillis = StoragePolicy.clampSegmentMinutes(
                    intent.getIntExtra(EXTRA_SEGMENT_MINUTES, StoragePolicy.DEFAULT_SEGMENT_MINUTES),
                ) * 60_000L
                val initial = CaptureState(
                    phase = RecorderState.PREPARING,
                    lectureId = id,
                )
                CaptureStore.update { initial }
                try {
                    startForeground(
                        NOTIFICATION_ID,
                        buildNotification(initial),
                        ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE,
                    )
                } catch (error: Exception) {
                    CaptureStore.update {
                        it.copy(phase = RecorderState.ERROR, error = RecordingError.SERVICE_START_FAILED)
                    }
                    stopSelf()
                    return START_NOT_STICKY
                }
                scope.launch { beginRecording(id) }
            }

            ACTION_PAUSE -> pauseFor(PauseReason.USER)
            ACTION_RESUME -> resumeRecording()
            ACTION_STOP -> stopRecording()
        }
        return START_NOT_STICKY
    }

    private suspend fun beginRecording(id: String) {
        val lecture = container.lectureRepository.findById(id)
        if (lecture == null) {
            finish(RecordingError.IO_ERROR, interrupted = true)
            return
        }
        lectureTitle = lecture.title
        CaptureStore.update { it.copy(phase = RecorderState.PREPARING, lectureId = id) }
        if (finished.get()) return
        if (ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) !=
            PackageManager.PERMISSION_GRANTED
        ) {
            finish(RecordingError.PERMISSION_DENIED, interrupted = true)
            return
        }
        val free = withContext(Dispatchers.IO) { container.files.storage().freeBytes }
        if (!StoragePolicy.canStart(free, segmentMillis)) {
            finish(RecordingError.OUT_OF_SPACE, interrupted = true)
            return
        }
        if (finished.get()) return
        container.lectureRepository.updateState(id, LectureState.RECORDING)
        val engine = AacRecorder(
            lectureId = id,
            files = container.files,
            segmentDurationMs = segmentMillis,
            listener = this,
        )
        recorder = engine
        if (finished.get()) {
            engine.stop()
            return
        }
        if (!engine.start()) {
            // The listener already reported the error; finalization is async.
            return
        }
        if (finished.get()) {
            engine.stop()
            return
        }
        requestAudioFocus()
        registerSilencingCallback()
        acquireWakeLock()
        startTimer()
        postNotification(CaptureStore.state.value)
    }

    override fun onStarted() {
        CaptureStore.update { it.copy(phase = RecorderState.RECORDING, error = null) }
        postNotification(CaptureStore.state.value)
    }

    override fun onSegmentFinalized(segment: FinalizedSegment) {
        segments += segment
        CaptureStore.update { it.copy(segmentCount = segments.size) }
        val id = lectureId
        if (id != null) {
            scope.launch {
                runCatching { container.recordingRepository.saveFinalizedSegment(id, segment) }
            }
        }
        scope.launch { checkStorageAndAbort() }
    }

    override fun onPaused(elapsedMs: Long) {
        releaseWakeLock()
        CaptureStore.update {
            it.copy(
                phase = RecorderState.PAUSED,
                elapsedMs = elapsedMs,
                pauseReason = pauseReason,
            )
        }
        postNotification(CaptureStore.state.value)
    }

    override fun onResumed() {
        acquireWakeLock()
        CaptureStore.update { it.copy(phase = RecorderState.RECORDING, pauseReason = null) }
        postNotification(CaptureStore.state.value)
    }

    override fun onError(error: RecordingError) {
        scope.launch { finish(error, interrupted = true) }
    }

    override fun onStopped(elapsedMs: Long) {
        scope.launch { finish(null, interrupted = false, elapsedOverride = elapsedMs) }
    }

    private fun pauseFor(reason: PauseReason) {
        val state = CaptureStore.state.value
        if (state.phase != RecorderState.RECORDING) return
        pauseReason = reason
        CaptureStore.update { it.copy(pauseReason = reason) }
        recorder?.pause()
    }

    private fun resumeRecording() {
        if (CaptureStore.state.value.phase != RecorderState.PAUSED) return
        pauseReason = PauseReason.USER
        recorder?.resume()
    }

    private fun stopRecording() {
        if (finished.get()) return
        CaptureStore.update { it.copy(phase = RecorderState.FINALIZING) }
        postNotification(CaptureStore.state.value)
        val engine = recorder
        if (engine == null) {
            scope.launch { finish(null, interrupted = true) }
        } else {
            scope.launch { engine.stop() }
        }
    }

    private suspend fun checkStorageAndAbort() {
        if (finished.get() || storageFailureHandled.get()) return
        if (CaptureStore.state.value.phase != RecorderState.RECORDING) return
        val free = withContext(Dispatchers.IO) { container.files.storage().freeBytes }
        if (StoragePolicy.shouldStop(free, segmentMillis)) {
            if (storageFailureHandled.compareAndSet(false, true)) {
                CaptureStore.update { it.copy(error = RecordingError.OUT_OF_SPACE) }
                recorder?.abort(RecordingError.OUT_OF_SPACE)
            }
        }
    }

    private suspend fun finish(
        error: RecordingError?,
        interrupted: Boolean,
        elapsedOverride: Long? = null,
    ) {
        if (!finished.compareAndSet(false, true)) return
        timerJob?.cancel()
        CaptureStore.update {
            it.copy(
                phase = RecorderState.FINALIZING,
                error = error,
                elapsedMs = elapsedOverride ?: recorder?.currentElapsedMs() ?: it.elapsedMs,
            )
        }
        postNotification(CaptureStore.state.value)

        releaseAudioResources()
        val id = lectureId
        var outcome: FinalizeOutcome? = null
        if (id != null) {
            container.recordingRepository.saveFinalizedSegments(id, segments.toList())
            outcome = runCatching {
                container.recordingRepository.finalizeLecture(id, interrupted = interrupted)
            }.getOrNull()
        }
        val finalError = error ?: if (id != null && outcome == null) RecordingError.IO_ERROR else null
        CaptureStore.update {
            it.copy(
                phase = if (finalError != null) RecorderState.ERROR else RecorderState.READY,
                lectureId = id,
                elapsedMs = outcome?.durationMs ?: it.elapsedMs,
                segmentCount = segments.size,
                playbackReady = outcome?.playable,
                playbackError = outcome?.remuxError,
                error = finalError,
                pauseReason = null,
            )
        }
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    private fun startTimer() {
        timerJob?.cancel()
        timerJob = scope.launch {
            var lastStorageCheck = 0L
            var lastNotification = 0L
            while (isActive) {
                val engine = recorder ?: break
                val phase = CaptureStore.state.value.phase
                val now = System.currentTimeMillis()
                if (phase == RecorderState.RECORDING || phase == RecorderState.PAUSED) {
                    CaptureStore.update { it.copy(elapsedMs = engine.currentElapsedMs()) }
                    if (now - lastNotification >= 1_000) {
                        lastNotification = now
                        postNotification(CaptureStore.state.value)
                    }
                }
                if (phase == RecorderState.RECORDING && now - lastStorageCheck >= 30_000) {
                    lastStorageCheck = now
                    checkStorageAndAbort()
                }
                delay(250)
            }
        }
    }

    private fun requestAudioFocus() {
        val manager = getSystemService(AudioManager::class.java) ?: return
        audioManager = manager
        val attributes = AudioAttributes.Builder()
            .setUsage(AudioAttributes.USAGE_VOICE_COMMUNICATION)
            .setContentType(AudioAttributes.CONTENT_TYPE_SPEECH)
            .build()
        val request = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT)
            .setAudioAttributes(attributes)
            .setOnAudioFocusChangeListener(focusListener, Handler(Looper.getMainLooper()))
            .build()
        audioFocusRequest = request
        manager.requestAudioFocus(request)
    }

    private fun registerSilencingCallback() {
        val manager = audioManager ?: return
        runCatching {
            manager.registerAudioRecordingCallback(
                silencingCallback,
                Handler(Looper.getMainLooper()),
            )
            silencingCallbackRegistered = true
        }
    }

    private fun acquireWakeLock() {
        if (wakeLock?.isHeld == true) return
        val power = getSystemService(PowerManager::class.java) ?: return
        wakeLock = power.newWakeLock(
            PowerManager.PARTIAL_WAKE_LOCK,
            "LectureCompanion:recording",
        ).apply {
            setReferenceCounted(false)
            acquire(MAX_WAKE_LOCK_MS)
        }
    }

    private fun releaseWakeLock() {
        runCatching { if (wakeLock?.isHeld == true) wakeLock?.release() }
        wakeLock = null
    }

    private fun releaseAudioResources() {
        val manager = audioManager
        if (manager != null && silencingCallbackRegistered) {
            runCatching { manager.unregisterAudioRecordingCallback(silencingCallback) }
        }
        silencingCallbackRegistered = false
        val request = audioFocusRequest
        if (manager != null && request != null) {
            runCatching { manager.abandonAudioFocusRequest(request) }
        }
        audioFocusRequest = null
        releaseWakeLock()
        recorder = null
    }

    private fun createNotificationChannel() {
        val manager = getSystemService(NotificationManager::class.java) ?: return
        val channel = NotificationChannel(
            CHANNEL_ID,
            getString(R.string.recording_channel_name),
            NotificationManager.IMPORTANCE_LOW,
        ).apply {
            description = getString(R.string.recording_channel_description)
            setShowBadge(false)
            setSound(null, null)
            enableVibration(false)
        }
        manager.createNotificationChannel(channel)
    }

    private fun buildNotification(state: CaptureState): Notification {
        val title = when (state.phase) {
            RecorderState.PREPARING -> getString(R.string.notification_preparing_title)
            RecorderState.RECORDING -> getString(R.string.notification_recording_title)
            RecorderState.PAUSED -> getString(R.string.notification_paused_title)
            RecorderState.FINALIZING -> getString(R.string.notification_finalizing_title)
            else -> getString(R.string.notification_recording_title)
        }
        val time = DurationFormat.elapsed(state.elapsedMs)
        val text = if (lectureTitle.isBlank()) time else "$lectureTitle • $time"

        val builder = NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_notification)
            .setContentTitle(title)
            .setContentText(text)
            .setContentIntent(contentIntent())
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setShowWhen(false)
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
            .setPriority(NotificationCompat.PRIORITY_LOW)

        when (state.phase) {
            RecorderState.RECORDING -> {
                builder.addAction(
                    NotificationCompat.Action.Builder(
                        0,
                        getString(R.string.action_pause),
                        serviceIntent(ACTION_PAUSE, REQUEST_PAUSE),
                    ).build(),
                )
                builder.addAction(stopAction())
            }
            RecorderState.PAUSED -> {
                builder.addAction(
                    NotificationCompat.Action.Builder(
                        0,
                        getString(R.string.action_resume),
                        serviceIntent(ACTION_RESUME, REQUEST_RESUME),
                    ).build(),
                )
                builder.addAction(stopAction())
            }
            RecorderState.PREPARING -> builder.addAction(stopAction())
            else -> Unit
        }
        return builder.build()
    }

    private fun stopAction(): NotificationCompat.Action =
        NotificationCompat.Action.Builder(
            0,
            getString(R.string.action_stop),
            serviceIntent(ACTION_STOP, REQUEST_STOP),
        ).build()

    private fun serviceIntent(action: String, requestCode: Int): PendingIntent {
        val intent = Intent(this, RecordingService::class.java).setAction(action)
        return PendingIntent.getService(
            this,
            requestCode,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
    }

    private fun contentIntent(): PendingIntent {
        val intent = Intent(this, MainActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP)
        return PendingIntent.getActivity(
            this,
            REQUEST_OPEN,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
    }

    private fun postNotification(state: CaptureState) {
        runCatching {
            getSystemService(NotificationManager::class.java)?.notify(
                NOTIFICATION_ID,
                buildNotification(state),
            )
        }
    }

    override fun onDestroy() {
        timerJob?.cancel()
        releaseAudioResources()
        scope.cancel()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    companion object {
        const val ACTION_START = "com.lecturecompanion.action.START_RECORDING"
        const val ACTION_PAUSE = "com.lecturecompanion.action.PAUSE_RECORDING"
        const val ACTION_RESUME = "com.lecturecompanion.action.RESUME_RECORDING"
        const val ACTION_STOP = "com.lecturecompanion.action.STOP_RECORDING"
        const val EXTRA_LECTURE_ID = "lecture_id"
        const val EXTRA_SEGMENT_MINUTES = "segment_minutes"

        private const val CHANNEL_ID = "recording"
        private const val NOTIFICATION_ID = 4102
        private const val REQUEST_PAUSE = 20
        private const val REQUEST_RESUME = 21
        private const val REQUEST_STOP = 22
        private const val REQUEST_OPEN = 23
        private const val MAX_WAKE_LOCK_MS = 6L * 60L * 60L * 1_000L

        fun start(context: Context, lectureId: String, segmentMinutes: Int) {
            val intent = Intent(context, RecordingService::class.java).apply {
                action = ACTION_START
                putExtra(EXTRA_LECTURE_ID, lectureId)
                putExtra(EXTRA_SEGMENT_MINUTES, segmentMinutes)
            }
            ContextCompat.startForegroundService(context, intent)
        }

        fun pause(context: Context) {
            context.startService(Intent(context, RecordingService::class.java).setAction(ACTION_PAUSE))
        }

        fun resume(context: Context) {
            context.startService(Intent(context, RecordingService::class.java).setAction(ACTION_RESUME))
        }

        fun stop(context: Context) {
            context.startService(Intent(context, RecordingService::class.java).setAction(ACTION_STOP))
        }
    }
}
