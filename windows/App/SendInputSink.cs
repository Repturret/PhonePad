using System.Runtime.InteropServices;

namespace PhonePad.App;

internal sealed class SendInputSink : IInputSink
{
    private const uint Mouse = 0, Keyboard = 1;
    private const uint MoveFlag = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010,
        WheelFlag = 0x0800, HWheelFlag = 0x1000;
    private const uint ExtendedKey = 0x0001, KeyUp = 0x0002;
    private const ushort Control = 0x11, LeftWin = 0x5B;

    public void Move(int dx, int dy) => Send(MouseInput(MoveFlag, dx, dy));
    public void Wheel(int delta, bool horizontal) => Send(MouseInput(horizontal ? HWheelFlag : WheelFlag, data: delta));

    public void CtrlWheel(int delta) =>
        Send(Key(Control, true), MouseInput(WheelFlag, data: delta), Key(Control, false));

    public void Button(MouseButton button, bool down) => Send(MouseInput(button == MouseButton.Left
        ? (down ? LeftDown : LeftUp)
        : (down ? RightDown : RightUp)));

    public void Chord(params ushort[] virtualKeys) => Send(
        [.. virtualKeys.Select(k => Key(k, true)), .. virtualKeys.Reverse().Select(k => Key(k, false))]);

    /// <summary>Injects a zero-length move, which changes nothing, to prove the structures are accepted.</summary>
    public static bool SelfCheck() => SendInput(1, [MouseInput(MoveFlag)], Marshal.SizeOf<Input>()) == 1;

    // Returns fewer than requested when the foreground window is elevated; there is nothing to do about it here.
    private static void Send(params Input[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());

    private static Input MouseInput(uint flags, int dx = 0, int dy = 0, int data = 0) =>
        new() { Type = Mouse, Data = new InputUnion { Mouse = new MouseData { Dx = dx, Dy = dy, Data = data, Flags = flags } } };

    private static Input Key(ushort key, bool down) => new()
    {
        Type = Keyboard,
        Data = new InputUnion
        {
            Keyboard = new KeyData { Key = key, Flags = (down ? 0 : KeyUp) | (key == LeftWin ? ExtendedKey : 0) },
        },
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputUnion Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseData Mouse;
        [FieldOffset(0)] public KeyData Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseData { public int Dx, Dy, Data; public uint Flags, Time; public nint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyData { public ushort Key, Scan; public uint Flags, Time; public nint Extra; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
