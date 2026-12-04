package com.lecturecompanion

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.core.designsystem.LectureCompanionTheme

class MainActivity : ComponentActivity() {

    private val container: AppContainer
        get() = (application as LectureCompanionApplication).container

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            LectureCompanionTheme {
                LectureCompanionApp(container = container)
            }
        }
    }
}
