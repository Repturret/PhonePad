using PhonePad;

// A PC stand-in for the phone client's tests: approves every pairing and prints input instead of injecting it.
var store = new DeviceStore(Path.Combine(Path.GetTempPath(), $"phonepad-testhost-{Environment.ProcessId}.json"));
var cert = Certificates.Load(Certificates.CreatePfx());
var server = new Server(cert, store, new AutoApprove(), new InputTranslator(new ConsoleSink(), () => TranslatorSettings.Default), "TestHost", 0, config: () => new Config("landscape"));
var run = server.RunAsync(CancellationToken.None);
Console.WriteLine($"PORT={server.BoundPort}");
Console.WriteLine($"FP={Convert.ToHexStringLower(Certificates.Fingerprint(cert))}");
await run;

sealed class AutoApprove : IPairingUi
{
    public bool IsPairingOpen => true;
    public Task<bool> ConfirmAsync(string deviceName, string code, CancellationToken ct)
    {
        Console.WriteLine($"CODE={code}");
        return Task.FromResult(true);
    }
    public void ClosePairing() { }
    public void PairingAborted() { }
}

sealed class ConsoleSink : IInputSink
{
    public void Move(int dx, int dy) => Console.WriteLine($"move {dx} {dy}");
    public void Wheel(int delta, bool horizontal) => Console.WriteLine($"wheel {delta} {(horizontal ? "h" : "v")}");
    public void CtrlWheel(int delta) => Console.WriteLine($"ctrlwheel {delta}");
    public void Button(MouseButton button, bool down) => Console.WriteLine($"button {button} {(down ? "down" : "up")}");
    public void Chord(params ushort[] keys) => Console.WriteLine("chord " + string.Join("+", keys));
}
