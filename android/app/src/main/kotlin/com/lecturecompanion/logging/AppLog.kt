package com.lecturecompanion.logging

import android.util.Log

/**
 * Logging policy for Phase 1:
 *  - only event names, counts and error classes are logged;
 *  - never audio, transcripts, note bodies, prompts or file contents;
 *  - never tokens, server passwords or pairing codes.
 */
object AppLog {
    private const val TAG = "LectureCompanion"

    fun event(name: String) {
        Log.i(TAG, "event=$name")
    }

    fun warning(name: String, errorClass: String) {
        Log.w(TAG, "event=$name error=$errorClass")
    }

    fun error(name: String, throwable: Throwable) {
        Log.e(TAG, "event=$name error=${throwable.javaClass.simpleName}")
    }
}
