using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using GaugeOverlay.Core.Net;

namespace GaugeOverlay.App.Platform;

/// <summary>The rendezvous Worker (tools/rendezvous, hole-punch.plan.md) over HTTPS and one WebSocket. Every connection is
/// IPv4 (the Worker checks that the public candidate's IP is the caller's, and STUN gives an IPv4 one), 5 s timeouts. The
/// HostKey is sent only in the Authorization header and never logged.</summary>
public static class RendezvousClient
{
    public const string BaseUrl = "https://gauge-rendezvous.gaugeoverlay.workers.dev";
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    static readonly SocketsHttpHandler Handler = new()
    {
        ConnectCallback = ConnectIPv4, ConnectTimeout = Timeout, PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        AllowAutoRedirect = false,   // the Worker never redirects; a redirect would carry the HostKey elsewhere
    };
    static readonly HttpClient Http = new(Handler, disposeHandler: false) { Timeout = Timeout, MaxResponseContentBufferSize = Rendezvous.MaxBody };

    /// <summary>POST /s: registers a hosted session.</summary>
    public static async Task<(RendezvousOutcome Outcome, Registered? Session)> Register(Candidates mine)
    {
        var (outcome, body) = await Send(HttpMethod.Post, "/s", Rendezvous.CandidatesJson(mine));
        return outcome == RendezvousOutcome.Ok && body is not null && Rendezvous.TryReadRegistered(body, out var r)
            ? (outcome, r) : (outcome == RendezvousOutcome.Ok ? RendezvousOutcome.Down : outcome, null);
    }

    /// <summary>POST /s/{id}/join: the host's candidates, and the Worker tells the host about mine.</summary>
    public static async Task<(RendezvousOutcome Outcome, Candidates? Host)> Join(byte[] sessionId, Candidates mine)
    {
        var (outcome, body) = await Send(HttpMethod.Post, $"/s/{Rendezvous.IdText(sessionId)}/join", Rendezvous.CandidatesJson(mine));
        return outcome == RendezvousOutcome.Ok && body is not null && Rendezvous.TryReadCandidates(body, out var host)
            ? (outcome, host) : (outcome == RendezvousOutcome.Ok ? RendezvousOutcome.Down : outcome, null);
    }

    /// <summary>DELETE /s/{id}: ends the session at once (else the Worker drops it 2 min after the host socket closes).</summary>
    public static async Task Delete(Registered session) =>
        await Send(HttpMethod.Delete, "/s/" + Rendezvous.IdText(session.SessionId), null, session.HostKey);

    /// <summary>GET /s/{id}/ws: the host's channel (join events in, updates out); null if it can't connect, with
    /// <see cref="RendezvousOutcome.Gone"/> when the Worker no longer knows the session.</summary>
    public static async Task<(ClientWebSocket? Socket, RendezvousOutcome Outcome)> Connect(Registered session, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        ws.Options.CollectHttpResponseDetails = true;
        ws.Options.KeepAliveInterval = TimeSpan.Zero;   // the host loop sends "ping" text, which the Worker answers without waking
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            ws.Options.SetRequestHeader("Authorization", "Bearer " + session.HostKey);
            var uri = new Uri(BaseUrl.Replace("https://", "wss://", StringComparison.Ordinal) + $"/s/{Rendezvous.IdText(session.SessionId)}/ws");
            await ws.ConnectAsync(uri, new HttpMessageInvoker(Handler, disposeHandler: false), timeout.Token);
            return (ws, RendezvousOutcome.Ok);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or HttpRequestException or ArgumentException
            or InvalidOperationException or FormatException)   // UriFormatException is a FormatException
        {
            var outcome = ws.HttpStatusCode == 0 ? RendezvousOutcome.Down : Rendezvous.Outcome((int)ws.HttpStatusCode);
            ws.Dispose();
            return (null, outcome == RendezvousOutcome.Ok ? RendezvousOutcome.Down : outcome);
        }
    }

    /// <summary>One text message, or null when the socket closed, failed or sent something too long.</summary>
    public static async Task<string?> Receive(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[Rendezvous.MaxBody];
        int used = 0;
        try
        {
            while (true)
            {
                var r = await ws.ReceiveAsync(buffer.AsMemory(used), ct);
                if (r.MessageType == WebSocketMessageType.Close) return null;
                used += r.Count;
                if (r.EndOfMessage) return Encoding.UTF8.GetString(buffer, 0, used);
                if (used == buffer.Length) return null;
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException) { return null; }
    }

    public static async Task<bool> SendText(ClientWebSocket ws, string text, CancellationToken ct)
    {
        try
        {
            await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
            return true;
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException) { return false; }
    }

    static async Task<(RendezvousOutcome, string?)> Send(HttpMethod method, string path, string? json, string? hostKey = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, BaseUrl + path);
            if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            if (hostKey is not null) request.Headers.Authorization = new("Bearer", hostKey);
            using var response = await Http.SendAsync(request);
            // The outcome is the status alone: Cloudflare's daily limit (error 1027) comes as 429. An error's body is never read.
            var outcome = Rendezvous.Outcome((int)response.StatusCode);
            return (outcome, outcome == RendezvousOutcome.Ok ? await response.Content.ReadAsStringAsync() : null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or ArgumentException
            or InvalidOperationException or FormatException)
        { return (RendezvousOutcome.Down, null); }
    }

    /// <summary>IPv4 only: CF-Connecting-IP must be the address STUN saw on the UDP socket.</summary>
    static async ValueTask<Stream> ConnectIPv4(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, AddressFamily.InterNetwork, ct);
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
