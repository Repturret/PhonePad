package app.phonepad

import android.app.Application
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

class PadModel(application: Application) : AndroidViewModel(application) {
    private val prefs = Prefs(application)
    private val client = PadClient()
    private var reconnecting: Job? = null
    private var pairing: Job? = null

    val connected = client.connected
    val rttMs = client.rttMs

    var paired by mutableStateOf(prefs.paired)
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
        viewModelScope.launch {
            client.orientation.filterNotNull().collect {
                prefs.orientation = it
                orientation = it
            }
        }
    }

    fun start() {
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
    }

    fun send(actions: List<Action>) = actions.forEach(client::send)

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
