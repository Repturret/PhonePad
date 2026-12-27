package app.phonepad.core.net

import app.phonepad.core.protocol.Msg
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class SendQueueTest {
    @Test fun queuedMovesAreMerged_buttonOrderKept() {
        val queue = SendQueue()
        listOf(Msg.Move(1.0, 1.0), Msg.Move(2.0, 0.0), Msg.Btn("left", true), Msg.Move(3.0, 0.0), Msg.Move(1.0, 2.0))
            .forEach(queue::offer)
        assertEquals(Msg.Move(3.0, 1.0), queue.take())
        assertEquals(Msg.Btn("left", true), queue.take())
        assertEquals(Msg.Move(4.0, 2.0), queue.take())
        queue.close()
        assertNull(queue.take())
    }
}
