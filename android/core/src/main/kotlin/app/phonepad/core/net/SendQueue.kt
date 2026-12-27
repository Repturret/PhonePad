package app.phonepad.core.net

import app.phonepad.core.protocol.Msg

/**
 * Outgoing messages in order. When a slow link lets touch frames pile up, frames in the middle of a
 * movement are dropped: positions are absolute, so the latest one carries the whole distance.
 */
class SendQueue {
    private val lock = Object()
    private val items = ArrayDeque<Msg>()
    private var closed = false

    fun offer(message: Msg) = synchronized(lock) {
        if (closed) return@synchronized
        // The first frame of a set of fingers is where their movement is measured from: keep it.
        if (message is Msg.Touch && items.size >= 2 &&
            sameFingers(items[items.lastIndex], message) && sameFingers(items[items.lastIndex - 1], message)
        ) {
            items[items.lastIndex] = message
        } else {
            items.addLast(message)
        }
        lock.notifyAll()
    }

    /** Blocks for the next message; null once closed and drained. */
    fun take(): Msg? = synchronized(lock) {
        while (items.isEmpty() && !closed) lock.wait()
        items.removeFirstOrNull()
    }

    fun close() = synchronized(lock) {
        closed = true
        lock.notifyAll()
    }

    private fun sameFingers(queued: Msg, next: Msg.Touch) =
        queued is Msg.Touch && queued.fingers.map { it.id } == next.fingers.map { it.id }
}
