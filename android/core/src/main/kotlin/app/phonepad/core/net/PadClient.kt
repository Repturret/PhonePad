package app.phonepad.core.net

import app.phonepad.core.gesture.Action
import app.phonepad.core.protocol.*
import kotlinx.coroutines.*
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import java.io.IOException
import java.security.SecureRandom
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong
import kotlin.concurrent.thread

private const val CONNECT_MS = 1500
private const val PAIR_CONNECT_MS = 3000
private const val PING_MS = 500L

/** The phone's side of one PC connection. Safe to call from any thread. */
class PadClient(
    private val open: (address: String, port: Int, expectedFp: String?, timeoutMs: Int) -> Link = Connection::open,
) {
    private class Live(val connection: Link) {
        val queue = SendQueue()
        val sent = ConcurrentHashMap<Long, Long>()
        val trips = ArrayDeque<Long>()
    }

    /** Called, on a background thread, when a connection is lost without [close] having been asked. */
    @Volatile var onDropped: (Throwable) -> Unit = {}

    @Volatile private var live: Live? = null
    private val _connected = MutableStateFlow(false)
    private val _rttMs = MutableStateFlow<Long?>(null)
    private val _orientation = MutableStateFlow<String?>(null)
    private val pingIds = AtomicLong()

    val connected: StateFlow<Boolean> = _connected
    /** Median of the last few ping round trips. */
    val rttMs: StateFlow<Long?> = _rttMs
    /** Screen orientation chosen on the PC; null until the PC has sent it. */
    val orientation: StateFlow<String?> = _orientation

    suspend fun connect(host: Host, paired: Paired): Result<Unit> = attempt {
        close()
        withContext(Dispatchers.IO) {
            val connection = open(host.address, host.port, paired.fp, CONNECT_MS)
            try {
                connection.write(Msg.Hello(Protocol.VERSION, paired.deviceId, paired.token))
                when (val reply = connection.read()) {
                    is Msg.Welcome -> start(connection)
                    is Msg.Error -> throw Refused(reply.code)
                    else -> throw ProtocolException("unexpected reply")
                }
            } catch (e: Throwable) {
                connection.close()
                throw e
            }
        }
    }

    /**
     * [showCode] shows the six digits and returns the user's answer; it runs in the caller's context and
     * is cancelled if the PC ends first. Everything else runs on [Dispatchers.IO].
     */
    suspend fun pair(
        host: Host,
        deviceId: String,
        deviceName: String,
        showCode: suspend (String) -> Boolean,
    ): Result<Paired> = attempt {
        close()
        val caller = currentCoroutineContext().minusKey(Job)
        withContext(Dispatchers.IO) {
            val connection = open(host.address, host.port, host.fp, PAIR_CONNECT_MS)
            try {
                coroutineScope {
                    val np = ByteArray(32).also { SecureRandom().nextBytes(it) }
                    connection.write(
                        Msg.PairStart(Protocol.VERSION, deviceId, deviceName, PairingCode.commit(np).toHex()),
                    )
                    val challenge = connection.read()
                    if (challenge is Msg.Error) throw Refused(challenge.code)
                    val nc = (challenge as? Msg.PairChallenge)?.nc?.hexToBytes()
                        ?: throw ProtocolException("unexpected reply")
                    connection.write(Msg.PairReveal(np.toHex()))
                    val code = PairingCode.compute(connection.fingerprint.hexToBytes(), np, nc)

                    var declined = false
                    val answer = launch {
                        if (withContext(caller) { showCode(code) }) {
                            connection.write(Msg.PairConfirm)
                        } else {
                            declined = true
                            connection.close()
                        }
                    }
                    val pinger = launch {
                        while (isActive) {
                            delay(PING_MS)
                            try {
                                connection.write(Msg.Ping(pingIds.incrementAndGet()))
                            } catch (e: IOException) {
                                break
                            }
                        }
                    }
                    try {
                        val token = awaitToken(connection)
                        pinger.cancelAndJoin()
                        start(connection)
                        Paired(connection.fingerprint, deviceId, token, host.name, host.address)
                    } catch (e: IOException) {
                        throw if (declined) Refused("rejected") else e
                    } finally {
                        answer.cancel()
                        pinger.cancel()
                    }
                }
            } catch (e: Throwable) {
                connection.close()
                throw e
            }
        }
    }

    fun send(action: Action) {
        live?.queue?.offer(action.toMsg())
    }

    fun close() {
        live?.let { drop(it) }
    }

    private fun awaitToken(connection: Link): String {
        while (true) {
            when (val message = connection.read()) {
                is Msg.Pong -> Unit
                is Msg.Paired -> return message.token
                is Msg.Error -> throw Refused(message.code)
                else -> throw ProtocolException("unexpected reply")
            }
        }
    }

    private fun start(connection: Link) {
        val session = Live(connection)
        synchronized(this) {
            live?.let { drop(it) }
            live = session
            _connected.value = true
        }
        thread(name = "phonepad-send", isDaemon = true) {
            try {
                while (true) connection.write(session.queue.take() ?: break)
                // close() drains what was queued, button releases included, before the socket goes.
                connection.close()
            } catch (e: IOException) {
                drop(session, e)
                connection.close()
            }
        }
        thread(name = "phonepad-receive", isDaemon = true) {
            try {
                while (true) {
                    val message = connection.read()
                    when (message) {
                        is Msg.Pong -> roundTrip(session, message.id)
                        is Msg.Config -> _orientation.value = message.orientation
                        else -> Unit
                    }
                }
            } catch (e: IOException) {
                drop(session, e)
                connection.close()
            }
        }
        thread(name = "phonepad-ping", isDaemon = true) {
            while (live === session) {
                val id = pingIds.incrementAndGet()
                session.sent[id] = System.nanoTime()
                session.queue.offer(Msg.Ping(id))
                Thread.sleep(PING_MS)
            }
        }
    }

    private fun roundTrip(session: Live, id: Long) {
        val since = session.sent.remove(id) ?: return
        session.trips.addLast((System.nanoTime() - since) / 1_000_000)
        if (session.trips.size > 5) session.trips.removeFirst()
        _rttMs.value = session.trips.sorted()[session.trips.size / 2]
    }

    private fun drop(session: Live, cause: Throwable? = null) {
        synchronized(this) {
            if (live !== session) return
            live = null
            _connected.value = false
            _rttMs.value = null
        }
        session.queue.close()
        if (cause != null) onDropped(cause)
    }

    private suspend fun <T> attempt(block: suspend () -> T): Result<T> = try {
        Result.success(block())
    } catch (e: CancellationException) {
        throw e
    } catch (e: Exception) {
        Result.failure(e)
    }
}

