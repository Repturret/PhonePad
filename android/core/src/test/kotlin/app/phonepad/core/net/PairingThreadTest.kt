package app.phonepad.core.net

import app.phonepad.core.protocol.Msg
import kotlinx.coroutines.asCoroutineDispatcher
import kotlinx.coroutines.withContext
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.IOException
import java.util.concurrent.Executors
import java.util.concurrent.LinkedBlockingQueue

/** Android refuses socket work, closing included, on the thread that draws the UI. */
class PairingThreadTest {
    private class FakeLink(vararg replies: Msg) : Link {
        private val incoming = LinkedBlockingQueue<Any>().apply { addAll(replies) }
        val threads = mutableSetOf<String>()
        private fun note() = synchronized(threads) { threads += Thread.currentThread().name.substringBefore(' ') }
        override val fingerprint = "00".repeat(32)
        override fun read(): Msg { note(); return incoming.take() as? Msg ?: throw IOException("closed") }
        override fun write(message: Msg) { note() }
        override fun close() { note(); incoming.add("closed") }
    }

    private fun pairOn(link: FakeLink, accept: Boolean): Pair<Throwable?, String> {
        val ui = Executors.newSingleThreadExecutor { Thread(it, "fake-ui") }
        try {
            var shownOn = ""
            val error = runBlocking {
                withContext(ui.asCoroutineDispatcher()) {
                    PadClient { _, _, _, _ -> link }.pair(Host("PC", "x", 1, ""), "d", "D") {
                        shownOn = Thread.currentThread().name.substringBefore(' ')
                        accept
                    }.exceptionOrNull()
                }
            }
            return error to shownOn
        } finally {
            ui.shutdown()
        }
    }

    @Test fun refusalIsReportedWithoutSocketWorkOnTheUiThread() {
        val link = FakeLink(Msg.Error("notPairing"))
        val (error, _) = pairOn(link, true)
        assertEquals("notPairing", (error as Refused).code)
        assertEquals(false, "fake-ui" in link.threads)
    }

    @Test fun decliningClosesOffTheUiThreadButAsksOnIt() {
        val link = FakeLink(Msg.PairChallenge("11".repeat(32)))
        val (error, shownOn) = pairOn(link, false)
        assertEquals("rejected", (error as Refused).code)
        assertEquals("fake-ui", shownOn)
        assertEquals(false, "fake-ui" in link.threads)
    }
}
