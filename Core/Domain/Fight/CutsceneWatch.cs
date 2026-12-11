namespace GaugeOverlay.Core.Domain;

/// <summary>Finds a fight's cutscenes from what the engine reads each second (phase-timeline.plan.md, "Cutscene facts"). A stretch is
/// the HUD voted hidden with no loading screen in it; the 초각기 표시 banner decides what it was:
/// banner seen up to <see cref="BannerBefore"/> before it and not within <see cref="BannerAfter"/> after → 초각성기 used (a new bar or a
/// kill within <see cref="ResetWindow"/> says the banner went with a gate change: reset, a 게임 cutscene); banner unread → 모름; else 게임.
/// A used 초각성기 longer than <see cref="AwakeningMax"/> was cut off by a game cutscene: 초각성기 (CutOff, From = To) plus 게임.
/// A scene with the HUD up, a loading screen and a banner going out with the HUD up (대난투: no cutscene) save nothing. Mutable; one thread.</summary>
public sealed class CutsceneWatch
{
    /// <summary>The 초각성기 scene's HUD-less length, measured on 1440p native.mp4 at 4:20 (2.8 s, the banner last seen 0.2 s before it
    /// and gone when the HUD came back) plus up to 1 s of vote lag at each end; longer is a game cutscene on top.</summary>
    public const double AwakeningMax = 6;
    /// <summary>A HUD-less stretch shorter than this is a flicker, not a cutscene (replay of 21.59.27.02: 0.1 and 0.7 s blips in 대난투; the shortest real one seen is 2.8 s).</summary>
    public const double MinSeconds = 1.5;
    public static readonly TimeSpan BannerBefore = TimeSpan.FromSeconds(2), BannerAfter = TimeSpan.FromSeconds(3), ResetWindow = TimeSpan.FromSeconds(15);

    double? _upT;
    TimeSpan? _upAt;
    TimeSpan? _bannerAt;
    bool _unread;
    Stretch? _open;
    Waiting? _waiting;
    readonly List<RecordCutscene> _done = [];

    sealed class Stretch(double from, TimeSpan hiddenAt, bool bannerBefore, bool unread) { public readonly double From = from; public readonly TimeSpan HiddenAt = hiddenAt; public readonly bool BannerBefore = bannerBefore, Unread = unread; public bool Loading; }
    sealed class Waiting(double from, double? to, double seconds, TimeSpan returnAt, bool bannerBefore, bool unread) { public readonly double From = from; public double? To = to; public readonly double Seconds = seconds; public readonly TimeSpan ReturnAt = returnAt; public readonly bool BannerBefore = bannerBefore, Unread = unread; public bool AfterSeen, Reset; }

    /// <summary>One second. <paramref name="hud"/>: the HUD vote (null: unknown); <paramref name="banner"/>: the 초각기 표시 banner (null: not read);
    /// <paramref name="newBar"/>: a new boss bar was read (3 agreeing reads); <paramref name="fightT"/>: the fight clock now (null: the timer isn't read).</summary>
    public void Step(bool? hud, bool loading, bool? banner, bool newBar, double? fightT, TimeSpan now)
    {
        if (newBar && _waiting is { } waiting) waiting.Reset = true;   // the banner went with a gate change
        if (hud == true)
        {
            Back(now, fightT);
            if (_waiting is { } w)
            {
                if (fightT is { } t) w.To ??= Math.Max(t, w.From);
                if (banner == true && now - w.ReturnAt <= BannerAfter) w.AfterSeen = true;
                if (now - w.ReturnAt >= ResetWindow) Decide(killed: false);
            }
            if (fightT is { } up) _upT = up;
            _upAt = now;
            if (banner == true) _bannerAt = now;
            _unread = banner is null;
        }
        else if (hud == false && _upT is { } from && _upAt is { } upAt)
        {
            if (_open is null)
            {
                Decide(killed: false);   // a cutscene right after another: the first is settled with what it saw
                _open = new Stretch(from, now, _bannerAt is { } seen && upAt - seen <= BannerBefore, _unread);
            }
            if (loading) _open.Loading = true;
        }
    }

    void Back(TimeSpan now, double? fightT)
    {
        if (_open is not { } o) return;
        _open = null;
        double seconds = Math.Round((now - o.HiddenAt).TotalSeconds, 1);
        if (o.Loading || seconds < MinSeconds) return;   // a loading screen is no cutscene, a blip neither
        _waiting = new Waiting(o.From, fightT is { } t ? Math.Max(t, o.From) : null, seconds, now, o.BannerBefore, o.Unread);
    }

    /// <summary>Settles the stretch that has come back. <paramref name="killed"/>: the fight ended on a kill.</summary>
    void Decide(bool killed)
    {
        if (_waiting is not { } w) return;
        _waiting = null;
        double to = w.To ?? w.From + w.Seconds;
        bool used = !w.Unread && w.BannerBefore && !w.AfterSeen && !w.Reset && !killed;
        if (w.Unread) _done.Add(new(w.From, to, CutsceneKind.모름, w.Seconds));
        else if (!used) _done.Add(new(w.From, to, CutsceneKind.게임, w.Seconds));
        else if (w.Seconds <= AwakeningMax) _done.Add(new(w.From, to, CutsceneKind.초각성기, w.Seconds));
        else
        {
            _done.Add(new(w.From, w.From, CutsceneKind.초각성기, w.Seconds, CutOff: true));
            _done.Add(new(w.From, to, CutsceneKind.게임, w.Seconds));
        }
    }

    /// <summary>The settled cutscenes so far, in order; kept until <see cref="Clear"/>.</summary>
    public IReadOnlyList<RecordCutscene> Done => _done;

    /// <summary>The fight ends: the stretch waiting is settled (<paramref name="killed"/>: a kill within its window resets it); one still open is dropped.</summary>
    public IReadOnlyList<RecordCutscene> Finish(bool killed)
    {
        Decide(killed);
        _open = null;
        return [.. _done];
    }

    /// <summary>The fight clock went back to <paramref name="t"/>: later cutscenes were read on a wrong timer.</summary>
    public void Rewind(double t)
    {
        _done.RemoveAll(c => c.From > t);
        if (_waiting?.From > t) _waiting = null;
        if (_open?.From > t) _open = null;
        if (_upT > t) _upT = t;
    }

    /// <summary>A new fight: nothing carries over.</summary>
    public void Clear()
    {
        (_upT, _upAt, _bannerAt, _unread, _open, _waiting) = (null, null, null, false, null, null);
        _done.Clear();
    }
}

/// <summary>A new boss bar read from the max HP (3 agreeing reads of another max, or ???), as <see cref="FightRegions"/> tells bars apart.</summary>
public sealed class BarChange
{
    const int MinReads = 3;
    long? _max, _next;
    int _reads;
    TimeSpan _last = TimeSpan.MinValue;
    static readonly TimeSpan Every = TimeSpan.FromSeconds(0.9);   // the app steps on every meter publish too: a read counts once a second

    /// <summary>True on the read that makes a new bar.</summary>
    public bool Read(long? max, TimeSpan now)
    {
        if (max is not > 0 || _last != TimeSpan.MinValue && now - _last < Every) return false;
        _last = now;
        long m = max.Value;
        if (_max is not { } was) { _max = m; return false; }
        if (Same(m, was)) { _next = null; return false; }
        _reads = _next is { } n && Same(m, n) ? _reads + 1 : 1;
        _next = m;
        if (_reads < MinReads) return false;
        (_max, _next, _reads) = (m, null, 0);
        return true;
    }

    public void Clear() => (_max, _next, _reads, _last) = (null, null, 0, TimeSpan.MinValue);

    static bool Same(long a, long b) => FightRegions.IsHidden(a) || FightRegions.IsHidden(b) ? FightRegions.IsHidden(a) && FightRegions.IsHidden(b) : Math.Abs(a - b) <= a * 0.001;
}
