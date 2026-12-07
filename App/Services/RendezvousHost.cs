using System.Diagnostics;
using System.Net.WebSockets;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Net;

namespace GaugeOverlay.App.Services;

/// <summary>A hosted session's link to the rendezvous Worker (hole-punch.plan.md): registered, with its WebSocket open.
/// Passes each joiner the Worker announces on; every 30 s asks STUN again and sends an update when the address changed;
/// on a drop asks STUN and reconnects every 5 s. A running party never depends on it: failures only stop new joins
/// through the rendezvous code. Owned by <see cref="PartyService"/>, which closes it when the session ends.</summary>
sealed class RendezvousHost
{
    static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(30), RetryAfter = TimeSpan.FromSeconds(5);

    readonly StunClient _stun;
    readonly int _port;
    readonly CancellationTokenSource _stop = new();
    Candidates _mine;
    ClientWebSocket? _ws;

    RendezvousHost(StunClient stun, int port, Registered session, Candidates mine, ClientWebSocket ws) =>
        (_stun, _port, Session, _mine, _ws) = (stun, port, session, mine, ws);

    /// <summary>The Worker's session (its id goes into the rendezvous code).</summary>
    public Registered Session { get; }

    /// <summary>This host's candidates as last registered or updated.</summary>
    public Candidates Mine => _mine;

    /// <summary>Registers <paramref name="mine"/> (from <see cref="OwnCandidates"/>) and connects; on failure the outcome to tell.</summary>
    public static async Task<(RendezvousHost? Link, RendezvousOutcome Outcome)> Open(StunClient stun, int port, Candidates mine)
    {
        var (outcome, session) = await RendezvousClient.Register(mine);
        if (session is null) return (null, outcome);
        var (ws, connected) = await RendezvousClient.Connect(session, CancellationToken.None);
        if (ws is not null) return (new RendezvousHost(stun, port, session, mine, ws), RendezvousOutcome.Ok);
        _ = RendezvousClient.Delete(session);
        return (null, connected);
    }

    /// <summary>The socket's public endpoint from STUN (checked: global unicast, security review L2) and its LAN one.</summary>
    public static async Task<Candidates?> OwnCandidates(StunClient stun, int port, CancellationToken ct = default) =>
        await stun.Query(ct) is { } pub && Rendezvous.IsValidPublic(pub) ? new Candidates(pub, LocalAddress.Find(port)) : null;

    /// <summary>Starts the loop; <paramref name="onJoiner"/> and <paramref name="onGone"/> (a reconnect found the session
    /// dropped, <see cref="PartyPower.EndsParty(RendezvousOutcome)"/>: the loop ends) run on a background thread.</summary>
    public void Run(Action<Candidates> onJoiner, Action onGone) => _ = Task.Run(() => Loop(onJoiner, onGone, _stop.Token));

    /// <summary>Stops the loop and deletes the session at the Worker (best effort); the task ends with the DELETE.</summary>
    public Task Close()
    {
        if (_stop.IsCancellationRequested) return Task.CompletedTask;
        _stop.Cancel();
        return RendezvousClient.Delete(Session);
    }

    async Task Loop(Action<Candidates> onJoiner, Action onGone, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (_ws is { } ws)
                {
                    await Listen(ws, onJoiner, ct);
                    ws.Dispose();
                    _ws = null;
                    await Task.Delay(TimeSpan.FromSeconds(1), ct);   // a socket the Worker closes at once can't spin the loop
                    continue;
                }
                await Refresh(null, ct);
                var (again, outcome) = await RendezvousClient.Connect(Session, ct);
                if (PartyPower.EndsParty(outcome))
                {
                    onGone();
                    return;
                }
                if (again is not null) await RendezvousClient.SendText(again, Rendezvous.UpdateMessage(_mine), ct);
                _ws = again;
                if (again is null) await Task.Delay(RetryAfter, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.WriteLine($"[net] rendezvous link {e.GetType().Name}");
            onGone();   // the link is dead, so the code is: the same end as a dropped session
        }
        finally { _ws?.Dispose(); }
    }

    /// <summary>Reads join events until the socket drops; every 30 s refreshes the address and pings.</summary>
    async Task Listen(ClientWebSocket ws, Action<Candidates> onJoiner, CancellationToken ct)
    {
        var receive = RendezvousClient.Receive(ws, ct);
        var refresh = Stopwatch.StartNew();
        while (!ct.IsCancellationRequested)
        {
            var wait = RefreshEvery - refresh.Elapsed;
            if (wait > TimeSpan.Zero && await Task.WhenAny(receive, Task.Delay(wait, ct)) == receive)
            {
                if (await receive is not { } text) return;
                if (Rendezvous.TryReadJoinEvent(text, out var joiner)) onJoiner(joiner!);
                receive = RendezvousClient.Receive(ws, ct);
                continue;
            }
            refresh.Restart();
            if (!await Refresh(ws, ct) || !await RendezvousClient.SendText(ws, "ping", ct)) return;
        }
    }

    /// <summary>Asks STUN again; on a change, sends the update (when connected). False if the send failed.</summary>
    async Task<bool> Refresh(ClientWebSocket? ws, CancellationToken ct)
    {
        if (await OwnCandidates(_stun, _port, ct) is not { } now || now == _mine) return true;
        _mine = now;
        return ws is null || await RendezvousClient.SendText(ws, Rendezvous.UpdateMessage(now), ct);
    }
}
