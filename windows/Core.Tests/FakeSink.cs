using PhonePad;

public sealed class FakeSink : IInputSink
{
    private readonly List<string> _calls = new();
    public string[] Calls { get { lock (_calls) return _calls.ToArray(); } }
    private void Add(string s) { lock (_calls) _calls.Add(s); }
    public void Move(int dx, int dy) => Add($"move {dx} {dy}");
    public void Wheel(int delta, bool horizontal) => Add($"wheel {delta} {(horizontal ? "h" : "v")}");
    public void CtrlWheel(int delta) => Add($"ctrlwheel {delta}");
    public void Button(MouseButton b, bool down) => Add($"button {b} {(down ? "down" : "up")}");
    public void Chord(params ushort[] keys) => Add("chord " + string.Join("+", keys.Select(k => k.ToString("X2"))));
}
