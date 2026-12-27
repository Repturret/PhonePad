package app.phonepad.core.net

import app.phonepad.core.protocol.Msg
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.IOException
import java.net.SocketTimeoutException
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.LinkedBlockingQueue

class DropReportTest {
    private class FakeLink : Link {
        val incoming = LinkedBlockingQueue<Any>().apply {
            add(Msg.PairChallenge("11".repeat(32)))
            add(Msg.Paired("token"))
        }
        override val fingerprint = "00".repeat(32)
        override fun read(): Msg = when (val next = incoming.take()) {
            is Msg -> next
            else -> throw next as IOException
        }
        override fun write(message: Msg) {}
        override fun close() { incoming.add(IOException("closed")) }
    }

    private fun connected(block: suspend (PadClient, FakeLink, List<Throwable>) -> Unit) = runBlocking {
        val link = FakeLink()
        val drops = CopyOnWriteArrayList<Throwable>()
        val client = PadClient { _, _, _, _ -> link }
        client.onDropped = { drops += it }
        client.pair(Host("PC", "x", 1, ""), "d", "D") { true }.getOrThrow()
        block(client, link, drops)
    }

    @Test fun aLostConnectionIsReportedOnceWithItsCause() = connected { client, link, drops ->
        link.incoming.add(SocketTimeoutException("silent"))
        withTimeout(2000) { client.connected.first { !it } }
        Thread.sleep(100)
        assertEquals(1, drops.size)
        assertTrue(drops[0] is SocketTimeoutException)
    }

    @Test fun closingOnPurposeIsNotReported() = connected { client, _, drops ->
        client.close()
        Thread.sleep(200)
        assertEquals(emptyList<Throwable>(), drops.toList())
    }
}
