using System.Security.Cryptography;
using System.Text;

namespace PhonePad;

public interface IPairingUi
{
    bool IsPairingOpen { get; }
    /// <summary>Shows the code on the PC and returns the user's answer. Cancelled if the phone goes away.</summary>
    Task<bool> ConfirmAsync(string deviceName, string code, CancellationToken ct);
    void ClosePairing();
    /// <summary>A pairing got as far as the challenge and then stopped. Tell the user.</summary>
    void PairingAborted();
}

/// <param name="Auth">Time allowed for the first message.</param>
/// <param name="Pairing">Time allowed for a whole pairing.</param>
/// <param name="Idle">Silence after which the connection counts as lost.</param>
/// <param name="Release">Silence after which held buttons are let go, while the connection stays.</param>
public sealed record SessionTimeouts(TimeSpan Auth, TimeSpan Pairing, TimeSpan Idle, TimeSpan? Release = null)
{
    public static SessionTimeouts Default { get; } =
        new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(1.5));
}

internal sealed record SessionContext(
    byte[] CertFp, DeviceStore Store, IPairingUi Ui, InputTranslator Translator,
    string PcName, SessionTimeouts Timeouts, SemaphoreSlim PairingSlot, Func<Config>? Config, Action<string> Log, Func<bool> TapToClick,
    Func<System.Net.IPAddress, Task<bool>> Reachable,
    Func<double> ScrollInertia,
    Func<Session, Task> Promote, Action<Session> Ended);

/// <summary>One connection, from first message to disconnect.</summary>
internal sealed class Session(Stream stream, System.Net.IPAddress address, SessionContext context)
{
    private readonly LineReader _reader = new(stream);
    private readonly CancellationTokenSource _cancel = new();
    private readonly SemaphoreSlim _writing = new(1);
    private bool _ready;
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string? DeviceId { get; private set; }
    public string? DeviceName { get; private set; }
    public Task Done => _done.Task;
    public void Close() => _cancel.Cancel();

    public async Task RunAsync(CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cancel.Token);
        var authenticated = false;
        var reason = "폰이 연결을 닫음";
        var silent = false;
        try
        {
            authenticated = await AuthenticateAsync(linked.Token);
            if (!authenticated) return;
            context.Log($"연결됨: {DeviceName} ({address})");
            await ServeAsync(linked.Token);
        }
        catch (ProtocolException e)
        {
            reason = $"잘못된 메시지 ({e.Message})";
        }
        catch (OperationCanceledException)
        {
            silent = !ct.IsCancellationRequested && !_cancel.IsCancellationRequested;
            reason = ct.IsCancellationRequested ? "PC 프로그램 종료"
                : _cancel.IsCancellationRequested ? "다른 연결로 교체되었거나 등록이 삭제됨"
                : $"{context.Timeouts.Idle.TotalSeconds:0.#}초 동안 응답 없음";
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            reason = $"네트워크 오류 ({e.Message})";
        }
        finally
        {
            if (authenticated)
            {
                context.Log($"끊김: {DeviceName} - {reason}");
                if (silent) _ = ReportReachabilityAsync();
                context.Translator.ReleaseAll();
                context.Ended(this);
            }
            _done.TrySetResult();
        }
    }

    /// <summary>After a silence: is it the network that went away, or only the app that stopped talking?</summary>
    private async Task ReportReachabilityAsync()
    {
        var answers = await context.Reachable(address);
        context.Log($"폰 주소 {address}: 네트워크 응답 {(answers ? "있음 (앱 쪽이 멈춤)" : "없음 (연결 경로가 끊김)")}");
    }

    private async Task ServeAsync(CancellationToken ct)
    {
        var recognizer = new GestureRecognizer(context.TapToClick, context.ScrollInertia);
        var gate = new object();
        void Run(IEnumerable<InputAction> actions)
        {
            foreach (var action in actions) context.Translator.Apply(action);
        }

        // Disposing a timer waits for a running callback, so neither can touch a successor's buttons.
        // The phone sends nothing while fingers rest, so what falls due meanwhile has its own timer.
        Timer? due = null;
        void Schedule(long now)
        {
            if (recognizer.NextDueAt is { } at) due!.Change(Math.Max(0, at - now), Timeout.Infinite);
        }
        await using var timer = due = new Timer(_ =>
        {
            lock (gate)
            {
                if (recognizer.NextDueAt is not { } at) return;
                Run(recognizer.OnTick(at));
                Schedule(at);
            }
        });
        // A short outage must not leave a button stuck, nor cost the whole connection.
        await using var silence = new Timer(_ =>
        {
            lock (gate)
            {
                Run(recognizer.Cancel());
                context.Translator.ReleaseAll();
            }
        });
        var release = context.Timeouts.Release ?? Timeout.InfiniteTimeSpan;
        while (true)
        {
            silence.Change(release, Timeout.InfiniteTimeSpan);
            if (await ReadAsync(context.Timeouts.Idle, ct) is not { } message) return;
            ct.ThrowIfCancellationRequested();
            switch (message)
            {
                case Ping ping:
                    await SendAsync(new Pong(ping.Id), ct);
                    break;
                case Touch touch:
                    lock (gate)
                    {
                        Run(recognizer.OnFrame(touch.Time, touch.Fingers));
                        Schedule(touch.Time);
                    }
                    break;
                case TouchCancel:
                    lock (gate) Run(recognizer.Cancel());
                    break;
            }
        }
    }

    private async Task<bool> AuthenticateAsync(CancellationToken ct)
    {
        switch (await ReadAsync(context.Timeouts.Auth, ct))
        {
            case Hello hello:
                if (hello.V != Ports.Version) return await RefuseAsync("version", ct);
                if (!context.Store.Verify(hello.DeviceId, hello.Token)) return await RefuseAsync("auth", ct);
                DeviceId = hello.DeviceId;
                DeviceName = context.Store.List().FirstOrDefault(d => d.Id == hello.DeviceId)?.Name;
                await context.Promote(this);
                await GreetAsync(new Welcome(context.PcName), ct);
                return true;
            case PairStart start:
                return await PairAsync(start, ct);
            default:
                return false;
        }
    }

    private async Task<bool> PairAsync(PairStart start, CancellationToken ct)
    {
        if (start.V != Ports.Version) return await RefuseAsync("version", ct);
        if (!context.Ui.IsPairingOpen) return await RefuseAsync("notPairing", ct);
        if (!await context.PairingSlot.WaitAsync(0, ct)) return await RefuseAsync("notPairing", ct);
        var challenged = false;
        var finished = false;
        try
        {
            // Checked again under the slot: the previous holder may just have closed pairing.
            if (!context.Ui.IsPairingOpen) return await RefuseAsync("notPairing", ct);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(context.Timeouts.Pairing);

            var commit = FromHex(start.Commit);
            var nc = RandomNumberGenerator.GetBytes(32);
            // From here the other side can work out the code, so this is the one attempt: otherwise a
            // man in the middle could drop and retry until the two screens happen to show the same digits.
            challenged = true;
            await SendAsync(new PairChallenge(Convert.ToHexStringLower(nc)), limit.Token);
            if (await ReadAsync(context.Timeouts.Idle, limit.Token) is not PairReveal reveal) return false;
            var np = FromHex(reveal.Np);
            if (!CryptographicOperations.FixedTimeEquals(PairingCode.Commit(np), commit))
                return await RefuseAsync("pairingFailed", ct);

            var name = Clean(start.DeviceName);
            using var dialog = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
            try
            {
                if (!await BothConfirmAsync(name, PairingCode.Compute(context.CertFp, np, nc), dialog.Token))
                    return false;
            }
            catch (PairingRejected)
            {
                finished = true;
                context.Ui.ClosePairing();
                return await RefuseAsync("rejected", ct);
            }
            finally
            {
                dialog.Cancel();
            }

            context.Ui.ClosePairing();
            finished = true;
            var token = context.Store.Issue(start.DeviceId, name);
            DeviceId = start.DeviceId;
            DeviceName = name;
            await context.Promote(this);
            await GreetAsync(new Paired(token), ct);
            return true;
        }
        finally
        {
            if (challenged && !finished)
            {
                context.Ui.ClosePairing();
                context.Log("페어링 중단");
                context.Ui.PairingAborted();
            }
            context.PairingSlot.Release();
        }
    }

    private sealed class PairingRejected : Exception;

    /// <summary>Waits for the PC user and the phone user, answering pings meanwhile.</summary>
    private async Task<bool> BothConfirmAsync(string name, string code, CancellationToken ct)
    {
        var pc = context.Ui.ConfirmAsync(name, code, ct);
        var read = ReadAsync(context.Timeouts.Idle, ct);
        bool pcAccepted = false, phoneAccepted = false;
        while (!pcAccepted || !phoneAccepted)
        {
            if (!pcAccepted) await Task.WhenAny(pc, read);
            else await read;

            if (!pcAccepted && pc.IsCompleted)
            {
                if (!await pc) throw new PairingRejected();
                pcAccepted = true;
                continue;
            }

            switch (await read)
            {
                case null: return false;
                case PairConfirm: phoneAccepted = true; break;
                case Ping ping: await SendAsync(new Pong(ping.Id), ct); break;
                default: return false;
            }
            if (!pcAccepted || !phoneAccepted) read = ReadAsync(context.Timeouts.Idle, ct);
        }
        return true;
    }

    private async Task<Msg?> ReadAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        var line = await _reader.ReadAsync(limit.Token);
        return line == null ? null : Codec.Decode(line);
    }

    /// <summary>The first reply to an accepted phone, followed by the settings it has to apply.</summary>
    private async Task GreetAsync(Msg reply, CancellationToken ct)
    {
        // One lock over both, so a settings change cannot slip in ahead of the greeting or get lost.
        await _writing.WaitAsync(ct);
        try
        {
            await WriteAsync(reply, ct);
            if (context.Config != null) await WriteAsync(context.Config(), ct);
            _ready = true;
        }
        finally
        {
            _writing.Release();
        }
    }

    /// <summary>Sends the current settings to a phone that has already been greeted.</summary>
    public async Task PushConfigAsync()
    {
        try
        {
            await _writing.WaitAsync(_cancel.Token);
            try
            {
                if (_ready && context.Config != null) await WriteAsync(context.Config(), _cancel.Token);
            }
            finally
            {
                _writing.Release();
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The phone gets the settings when it reconnects.
        }
    }

    private async Task SendAsync(Msg message, CancellationToken ct)
    {
        await _writing.WaitAsync(ct);
        try
        {
            await WriteAsync(message, ct);
        }
        finally
        {
            _writing.Release();
        }
    }

    private async Task WriteAsync(Msg message, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(context.Timeouts.Idle);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(Codec.Encode(message) + "\n"), limit.Token);
        await stream.FlushAsync(limit.Token);
    }

    private async Task<bool> RefuseAsync(string code, CancellationToken ct)
    {
        await SendAsync(new Error(code), ct);
        return false;
    }

    private static byte[] FromHex(string hex)
    {
        if (hex.Length == 64 && hex.All(char.IsAsciiHexDigit)) return Convert.FromHexString(hex);
        throw new ProtocolException("expected 32 bytes of hex");
    }

    private static string Clean(string name)
    {
        var text = new string(name.Where(c => !char.IsControl(c)).Take(40).ToArray()).Trim();
        return text.Length == 0 ? "?" : text;
    }
}
