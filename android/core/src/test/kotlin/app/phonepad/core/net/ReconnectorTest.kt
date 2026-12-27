package app.phonepad.core.net

import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.currentTime
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.IOException

@OptIn(ExperimentalCoroutinesApi::class)
class ReconnectorTest {
    private val paired = Paired("aa", "d-1", "token", "PC", "10.0.0.1")
    private fun host(address: String, fp: String) = Host("PC", address, 47801, fp)
    private val tried = mutableListOf<Pair<Long, String>>()
    private val addresses get() = tried.map { it.second }
    private val times get() = tried.map { it.first }

    private fun TestScope.start(
        found: List<Host> = emptyList(),
        searchMs: Long = 1000,
        connectedFor: Long? = null,
        result: (Host) -> Result<Unit> = { Result.success(Unit) },
    ) = launch {
        Reconnector(
            discover = { delay(searchMs); found },
            connect = { h, _ -> tried += currentTime to h.address; result(h) },
            awaitDisconnect = { if (connectedFor == null) awaitCancellation() else delay(connectedFor) },
            now = { currentTime },
        ).run(paired)
    }

    @Test fun triesTheLastAddressWithoutWaitingForDiscovery() = runTest {
        val job = start()
        runCurrent()
        assertEquals(listOf(0L to "10.0.0.1"), tried)
        job.cancel()
    }

    @Test fun findsTheNewAddressByFingerprintWhenTheLastOneFails() = runTest {
        val job = start(
            found = listOf(host("10.0.0.9", "bb"), host("192.168.42.7", "aa")),
            result = { if (it.address == "10.0.0.1") Result.failure(IOException()) else Result.success(Unit) },
        )
        advanceTimeBy(5000)
        assertEquals(listOf("10.0.0.1", "192.168.42.7"), addresses)
        assertEquals(listOf(0L, 1000L), times) // discovery ran alongside the first attempt
        job.cancel()
    }

    @Test fun reconnectsAtOnceAfterALongConnectionDrops() = runTest {
        val job = start(connectedFor = 10_000)
        advanceTimeBy(20_001)
        assertEquals(listOf(0L, 10_000L, 20_000L), times)
        job.cancel()
    }

    @Test fun pausesAfterAConnectionThatDidNotLast() = runTest {
        // Two phones taking the PC from each other must not spin.
        val job = start(connectedFor = 100)
        advanceTimeBy(2300)
        assertEquals(listOf(0L, 1100L, 2200L), times)
        job.cancel()
    }

    @Test fun retriesAfter1_2_4_thenEvery4Seconds() = runTest {
        val job = start(searchMs = 0, result = { Result.failure(IOException()) })
        advanceTimeBy(12_000)
        assertEquals(listOf(0L, 1000L, 3000L, 7000L, 11000L), times)
        job.cancel()
    }

    @Test fun stopsWhenThePcNoLongerKnowsThisPhone() = runTest {
        val error = Reconnector({ emptyList() }, { _, _ -> Result.failure(Refused("auth")) }, {}).run(paired)
        assertEquals("auth", error.code)
    }
}
