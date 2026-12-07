using System.Net;

namespace GaugeOverlay.Core.Net;

/// <summary>When hole-punch packets go out (hole-punch.plan.md): to every candidate at once, then every
/// <see cref="Every"/>, at most <see cref="MaxSends"/> each, for <see cref="PunchFor"/>. A late tick sends one round,
/// never a burst. No clock of its own: the caller passes the time.</summary>
public sealed class PunchSchedule(IReadOnlyList<IPEndPoint> targets, TimeSpan start)
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(200), PunchFor = TimeSpan.FromSeconds(5);
    public const int MaxSends = 25;

    TimeSpan _last;

    public IReadOnlyList<IPEndPoint> Targets { get; } = targets;
    /// <summary>Rounds sent so far (each round goes to every target).</summary>
    public int Sent { get; private set; }
    public bool Stopped { get; private set; }

    /// <summary>The time is up: <see cref="PunchFor"/> since the start, the end included.</summary>
    public bool Expired(TimeSpan now) => now - start >= PunchFor;

    /// <summary>The targets to send to now (all of them, or none).</summary>
    public IReadOnlyList<IPEndPoint> Due(TimeSpan now)
    {
        if (Stopped || Sent >= MaxSends || Expired(now) || Sent > 0 && now - _last < Every) return [];
        (_last, Sent) = (now, Sent + 1);
        return Targets;
    }

    /// <summary>The other side answered (or the caller gave up): nothing more is sent.</summary>
    public void Stop() => Stopped = true;
}
