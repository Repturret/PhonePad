package app.phonepad.core.protocol

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

/** A finger on the pad, in dp. */
@Serializable
data class Finger(val id: Int, val x: Double, val y: Double)

object Protocol {
    const val VERSION = 2
    const val TCP_PORT = 47801
    const val UDP_PORT = 47800
    const val MAX_LINE_BYTES = 4096
}

@Serializable
sealed interface Msg {
    @Serializable @SerialName("discover") data class Discover(val v: Int) : Msg
    @Serializable @SerialName("here") data class Here(val v: Int, val name: String, val port: Int, val fp: String) : Msg
    @Serializable @SerialName("hello") data class Hello(val v: Int, val deviceId: String, val token: String) : Msg
    @Serializable @SerialName("pairStart")
    data class PairStart(val v: Int, val deviceId: String, val deviceName: String, val commit: String) : Msg
    @Serializable @SerialName("welcome") data class Welcome(val name: String) : Msg
    @Serializable @SerialName("pairChallenge") data class PairChallenge(val nc: String) : Msg
    @Serializable @SerialName("pairReveal") data class PairReveal(val np: String) : Msg
    @Serializable @SerialName("pairConfirm") data object PairConfirm : Msg
    @Serializable @SerialName("paired") data class Paired(val token: String) : Msg
    @Serializable @SerialName("error") data class Error(val code: String) : Msg
    /** Every finger down at [time] (the phone clock in ms); [w] and [h] are the pad size in dp. */
    @Serializable @SerialName("touch")
    data class Touch(val time: Long, val fingers: List<Finger>, val w: Double, val h: Double) : Msg
    @Serializable @SerialName("touchCancel") data object TouchCancel : Msg
    @Serializable @SerialName("ping") data class Ping(val id: Long) : Msg
    @Serializable @SerialName("pong") data class Pong(val id: Long) : Msg
    @Serializable @SerialName("config") data class Config(val orientation: String) : Msg
}
