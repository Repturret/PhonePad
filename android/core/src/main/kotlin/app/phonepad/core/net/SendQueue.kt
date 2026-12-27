package app.phonepad.core.net

import app.phonepad.core.protocol.Msg

/** Outgoing messages in order. Moves that pile up are merged so a slow link cannot build a backlog. */
class SendQueue {
    private val lock = Object()
    private val items = ArrayDeque<Msg>()
    private var closed = false

    fun offer(message: Msg) = synchronized(lock) {
        if (closed) return@synchronized
        val last = items.lastOrNull()
        if (message is Msg.Move && last is Msg.Move) {
            items[items.lastIndex] = Msg.Move(last.dx + message.dx, last.dy + message.dy)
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
}
