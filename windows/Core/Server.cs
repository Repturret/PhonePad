using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace PhonePad;

public sealed class Server
{
    private const int MaxUnauthenticated = 4;

    private readonly X509Certificate2 _cert;
    private readonly int _port;
    private readonly SessionContext _context;
    private readonly SemaphoreSlim _promotion = new(1);
    private readonly HashSet<Session> _sessions = new();
    private Session? _active;
    private int _unauthenticated;

    public Server(X509Certificate2 cert, DeviceStore store, IPairingUi ui, InputTranslator translator,
        string pcName, int port = Ports.Tcp, SessionTimeouts? timeouts = null, Func<Config>? config = null,
        Action<string>? log = null, Func<bool>? tapToClick = null, Func<IPAddress, Task<bool>>? reachable = null,
        Func<bool>? scrollInertia = null)
    {
        _cert = cert;
        _port = port;
        _context = new SessionContext(Certificates.Fingerprint(cert), store, ui, translator, pcName,
            timeouts ?? SessionTimeouts.Default, new SemaphoreSlim(1), config, log ?? (_ => { }),
            tapToClick ?? (() => true), reachable ?? AnswersPingAsync,
            scrollInertia ?? (() => false), PromoteAsync, Ended);
    }

    public int BoundPort { get; private set; }

    /// <summary>Name of the connected phone, or null when none is.</summary>
    public event Action<string?>? ConnectedDeviceChanged;

    /// <summary>Tells the connected phone, if any, about changed settings.</summary>
    public Task PushConfigAsync()
    {
        var active = _active;
        return active == null ? Task.CompletedTask : Task.Run(active.PushConfigAsync);
    }

    public void Disconnect(string deviceId)
    {
        lock (_sessions)
            // A copy: closing can end a session, and remove it, before Close returns.
            foreach (var session in _sessions.Where(s => s.DeviceId == deviceId).ToList())
                session.Close();
    }

    /// <summary>Listens until cancelled. Throws <see cref="SocketException"/> at once if the port is taken.</summary>
    public Task RunAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Start();
        BoundPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        // Off the caller's thread: a UI thread that is busy or blocked must not stall input.
        return Task.Run(() => AcceptAsync(listener, ct));
    }

    private async Task AcceptAsync(TcpListener listener, CancellationToken ct)
    {
        var running = new List<Task>();
        try
        {
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(ct); }
                catch (SocketException) { continue; }

                if (Interlocked.Increment(ref _unauthenticated) > MaxUnauthenticated)
                {
                    Interlocked.Decrement(ref _unauthenticated);
                    client.Dispose();
                    continue;
                }
                running.RemoveAll(t => t.IsCompleted);
                running.Add(ServeAsync(client, ct));
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            listener.Stop();
            await Task.WhenAll(running);
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        Session? session = null;
        var counted = true;
        void Uncount()
        {
            if (!counted) return;
            counted = false;
            Interlocked.Decrement(ref _unauthenticated);
        }

        try
        {
            using (client)
            {
                client.NoDelay = true;
                await using var ssl = new SslStream(client.GetStream());
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    limit.CancelAfter(_context.Timeouts.Auth);
                    await ssl.AuthenticateAsServerAsync(
                        new SslServerAuthenticationOptions { ServerCertificate = _cert }, limit.Token);
                }
                var address = (client.Client.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
                session = new Session(ssl, address, _context with
                {
                    Promote = async s => { Uncount(); await PromoteAsync(s); },
                });
                lock (_sessions) _sessions.Add(session);
                await session.RunAsync(ct);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or System.Security.Authentication.AuthenticationException or SocketException)
        {
            // A failed handshake or a dropped socket concerns only this client.
        }
        finally
        {
            Uncount();
            if (session != null)
                lock (_sessions) _sessions.Remove(session);
        }
    }

    private static async Task<bool> AnswersPingAsync(IPAddress address)
    {
        try
        {
            using var ping = new System.Net.NetworkInformation.Ping();
            return (await ping.SendPingAsync(address, 1000)).Status == IPStatus.Success;
        }
        catch (PingException)
        {
            return false;
        }
    }

    /// <summary>Makes a session the only one driving input, after the previous one has let go.</summary>
    private async Task PromoteAsync(Session session)
    {
        await _promotion.WaitAsync();
        try
        {
            if (_active is { } old)
            {
                old.Close();
                await old.Done;
            }
            _active = session;
        }
        finally
        {
            _promotion.Release();
        }
        ConnectedDeviceChanged?.Invoke(session.DeviceName);
    }

    private void Ended(Session session)
    {
        if (Interlocked.CompareExchange(ref _active, null, session) == session)
            ConnectedDeviceChanged?.Invoke(null);
    }
}
