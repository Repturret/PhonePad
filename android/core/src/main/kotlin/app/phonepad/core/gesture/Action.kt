package app.phonepad.core.gesture

/** A touch point in dp. */
data class Finger(val id: Int, val x: Float, val y: Float)

data class GestureConfig(val tapToClick: Boolean = true, val sensitivity: Float = 1f)

enum class MouseButton { LEFT, RIGHT }

enum class Dir { UP, DOWN, LEFT, RIGHT }

sealed interface Action {
    data class Move(val dx: Float, val dy: Float) : Action
    data class Scroll(val dx: Float, val dy: Float) : Action
    data class Zoom(val d: Float) : Action
    data object ZoomEnd : Action
    data class Button(val button: MouseButton, val down: Boolean) : Action
    data class Swipe(val dir: Dir) : Action
}
