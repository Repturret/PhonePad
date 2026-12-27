package app.phonepad.core.protocol

import app.phonepad.core.protocol.Finger
import kotlinx.serialization.json.*
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.File

fun protocolFile(name: String): File =
    generateSequence(File("").absoluteFile) { it.parentFile }.map { File(it, "protocol/$name") }.first { it.exists() }

private fun hex(s: String) = s.chunked(2).map { it.toInt(16).toByte() }.toByteArray()

private fun normal(e: JsonElement): Any? = when (e) {
    is JsonObject -> e.mapValues { normal(it.value) }
    is JsonPrimitive -> if (!e.isString && e.doubleOrNull != null) e.double else e.content
    else -> e.toString()
}

class CodecTest {
    @Test fun everySampleLineRoundTrips() {
        val lines = protocolFile("messages.jsonl").readLines().filter { it.isNotBlank() }
        for (line in lines) {
            val back = Codec.encode(Codec.decode(line))
            assertEquals(normal(Json.parseToJsonElement(line)), normal(Json.parseToJsonElement(back)))
        }
    }

    @Test fun badLinesThrow() {
        for (line in listOf("{", "null", """{"t":"nope"}""", """{"t":"touch","time":1}""")) {
            assertThrows(line, ProtocolException::class.java) { Codec.decode(line) }
        }
    }

    @Test fun touchFramesCarryEveryFinger() {
        val line = Codec.encode(Msg.Touch(5, listOf(Finger(1, 2.5, 3.0)), 400.0, 800.0))
        assertEquals("""{"t":"touch","time":5,"fingers":[{"id":1,"x":2.5,"y":3.0}],"w":400.0,"h":800.0}""", line)
    }

    @Test fun pairingMatchesSharedVector() {
        val v = Json.parseToJsonElement(protocolFile("pairing-vector.json").readText()).jsonObject
        fun get(k: String) = v.getValue(k).jsonPrimitive.content
        assertEquals(get("code"), PairingCode.compute(hex(get("fp")), hex(get("np")), hex(get("nc"))))
        assertEquals(get("commit"), PairingCode.commit(hex(get("np"))).toHex())
    }
}
