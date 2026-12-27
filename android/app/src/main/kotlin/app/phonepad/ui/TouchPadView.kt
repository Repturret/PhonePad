package app.phonepad.ui

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Rect
import android.os.Build
import android.view.MotionEvent
import android.view.View
import app.phonepad.core.protocol.Finger
import app.phonepad.core.protocol.Msg

/**
 * The black touch surface. It only reports where the fingers are (in dp) and when; what that means —
 * tap, drag, scroll, click — is decided by the PC.
 */
class TouchPadView(context: Context) : View(context) {
    private val density = resources.displayMetrics.density
    var onMessage: (Msg) -> Unit = {}

    init {
        setBackgroundColor(android.graphics.Color.BLACK)
    }

    /** Releases anything held: the app is leaving the screen or the pad changed. */
    fun cancel() = onMessage(Msg.TouchCancel)

    private fun frame(event: MotionEvent, skip: Int = -1) {
        val fingers = (0 until event.pointerCount).filter { it != skip }.map {
            Finger(event.getPointerId(it), (event.getX(it) / density).toDouble(), (event.getY(it) / density).toDouble())
        }
        send(event.eventTime, fingers)
    }

    private fun send(time: Long, fingers: List<Finger>) =
        onMessage(Msg.Touch(time, fingers, (width / density).toDouble(), (height / density).toDouble()))

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(event: MotionEvent): Boolean {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                requestUnbufferedDispatch(event)
                frame(event)
            }
            MotionEvent.ACTION_POINTER_DOWN, MotionEvent.ACTION_MOVE -> frame(event)
            MotionEvent.ACTION_POINTER_UP -> {
                frame(event)
                frame(event, skip = event.actionIndex)
            }
            MotionEvent.ACTION_UP -> {
                frame(event)
                send(event.eventTime, emptyList())
            }
            MotionEvent.ACTION_CANCEL -> cancel()
        }
        return true
    }

    override fun onLayout(changed: Boolean, left: Int, top: Int, right: Int, bottom: Int) {
        super.onLayout(changed, left, top, right, bottom)
        // Ask the system not to treat swipes from the sides as "back" while on the pad.
        if (Build.VERSION.SDK_INT >= 29) systemGestureExclusionRects = listOf(Rect(0, 0, width, height))
    }

    override fun onSizeChanged(w: Int, h: Int, oldw: Int, oldh: Int) {
        super.onSizeChanged(w, h, oldw, oldh)
        cancel()
    }

    override fun onDetachedFromWindow() {
        cancel()
        super.onDetachedFromWindow()
    }
}
