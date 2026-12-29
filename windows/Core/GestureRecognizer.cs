namespace PhonePad;

/// <summary>
/// Turns the phone's touch frames into actions. Call <see cref="OnFrame"/> with every finger currently
/// down (none when the last one lifts) and <see cref="OnTick"/> once <see cref="PendingReleaseAt"/> is
/// reached. Times are the phone's clock, so network delay cannot turn a tap into a drag. Not thread-safe.
/// </summary>
/// <param name="inertia">How far a scroll coasts after the fingers lift: 0 is off, 1 about 0.3 s of travel.</param>
public sealed class GestureRecognizer(Func<bool> tapToClick, Func<double>? inertia = null)
{
    private const long TapMaxMs = 200, TapHoldMs = 180;
    /// <summary>How long a click waits to see whether a third finger is coming.</summary>
    private const long ClickWaitMs = 70;
    private const double SlopDp = 10, SwipeMinDp = 60;
    // Inertia: how recent and fast a scroll must be at lift to coast, and how the coast dies away.
    private const long CoastStepMs = 16, CoastStaleMs = 80, CoastWindowMs = 100;
    private const double CoastStartDpPerMs = 0.1, CoastStopDpPerMs = 0.02, CoastDecayMs = 325;

    private enum Mode
    {
        Idle,
        /// <summary>One finger that has neither moved nor rested long enough to steer the pointer.</summary>
        Pending,
        /// <summary>One finger steers; a second holds a button, and while it does, others may take over.</summary>
        Pointer,
        TwoUndecided, Scrolling, Zooming,
        /// <summary>Three fingers turn the wheel; one of them alone can go back to steering.</summary>
        Wheel,
        Four,
        /// <summary>Nothing more can happen until every finger is up.</summary>
        Done,
    }

    private Mode _mode = Mode.Idle;
    private long _startTime;
    private int _maxFingers;
    private bool _moved, _usedClickFinger, _tapDrag;
    private readonly Dictionary<int, Finger> _origins = new();
    private Finger? _pointer;
    private int? _clickId;
    private MouseButton? _clickButton;
    // A click finger that has landed but not pressed yet, with the movement made meanwhile.
    private long? _clickDueAt;
    private MouseButton _waitingButton;
    private readonly List<InputAction> _waitingMoves = new();
    private bool _wheelTurning;
    // Fingers it takes to turn the wheel: three, or two after a two-finger scroll dropped to one.
    private int _wheelFingers;
    private HashSet<int> _wheelIds = new();
    private HashSet<int> _down = new(), _landed = new();
    private readonly List<(long Time, long Elapsed, double Dx, double Dy)> _scrolls = new();
    private long _now, _previousFrame;
    private long? _coastAt;
    private double _coastX, _coastY, _coastDecayMs;
    private bool _stoppedCoast;
    private double _baseX, _baseY, _baseSpread;
    private readonly HashSet<MouseButton> _held = new();
    private List<InputAction> _out = new();

    /// <summary>When a tapped button is due to come up, or null.</summary>
    public long? PendingReleaseAt { get; private set; }

    /// <summary>When <see cref="OnTick"/> next has something to do, or null.</summary>
    public long? NextDueAt =>
        new[] { PendingReleaseAt, _clickDueAt, _coastAt }.Min();

    public IReadOnlyList<InputAction> OnTick(long time)
    {
        Expire(time);
        return Drain();
    }

    public IReadOnlyList<InputAction> Cancel()
    {
        if (_mode == Mode.Zooming) _out.Add(new ZoomEnd());
        foreach (var button in _held.ToList()) Release(button);
        _coastAt = null;
        ResetTouch();
        PendingReleaseAt = null;
        return Drain();
    }

    public IReadOnlyList<InputAction> OnFrame(long time, IReadOnlyList<Finger> fingers)
    {
        Expire(time);
        _now = time;
        // A finger on a coasting pad stops it, and that touch is not a tap.
        if (fingers.Count > 0 && _coastAt != null)
        {
            _coastAt = null;
            _stoppedCoast = true;
        }
        if (fingers.Count == 0)
        {
            if (_mode != Mode.Idle) Finish(time);
        }
        else
        {
            if (_mode == Mode.Idle) Begin(time, fingers);
            var ids = fingers.Select(f => f.Id).ToHashSet();
            _landed = ids.Where(id => !_down.Contains(id)).ToHashSet();
            _down = ids;
            Track(fingers);
            Step(time, fingers);
            _previousFrame = time;
        }
        return Drain();
    }

    private void Begin(long time, IReadOnlyList<Finger> fingers)
    {
        _startTime = time;
        _mode = Mode.Pending;
        _pointer = fingers[0];
        if (PendingReleaseAt == null) return;
        // A finger landing just after a tap keeps the button down: tap-and-drag.
        PendingReleaseAt = null;
        if (fingers.Count == 1) _tapDrag = true;
        else Release(MouseButton.Left);
    }

    private void Track(IReadOnlyList<Finger> fingers)
    {
        _maxFingers = Math.Max(_maxFingers, fingers.Count);
        foreach (var finger in fingers)
        {
            _origins.TryAdd(finger.Id, finger);
            var origin = _origins[finger.Id];
            if (double.Hypot(finger.X - origin.X, finger.Y - origin.Y) > SlopDp) _moved = true;
        }
    }

    private void Step(long time, IReadOnlyList<Finger> fingers)
    {
        switch (_mode)
        {
            case Mode.Pending: Pend(time, fingers); break;
            case Mode.Pointer: Steer(time, fingers); break;
            case Mode.TwoUndecided or Mode.Scrolling or Mode.Zooming: Two(fingers); break;
            case Mode.Wheel: TurnWheel(fingers); break;
            case Mode.Four: FourFingers(fingers); break;
        }
    }

    private void Pend(long time, IReadOnlyList<Finger> fingers)
    {
        var current = fingers.FirstOrDefault(f => f.Id == _pointer!.Id);
        if (current != null && (_moved || time - _startTime >= TapMaxMs))
        {
            // The distance travelled so far is dropped, so taps do not nudge the cursor.
            _mode = Mode.Pointer;
            _pointer = current;
            if (fingers.Count > 1) Steer(time, fingers);
        }
        else if (fingers.Count > 1)
        {
            EndTapDrag();
            EnterMulti(fingers);
        }
        else if (current == null) _mode = Mode.Done;
    }

    private void Steer(long time, IReadOnlyList<Finger> fingers)
    {
        // Three fingers with no button pressed yet: this is the wheel (or a four-finger swipe).
        if (fingers.Count >= 3 && (_clickId == null || _clickDueAt != null))
        {
            LeavePointer();
            EnterMulti(fingers);
            return;
        }
        var previous = _pointer;
        var current = previous == null ? null : fingers.FirstOrDefault(f => f.Id == previous.Id);
        if (previous != null && current != null)
        {
            var (dx, dy) = (current.X - previous.X, current.Y - previous.Y);
            if (dx != 0 || dy != 0) (_clickDueAt != null ? _waitingMoves : _out).Add(new Move(dx, dy));
        }
        if (current == null) PressWaitingClick();
        if (_clickId != null && fingers.All(f => f.Id != _clickId))
        {
            PressWaitingClick();
            ReleaseClickFinger();
        }

        var newcomer = fingers.FirstOrDefault(f => _landed.Contains(f.Id) && f.Id != current?.Id && f.Id != _clickId);
        if (_clickId != null)
        {
            // While a button is held, a finger put down afresh takes over steering, so a long drag
            // can go on past the edge of the pad. With none new, one still resting takes it back.
            current = newcomer ?? current ?? fingers.FirstOrDefault(f => f.Id != _clickId);
            // The held finger now owns the button, whoever pressed it first.
            if (previous != null && current?.Id != previous.Id && _tapDrag && _clickButton == null)
            {
                _tapDrag = false;
                _clickButton = MouseButton.Left;
            }
        }
        else if (current != null && newcomer != null)
        {
            _clickId = newcomer.Id;
            _usedClickFinger = true;
            _waitingButton = newcomer.X < current.X ? MouseButton.Left : MouseButton.Right;
            _clickDueAt = time + ClickWaitMs;
        }
        _pointer = current;

        if (current == null && _clickId == null)
        {
            EndTapDrag();
            _mode = Mode.Done;
        }
    }

    private void PressWaitingClick()
    {
        if (_clickDueAt == null) return;
        _clickDueAt = null;
        // A button already held by tap-and-drag stays owned by the drag.
        if (Press(_waitingButton)) _clickButton = _waitingButton;
        _out.AddRange(_waitingMoves);
        _waitingMoves.Clear();
    }

    private void LeavePointer()
    {
        EndTapDrag();
        _pointer = null;
        _clickId = null;
        _clickDueAt = null;
        _waitingMoves.Clear();
    }

    private void EndTapDrag()
    {
        if (!_tapDrag) return;
        _tapDrag = false;
        Release(MouseButton.Left);
    }

    private void ReleaseClickFinger()
    {
        if (_clickButton is { } button) Release(button);
        _clickButton = null;
        _clickId = null;
    }

    private void EnterMulti(IReadOnlyList<Finger> fingers)
    {
        _mode = fingers.Count switch { 2 => Mode.TwoUndecided, 3 => Mode.Wheel, 4 => Mode.Four, _ => Mode.Done };
        _wheelTurning = false;
        _wheelFingers = 3;
        _scrolls.Clear();
        _wheelIds = fingers.Select(f => f.Id).ToHashSet();
        Rebase(fingers);
    }

    private void Rebase(IReadOnlyList<Finger> fingers)
    {
        _baseX = fingers.Average(f => f.X);
        _baseY = fingers.Average(f => f.Y);
        _baseSpread = Spread(fingers);
    }

    private static double Spread(IReadOnlyList<Finger> fingers) =>
        fingers.Count < 2 ? 0 : double.Hypot(fingers[0].X - fingers[1].X, fingers[0].Y - fingers[1].Y);

    private void Two(IReadOnlyList<Finger> fingers)
    {
        if (fingers.Count != 2)
        {
            if (_mode == Mode.Zooming) _out.Add(new ZoomEnd());
            if (fingers.Count > 2) EnterMulti(fingers);
            else if (_mode == Mode.Scrolling)
            {
                // The finger left behind can go straight on to steer, or be rejoined to scroll on.
                _mode = Mode.Wheel;
                _wheelFingers = 2;
                _wheelTurning = true;
                _pointer = null;
                TurnWheel(fingers);
            }
            else _mode = Mode.Done;
            return;
        }
        var dx = fingers.Average(f => f.X) - _baseX;
        var dy = fingers.Average(f => f.Y) - _baseY;
        var apart = Spread(fingers) - _baseSpread;
        switch (_mode)
        {
            case Mode.TwoUndecided:
                var travel = double.Hypot(dx, dy);
                if (travel < SlopDp && Math.Abs(apart) < SlopDp) return;
                _mode = Math.Abs(apart) > travel ? Mode.Zooming : Mode.Scrolling;
                break;
            case Mode.Scrolling:
                if (dx != 0 || dy != 0) TurnBy(dx, dy);
                break;
            case Mode.Zooming:
                if (apart != 0) _out.Add(new Zoom(apart));
                break;
        }
        Rebase(fingers);
    }

    private void TurnWheel(IReadOnlyList<Finger> fingers)
    {
        if (fingers.Count >= 4)
        {
            EnterMulti(fingers);
            return;
        }
        if (fingers.Count == 1)
        {
            // Steering resumes once the finger left alone really moves, not on the jitter of lifting.
            var finger = fingers[0];
            if (_pointer?.Id != finger.Id) _pointer = finger;
            else if (double.Hypot(finger.X - _pointer.X, finger.Y - _pointer.Y) > SlopDp)
            {
                _pointer = finger;
                _scrolls.Clear();
                _mode = Mode.Pointer;
            }
            return;
        }
        _pointer = null;
        var ids = fingers.Select(f => f.Id).ToHashSet();
        if (fingers.Count < _wheelFingers || !ids.SetEquals(_wheelIds))
        {
            _wheelIds = ids;
            Rebase(fingers);
            return;
        }
        var dx = fingers.Average(f => f.X) - _baseX;
        var dy = fingers.Average(f => f.Y) - _baseY;
        if (!_wheelTurning)
        {
            if (double.Hypot(dx, dy) < SlopDp) return;
            _wheelTurning = true;
        }
        else if (dx != 0 || dy != 0) TurnBy(dx, dy);
        Rebase(fingers);
    }

    private void TurnBy(double dx, double dy)
    {
        _out.Add(new Scroll(dx, dy));
        _scrolls.Add((_now, _now - _previousFrame, dx, dy));
        _scrolls.RemoveAll(s => s.Time <= _now - CoastWindowMs);
    }

    private void StartCoast(long time)
    {
        var strength = inertia?.Invoke() ?? 0;
        if (_scrolls.Count == 0 || time - _scrolls[^1].Time > CoastStaleMs || strength <= 0) return;
        // Distance coasted is speed times this, so strength scales it directly.
        _coastDecayMs = CoastDecayMs * strength;
        var elapsed = _scrolls.Sum(s => s.Elapsed);
        if (elapsed <= 0) return;
        _coastX = _scrolls.Sum(s => s.Dx) / elapsed;
        _coastY = _scrolls.Sum(s => s.Dy) / elapsed;
        if (double.Hypot(_coastX, _coastY) >= CoastStartDpPerMs) _coastAt = time + CoastStepMs;
    }

    private void Coast(long time)
    {
        _out.Add(new Scroll(_coastX * CoastStepMs, _coastY * CoastStepMs));
        var decay = Math.Exp(-CoastStepMs / _coastDecayMs);
        _coastX *= decay;
        _coastY *= decay;
        _coastAt = double.Hypot(_coastX, _coastY) >= CoastStopDpPerMs ? time + CoastStepMs : null;
    }

    private void FourFingers(IReadOnlyList<Finger> fingers)
    {
        if (fingers.Count != 4)
        {
            _mode = Mode.Done;
            return;
        }
        var dx = fingers.Average(f => f.X) - _baseX;
        var dy = fingers.Average(f => f.Y) - _baseY;
        if (double.Hypot(dx, dy) < SwipeMinDp) return;
        _out.Add(new Swipe(Math.Abs(dx) > Math.Abs(dy) ? (dx < 0 ? "left" : "right") : (dy < 0 ? "up" : "down")));
        _mode = Mode.Done;
    }

    private void Finish(long time)
    {
        if (_mode == Mode.Zooming) _out.Add(new ZoomEnd());
        PressWaitingClick();
        ReleaseClickFinger();
        if (_mode != Mode.Zooming) StartCoast(time);
        var tap = !_moved && !_usedClickFinger && !_stoppedCoast && time - _startTime <= TapMaxMs;
        if (_tapDrag)
        {
            Release(MouseButton.Left);
            // A second quick tap completes a double click.
            if (tap && _maxFingers == 1)
            {
                Press(MouseButton.Left);
                Release(MouseButton.Left);
            }
        }
        else if (tap && tapToClick())
        {
            if (_maxFingers == 1)
            {
                Press(MouseButton.Left);
                PendingReleaseAt = time + TapHoldMs;
            }
            else if (_maxFingers == 2)
            {
                Press(MouseButton.Right);
                Release(MouseButton.Right);
            }
        }
        ResetTouch();
    }

    private void Expire(long time)
    {
        if (PendingReleaseAt is { } release && time >= release)
        {
            PendingReleaseAt = null;
            Release(MouseButton.Left);
        }
        if (_clickDueAt is { } click && time >= click) PressWaitingClick();
        if (_coastAt is { } coast && time >= coast) Coast(time);
    }

    private bool Press(MouseButton button)
    {
        if (!_held.Add(button)) return false;
        _out.Add(new Btn(button == MouseButton.Left ? "left" : "right", true));
        return true;
    }

    private void Release(MouseButton button)
    {
        if (_held.Remove(button)) _out.Add(new Btn(button == MouseButton.Left ? "left" : "right", false));
    }

    private void ResetTouch()
    {
        _mode = Mode.Idle;
        _maxFingers = 0;
        _moved = _usedClickFinger = _tapDrag = _stoppedCoast = false;
        _scrolls.Clear();
        _pointer = null;
        _clickId = null;
        _clickButton = null;
        _clickDueAt = null;
        _waitingMoves.Clear();
        _down = new HashSet<int>();
        _origins.Clear();
    }

    private IReadOnlyList<InputAction> Drain()
    {
        var actions = _out;
        _out = new List<InputAction>();
        return actions;
    }
}
