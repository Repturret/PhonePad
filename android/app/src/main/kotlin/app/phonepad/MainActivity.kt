package app.phonepad

import android.content.pm.ActivityInfo
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.darkColorScheme
import androidx.compose.foundation.layout.Box
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Modifier
import app.phonepad.ui.ConnectScreen
import app.phonepad.ui.SettingsScreen
import app.phonepad.ui.TrackpadScreen

class MainActivity : ComponentActivity() {
    private val model: PadModel by viewModels()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            LaunchedEffect(model.orientation) { requestedOrientation = screenOrientation(model.orientation) }
            MaterialTheme(colorScheme = darkColorScheme()) {
                Surface {
                    Box(Modifier.safeDrawingPadding()) {
                        var settings by rememberSaveable { mutableStateOf(false) }
                        BackHandler(settings) { settings = false }
                        when {
                            settings -> SettingsScreen(model) { settings = false }
                            model.paired != null -> TrackpadScreen(model) { settings = true }
                            else -> ConnectScreen(model)
                        }
                    }
                }
            }
        }
    }

    override fun onStart() {
        super.onStart()
        model.start()
    }

    override fun onStop() {
        // Leaving the trackpad detaches nothing, so release held buttons by closing: the PC lifts them.
        model.stop()
        super.onStop()
    }
}

private fun screenOrientation(choice: String) = when (choice) {
    "portrait" -> ActivityInfo.SCREEN_ORIENTATION_PORTRAIT
    "landscape" -> ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
    "portraitReverse" -> ActivityInfo.SCREEN_ORIENTATION_REVERSE_PORTRAIT
    "landscapeReverse" -> ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE
    else -> ActivityInfo.SCREEN_ORIENTATION_FULL_SENSOR
}
