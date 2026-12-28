using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using PhonePad;

public sealed class FakeUi : IPairingUi
{
    public bool IsPairingOpen { get; set; }
    public TaskCompletionSource<bool> Answer { get; } = new();
    public TaskCompletionSource<string> Code { get; } = new();
    public Task<bool> ConfirmAsync(string deviceName, string code, CancellationToken ct)
    {
        Code.TrySetResult(code);
        return Answer.Task.WaitAsync(ct);
    }
    public void ClosePairing() => IsPairingOpen = false;
    public int Aborted;
    public void PairingAborted() => Interlocked.Increment(ref Aborted);
}

public sealed class Client : IDisposable
{
    private readonly TcpClient _tcp = new();
    private SslStream _ssl = null!;
    private StreamReader _reader = null!;
    public byte[] CertFp { get; private set; } = [];

    public static async Task<Client> Connect(int port)
    {
        var c = new Client();
        await c._tcp.ConnectAsync(IPAddress.Loopback, port);
        c._ssl = new SslStream(c._tcp.GetStream(), false, (_, cert, _, _) =>
        {
            c.CertFp = SHA256.HashData(cert!.GetRawCertData());
            return true;
        });
        await c._ssl.AuthenticateAsClientAsync("phonepad");
        c._reader = new StreamReader(c._ssl);
        return c;
    }

    public Task Send(Msg m) => Raw(Codec.Encode(m) + "\n");

    private Task Frame(long time, params Finger[] fingers) => Send(new Touch(time, fingers, 400, 800));

    /// <summary>One finger steers, a second to its left presses and holds the left button.</summary>
    public async Task HoldLeft(long at = 0)
    {
        await Frame(at, new Finger(1, 200, 100));
        await Frame(at + 16, new Finger(1, 230, 100));
        await Frame(at + 32, new Finger(1, 230, 100), new Finger(2, 100, 100));
        // The press waits briefly in case a third finger turns this into the wheel.
        await Frame(at + 120, new Finger(1, 230, 100), new Finger(2, 100, 100));
    }

    public async Task Drag3Right()
    {
        await Frame(0, new Finger(1, 100, 100));
        await Frame(16, new Finger(1, 120, 100));
        await Frame(32, new Finger(1, 123, 100));
    }
    public async Task Raw(string s) => await _ssl.WriteAsync(Encoding.UTF8.GetBytes(s));

    /// <summary>Next message, or null when the server closed the connection.</summary>
    public async Task<Msg?> Read()
    {
        try
        {
            var line = await _reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
            return line == null ? null : Codec.Decode(line);
        }
        catch (IOException) { return null; }
    }

    public void Dispose() => _tcp.Dispose();
}

public sealed class ServerTests : IAsyncLifetime
{
    private static readonly System.Security.Cryptography.X509Certificates.X509Certificate2 Cert =
        Certificates.Load(Certificates.CreatePfx());

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-{Guid.NewGuid():N}.json");
    private readonly FakeSink _sink = new();
    private readonly FakeUi _ui = new();
    private readonly CancellationTokenSource _stop = new();
    private DeviceStore _store = null!;
    private Server _server = null!;
    private Task _run = null!;
    private string _token = "";

    public Task InitializeAsync()
    {
        _store = new DeviceStore(_path);
        _token = _store.Issue("d-1", "Pixel");
        var translator = new InputTranslator(_sink, () => TranslatorSettings.Default);
        _server = new Server(Cert, _store, _ui, translator, "PC", 0,
            new SessionTimeouts(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(600)));
        _run = _server.RunAsync(_stop.Token);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _stop.Cancel();
        await _run;
        File.Delete(_path);
    }

    private Task<Client> Open() => Client.Connect(_server.BoundPort);

    private async Task<Client> Authed()
    {
        var c = await Open();
        await c.Send(new Hello(2, "d-1", _token));
        Assert.Equal(new Welcome("PC"), await c.Read());
        return c;
    }

    private async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition(), string.Join(", ", _sink.Calls));
    }

    private static async Task ErrorThenClosed(Client c, string code)
    {
        Assert.Equal(new Error(code), await c.Read());
        Assert.Null(await c.Read());
    }

    private static async Task<byte[]> StartPairing(Client c, string deviceId = "d-2")
    {
        var np = RandomNumberGenerator.GetBytes(32);
        await c.Send(new PairStart(2, deviceId, "Tab", Convert.ToHexStringLower(PairingCode.Commit(np))));
        return np;
    }

    [Fact]
    public async Task InputBeforeAuthClosesAndSinkUntouched()
    {
        using var c = await Open();
        await c.Drag3Right();
        Assert.Null(await c.Read());
        Assert.Empty(_sink.Calls);
    }

    [Fact]
    public async Task BadTokenIsRejected()
    {
        using var c = await Open();
        await c.Send(new Hello(2, "d-1", new string('0', 64)));
        await ErrorThenClosed(c, "auth");
    }

    [Fact]
    public async Task WrongVersionIsRejected()
    {
        using var c = await Open();
        await c.Send(new Hello(1, "d-1", _token));
        await ErrorThenClosed(c, "version");
    }

    [Fact]
    public async Task PairingClosedIsRejected()
    {
        using var c = await Open();
        await StartPairing(c);
        await ErrorThenClosed(c, "notPairing");
    }

    [Fact]
    public async Task RevealNotMatchingCommitFails()
    {
        _ui.IsPairingOpen = true;
        using var c = await Open();
        await StartPairing(c);
        Assert.IsType<PairChallenge>(await c.Read());
        await c.Send(new PairReveal(new string('a', 64)));
        await ErrorThenClosed(c, "pairingFailed");
    }

    [Theory]
    [InlineData("drop")]
    [InlineData("wrongReveal")]
    public async Task OneAbandonedAttemptEndsPairingMode(string how)
    {
        _ui.IsPairingOpen = true;
        var first = await Open();
        await StartPairing(first);
        Assert.IsType<PairChallenge>(await first.Read());
        if (how == "drop") first.Dispose();
        else await first.Send(new PairReveal(new string('a', 64)));
        await Until(() => !_ui.IsPairingOpen && _ui.Aborted == 1);

        using var second = await Open();
        await StartPairing(second);
        await ErrorThenClosed(second, "notPairing");
        first.Dispose();
    }

    private sealed class NeverRuns : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    [Fact]
    public async Task ServerAndDiscoveryDoNotUseTheCallersThread()
    {
        var translator = new InputTranslator(_sink, () => TranslatorSettings.Default);
        var server = new Server(Cert, _store, _ui, translator, "PC", 0);
        var discovery = new Discovery("PC", Certificates.Fingerprint(Cert), 47801, 0);
        var previous = SynchronizationContext.Current;
        Task serving, answering;
        SynchronizationContext.SetSynchronizationContext(new NeverRuns());
        try
        {
            serving = server.RunAsync(_stop.Token);
            answering = discovery.RunAsync(_stop.Token);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }

        using var c = await Client.Connect(server.BoundPort).WaitAsync(TimeSpan.FromSeconds(5));
        await c.Send(new Hello(2, "d-1", _token));
        Assert.Equal(new Welcome("PC"), await c.Read());
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        await udp.SendAsync(Encoding.UTF8.GetBytes(Codec.Encode(new Discover(2))),
            new IPEndPoint(IPAddress.Loopback, discovery.BoundPort));
        await udp.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
        _stop.Cancel();
        await Task.WhenAll(serving, answering).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task SuccessfulPairingShowsSameCodeAndAuthenticates()
    {
        _ui.IsPairingOpen = true;
        using var c = await Open();
        var np = await StartPairing(c);
        var nc = Convert.FromHexString(Assert.IsType<PairChallenge>(await c.Read()).Nc);
        await c.Send(new PairReveal(Convert.ToHexStringLower(np)));
        Assert.Equal(PairingCode.Compute(c.CertFp, np, nc), await _ui.Code.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        await c.Send(new PairConfirm());
        _ui.Answer.SetResult(true);
        var paired = Assert.IsType<Paired>(await c.Read());
        Assert.True(_store.Verify("d-2", paired.Token));
        Assert.False(_ui.IsPairingOpen);
        await c.Drag3Right();
        await Until(() => _sink.Calls.Contains("move 3 0"));
    }

    [Fact]
    public async Task PcRejectsStoresNothing()
    {
        _ui.IsPairingOpen = true;
        using var c = await Open();
        var np = await StartPairing(c);
        Assert.IsType<PairChallenge>(await c.Read());
        await c.Send(new PairReveal(Convert.ToHexStringLower(np)));
        await c.Send(new PairConfirm());
        _ui.Answer.SetResult(false);
        await ErrorThenClosed(c, "rejected");
        Assert.Single(_store.List());
    }

    [Fact]
    public async Task PhoneNeverConfirmsStoresNothing()
    {
        _ui.IsPairingOpen = true;
        using var c = await Open();
        var np = await StartPairing(c);
        Assert.IsType<PairChallenge>(await c.Read());
        await c.Send(new PairReveal(Convert.ToHexStringLower(np)));
        _ui.Answer.SetResult(true);
        Assert.Null(await c.Read());
        Assert.Single(_store.List());
    }

    [Theory]
    [InlineData("oversize")]
    [InlineData("invalid")]
    public async Task BadLineCloses(string kind)
    {
        using var c = await Authed();
        await c.Raw(kind == "oversize" ? new string(' ', 5000) : "{nope\n");
        Assert.Null(await c.Read());
    }

    [Fact]
    public async Task DisconnectWhileButtonDownReleases()
    {
        var c = await Authed();
        await c.HoldLeft();
        await Until(() => _sink.Calls.Contains("button Left down"));
        c.Dispose();
        await Until(() => _sink.Calls.Contains("button Left up"));
    }

    [Fact]
    public async Task SilenceReleasesAndCloses()
    {
        using var c = await Authed();
        await c.HoldLeft();
        Assert.Null(await c.Read());
        await Until(() => _sink.Calls.Contains("button Left up"));
    }

    [Fact]
    public async Task NewAuthedClientReplacesOldAndReleasesItsButtons()
    {
        using var old = await Authed();
        await old.HoldLeft();
        await Until(() => _sink.Calls.Contains("button Left down"));
        using var fresh = await Authed();
        Assert.Contains("button Left up", _sink.Calls);
        Assert.Null(await old.Read());
    }

    [Fact]
    public async Task UnauthedClientDoesNotKickActive()
    {
        using var active = await Authed();
        using var stranger = await Open();
        await stranger.Send(new Hello(2, "d-9", new string('0', 64)));
        await ErrorThenClosed(stranger, "auth");
        await active.Send(new Ping(5));
        Assert.Equal(new Pong(5), await active.Read());
    }

    [Fact]
    public async Task RemovingADeviceCanDropItsConnection()
    {
        using var c = await Authed();
        _server.Disconnect("d-1");
        Assert.Null(await c.Read());
    }

    [Fact]
    public async Task DiscoveryRepliesWithPortAndFingerprint()
    {
        var discovery = new Discovery("PC", Certificates.Fingerprint(Cert), 47801, 0);
        var run = discovery.RunAsync(_stop.Token);
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        var to = new IPEndPoint(IPAddress.Loopback, discovery.BoundPort);
        await udp.SendAsync(Encoding.UTF8.GetBytes("garbage"), to);
        await udp.SendAsync(Encoding.UTF8.GetBytes(Codec.Encode(new Discover(2))), to);
        var reply = await udp.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
        var here = Assert.IsType<Here>(Codec.Decode(Encoding.UTF8.GetString(reply.Buffer)));
        Assert.Equal(new Here(2, "PC", 47801, Convert.ToHexStringLower(Certificates.Fingerprint(Cert))), here);
        _stop.Cancel();
        await run;
    }
}

public sealed class ConfigPushTests
{
    [Fact]
    public async Task PhoneGetsConfigAfterWelcomeAndOnEveryChange()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pp-{Guid.NewGuid():N}.json");
        using var stop = new CancellationTokenSource();
        var store = new DeviceStore(path);
        var token = store.Issue("d-1", "Pixel");
        var orientation = "portrait";
        var server = new Server(Certificates.Load(Certificates.CreatePfx()), store, new FakeUi(),
            new InputTranslator(new FakeSink(), () => TranslatorSettings.Default), "PC", 0,
            config: () => new Config(orientation));
        var run = server.RunAsync(stop.Token);
        await server.PushConfigAsync(); // nobody connected: nothing to do

        using var c = await Client.Connect(server.BoundPort);
        await c.Send(new Hello(2, "d-1", token));
        Assert.Equal(new Welcome("PC"), await c.Read());
        Assert.Equal(new Config("portrait"), await c.Read());

        orientation = "landscape";
        await server.PushConfigAsync();
        Assert.Equal(new Config("landscape"), await c.Read());

        stop.Cancel();
        await run;
        File.Delete(path);
    }
}

public sealed class ShortOutageTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pp-{Guid.NewGuid():N}.json");
    private readonly FakeSink _sink = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<string> _log = new();
    private Server _server = null!;
    private Task _run = null!;
    private string _token = "";

    public Task InitializeAsync()
    {
        var store = new DeviceStore(_path);
        _token = store.Issue("d-1", "Pixel");
        _server = new Server(Certificates.Load(Certificates.CreatePfx()), store, new FakeUi(),
            new InputTranslator(_sink, () => TranslatorSettings.Default), "PC", 0,
            new SessionTimeouts(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(2500),
                TimeSpan.FromMilliseconds(400)),
            log: line => { lock (_log) _log.Add(line); }, reachable: _ => Task.FromResult(false));
        _run = _server.RunAsync(_stop.Token);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _stop.Cancel();
        await _run;
        File.Delete(_path);
    }

    private string Log() { lock (_log) return string.Join("\n", _log); }

    private async Task<Client> Authed()
    {
        var c = await Client.Connect(_server.BoundPort);
        await c.Send(new Hello(2, "d-1", _token));
        Assert.Equal(new Welcome("PC"), await c.Read());
        return c;
    }

    private async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition(), string.Join(", ", _sink.Calls) + " | " + Log());
    }

    [Fact]
    public async Task TheLogSaysWhereThePhoneWasAndWhetherItStillAnsweredAfterASilence()
    {
        using var c = await Authed();
        await Until(() => Log().Contains("연결됨: Pixel (127.0.0.1)"));
        await Until(() => Log().Contains("끊김: Pixel - 2.5초 동안 응답 없음"));
        await Until(() => Log().Contains("폰 주소 127.0.0.1: 네트워크 응답 없음"));
    }

    [Fact]
    public async Task ShortSilenceReleasesButtonsButKeepsTheConnection()
    {
        using var c = await Authed();
        var at = 0L;
        await c.HoldLeft(at);
        await Until(() => _sink.Calls.Contains("button Left up"));
        await c.Send(new Ping(1));
        Assert.Equal(new Pong(1), await c.Read());
        at = 5000;
        await c.HoldLeft(at);
        await Until(() => _sink.Calls.Count(x => x == "button Left down") == 2);
    }

    [Fact]
    public async Task PingsKeepAHeldButtonDown()
    {
        using var c = await Authed();
        await c.HoldLeft();
        for (var i = 0; i < 8; i++)
        {
            await Task.Delay(100);
            await c.Send(new Ping(i));
            Assert.Equal(new Pong(i), await c.Read());
        }
        Assert.DoesNotContain("button Left up", _sink.Calls);
    }

    [Fact]
    public async Task LogSaysThePhoneClosed()
    {
        var c = await Authed();
        c.Dispose();
        await Until(() => Log().Contains("끊김: Pixel"));
        Assert.Contains("연결됨: Pixel", Log());
        Assert.Contains("폰", Log());
    }

    [Fact]
    public async Task LogSaysWhenTheLineWentSilent()
    {
        using var c = await Authed();
        await Until(() => Log().Contains("응답 없음"));
    }

    [Fact]
    public async Task LogSaysWhenAMessageWasInvalid()
    {
        using var c = await Authed();
        await c.Raw("{nope\n");
        await Until(() => Log().Contains("잘못된 메시지"));
    }
}

public sealed class RemoteGestureTests
{
    private static async Task<(Client, FakeSink, Func<Task>)> Start(bool tapToClick, bool inertia = false)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pp-{Guid.NewGuid():N}.json");
        var stop = new CancellationTokenSource();
        var store = new DeviceStore(path);
        var token = store.Issue("d-1", "Pixel");
        var sink = new FakeSink();
        var server = new Server(Certificates.Load(Certificates.CreatePfx()), store, new FakeUi(),
            new InputTranslator(sink, () => TranslatorSettings.Default), "PC", 0, tapToClick: () => tapToClick,
            scrollInertia: () => inertia ? 1 : 0);
        var run = server.RunAsync(stop.Token);
        var c = await Client.Connect(server.BoundPort);
        await c.Send(new Hello(Ports.Version, "d-1", token));
        Assert.Equal(new Welcome("PC"), await c.Read());
        return (c, sink, async () => { c.Dispose(); stop.Cancel(); await run; File.Delete(path); });
    }

    [Fact]
    public async Task ATapSentAsTouchesClicksAndReleasesByItself()
    {
        var (c, sink, stop) = await Start(tapToClick: true);
        await c.Send(new Touch(1000, [new Finger(0, 50, 50)], 400, 800));
        await c.Send(new Touch(1050, [], 400, 800));
        for (var i = 0; i < 100 && sink.Calls.Length < 2; i++) await Task.Delay(20);
        Assert.Equal(new[] { "button Left down", "button Left up" }, sink.Calls);
        await stop();
    }

    [Fact]
    public async Task TapToClickCanBeTurnedOffOnThePc()
    {
        var (c, sink, stop) = await Start(tapToClick: false);
        await c.Send(new Touch(1000, [new Finger(0, 50, 50)], 400, 800));
        await c.Send(new Touch(1050, [], 400, 800));
        await c.Send(new Ping(1));
        Assert.Equal(new Pong(1), await c.Read());
        Assert.Empty(sink.Calls);
        await stop();
    }

    [Fact]
    public async Task WithInertiaOnTheWheelKeepsTurningAfterTheFingersLift()
    {
        var (c, sink, stop) = await Start(tapToClick: true, inertia: true);
        foreach (var (time, y) in new[] { (0, 100), (16, 140), (32, 180), (48, 220), (64, 260) })
            await c.Send(new Touch(time, [new Finger(0, 50, y), new Finger(1, 150, y)], 400, 800));
        await c.Send(new Touch(80, [], 400, 800));
        await c.Send(new Ping(1));
        Assert.Equal(new Pong(1), await c.Read());
        var atLift = sink.Calls.Length;
        for (var i = 0; i < 100 && sink.Calls.Length < atLift + 3; i++) await Task.Delay(20);
        Assert.True(sink.Calls.Length >= atLift + 3, string.Join(", ", sink.Calls));
        await stop();
    }

    [Fact]
    public async Task TouchCancelReleasesAHeldButton()
    {
        var (c, sink, stop) = await Start(tapToClick: true);
        await c.HoldLeft();
        await c.Send(new TouchCancel());
        await c.Send(new Ping(1));
        Assert.Equal(new Pong(1), await c.Read());
        Assert.Equal("button Left up", sink.Calls[^1]);
        await stop();
    }
}
