package app.phonepad

import android.app.Application
import android.content.Context
import android.net.wifi.WifiManager
import android.os.Build
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import app.phonepad.core.gesture.Action
import app.phonepad.core.gesture.GestureConfig
import app.phonepad.core.net.Host
import app.phonepad.core.net.PadClient
import app.phonepad.core.net.Reconnector
import app.phonepad.core.net.Refused
import app.phonepad.core.net.discover
import app.phonepad.core.protocol.Protocol
import app.phonepad.data.Prefs
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import java.net.SocketTimeoutException
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class PadModel(application: Application) : AndroidViewModel(application) {
    private val prefs = Prefs(application)
    private val client = PadClient()
    private var reconnecting: Job? = null
    private var pairing: Job? = null
    // Wi-Fi power saving delays packets by tens of milliseconds or more; hold it off while on screen.
    private val wifiLock = (application.getSystemService(Context.WIFI_SERVICE) as WifiManager)
        .createWifiLock(
            if (Build.VERSION.SDK_INT >= 29) WifiManager.WIFI_MODE_FULL_LOW_LATENCY
            else @Suppress("DEPRECATION") WifiManager.WIFI_MODE_FULL_HIGH_PERF,
            "phonepad",
        ).apply { setReferenceCounted(false) }

    val connected = client.connected
    val rttMs = client.rttMs

    var paired by mutableStateOf(prefs.paired)
        private set
    var history by mutableStateOf(prefs.history)
        private set
    var orientation by mutableStateOf(prefs.orientation)
        private set
    var gestures by mutableStateOf(prefs.gestures)
        private set
    var hosts by mutableStateOf(emptyList<Host>())
        private set
    var searching by mutableStateOf(false)
        private set
    var message by mutableStateOf<String?>(null)
        private set
    /** Set while the user has to compare the six digits. */
    var code by mutableStateOf<String?>(null)
        private set
    private var answer: CompletableDeferred<Boolean>? = null

    init {
        client.onDropped = { cause ->
            viewModelScope.launch {
                record(
                    if (cause is SocketTimeoutException) "끊김: 8초 동안 응답 없음"
                    else "끊김: 네트워크 오류 (${cause.message ?: cause.javaClass.simpleName})",
                )
            }
        }
        viewModelScope.launch {
            client.orientation.filterNotNull().collect {
                prefs.orientation = it
                orientation = it
            }
        }
    }

    fun start() {
        wifiLock.acquire()
        val target = paired ?: return search()
        reconnecting?.cancel()
        reconnecting = viewModelScope.launch {
            // Right after pairing the connection is already up.
            connected.first { !it }
            var current = target
            val refused = Reconnector(
                discover = { discover() },
                connect = { host, _ -> client.connect(host, current) },
                awaitDisconnect = { connected.first { !it } },
                onConnected = { host ->
                    current = current.copy(lastAddress = host.address)
                    prefs.paired = current
                    record("연결됨: ${host.address}")
                    message = null
                },
            ).run(target)
            message = describe(refused)
            if (refused.code == "auth") forget()
        }
    }

    fun stop() {
        reconnecting?.cancel()
        pairing?.cancel()
        client.close()
        if (wifiLock.isHeld) wifiLock.release()
    }

    fun send(actions: List<Action>) = actions.forEach(client::send)

    private fun record(event: String) {
        val time = SimpleDateFormat("MM-dd HH:mm:ss", Locale.getDefault()).format(Date())
        history = (listOf("$time  $event") + history).take(20)
        prefs.history = history
    }

    fun search() {
        if (searching) return
        searching = true
        viewModelScope.launch {
            try {
                hosts = discover()
            } finally {
                searching = false
            }
        }
    }

    fun pairByAddress(address: String) {
        val trimmed = address.trim()
        if (trimmed.isNotEmpty()) pair(Host(trimmed, trimmed, Protocol.TCP_PORT, ""))
    }

    fun pair(host: Host) {
        if (pairing?.isActive == true) return
        message = "연결하는 중…"
        pairing = viewModelScope.launch {
            val result = client.pair(host, prefs.deviceId, Build.MODEL) { digits ->
                val choice = CompletableDeferred<Boolean>()
                answer = choice
                code = digits
                message = null
                try {
                    choice.await()
                } finally {
                    code = null
                }
            }
            result.onSuccess {
                prefs.paired = it
                paired = it
                message = null
                start()
            }.onFailure { message = describe(it) }
        }
    }

    fun answerCode(accept: Boolean) {
        answer?.complete(accept)
    }

    fun update(config: GestureConfig) {
        gestures = config
        prefs.gestures = config
    }

    fun forget() {
        reconnecting?.cancel()
        client.close()
        prefs.paired = null
        paired = null
        search()
    }

    private fun describe(error: Throwable) = when ((error as? Refused)?.code) {
        "version" -> "앱과 PC 프로그램을 업데이트하세요."
        "auth" -> "PC에서 이 폰이 삭제되었습니다. 다시 페어링하세요."
        "notPairing" -> "PC 트레이에서 '새 기기 페어링'을 누른 뒤 다시 시도하세요."
        "rejected" -> "연결이 취소되었습니다."
        else -> "연결하지 못했습니다. PC 프로그램과 네트워크를 확인하세요."
    }
}
