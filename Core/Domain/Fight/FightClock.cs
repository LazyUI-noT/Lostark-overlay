namespace GaugeOverlay.Core.Domain;

/// <summary>The 전분 record as its timer shows it: the last value read and when, when it last moved, which record (fight) it
/// is (0: none seen yet), whether it is stopped (a phase change, the end of a fight), and a lower read waiting for a second to
/// confirm it (<see cref="Lower"/>): a new record when it fits the time the timer went unseen (<see cref="LowerNew"/>), else a
/// correction of the same record. <see cref="LowerFrom"/>: the last read before the lower ones, which <see cref="SeenAt"/> no
/// longer holds once one came.</summary>
public sealed record FightClockState(int? Timer, TimeSpan SeenAt, TimeSpan MovedAt, int Fight, bool Frozen, int? Lower = null, bool LowerNew = false,
    TimeSpan LowerFrom = default)
{
    public static readonly FightClockState None = new(null, TimeSpan.Zero, TimeSpan.Zero, 0, false);
}

/// <summary>The 전분 record's lifecycle (spec § C Lifecycle): its timer read once a second counts up while the fight runs, stays
/// put while it is stopped (frozen after <see cref="FrozenAfter"/>), and goes back when a new record starts (two reads agreeing). Unreadable reads
/// change nothing. Pure.</summary>
public static class FightClock
{
    public static readonly TimeSpan FrozenAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>A new record starts at 00:00, so its first read is at most the time the timer went unseen plus this. A lower
    /// read past that, while the timer was read all along, corrects the same record instead: a misread that held (0:24 read as
    /// 9:25 for 10 s, then 0:35; bossbar-1511, 2026-12-10) or a replay that jumped back (290 → 275) split one fight in two.</summary>
    public static readonly TimeSpan RestartSlack = TimeSpan.FromSeconds(5);

    public static FightClockState Update(FightClockState s, int? timerSeconds, TimeSpan now)
    {
        if (timerSeconds is not { } t || t < 0) return s;
        if (s.Timer is not { } was) return new(t, now, now, s.Fight + 1, false);
        if (t < was)   // once the next read agrees (counting on from the lower value), so one misread is not
        {
            if (s.Lower is { } l && t >= l && t <= l + 2) return new(t, now, now, s.LowerNew ? s.Fight + 1 : s.Fight, false);
            var from = s.Lower is null ? s.SeenAt : s.LowerFrom;   // a second lower read that doesn't agree: still from the last accepted read
            return s with { Lower = t, LowerNew = t <= (now - from + RestartSlack).TotalSeconds, LowerFrom = from, SeenAt = now };
        }
        if (t > was) return new(t, now, now, s.Fight, false);
        return s with { SeenAt = now, Lower = null, LowerNew = false, Frozen = now - s.MovedAt >= FrozenAfter };
    }

    /// <summary>A new record after another one: the next gate (no loading screen between gates, its record starts at 00:00)
    /// or a retry. The first record seen is not one.</summary>
    public static bool Restarted(FightClockState was, FightClockState now) => was.Fight > 0 && now.Fight != was.Fight;

    /// <summary>A clock read this recently decides <see cref="Running"/>; an older one (the 전분 closed, the meter off) doesn't.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(3);

    /// <summary>A fight is on: the 전분 timer read lately and not stopped, or without such a read a boss bar up. Used to hold the
    /// game menu's OCR (perf-hotspots.plan.md step 2): the menu is opened in a dungeon once the 전분 stopped (user, 2026-11-08).</summary>
    public static bool Running(FightClockState clock, TimeSpan now, bool bossUp) =>
        clock.Timer is not null && now - clock.SeenAt <= FreshFor ? !clock.Frozen : bossUp;
}
