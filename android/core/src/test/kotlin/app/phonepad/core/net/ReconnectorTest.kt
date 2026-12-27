package app.phonepad.core.net

import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.currentTime
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.IOException

@OptIn(ExperimentalCoroutinesApi::class)
class ReconnectorTest {
    private val paired = Paired("aa", "d-1", "token", "PC", "10.0.0.1")
    private fun host(address: String, fp: String) = Host("PC", address, 47801, fp)

    private fun run(found: List<Host>, result: (Host) -> Result<Unit>, check: suspend (MutableList<Pair<Long, String>>) -> Unit = {}) {
        runTest {
            val tried = mutableListOf<Pair<Long, String>>()
            val job = launch {
                Reconnector(
                    discover = { found },
                    connect = { h, _ -> tried += currentTime to h.address; result(h) },
                    awaitDisconnect = { awaitCancellation() },
                ).run(paired)
            }
            advanceTimeBy(12_000)
            check(tried)
            job.cancel()
        }
    }

    @Test fun picksHostByFingerprint_notByAddress() =
        run(listOf(host("10.0.0.1", "bb"), host("192.168.42.7", "aa")), { Result.success(Unit) }) { tried ->
            assertEquals(listOf("192.168.42.7"), tried.map { it.second })
        }

    @Test fun fallsBackToLastAddress_whenDiscoveryEmpty() =
        run(emptyList(), { Result.success(Unit) }) { assertEquals(listOf("10.0.0.1"), it.map { t -> t.second }) }

    @Test fun retriesAfter1_2_4_thenEvery4Seconds() =
        run(emptyList(), { Result.failure(IOException()) }) {
            assertEquals(listOf(0L, 1000L, 3000L, 7000L, 11000L), it.map { t -> t.first })
        }

    @Test fun stopsWhenThePcNoLongerKnowsThisPhone() = runTest {
        val error = Reconnector({ emptyList() }, { _, _ -> Result.failure(Refused("auth")) }, {}).run(paired)
        assertEquals("auth", error.code)
    }
}
