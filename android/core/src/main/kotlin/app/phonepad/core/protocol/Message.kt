package app.phonepad.core.protocol

import app.phonepad.core.gesture.Action
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

object Protocol {
    const val VERSION = 1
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
    @Serializable @SerialName("move") data class Move(val dx: Double, val dy: Double) : Msg
    @Serializable @SerialName("scroll") data class Scroll(val dx: Double, val dy: Double) : Msg
    @Serializable @SerialName("zoom") data class Zoom(val d: Double) : Msg
    @Serializable @SerialName("zoomEnd") data object ZoomEnd : Msg
    @Serializable @SerialName("btn") data class Btn(val b: String, val down: Boolean) : Msg
    @Serializable @SerialName("swipe") data class Swipe(val dir: String) : Msg
    @Serializable @SerialName("ping") data class Ping(val id: Long) : Msg
    @Serializable @SerialName("pong") data class Pong(val id: Long) : Msg
    @Serializable @SerialName("config") data class Config(val orientation: String) : Msg
}

fun Action.toMsg(): Msg = when (this) {
    is Action.Move -> Msg.Move(dx.toDouble(), dy.toDouble())
    is Action.Scroll -> Msg.Scroll(dx.toDouble(), dy.toDouble())
    is Action.Zoom -> Msg.Zoom(d.toDouble())
    Action.ZoomEnd -> Msg.ZoomEnd
    is Action.Button -> Msg.Btn(button.name.lowercase(), down)
    is Action.Swipe -> Msg.Swipe(dir.name.lowercase())
}
