using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>The meter as read on this PC: the 전분 panel's last reading (null: unread), the boss damage of the current record,
/// the record's clock, whether the panel is (still) being read, when it last read, when the boss HP was last read, and when my
/// skill bar last carried the dead / disabled tint (Vision.SkillTint, set by the engine; default: never), and whether its last
/// sighting did (<paramref name="TintLast"/>: true and the bar gone since is a death, <see cref="Died"/>). <paramref name="Late"/>: the
/// record's first 전분 read found the fight underway (<see cref="MeterTracker.Underway"/>; null until that read). <paramref name="Support"/>:
/// this step's 서포터 확인 figures (JeonbunReader.ReadSupport; null: not read), <paramref name="SupportClear"/>: no other window
/// covered the game as they were read (support-proof.plan.md, guard 6).</summary>
public sealed record MeterStatus(JeonbunReading? Panel, BossDamageState Boss, FightClockState Clock, bool PanelFound, TimeSpan LastRead = default,
    TimeSpan HpAt = default, TimeSpan TintAt = default, bool TintLast = false, bool? Late = null, SupportCells? Support = null, bool SupportClear = false)
{
    /// <summary>Dead: the skill bar was tinted when last seen, and hasn't been seen since (dead-disabled.plan.md, the death save).</summary>
    public bool Died(TimeSpan now) => TintLast && TintAt > TimeSpan.Zero && now - TintAt > FightRecorder.HpFresh;

    public static readonly MeterStatus None = new(null, BossDamageState.None, FightClockState.None, false);

    /// <summary>The skill bar is tinted this second: seen so within <see cref="FightRecorder.HpFresh"/> (the slots are read
    /// several times a second while the bar is on screen).</summary>
    public bool Tinted(TimeSpan now) => TintAt > TimeSpan.Zero && now - TintAt <= FightRecorder.HpFresh;
}

/// <summary>The meter's once-a-second step (spec § C): the 전분 timer moves the record (a new one starts the boss damage over,
/// so it counts from the HP the record first saw), then the boss HP read adds to it. A read missed now and then (a flash behind
/// the see-through panel) keeps the last figures for up to <see cref="Hold"/>, so the meter doesn't flicker; a longer gap
/// (a cutscene, the inventory over it) clears them. Pure.</summary>
public static class MeterTracker
{
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(5);

    public static MeterStatus Step(MeterStatus s, (long Current, long Max)? hp, JeonbunReading? panel, bool panelFound, TimeSpan now, long shield = 0)
    {
        var clock = FightClock.Update(s.Clock, panel?.Timer, now);
        bool restart = clock.Fight != s.Clock.Fight;
        var boss = restart ? BossDamageState.None : s.Boss;
        var hpAt = hp is not null ? now : restart ? TimeSpan.Zero : s.HpAt;
        // Judged at the record's first 전분 read, not at its first boss read: a boss bar read late after a reset stays a mid-bar start.
        var late = restart ? null : s.Late;
        if (panel is not null)
        {
            late ??= Underway(panel);
            // A 00:00 read with no damage is still the prep phase (user, 2026-12-16): keep LastRead unset so WindowLinger.Waiting stays true.
            bool active = panel.Timer > 0 || panel.Damage > 0 || panel.Dps > 0;
            var lastRead = active ? now : restart ? TimeSpan.Zero : s.LastRead;
            return new(panel, BossDamage.Update(boss, hp, shield, late == true), clock, true, lastRead, hpAt) { Late = late };
        }
        bool held = s.Panel is not null && now - s.LastRead < Hold;
        return new(held || panelFound ? s.Panel : null, BossDamage.Update(boss, hp, shield, late == true), clock, held || panelFound, s.LastRead, hpAt) { Late = late };
    }

    /// <summary>The fight began before this record's first 전분 read (the app started or looked late, user 2026-12-03): the 전분
    /// shows damage and its timer is past the first seconds. A record that a 전분 reset starts reads it at 0-1 s, so a gate that starts
    /// mid-bar keeps counting from its first boss read.</summary>
    internal static bool Underway(JeonbunReading p) => p.Damage > 0 && p.Timer >= UnderwayAfter;

    const int UnderwayAfter = 5;   // seconds on the 전분 timer

    /// <summary>My figures for the party (id, name and party are the session's), or null while the panel isn't read.</summary>
    public static MeterSample? Mine(MeterStatus s, MeterRole role) =>
        s.Panel is not { } p ? null
        : new(0, "", 0, role, 1, p.Damage, p.Dps, p.Timer, !s.Clock.Frozen, s.Clock.Fight, BossDamage.Taken(s.Boss));
}
