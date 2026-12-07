using System.Net;

namespace GaugeOverlay.Core.Net;

/// <summary>UDP hole punching (hole-punch.plan.md). A joiner given the host's candidates by the rendezvous Worker sends its
/// Hello to each on a <see cref="PunchSchedule"/> and keeps the one whose handshake reply (Pending or Welcome) came first;
/// with no reply in <see cref="PunchSchedule.PunchFor"/> it ends with <see cref="PunchFailed"/> (a Direct join keeps
/// <see cref="JoinTimeout"/>). The host, told of a joiner by the Worker (<see cref="Expect"/>), sends 8-byte probes
/// to the joiner's candidates so its own NAT lets the Hellos in; a probe carries nothing and every receiver drops it on
/// length. The handshake itself is unchanged: group key, signed Hello, Welcome pinned to the host key in the code.</summary>
public sealed partial class PartySession
{
    /// <summary>A host probe's size: under <see cref="SessionCrypto.HeaderSize"/>, so <see cref="SessionCrypto.TryPeek"/>
    /// and every PacketKey drop it, and not a STUN message.</summary>
    public const int ProbeSize = 8;
    static readonly byte[] Probe = "GOPUNCH1"u8.ToArray();

    /// <summary>Peer notice when the punch ran out (wording to be settled in phase 5 with the UI text).</summary>
    public const string PunchFailedText = "자동 연결 안 됨: 호스트에게 포트 포워딩용 참가 코드를 받아 붙여 넣으세요.";
    /// <summary>Host notice when a joiner the Worker announced never got through.</summary>
    public const string JoinerUnreachable = "파티원 참가 실패: 자동 연결이 안 되었습니다. 포트 포워딩용 참가 코드를 파티원에게 보내세요.";

    IReadOnlyList<IPEndPoint> _hostCandidates = [];   // peer only, punching: where the host may answer from
    PunchSchedule? _punch;                            // peer only, punching: the Hellos until the host answers
    readonly List<PunchSchedule> _probes = [];        // host only: joiners the Worker announced, not yet heard
    TimeSpan? _unreachableToldAt;                     // host only: the last JoinerUnreachable notice

    /// <summary>Peer: the punch ran out with no answer from any host candidate.</summary>
    public bool PunchFailed { get; private set; }

    /// <summary>Joins through the rendezvous Worker: <paramref name="code"/> must be a rendezvous code and
    /// <paramref name="host"/> the host's addresses from the Worker. Null if the code isn't a rendezvous code, the public
    /// candidate isn't global unicast or the local one isn't private. Otherwise as <see cref="Join"/>.</summary>
    public static PartySession? JoinVia(string code, Candidates host, string name, TimeSpan now,
        Action<byte[], IPEndPoint> send, Version app, DeviceIdentity device, bool rejoin = false)
    {
        if (!Valid(host) || !JoinCode.TryParse(code, out var parsed)) return null;
        var targets = host.All;
        using (parsed)
        {
            if (!parsed.IsRendezvous) return null;
            var session = new PartySession(new SessionCrypto(parsed.Secret), name, now, send, app, null, parsed.Pin, device, rejoin)
            {
                _hostCandidates = targets,
                _punch = new PunchSchedule(targets, now),
            };
            session.SendHello(now);
            return session;
        }
    }

    /// <summary>Host: the Worker says a joiner at <paramref name="joiner"/> is about to Hello; probes go to its candidates
    /// on a schedule until its Hello arrives, and <see cref="JoinerUnreachable"/> is told once if none does. False (and
    /// nothing sent) when not the host, ended, a candidate isn't valid, or <see cref="MaxPending"/> punches are open.</summary>
    public bool Expect(Candidates joiner, TimeSpan now)
    {
        if (Ended || !_isHost || !Valid(joiner) || _probes.Count >= MaxPending) return false;
        var schedule = new PunchSchedule(joiner.All, now);
        _probes.Add(schedule);
        SendProbes(schedule, now);
        return true;
    }

    static bool Valid(Candidates c) => Rendezvous.IsValidPublic(c.Public) && (c.Local is null || Rendezvous.IsValidLocal(c.Local));

    /// <summary>Host: probes due, and punches that ran out. Those failing within one <see cref="PunchSchedule.PunchFor"/>
    /// of the last notice give no new one (a cosmetic notice, not one per joiner).</summary>
    void TickPunches(TimeSpan now)
    {
        foreach (var p in _probes.ToList())
        {
            if (!p.Expired(now)) { SendProbes(p, now); continue; }
            _probes.Remove(p);
            if (_unreachableToldAt is { } told && now - told < PunchSchedule.PunchFor) continue;
            (_notice, _unreachableToldAt) = (_notice ?? JoinerUnreachable, now);
        }
    }
    void SendProbes(PunchSchedule p, TimeSpan now)
    {
        foreach (var ep in p.Due(now)) _send((byte[])Probe.Clone(), ep);
    }

    /// <summary>Host: a Hello came from <paramref name="from"/>: the punch to that joiner has worked. The same endpoint,
    /// else the one punch with that address (a NAT may show another port); with two joiners behind one address and no
    /// exact match, neither is stopped.</summary>
    void Answered(IPEndPoint from)
    {
        if (_probes.Find(p => p.Targets.Contains(from)) is { } exact) { _probes.Remove(exact); return; }
        var same = _probes.Where(p => p.Targets.Any(t => t.Address.Equals(from.Address))).Take(2).ToList();
        if (same.Count == 1) _probes.Remove(same[0]);
    }

    /// <summary>Peer, rejoining: a new punch round to the same candidates (until <see cref="RejoinFor"/>).</summary>
    void RestartPunch(TimeSpan now)
    {
        _punch = new PunchSchedule(_hostCandidates, now);
        SendHello(now);
    }

    /// <summary>Peer: a handshake reply is taken only from the host's endpoint, or while punching from one of its candidates.</summary>
    bool IsHostCandidate(IPEndPoint from) => _hostEndpoint is { } host ? from.Equals(host) : _hostCandidates.Contains(from);

    /// <summary>Peer: the host's pinned Welcome came from <paramref name="from"/>: only that endpoint is used from now on.
    /// A Pending doesn't lock (any token holder can seal one from a spoofed candidate).</summary>
    void LockHost(IPEndPoint from)
    {
        _hostEndpoint = from;
        _punch?.Stop();
    }

    void PunchOut()
    {
        PunchFailed = true;
        End(PunchFailedText);
    }
}
