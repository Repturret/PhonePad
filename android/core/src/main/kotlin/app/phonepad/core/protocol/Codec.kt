package app.phonepad.core.protocol

import kotlinx.serialization.json.Json

class ProtocolException(message: String) : java.io.IOException(message)

object Codec {
    private val json = Json {
        classDiscriminator = "t"
        ignoreUnknownKeys = true
    }

    fun encode(message: Msg): String = json.encodeToString(Msg.serializer(), message)

    fun decode(line: String): Msg = try {
        json.decodeFromString(Msg.serializer(), line)
    } catch (e: IllegalArgumentException) {
        throw ProtocolException(e.message ?: "invalid message")
    }
}
