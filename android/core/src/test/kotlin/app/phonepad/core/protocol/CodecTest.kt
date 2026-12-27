package app.phonepad.core.protocol

import app.phonepad.core.gesture.Action
import app.phonepad.core.gesture.Dir
import app.phonepad.core.gesture.MouseButton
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
        for (line in listOf("{", "null", """{"t":"nope"}""", """{"t":"move","dx":1}""")) {
            assertThrows(line, ProtocolException::class.java) { Codec.decode(line) }
        }
    }

    @Test fun actionsBecomeMessages() {
        assertEquals(Msg.Move(1.5, -2.0), Action.Move(1.5f, -2f).toMsg())
        assertEquals(Msg.Btn("right", true), Action.Button(MouseButton.RIGHT, true).toMsg())
        assertEquals(Msg.Swipe("left"), Action.Swipe(Dir.LEFT).toMsg())
        assertEquals(Msg.ZoomEnd, Action.ZoomEnd.toMsg())
    }

    @Test fun pairingMatchesSharedVector() {
        val v = Json.parseToJsonElement(protocolFile("pairing-vector.json").readText()).jsonObject
        fun get(k: String) = v.getValue(k).jsonPrimitive.content
        assertEquals(get("code"), PairingCode.compute(hex(get("fp")), hex(get("np")), hex(get("nc"))))
        assertEquals(get("commit"), PairingCode.commit(hex(get("np"))).toHex())
    }
}
