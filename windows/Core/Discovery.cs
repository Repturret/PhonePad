using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PhonePad;

/// <summary>Answers the phone's broadcast so it can find this PC.</summary>
public sealed class Discovery(string pcName, byte[] certFp, int tcpPort, int udpPort = Ports.Udp)
{
    public int BoundPort { get; private set; }

    public Task RunAsync(CancellationToken ct)
    {
        var udp = new UdpClient(new IPEndPoint(IPAddress.Any, udpPort));
        BoundPort = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        return Task.Run(() => AnswerAsync(udp, ct));
    }

    private async Task AnswerAsync(UdpClient udp, CancellationToken ct)
    {
        var reply = Encoding.UTF8.GetBytes(Codec.Encode(
            new Here(Ports.Version, pcName, tcpPort, Convert.ToHexStringLower(certFp))));
        using (udp)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var request = await udp.ReceiveAsync(ct);
                    if (Codec.Decode(Encoding.UTF8.GetString(request.Buffer)) is Discover)
                        await udp.SendAsync(reply, request.RemoteEndPoint, ct);
                }
                catch (OperationCanceledException) { }
                catch (Exception e) when (e is SocketException or ProtocolException)
                {
                    // Stray packets and ICMP resets must not stop discovery.
                }
            }
        }
    }
}
