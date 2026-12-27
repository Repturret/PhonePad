package app.phonepad.core.net

import app.phonepad.core.protocol.Finger
import app.phonepad.core.protocol.Msg
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class SendQueueTest {
    private fun touch(time: Long, vararg ids: Int) =
        Msg.Touch(time, ids.map { Finger(it, time.toDouble(), 0.0) }, 400.0, 800.0)

    private fun drain(queue: SendQueue): List<Msg> {
        queue.close()
        return generateSequence(queue::take).toList()
    }

    @Test fun backloggedMovesKeepTheFirstAndLatestPositionOfEachSetOfFingers() {
        val queue = SendQueue()
        listOf(
            touch(1, 0), touch(2, 0), touch(3, 0), touch(4, 0),
            touch(5, 0, 1), touch(6, 0, 1), touch(7, 0, 1),
            touch(8), touch(9, 0),
        ).forEach(queue::offer)
        assertEquals(listOf(1L, 4L, 5L, 7L, 8L, 9L), drain(queue).map { (it as Msg.Touch).time })
    }

    @Test fun otherMessagesBreakTheRun() {
        val queue = SendQueue()
        listOf(touch(1, 0), touch(2, 0), Msg.TouchCancel, touch(3, 0), touch(4, 0)).forEach(queue::offer)
        assertEquals(5, drain(queue).size)
    }

    @Test fun nothingAfterClose() {
        val queue = SendQueue()
        queue.close()
        queue.offer(Msg.TouchCancel)
        assertNull(queue.take())
    }
}
