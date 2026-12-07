using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using GaugeOverlay.Core.Net;

namespace GaugeOverlay.App.Platform;

/// <summary>Asks Cloudflare STUN for the party socket's public IPv4 endpoint, over that same socket (hole-punch.plan.md).
/// Sends at 0, 0.5 and 1.5 s and gives up at 3 s. Takes over <see cref="UdpTransport.Intercept"/>: a packet is consumed only
/// if it comes from the STUN server's endpoint, looks like STUN and answers an open transaction id; everything else goes on
/// to the party session.</summary>
public sealed class StunClient
{
    public const string Server = "stun.cloudflare.com";
    public const int ServerPort = 3478;
    static readonly TimeSpan[] SendAt = [TimeSpan.Zero, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(1500)];
    static readonly TimeSpan GiveUp = TimeSpan.FromSeconds(3);

    readonly UdpTransport _udp;
    readonly ConcurrentDictionary<string, (IPEndPoint Server, TaskCompletionSource<IPEndPoint> Done)> _open = new();

    public StunClient(UdpTransport udp)
    {
        _udp = udp;
        udp.Intercept = Take;
    }

    /// <summary>The socket's public endpoint as the STUN server saw it, or null (no DNS, no answer within 3 s).</summary>
    public async Task<IPEndPoint?> Query(CancellationToken ct = default)
    {
        if (await Resolve(ct) is not { } server) return null;
        var txId = Stun.NewTransactionId();
        var key = Convert.ToHexString(txId);
        var done = new TaskCompletionSource<IPEndPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
        _open[key] = (server, done);
        try
        {
            var request = Stun.BindingRequest(txId);
            var started = DateTime.UtcNow;
            foreach (var at in SendAt)
            {
                var wait = at - (DateTime.UtcNow - started);
                if (wait > TimeSpan.Zero && await Task.WhenAny(done.Task, Task.Delay(wait, ct)) == done.Task) break;
                _udp.Send(request, server);
            }
            var left = GiveUp - (DateTime.UtcNow - started);
            if (left > TimeSpan.Zero) await Task.WhenAny(done.Task, Task.Delay(left, ct));
            return done.Task.IsCompletedSuccessfully ? done.Task.Result : null;
        }
        catch (OperationCanceledException) { return null; }
        finally { _open.TryRemove(key, out _); }
    }

    bool Take(byte[] data, IPEndPoint from)
    {
        if (data.Length < Stun.HeaderSize || !Stun.LooksLikeStun(data)) return false;
        var key = Convert.ToHexString(data, 8, Stun.TxIdSize);
        if (!_open.TryGetValue(key, out var open) || !open.Server.Equals(from)) return false;
        if (Stun.TryParseBindingResponse(data, Convert.FromHexString(key), out var mapped)) open.Done.TrySetResult(mapped);
        return true;
    }

    static async Task<IPEndPoint?> Resolve(CancellationToken ct)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(Server, AddressFamily.InterNetwork, ct);
            return addresses.Length > 0 ? new IPEndPoint(addresses[0], ServerPort) : null;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or ArgumentException) { return null; }
    }
}
