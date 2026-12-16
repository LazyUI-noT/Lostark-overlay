using System.Net;
using System.Net.Sockets;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Net;

namespace GaugeOverlay.App.Services;

/// <summary>Hole punching through the rendezvous Worker (hole-punch.plan.md, phase 4). The host tries it first and falls
/// back to the port-forward code (STUN failed, Worker down or over its limit); a joiner with a rendezvous code asks the
/// Worker for the host's candidates. STUN and HTTP run outside the lock; their results reach the session under it, and a
/// generation counter (bumped at every start and end) drops those that arrive for a session that is gone.</summary>
public sealed partial class PartyService
{
    const string Reconnecting = "다시 연결 중…";
    static readonly TimeSpan RejoinRetry = TimeSpan.FromSeconds(5);

    int _generation;
    RendezvousHost? _link;              // host: the Worker link, null on the port-forward path
    bool _portForwardUnavailable;       // host: the hosting port was taken, so the port-forward code can't work
    bool _directOffered;                // host: DirectCodeNeeded raised this session
    string? _directCode;                // raised after the lock is released
    volatile bool _tokenIsDirect;
    byte[]? _rejoinSession;             // peer: the Worker session id of a rendezvous code (null for a port-forward code)
    bool _reconnecting;                 // peer: between sessions, asking the Worker again (RejoinFor)
    string? _lostNotice;                // peer: the "host lost" notice, shown if the rendezvous rejoin fails
    CancellationTokenSource? _reconnect;
    Task? _closing;                     // host: the last session's DELETE at the Worker

    /// <summary>Host: <see cref="Token"/> is the port-forward code (STUN or the Worker failed), so the router must forward
    /// the port; false for a rendezvous code.</summary>
    public bool TokenIsDirect => _tokenIsDirect;

    /// <summary>Host: a joiner never got through by hole punching; the argument is the port-forward code to send. Raised
    /// once a session, and only when the hosting port was free. Background thread.</summary>
    public event Action<string>? DirectCodeNeeded;

    async Task<bool> HostViaWorker(int port, string name)
    {
        var first = Bind(port);
        bool portFree = first is not null;
        if ((first ?? Bind(0)) is not { } udp) return Fail("UDP 소켓을 열 수 없습니다.");
        try
        {
            Listen(udp);
            var stun = new StunClient(udp);
            var mine = await RendezvousHost.OwnCandidates(stun, udp.Port);
            RendezvousHost? link = null;
            RendezvousOutcome? outcome = null;
            if (mine is not null) (link, outcome) = await RendezvousHost.Open(stun, udp.Port, mine);
            var ip = mine?.Public.Address ?? (link is null && portFree ? await FetchPublicIp() : null);
            if (link is null && (!portFree || ip is null))
            {
                udp.Dispose();
                return Fail(portFree ? "공인 IP(IPv4)를 확인하지 못했습니다. 인터넷 연결을 확인하세요." : PunchNotices.NothingToHost(port));
            }
            string? notice = link is null ? PunchNotices.HostFallback(outcome) : portFree ? null : PunchNotices.PortTaken(port);
            Locked(() =>
            {
                ForgetRejoin();
                Start(udp, PartySession.Host(new IPEndPoint(ip!, port), name, Now, udp.Send, Updater.Current, _approveJoins, _trusted, link?.Session.SessionId), stun);
                (_link, _portForwardUnavailable, _notice) = (link, !portFree, notice ?? _notice);
                int generation = _generation;
                link?.Run(joiner => Locked(() => { if (generation == _generation) _session?.Expect(joiner, Now); }),
                    () => Locked(() => { if (generation == _generation) EndForLostLink(); }));
            });
            return true;
        }
        catch
        {
            udp.Dispose();   // else the hosting port stays bound and the next 호스트 시작 finds it taken
            throw;
        }
    }

    /// <summary>Joins with a rendezvous code: STUN, the Worker's join, then the punch (<see cref="PartySession.JoinVia"/>).</summary>
    async Task<bool> JoinViaWorker(string code, byte[] sessionId, string name)
    {
        Task<bool> joined;
        try { joined = await StartViaWorker(code, sessionId, name); }
        finally { lock (_lock) _starting = false; }
        return await joined;
    }

    async Task<Task<bool>> StartViaWorker(string code, byte[] sessionId, string name)
    {
        if (Bind(0) is not { } udp) return Task.FromResult(Fail("UDP 소켓을 열 수 없습니다."));
        Listen(udp);
        var stun = new StunClient(udp);
        var (outcome, host) = await AskWorker(stun, udp.Port, sessionId);
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool started = false;
        if (host is not null)
            Locked(() =>
            {
                if (PartySession.JoinVia(code, host, name, Now, udp.Send, Updater.Current, _device) is not { } session) return;
                started = true;
                (_rejoinToken, _rejoinName, _rejoinSession) = (code, name, sessionId);
                Start(udp, session, stun);
                _joining = done;
            });
        if (started) return done.Task;
        udp.Dispose();
        return Task.FromResult(Fail(PunchNotices.JoinFailed(outcome)));
    }

    /// <summary>My candidates by STUN, then the Worker's join. A null outcome: STUN failed.</summary>
    static async Task<(RendezvousOutcome? Outcome, Candidates? Host)> AskWorker(StunClient stun, int port, byte[] sessionId)
    {
        if (await RendezvousHost.OwnCandidates(stun, port) is not { } mine) return (null, null);
        var (outcome, host) = await RendezvousClient.Join(sessionId, mine);
        return (outcome, host);
    }

    /// <summary>Under the lock: the host went silent on a rendezvous join. Keeps the socket and asks the Worker again
    /// (either side's address may have changed) every 5 s within <see cref="PartySession.RejoinFor"/>.</summary>
    bool BeginReconnect(byte[] sessionId, string code, UdpTransport udp, StunClient stun, string? lostNotice)
    {
        (_session, _reconnecting, _lostNotice, _peersDirty, _statusDirty) = (null, true, lostNotice, true, true);
        int generation = ++_generation;
        var stop = _reconnect = new CancellationTokenSource();
        _ = Reconnect(generation, code, _rejoinName, sessionId, udp, stun, stop.Token);
        return true;
    }

    async Task Reconnect(int generation, string code, string name, byte[] sessionId, UdpTransport udp, StunClient stun, CancellationToken ct)
    {
        try
        {
            var until = Now + PartySession.RejoinFor;
            while (Now < until && !ct.IsCancellationRequested)
            {
                var (outcome, host) = await AskWorker(stun, udp.Port, sessionId);
                if (host is not null && Resume(generation, code, name, host)) return;
                if (outcome is { } o && !PunchNotices.RetryRejoin(o)) break;
                await Task.Delay(RejoinRetry, ct);
            }
        }
        catch (OperationCanceledException) { return; }   // left: Leave already ended it
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine($"[net] rejoin {e.GetType().Name}");   // falls through: "다시 연결 중…" must not hang
        }
        Locked(() => { if (generation == _generation && _reconnecting) EndReconnect(_lostNotice); });
    }

    /// <summary>The Worker answered: a rejoining punch to the host's current candidates, if still wanted.</summary>
    bool Resume(int generation, string code, string name, Candidates host)
    {
        bool resumed = false;
        Locked(() =>
        {
            if (generation != _generation || !_reconnecting || _udp is not { } udp
                || PartySession.JoinVia(code, host, name, Now, udp.Send, Updater.Current, _device, rejoin: true) is not { } again) return;
            (_session, _reconnecting, resumed) = (again, false, true);
            if (_published is { } p) again.Publish(p.Mine, p.Name, p.Send, p.Gauge, Now, p.Place, p.Gate);
            if (_look is { } look) again.PublishLook(look, Now);
            _peersDirty = _statusDirty = true;
        });
        return resumed;
    }

    /// <summary>Under the lock: the rendezvous rejoin gave up or was left; closes the socket.</summary>
    void EndReconnect(string? notice)
    {
        _reconnect?.Cancel();
        (_reconnect, _reconnecting, _lostNotice) = (null, false, null);
        _notice = notice ?? _notice;
        ForgetRejoin();
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        _udp?.Dispose();
        (_udp, _stun, _generation, _peersDirty, _statusDirty) = (null, null, _generation + 1, true, true);
        _joining?.TrySetResult(false);
        _joining = null;
    }

    void ForgetRejoin() => (_rejoinToken, _rejoinSession) = (null, null);

    void CloseLink()
    {
        if (_link is { } link) _closing = link.Close();
        (_link, _portForwardUnavailable) = (null, false);
    }

    /// <summary>Under the lock: the Worker dropped the session during a long internet drop. Ends the party as closing the
    /// app does (members still reachable get Bye); there is nothing left to DELETE.</summary>
    void EndForLostLink()
    {
        _link = null;
        ForgetRejoin();
        _session?.Leave();
        _notice = PunchNotices.InternetLost;
    }

    /// <summary>Sleep or hibernation (<see cref="PartyPower"/>): a host ends the party as closing the app does, and waits up
    /// to <paramref name="wait"/> for the Worker's DELETE before the PC suspends. Members keep theirs. Any thread.</summary>
    public void Suspending(PowerChange change, TimeSpan wait)
    {
        if (!PartyPower.EndsParty(change, IsHost)) return;
        Locked(() =>
        {
            ForgetRejoin();
            _session?.Leave();   // Sync, after this, closes the Worker link and keeps its DELETE in _closing
        });
        Task? closing;
        lock (_lock) (closing, _closing) = (_closing, null);
        try { closing?.Wait(wait); }
        catch (AggregateException) { }   // the Worker drops it 2 min after the socket closes anyway
    }

    /// <summary>Under the lock: a host's "joiner unreachable" asks for the port-forward code, once a session, or says
    /// there is none when the hosting port was taken. Other notices pass unchanged.</summary>
    string? HostNotice(PartySession s, string? notice)
    {
        if (notice != PartySession.JoinerUnreachable || !s.IsHost) return notice;
        if (_portForwardUnavailable) return PunchNotices.JoinerUnreachableNoPort;
        if (!_directOffered && s.DirectToken is { } direct) (_directOffered, _directCode) = (true, direct);
        return notice;
    }
}
