using System.Net;
using System.Net.Sockets;

namespace GaugeOverlay.App.Platform;

/// <summary>One IPv4 UDP socket with a background receive loop. No logic: bytes in, bytes out.</summary>
public sealed class UdpTransport : IDisposable
{
    readonly UdpClient _udp;
    readonly CancellationTokenSource _stop = new();

    /// <summary>Raised on the receive task (a background thread).</summary>
    public event Action<byte[], IPEndPoint>? Received;

    /// <summary>Runs before <see cref="Received"/>; a packet it returns true for is consumed (the STUN replies,
    /// <see cref="StunClient"/>). Background thread.</summary>
    public Func<byte[], IPEndPoint, bool>? Intercept { get; set; }

    /// <summary>The bound local port.</summary>
    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    /// <summary>Binds <paramref name="port"/> on all interfaces (0 = any free port). Throws SocketException if taken.</summary>
    public UdpTransport(int port)
    {
        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        const int SioUdpConnReset = -1744830452;   // don't fail receives on ICMP "port unreachable" from a closed peer
        _udp.Client.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
        _ = Task.Run(Loop);
    }

    public void Send(byte[] data, IPEndPoint to)
    {
        try { _udp.Send(data, data.Length, to); }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { }   // a peer gone or the socket closing: a lost datagram, like any UDP loss
    }

    async Task Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var r = await _udp.ReceiveAsync(_stop.Token);
                if (Intercept?.Invoke(r.Buffer, r.RemoteEndPoint) != true) Received?.Invoke(r.Buffer, r.RemoteEndPoint);
            }
            catch (SocketException) { }   // ICMP reset from one peer (SioUdpConnReset covers most): keep receiving from the rest
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _udp.Dispose();
    }
}
