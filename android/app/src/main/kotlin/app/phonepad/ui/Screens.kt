package app.phonepad.ui

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.provider.Settings
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import app.phonepad.PadModel

/** A black pad with nothing on it but a faint note that the app is running. Back opens the settings. */
@Composable
fun TrackpadScreen(model: PadModel) {
    val connected by model.connected.collectAsState()
    var pad by remember { mutableStateOf<TouchPadView?>(null) }
    LaunchedEffect(connected) { if (!connected) pad?.cancel() }
    Immersive()

    Box(Modifier.fillMaxSize()) {
        AndroidView(
            factory = { context -> TouchPadView(context).also { pad = it } },
            modifier = Modifier.fillMaxSize(),
            update = { view ->
                view.onMessage = model::send
                view.keepScreenOn = connected
            },
        )
        // Plain text takes no touches, so the whole screen stays usable.
        Text(
            if (connected) "PhonePad" else "${model.message ?: "PC를 찾는 중…"}\n뒤로 가기를 누르면 설정",
            Modifier.align(Alignment.Center).padding(24.dp),
            color = Color.DarkGray,
            textAlign = TextAlign.Center,
        )
    }
}

@Composable
fun ConnectScreen(model: PadModel) {
    val context = LocalContext.current
    var address by rememberSaveable { mutableStateOf("") }

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(20.dp)) {
        Text("PC 연결", style = MaterialTheme.typography.headlineSmall)
        Text("PC에서 PhonePad를 실행하고 트레이 메뉴의 '새 기기 페어링'을 누르세요.")
        model.message?.let { Text(it, Modifier.padding(vertical = 8.dp), color = MaterialTheme.colorScheme.error) }

        for (host in model.hosts) {
            ListItem(
                headlineContent = { Text(host.name) },
                supportingContent = { Text(host.address) },
                modifier = Modifier.clickable { model.pair(host) },
            )
        }
        Button(onClick = model::search, enabled = !model.searching) {
            Text(if (model.searching) "찾는 중…" else "PC 다시 찾기")
        }

        Spacer(Modifier.height(24.dp))
        OutlinedTextField(address, { address = it }, label = { Text("PC의 IP 주소 직접 입력") }, singleLine = true)
        TextButton(onClick = { model.pairByAddress(address) }) { Text("이 주소로 연결") }

        Spacer(Modifier.height(24.dp))
        Text("USB로 연결하려면 케이블을 꽂고 'USB 테더링'을 켠 뒤 PC를 다시 찾으세요. 이때 PC가 폰의 모바일 데이터를 사용할 수 있습니다.")
        TextButton(onClick = { openTethering(context) }) { Text("USB 테더링 설정 열기") }
    }

    model.code?.let { code ->
        AlertDialog(
            onDismissRequest = { model.answerCode(false) },
            title = { Text("숫자 확인") },
            text = {
                Column {
                    Text(code, fontSize = 40.sp)
                    Text("PC에 같은 숫자가 보이면 양쪽에서 허용하세요.")
                }
            },
            confirmButton = { TextButton(onClick = { model.answerCode(true) }) { Text("허용") } },
            dismissButton = { TextButton(onClick = { model.answerCode(false) }) { Text("취소") } },
        )
    }
}

@Composable
fun SettingsScreen(model: PadModel, close: () -> Unit) {
    val rtt by model.rttMs.collectAsState()

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(20.dp)) {
        Text("설정", style = MaterialTheme.typography.headlineSmall)
        Text("조작 방식, 감도, 화면 방향은 PC의 PhonePad 설정 창에서 바꿉니다.", Modifier.padding(vertical = 16.dp))
        Text("왕복 시간: ${rtt?.let { "$it ms" } ?: "-"}", Modifier.padding(vertical = 16.dp))
        model.paired?.let {
            Text("등록된 PC: ${it.name}")
            TextButton(onClick = { model.forget(); close() }) { Text("이 PC 삭제") }
        }
        Button(onClick = close) { Text("닫기") }

        Text("연결 기록", Modifier.padding(top = 24.dp, bottom = 8.dp), style = MaterialTheme.typography.titleMedium)
        if (model.history.isEmpty()) Text("아직 없습니다.")
        for (line in model.history) Text(line, style = MaterialTheme.typography.bodySmall)
    }
}

private fun openTethering(context: Context) {
    val direct = Intent().setClassName("com.android.settings", "com.android.settings.TetherSettings")
    for (intent in listOf(direct, Intent(Settings.ACTION_WIRELESS_SETTINGS))) {
        try {
            context.startActivity(intent)
            return
        } catch (_: Exception) {
            // Not every maker ships the direct screen.
        }
    }
}

/**
 * Hides the system bars while the pad is shown. Without this, Android turns swipes near the edges into
 * Back and Home; a swipe from an edge still brings the bars up for a moment.
 */
@Composable
private fun Immersive() {
    val window = (LocalContext.current as Activity).window
    val view = LocalView.current
    DisposableEffect(window, view) {
        val bars = WindowCompat.getInsetsController(window, view)
        bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        bars.hide(WindowInsetsCompat.Type.systemBars())
        onDispose { bars.show(WindowInsetsCompat.Type.systemBars()) }
    }
}
