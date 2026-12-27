package app.phonepad.core.net

import app.phonepad.core.protocol.Finger
import app.phonepad.core.protocol.Msg
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.Assert.*
import org.junit.Assume.assumeNotNull
import org.junit.Test
import java.io.File

/** Against `windows/TestHost`: -Dphonepad.host=127.0.0.1:PORT -Dphonepad.log=<its output file>. */
class LiveServerTest {
    @Test fun pairsReconnectsAndRejectsOtherCertificate() = runBlocking {
        val address = System.getProperty("phonepad.host")
        assumeNotNull(address)
        val (ip, port) = address.split(":")
        val host = Host("TestHost", ip, port.toInt(), "")
        val log = File(System.getProperty("phonepad.log"))

        val client = PadClient()
        var shown = ""
        val paired = client.pair(host, "live-test", "Live") { code ->
            shown = code
            delay(1500) // the user comparing numbers; pings must keep the connection alive
            true
        }.getOrThrow()
        assertEquals(log.readLines().last { it.startsWith("CODE=") }.removePrefix("CODE="), shown)
        assertTrue(client.connected.value)

        fun frame(time: Long, vararg fingers: Finger) = client.send(Msg.Touch(time, fingers.toList(), 400.0, 800.0))
        frame(0, Finger(0, 200.0, 100.0))
        frame(16, Finger(0, 230.0, 100.0))
        frame(32, Finger(0, 230.0, 100.0), Finger(1, 100.0, 100.0))
        frame(48, Finger(0, 237.0, 100.0), Finger(1, 100.0, 100.0))
        delay(4000) // longer than the idle limit: heartbeats must hold the connection
        assertTrue(client.connected.value)
        assertNotNull(client.rttMs.value)
        assertEquals("landscape", client.orientation.value)
        assertTrue(log.readText().contains("move 7 0"))
        client.close()
        withTimeout(2000) { client.connected.first { !it } }
        delay(500)
        assertTrue(log.readText().contains("button Left up"))

        client.connect(host, paired).getOrThrow()
        client.close()

        assertTrue(client.connect(host, paired.copy(fp = "00".repeat(32))).isFailure)
        val refused = client.connect(host, paired.copy(token = "00".repeat(32))).exceptionOrNull()
        assertEquals("auth", (refused as Refused).code)
    }
}
