package app.phonepad.core.gesture

import kotlin.math.abs
import kotlin.math.hypot

private const val TAP_MAX_MS = 200L
private const val SLOP_DP = 10f
private const val TAP_HOLD_MS = 180L
private const val SWIPE_MIN_DP = 60f

/**
 * Turns touch frames into actions. Call [onFrame] with every finger currently down (an empty list
 * when the last one lifts) and [onTick] regularly. Not thread-safe.
 */
class GestureRecognizer(var config: GestureConfig) {
    private enum class Mode {
        IDLE,
        /** One finger that has neither moved nor rested long enough to steer the pointer. */
        PENDING,
        /** One finger steers; a second holds a mouse button, and while it does, others may take over steering. */
        POINTER,
        TWO_UNDECIDED, SCROLL, ZOOM, THREE,
        /** Nothing more can happen until every finger is up. */
        DONE,
    }

    private var mode = Mode.IDLE
    private var startTime = 0L
    private var maxFingers = 0
    private var moved = false
    private var usedClickFinger = false
    private val origins = HashMap<Int, Finger>()

    private var pointer: Finger? = null
    private var clickId: Int? = null
    private var clickButton: MouseButton? = null
    private var down = emptySet<Int>()
    private var landed = emptySet<Int>()

    private var baseX = 0f
    private var baseY = 0f
    private var baseSpread = 0f

    private val held = mutableSetOf<MouseButton>()
    private var releaseAt: Long? = null
    private var tapDrag = false

    private val out = mutableListOf<Action>()

    fun onTick(timeMs: Long): List<Action> {
        expireTap(timeMs)
        return drain()
    }

    fun cancel(): List<Action> {
        if (mode == Mode.ZOOM) out += Action.ZoomEnd
        held.toList().forEach(::release)
        reset()
        return drain()
    }

    fun onFrame(timeMs: Long, fingers: List<Finger>): List<Action> {
        expireTap(timeMs)
        if (fingers.isEmpty()) {
            if (mode != Mode.IDLE) finish(timeMs)
        } else {
            if (mode == Mode.IDLE) begin(timeMs, fingers)
            landed = fingers.mapTo(mutableSetOf()) { it.id } - down
            down = fingers.mapTo(mutableSetOf()) { it.id }
            track(fingers)
            step(timeMs, fingers)
        }
        return drain()
    }

    private fun begin(timeMs: Long, fingers: List<Finger>) {
        startTime = timeMs
        mode = Mode.PENDING
        pointer = fingers.first()
        if (releaseAt != null) {
            // A finger landing just after a tap keeps the button down: tap-and-drag.
            releaseAt = null
            if (fingers.size == 1) tapDrag = true else release(MouseButton.LEFT)
        }
    }

    private fun track(fingers: List<Finger>) {
        maxFingers = maxOf(maxFingers, fingers.size)
        for (finger in fingers) {
            val origin = origins.getOrPut(finger.id) { finger }
            if (hypot(finger.x - origin.x, finger.y - origin.y) > SLOP_DP) moved = true
        }
    }

    private fun step(timeMs: Long, fingers: List<Finger>) {
        when (mode) {
            Mode.PENDING -> pending(timeMs, fingers)
            Mode.POINTER -> steer(fingers)
            Mode.TWO_UNDECIDED, Mode.SCROLL, Mode.ZOOM -> two(fingers)
            Mode.THREE -> three(fingers)
            Mode.IDLE, Mode.DONE -> Unit
        }
    }

    private fun pending(timeMs: Long, fingers: List<Finger>) {
        val first = pointer!!
        val current = fingers.find { it.id == first.id }
        val established = current != null && (moved || timeMs - startTime >= TAP_MAX_MS)
        when {
            established -> {
                // The distance travelled so far is dropped, so taps do not nudge the cursor.
                mode = Mode.POINTER
                pointer = current
                if (fingers.size > 1) steer(fingers)
            }
            fingers.size > 1 -> {
                if (tapDrag) {
                    tapDrag = false
                    release(MouseButton.LEFT)
                }
                enterMulti(fingers)
            }
            current == null -> mode = Mode.DONE
        }
    }

    private fun steer(fingers: List<Finger>) {
        val previous = pointer
        var current = previous?.let { p -> fingers.find { it.id == p.id } }
        if (previous != null && current != null) {
            val dx = (current.x - previous.x) * config.sensitivity
            val dy = (current.y - previous.y) * config.sensitivity
            if (dx != 0f || dy != 0f) out += Action.Move(dx, dy)
        }
        if (clickId != null && fingers.none { it.id == clickId }) releaseClickFinger()

        val newcomer = fingers.find { it.id in landed && it.id != current?.id && it.id != clickId }
        if (clickId != null) {
            // While a button is held, a finger put down afresh takes over steering, so a long drag
            // can go on past the edge of the pad. With none new, one still resting takes it back.
            current = newcomer ?: current ?: fingers.find { it.id != clickId }
            // The held finger now owns the button, whoever pressed it first.
            if (previous != null && current?.id != previous.id && tapDrag && clickButton == null) {
                tapDrag = false
                clickButton = MouseButton.LEFT
            }
        } else if (current != null && newcomer != null) {
            clickId = newcomer.id
            usedClickFinger = true
            val button = if (newcomer.x < current.x) MouseButton.LEFT else MouseButton.RIGHT
            // A button already held by tap-and-drag stays owned by the drag.
            if (press(button)) clickButton = button
        }
        pointer = current

        if (current == null && clickId == null) {
            if (tapDrag) {
                tapDrag = false
                release(MouseButton.LEFT)
            }
            mode = Mode.DONE
        }
    }

    private fun releaseClickFinger() {
        clickButton?.let(::release)
        clickButton = null
        clickId = null
    }

    private fun enterMulti(fingers: List<Finger>) {
        mode = when (fingers.size) {
            2 -> Mode.TWO_UNDECIDED
            3 -> Mode.THREE
            else -> Mode.DONE
        }
        rebase(fingers)
    }

    private fun rebase(fingers: List<Finger>) {
        baseX = fingers.sumOf { it.x.toDouble() }.toFloat() / fingers.size
        baseY = fingers.sumOf { it.y.toDouble() }.toFloat() / fingers.size
        baseSpread = spread(fingers)
    }

    private fun spread(fingers: List<Finger>) =
        if (fingers.size < 2) 0f else hypot(fingers[0].x - fingers[1].x, fingers[0].y - fingers[1].y)

    private fun two(fingers: List<Finger>) {
        if (fingers.size != 2) {
            if (mode == Mode.ZOOM) out += Action.ZoomEnd
            if (fingers.size > 2) enterMulti(fingers) else mode = Mode.DONE
            return
        }
        val x = (fingers[0].x + fingers[1].x) / 2
        val y = (fingers[0].y + fingers[1].y) / 2
        val dx = x - baseX
        val dy = y - baseY
        val apart = spread(fingers) - baseSpread
        when (mode) {
            Mode.TWO_UNDECIDED -> {
                val travel = hypot(dx, dy)
                if (travel < SLOP_DP && abs(apart) < SLOP_DP) return
                mode = if (abs(apart) > travel) Mode.ZOOM else Mode.SCROLL
            }
            Mode.SCROLL -> if (dx != 0f || dy != 0f) out += Action.Scroll(dx, dy)
            Mode.ZOOM -> if (apart != 0f) out += Action.Zoom(apart)
            else -> Unit
        }
        rebase(fingers)
    }

    private fun three(fingers: List<Finger>) {
        if (fingers.size != 3) {
            mode = Mode.DONE
            return
        }
        val dx = fingers.sumOf { it.x.toDouble() }.toFloat() / 3 - baseX
        val dy = fingers.sumOf { it.y.toDouble() }.toFloat() / 3 - baseY
        if (hypot(dx, dy) < SWIPE_MIN_DP) return
        out += Action.Swipe(
            if (abs(dx) > abs(dy)) {
                if (dx < 0) Dir.LEFT else Dir.RIGHT
            } else {
                if (dy < 0) Dir.UP else Dir.DOWN
            },
        )
        mode = Mode.DONE
    }

    private fun finish(timeMs: Long) {
        if (mode == Mode.ZOOM) out += Action.ZoomEnd
        releaseClickFinger()
        val tap = !moved && !usedClickFinger && timeMs - startTime <= TAP_MAX_MS
        if (tapDrag) {
            release(MouseButton.LEFT)
            // A second quick tap completes a double click.
            if (tap && maxFingers == 1) {
                press(MouseButton.LEFT)
                release(MouseButton.LEFT)
            }
        } else if (tap && config.tapToClick) {
            when (maxFingers) {
                1 -> {
                    press(MouseButton.LEFT)
                    releaseAt = timeMs + TAP_HOLD_MS
                }
                2 -> {
                    press(MouseButton.RIGHT)
                    release(MouseButton.RIGHT)
                }
            }
        }
        resetTouch()
    }

    private fun expireTap(timeMs: Long) {
        val deadline = releaseAt ?: return
        if (timeMs >= deadline) {
            releaseAt = null
            release(MouseButton.LEFT)
        }
    }

    private fun press(button: MouseButton): Boolean {
        if (!held.add(button)) return false
        out += Action.Button(button, true)
        return true
    }

    private fun release(button: MouseButton) {
        if (held.remove(button)) out += Action.Button(button, false)
    }

    private fun resetTouch() {
        mode = Mode.IDLE
        maxFingers = 0
        moved = false
        usedClickFinger = false
        tapDrag = false
        pointer = null
        clickId = null
        clickButton = null
        down = emptySet()
        origins.clear()
    }

    private fun reset() {
        resetTouch()
        releaseAt = null
    }

    private fun drain(): List<Action> = out.toList().also { out.clear() }
}
