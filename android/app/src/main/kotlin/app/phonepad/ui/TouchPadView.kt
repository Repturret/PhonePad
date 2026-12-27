package app.phonepad.ui

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Rect
import android.os.Build
import android.os.SystemClock
import android.view.MotionEvent
import android.view.View
import app.phonepad.core.gesture.Action
import app.phonepad.core.gesture.Finger
import app.phonepad.core.gesture.GestureConfig
import app.phonepad.core.gesture.GestureRecognizer

/** The black touch surface: converts MotionEvents to finger frames in dp. */
class TouchPadView(context: Context) : View(context) {
    private val recognizer = GestureRecognizer(GestureConfig())
    private val density = resources.displayMetrics.density
    var onActions: (List<Action>) -> Unit = {}

    var config: GestureConfig
        get() = recognizer.config
        set(value) {
            recognizer.config = value
        }

    private val ticker = object : Runnable {
        override fun run() {
            emit(recognizer.onTick(SystemClock.uptimeMillis()))
            postDelayed(this, 16)
        }
    }

    init {
        setBackgroundColor(android.graphics.Color.BLACK)
    }

    /** Releases anything held: the app is leaving the screen or the link dropped. */
    fun cancel() = emit(recognizer.cancel())

    private fun emit(actions: List<Action>) {
        if (actions.isNotEmpty()) onActions(actions)
    }

    private fun frame(event: MotionEvent, time: Long, skip: Int = -1, history: Int = -1) {
        val fingers = (0 until event.pointerCount).filter { it != skip }.map {
            val x = if (history < 0) event.getX(it) else event.getHistoricalX(it, history)
            val y = if (history < 0) event.getY(it) else event.getHistoricalY(it, history)
            Finger(event.getPointerId(it), x / density, y / density)
        }
        emit(recognizer.onFrame(time, fingers))
    }

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(event: MotionEvent): Boolean {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                requestUnbufferedDispatch(event)
                frame(event, event.eventTime)
            }
            MotionEvent.ACTION_POINTER_DOWN -> frame(event, event.eventTime)
            MotionEvent.ACTION_MOVE -> {
                for (i in 0 until event.historySize) frame(event, event.getHistoricalEventTime(i), history = i)
                frame(event, event.eventTime)
            }
            MotionEvent.ACTION_POINTER_UP -> {
                frame(event, event.eventTime)
                frame(event, event.eventTime, skip = event.actionIndex)
            }
            MotionEvent.ACTION_UP -> {
                frame(event, event.eventTime)
                emit(recognizer.onFrame(event.eventTime, emptyList()))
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

    override fun onAttachedToWindow() {
        super.onAttachedToWindow()
        post(ticker)
    }

    override fun onDetachedFromWindow() {
        removeCallbacks(ticker)
        cancel()
        super.onDetachedFromWindow()
    }
}
