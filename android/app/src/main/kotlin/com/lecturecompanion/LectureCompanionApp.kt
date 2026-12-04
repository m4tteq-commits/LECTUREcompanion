package com.lecturecompanion

import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.List
import androidx.compose.material.icons.filled.Home
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Settings
import androidx.compose.ui.platform.LocalContext
import androidx.compose.material3.Icon
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.lifecycle.viewmodel.compose.viewModel
import androidx.navigation.NavGraph.Companion.findStartDestination
import androidx.navigation.NavHostController
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.currentBackStackEntryAsState
import androidx.navigation.compose.rememberNavController
import androidx.navigation.navArgument
import androidx.navigation.NavType
import com.lecturecompanion.core.data.AppContainer
import com.lecturecompanion.screens.CoursesScreen
import com.lecturecompanion.screens.HomeScreen
import com.lecturecompanion.screens.HyperOsScreen
import com.lecturecompanion.screens.LectureDetailScreen
import com.lecturecompanion.screens.LibraryScreen
import com.lecturecompanion.screens.RecordingScreen
import com.lecturecompanion.screens.SettingsScreen
import com.lecturecompanion.screens.SyncScreen
import com.lecturecompanion.screens.TrashScreen
import com.lecturecompanion.sync.SyncScheduler
import com.lecturecompanion.viewmodel.CoursesViewModel
import com.lecturecompanion.viewmodel.HomeViewModel
import com.lecturecompanion.viewmodel.LectureDetailViewModel
import com.lecturecompanion.viewmodel.LibraryViewModel
import com.lecturecompanion.viewmodel.RecordingViewModel
import com.lecturecompanion.viewmodel.SyncViewModel
import com.lecturecompanion.viewmodel.TrashViewModel

private enum class Destination(
    val route: String,
    val labelRes: Int,
    val icon: ImageVector,
) {
    Home("home", R.string.nav_home, Icons.Filled.Home),
    Library("library", R.string.nav_library, Icons.AutoMirrored.Filled.List),
    Sync("sync", R.string.nav_sync, Icons.Filled.Refresh),
    Settings("settings", R.string.nav_settings, Icons.Filled.Settings),
}

private const val RECORDING_ROUTE = "recording/{lectureId}"
private const val LECTURE_ROUTE = "lecture/{lectureId}"
private const val COURSES_ROUTE = "courses"
private const val HYPEROS_ROUTE = "hyperos"
private const val TRASH_ROUTE = "trash"

@Composable
fun LectureCompanionApp(container: AppContainer) {
    val appViewModel: AppViewModel = viewModel(factory = AppViewModel.factory(container.settings))
    val context = LocalContext.current
    val navController = rememberNavController()
    val backStackEntry by navController.currentBackStackEntryAsState()
    val currentRoute = backStackEntry?.destination?.route
    val showBottomBar = Destination.entries.any { it.route == currentRoute }

    fun openLectureFromRecording(lectureId: String) {
        navController.navigate("lecture/$lectureId") {
            popUpTo(RECORDING_ROUTE) { inclusive = true }
        }
    }

    Scaffold(
        bottomBar = {
            if (showBottomBar) {
                NavigationBar {
                    Destination.entries.forEach { destination ->
                        NavigationBarItem(
                            selected = currentRoute == destination.route,
                            onClick = {
                                navController.navigate(destination.route) {
                                    popUpTo(navController.graph.findStartDestination().id) { saveState = true }
                                    launchSingleTop = true
                                    restoreState = true
                                }
                            },
                            icon = {
                                Icon(
                                    destination.icon,
                                    contentDescription = stringResource(destination.labelRes),
                                )
                            },
                            label = { Text(stringResource(destination.labelRes)) },
                        )
                    }
                }
            }
        },
    ) { innerPadding ->
        NavHost(
            navController = navController,
            startDestination = Destination.Home.route,
            modifier = Modifier.padding(innerPadding),
        ) {
            composable(Destination.Home.route) {
                val viewModel: HomeViewModel = viewModel(factory = HomeViewModel.factory(container))
                HomeScreen(
                    viewModel = viewModel,
                    settings = appViewModel.settings,
                    onOpenRecording = { id -> navController.navigate("recording/$id") },
                    onOpenLecture = { id -> navController.navigate("lecture/$id") },
                    onOpenLibrary = { navController.navigate(Destination.Library.route) },
                    onOpenCourses = { navController.navigate(COURSES_ROUTE) },
                    onOpenHyperOs = { navController.navigate(HYPEROS_ROUTE) },
                )
            }

            composable(Destination.Library.route) {
                val viewModel: LibraryViewModel = viewModel(factory = LibraryViewModel.factory(container))
                LibraryScreen(
                    viewModel = viewModel,
                    onOpenLecture = { id -> navController.navigate("lecture/$id") },
                    onRecord = {
                        navController.navigate(Destination.Home.route) {
                            popUpTo(navController.graph.findStartDestination().id) { inclusive = false }
                            launchSingleTop = true
                        }
                    },
                    onOpenTrash = { navController.navigate(TRASH_ROUTE) },
                )
            }

            composable(Destination.Sync.route) {
                val syncViewModel: SyncViewModel = viewModel(
                    factory = SyncViewModel.factory(container),
                )
                SyncScreen(
                    appViewModel = appViewModel,
                    syncViewModel = syncViewModel,
                    onSaveServer = {
                        SyncScheduler.reschedule(context, appViewModel.settings)
                    },
                )
            }

            composable(Destination.Settings.route) {
                SettingsScreen(
                    viewModel = appViewModel,
                    onSave = {
                        appViewModel.save()
                        SyncScheduler.reschedule(context, appViewModel.settings)
                    },
                    onOpenHyperOs = { navController.navigate(HYPEROS_ROUTE) },
                )
            }

            composable(COURSES_ROUTE) {
                val viewModel: CoursesViewModel = viewModel(factory = CoursesViewModel.factory(container))
                CoursesScreen(viewModel = viewModel, onBack = { navController.popBackStack() })
            }

            composable(HYPEROS_ROUTE) {
                HyperOsScreen(onBack = { navController.popBackStack() })
            }

            composable(TRASH_ROUTE) {
                val viewModel: TrashViewModel = viewModel(
                    factory = TrashViewModel.factory(container),
                )
                TrashScreen(viewModel = viewModel, onBack = { navController.popBackStack() })
            }

            composable(
                route = RECORDING_ROUTE,
                arguments = listOf(navArgument("lectureId") { type = NavType.StringType }),
            ) { entry ->
                val lectureId = entry.arguments?.getString("lectureId").orEmpty()
                val viewModel: RecordingViewModel = viewModel(
                    key = "recording-$lectureId",
                    factory = RecordingViewModel.factory(container, lectureId),
                )
                RecordingScreen(
                    viewModel = viewModel,
                    onOpenLecture = { id -> openLectureFromRecording(id) },
                    onBack = { navController.popBackStack() },
                )
            }

            composable(
                route = LECTURE_ROUTE,
                arguments = listOf(navArgument("lectureId") { type = NavType.StringType }),
            ) { entry ->
                val lectureId = entry.arguments?.getString("lectureId").orEmpty()
                val viewModel: LectureDetailViewModel = viewModel(
                    key = "lecture-$lectureId",
                    factory = LectureDetailViewModel.factory(container, lectureId),
                )
                LectureDetailScreen(
                    viewModel = viewModel,
                    onBack = { navController.popBackStack() },
                    onOpenRecording = { id -> navController.navigate("recording/$id") },
                )
            }
        }
    }
}
