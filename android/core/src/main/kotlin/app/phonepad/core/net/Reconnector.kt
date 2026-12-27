package app.phonepad.core.net

import app.phonepad.core.protocol.Protocol
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay

/** A connection that lived this long was healthy: its loss is retried without a pause. */
private const val STABLE_MS = 5000L

/** Keeps a paired PC connected, finding it again by certificate when its address changes. */
class Reconnector(
    private val discover: suspend () -> List<Host>,
    private val connect: suspend (Host, Paired) -> Result<Unit>,
    private val awaitDisconnect: suspend () -> Unit,
    private val onConnected: (Host) -> Unit = {},
    private val now: () -> Long = { System.nanoTime() / 1_000_000 },
) {
    private sealed interface Attempt {
        data class Connected(val host: Host) : Attempt
        data class GiveUp(val refused: Refused) : Attempt
        data object Failed : Attempt
    }

    /** Runs until cancelled. Returns only for a refusal that retrying cannot fix. */
    suspend fun run(paired: Paired): Refused {
        var last = Host(paired.name, paired.lastAddress, Protocol.TCP_PORT, paired.fp)
        var wait = 1000L
        while (true) {
            when (val result = attempt(paired, last)) {
                is Attempt.GiveUp -> return result.refused
                is Attempt.Connected -> {
                    last = result.host
                    wait = 1000L
                    onConnected(result.host)
                    val since = now()
                    awaitDisconnect()
                    if (now() - since >= STABLE_MS) continue
                }
                Attempt.Failed -> Unit
            }
            delay(wait)
            wait = (wait * 2).coerceAtMost(4000L)
        }
    }

    /** The last address at once, with a search running alongside in case the PC has moved. */
    private suspend fun attempt(paired: Paired, last: Host): Attempt = coroutineScope {
        val search = async { discover() }
        var outcome = tryHost(last, paired)
        if (outcome == Attempt.Failed) {
            for (host in search.await().filter { it.fp == paired.fp && it.address != last.address }) {
                outcome = tryHost(host, paired)
                if (outcome != Attempt.Failed) break
            }
        }
        search.cancel()
        outcome
    }

    private suspend fun tryHost(host: Host, paired: Paired): Attempt {
        val failure = connect(host, paired).exceptionOrNull() ?: return Attempt.Connected(host)
        return if (failure is Refused && (failure.code == "auth" || failure.code == "version")) {
            Attempt.GiveUp(failure)
        } else {
            Attempt.Failed
        }
    }
}
