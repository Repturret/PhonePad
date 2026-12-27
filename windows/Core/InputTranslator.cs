namespace PhonePad;

public enum MouseButton { Left, Right }

public interface IInputSink
{
    void Move(int dx, int dy);
    void Wheel(int delta, bool horizontal);
    void CtrlWheel(int delta);
    void Button(MouseButton button, bool down);
    void Chord(params ushort[] virtualKeys);
}

public enum SwipeAction { TaskView, Desktop, NextApp, PreviousApp, None }

public sealed record TranslatorSettings(
    bool NaturalScroll, double ScrollSpeed,
    SwipeAction Up, SwipeAction Down, SwipeAction Left, SwipeAction Right, double PointerSensitivity = 1.0, double? VerticalSensitivity = null)
{
    public static TranslatorSettings Default { get; } = new(
        true, 1.0, SwipeAction.TaskView, SwipeAction.Desktop, SwipeAction.NextApp, SwipeAction.PreviousApp);
}

/// <summary>Turns phone messages into input calls. All members are thread-safe.</summary>
public sealed class InputTranslator(IInputSink sink, Func<TranslatorSettings> settings)
{
    private const ushort Shift = 0x10, Alt = 0x12, Tab = 0x09, Win = 0x5B, KeyD = 0x44;
    private const double WheelPerDp = 3, DpPerZoomNotch = 40;
    private const int Notch = 120, Limit = 10_000;

    private readonly object _gate = new();
    private readonly HashSet<MouseButton> _held = new();
    private double _moveX, _moveY, _wheelX, _wheelY, _zoom;

    public void Apply(InputAction message)
    {
        lock (_gate)
        {
            switch (message)
            {
                case Move m: ApplyMove(m); break;
                case Scroll s: ApplyScroll(s); break;
                case Zoom z: ApplyZoom(z.D); break;
                case ZoomEnd: _zoom = 0; break;
                case Btn b: ApplyButton(b.B == "left" ? MouseButton.Left : MouseButton.Right, b.Down); break;
                case Swipe s: ApplySwipe(s.Dir); break;
            }
        }
    }

    public void ReleaseAll()
    {
        lock (_gate)
        {
            foreach (var button in _held) sink.Button(button, false);
            _held.Clear();
            _moveX = _moveY = _wheelX = _wheelY = _zoom = 0;
        }
    }

    private static int Take(ref double remainder, double amount)
    {
        remainder = Math.Clamp(remainder + amount, -Limit, Limit);
        // The epsilon keeps 0.4 * 5 from truncating to 1.
        var whole = (int)Math.Truncate(remainder + Math.CopySign(1e-9, remainder));
        remainder -= whole;
        return whole;
    }

    private void ApplyMove(Move m)
    {
        var current = settings();
        var k = current.PointerSensitivity;
        var x = Take(ref _moveX, m.Dx * k);
        var y = Take(ref _moveY, m.Dy * (current.VerticalSensitivity ?? k));
        if (x != 0 || y != 0) sink.Move(x, y);
    }

    private void ApplyScroll(Scroll s)
    {
        var current = settings();
        var k = WheelPerDp * current.ScrollSpeed * (current.NaturalScroll ? 1 : -1);
        var vertical = Take(ref _wheelY, s.Dy * k);
        var horizontal = Take(ref _wheelX, -s.Dx * k);
        if (vertical != 0) sink.Wheel(vertical, false);
        if (horizontal != 0) sink.Wheel(horizontal, true);
    }

    private void ApplyZoom(double d)
    {
        _zoom = Math.Clamp(_zoom + d, -Limit, Limit);
        while (Math.Abs(_zoom) >= DpPerZoomNotch)
        {
            var sign = Math.Sign(_zoom);
            sink.CtrlWheel(sign * Notch);
            _zoom -= sign * DpPerZoomNotch;
        }
    }

    private void ApplyButton(MouseButton button, bool down)
    {
        if (down ? _held.Add(button) : _held.Remove(button)) sink.Button(button, down);
    }

    private void ApplySwipe(string direction)
    {
        var current = settings();
        var action = direction switch
        {
            "up" => current.Up,
            "down" => current.Down,
            "left" => current.Left,
            _ => current.Right,
        };
        switch (action)
        {
            case SwipeAction.TaskView: sink.Chord(Win, Tab); break;
            case SwipeAction.Desktop: sink.Chord(Win, KeyD); break;
            case SwipeAction.NextApp: sink.Chord(Alt, Shift, Tab); break;
            case SwipeAction.PreviousApp: sink.Chord(Alt, Tab); break;
        }
    }
}
