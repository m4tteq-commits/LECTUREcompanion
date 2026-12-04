package com.lecturecompanion.core.designsystem

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp

// Palette: deep ink + academic amber, readable in lecture halls.
private val Amber = Color(0xFFB4690E)
private val AmberLight = Color(0xFFFFB95C)
private val Ink = Color(0xFF14171C)
private val Paper = Color(0xFFFDFBF7)
private val Slate = Color(0xFF3D4A5C)
private val Mist = Color(0xFFE7E2D8)

private val LightColors = lightColorScheme(
    primary = Amber,
    onPrimary = Color.White,
    primaryContainer = Color(0xFFFFE0B2),
    onPrimaryContainer = Ink,
    secondary = Slate,
    onSecondary = Color.White,
    background = Paper,
    onBackground = Ink,
    surface = Paper,
    onSurface = Ink,
    surfaceVariant = Mist,
    onSurfaceVariant = Slate,
    error = Color(0xFFB3261E),
    onError = Color.White,
)

private val DarkColors = darkColorScheme(
    primary = AmberLight,
    onPrimary = Ink,
    primaryContainer = Color(0xFF5A3A00),
    onPrimaryContainer = Color(0xFFFFE0B2),
    secondary = Color(0xFFB9C6D8),
    onSecondary = Ink,
    background = Color(0xFF0F1216),
    onBackground = Color(0xFFEDE9E1),
    surface = Color(0xFF161A20),
    onSurface = Color(0xFFEDE9E1),
    surfaceVariant = Color(0xFF2A3038),
    onSurfaceVariant = Color(0xFFC4CBD6),
    error = Color(0xFFF2B8B5),
    onError = Color(0xFF601410),
)

private val AppTypography = Typography(
    headlineMedium = TextStyle(fontWeight = FontWeight.SemiBold, fontSize = 26.sp, lineHeight = 32.sp),
    titleLarge = TextStyle(fontWeight = FontWeight.SemiBold, fontSize = 20.sp, lineHeight = 26.sp),
    titleMedium = TextStyle(fontWeight = FontWeight.Medium, fontSize = 16.sp, lineHeight = 22.sp),
    bodyLarge = TextStyle(fontSize = 16.sp, lineHeight = 24.sp),
    bodyMedium = TextStyle(fontSize = 14.sp, lineHeight = 20.sp),
    labelLarge = TextStyle(fontWeight = FontWeight.Medium, fontSize = 14.sp, lineHeight = 18.sp),
)

@Composable
fun LectureCompanionTheme(
    darkTheme: Boolean = isSystemInDarkTheme(),
    content: @Composable () -> Unit,
) {
    MaterialTheme(
        colorScheme = if (darkTheme) DarkColors else LightColors,
        typography = AppTypography,
        content = content,
    )
}

/** Spacing scale used across both native apps (concept only on Windows). */
object Spacing {
    val xs = 4
    val sm = 8
    val md = 16
    val lg = 24
    val xl = 32
}
