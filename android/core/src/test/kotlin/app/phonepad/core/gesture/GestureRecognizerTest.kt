package app.phonepad.core.gesture

import app.phonepad.core.gesture.Action.*
import app.phonepad.core.gesture.MouseButton.LEFT
import app.phonepad.core.gesture.MouseButton.RIGHT
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class GestureRecognizerTest {
    private val recognizer = GestureRecognizer(GestureConfig())
    private val out = mutableListOf<Action>()

    private fun f(id: Int, x: Float, y: Float = 100f) = Finger(id, x, y)
    private fun at(time: Long, vararg fingers: Finger) { out += recognizer.onFrame(time, fingers.toList()) }
    private fun tick(time: Long) { out += recognizer.onTick(time) }
    private fun expect(vararg actions: Action) {
        assertEquals(actions.toList(), out)
        out.clear()
    }
    private fun down(b: MouseButton) = Button(b, true)
    private fun up(b: MouseButton) = Button(b, false)

    @Test fun oneFingerDrag_movesAfterSlop() {
        at(0, f(1, 100f)); at(16, f(1, 105f)); at(32, f(1, 115f)); at(48, f(1, 130f)); at(64, f(1, 130f, 110f)); at(80)
        expect(Move(15f, 0f), Move(0f, 10f))
    }

    @Test fun restingFingerStartsMovingAfter200ms() {
        at(0, f(1, 100f)); at(250, f(1, 101f)); at(266, f(1, 104f))
        expect(Move(3f, 0f))
    }

    @Test fun sensitivityScalesMoves() {
        recognizer.config = GestureConfig(sensitivity = 2f)
        at(0, f(1, 100f)); at(16, f(1, 120f)); at(32, f(1, 125f))
        expect(Move(10f, 0f))
    }

    @Test fun tap_pressesThenReleasesOnTick() {
        at(0, f(1, 100f)); at(50)
        expect(down(LEFT))
        tick(229); expect()
        tick(230); expect(up(LEFT))
    }

    @Test fun tapThenHoldAndMove_drags() {
        at(0, f(1, 100f)); at(50); at(120, f(1, 100f)); tick(400); at(410, f(1, 120f)); at(430, f(1, 140f)); at(450)
        expect(down(LEFT), Move(20f, 0f), up(LEFT))
    }

    @Test fun doubleTap_givesDoubleClick() {
        at(0, f(1, 100f)); at(50); at(120, f(1, 100f)); at(170); tick(1000)
        expect(down(LEFT), up(LEFT), down(LEFT), up(LEFT))
    }

    @Test fun lateSecondTouchReleasesFirst() {
        at(0, f(1, 100f)); at(50); at(400, f(1, 100f))
        expect(down(LEFT), up(LEFT))
    }

    @Test fun tapToClickOff_noButtons() {
        recognizer.config = GestureConfig(tapToClick = false)
        at(0, f(1, 100f)); at(50); tick(500)
        at(600, f(1, 100f), f(2, 140f)); at(650); tick(900)
        expect()
    }

    private fun dragPlusTouch(clickX: Float, button: MouseButton) {
        at(0, f(1, 200f)); at(16, f(1, 220f)); at(32, f(1, 230f))
        at(48, f(1, 230f), f(2, clickX)); at(64, f(1, 250f), f(2, clickX + 30f)); at(80, f(1, 250f)); at(96, f(1, 260f))
        at(112)
        expect(Move(10f, 0f), down(button), Move(20f, 0f), up(button), Move(10f, 0f))
    }

    @Test fun dragPlusLeftTouch_leftButton() = dragPlusTouch(120f, LEFT)
    @Test fun dragPlusRightTouch_rightButton() = dragPlusTouch(340f, RIGHT)

    @Test fun heldStillFingerAlsoAcceptsClickFinger() {
        at(0, f(1, 200f)); at(300, f(1, 200f), f(2, 300f)); at(340, f(1, 200f)); at(360)
        expect(down(RIGHT), up(RIGHT))
    }

    @Test fun clickFingerTwice_twoClicks() {
        at(0, f(1, 200f)); at(16, f(1, 220f))
        at(32, f(1, 220f), f(2, 100f)); at(48, f(1, 220f)); at(64, f(1, 220f), f(2, 100f)); at(80, f(1, 220f)); at(96)
        expect(down(LEFT), up(LEFT), down(LEFT), up(LEFT))
    }

    @Test fun liftPointerFirst_releasesAndGoesQuiet() {
        at(0, f(1, 200f)); at(16, f(1, 220f)); at(32, f(1, 220f), f(2, 100f))
        at(48, f(2, 100f)); at(64, f(2, 180f)); at(80); tick(500)
        expect(down(LEFT), up(LEFT))
    }

    @Test fun clickFingerDuringTapDragDoesNotEndTheDrag() {
        at(0, f(1, 200f)); at(50); at(120, f(1, 200f)); at(140, f(1, 230f))
        out.clear()
        at(160, f(1, 230f), f(2, 100f)); at(180, f(1, 230f)); at(200, f(1, 250f))
        expect(Move(20f, 0f))
        at(220); expect(up(LEFT))
    }

    @Test fun twoFingerTap_rightClick() {
        at(0, f(1, 100f)); at(20, f(1, 100f), f(2, 140f)); at(80, f(2, 140f)); at(90)
        expect(down(RIGHT), up(RIGHT))
    }

    @Test fun twoFingerParallel_scrolls() {
        at(0, f(1, 100f), f(2, 160f))
        at(16, f(1, 100f, 120f), f(2, 160f, 120f))
        at(32, f(1, 100f, 150f), f(2, 160f, 150f))
        at(48, f(1, 60f, 150f), f(2, 220f, 150f))
        at(64)
        expect(Scroll(0f, 30f), Scroll(10f, 0f))
    }

    @Test fun twoFingerApart_zooms() {
        at(0, f(1, 200f), f(2, 260f))
        at(16, f(1, 190f), f(2, 270f))
        at(32, f(1, 170f), f(2, 290f))
        at(48, f(1, 170f, 160f), f(2, 290f, 160f))
        at(64)
        expect(Zoom(40f), ZoomEnd)
    }

    @Test fun liftOneOfTwo_noJumpNoRightClick() {
        at(0, f(1, 100f), f(2, 160f)); at(16, f(1, 100f, 130f), f(2, 160f, 130f)); at(32, f(1, 100f, 150f), f(2, 160f, 150f))
        out.clear()
        at(48, f(2, 160f, 150f)); at(64, f(2, 200f, 250f)); at(80); tick(500)
        expect()
    }

    @Test fun threeFingerSwipe_firesOnce() {
        at(0, f(1, 100f, 400f), f(2, 160f, 400f), f(3, 220f, 400f))
        for (i in 1..10) at(i * 16L, f(1, 100f, 400f - i * 20), f(2, 160f, 400f - i * 20), f(3, 220f, 400f - i * 20))
        at(200)
        expect(Swipe(Dir.UP))
    }

    @Test fun threeFingersArrivingOneByOneSwipeSideways() {
        at(0, f(1, 100f)); at(10, f(1, 100f), f(2, 160f)); at(20, f(1, 100f), f(2, 160f), f(3, 220f))
        at(36, f(1, 20f), f(2, 80f), f(3, 140f)); at(50)
        expect(Swipe(Dir.LEFT))
    }

    @Test fun cancelDuringDrag_releasesButton() {
        at(0, f(1, 100f)); at(50); at(120, f(1, 100f))
        out.clear()
        out += recognizer.cancel()
        expect(up(LEFT))
        assertTrue(recognizer.cancel().isEmpty())
    }

    @Test fun cancelDuringTouch_noClick() {
        at(0, f(1, 100f))
        out += recognizer.cancel()
        tick(500)
        expect()
    }

    @Test fun cancelWhileClickFingerHeldReleasesIt() {
        at(0, f(1, 200f)); at(16, f(1, 220f)); at(32, f(1, 220f), f(2, 300f))
        out.clear()
        out += recognizer.cancel()
        expect(up(RIGHT))
    }
}
