package app.phonepad.core.net

import app.phonepad.core.protocol.Protocol
import kotlinx.coroutines.delay

/** Keeps a paired PC connected, finding it again by certificate when its address changes. */
class Reconnector(
    private val discover: suspend () -> List<Host>,
    private val connect: suspend (Host, Paired) -> Result<Unit>,
    private val awaitDisconnect: suspend () -> Unit,
    private val onConnected: (Host) -> Unit = {},
) {
    /** Runs until cancelled. Returns only for a refusal that retrying cannot fix. */
    suspend fun run(paired: Paired): Refused {
        var wait = 1000L
        while (true) {
            val candidates = discover().filter { it.fp == paired.fp }
                .ifEmpty { listOf(Host(paired.name, paired.lastAddress, Protocol.TCP_PORT, paired.fp)) }
            var connected = false
            for (host in candidates) {
                val failure = connect(host, paired).exceptionOrNull()
                if (failure == null) {
                    connected = true
                    onConnected(host)
                    break
                }
                if (failure is Refused && (failure.code == "auth" || failure.code == "version")) return failure
            }
            if (connected) {
                wait = 1000L
                awaitDisconnect()
            }
            delay(wait)
            wait = (wait * 2).coerceAtMost(4000L)
        }
    }
}
