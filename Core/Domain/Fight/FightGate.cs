namespace GaugeOverlay.Core.Domain;

/// <summary>Whether the player is fighting, as far as the reads tell.</summary>
public enum FightState { Unknown, Fighting, Outside }

/// <summary>When autofit may show its card and change a size (user, 2026-11-24: only outside fights). A stopped 전분 also means a phase
/// change, so a size change waits for the boss to be gone (<see cref="RaidPresence.BossRecent"/>) too. Pure.</summary>
public static class FightGate
{
    /// <summary>How long the channel box's gold arrow says outside.</summary>
    static readonly TimeSpan OutFor = TimeSpan.FromSeconds(10);

    public static FightState Of(FightClockState clock, RaidPresence presence, TimeSpan now)
    {
        bool boss = presence.BossUp(now);
        if (boss || FightClock.Running(clock, now, boss)) return FightState.Fighting;
        bool stopped = clock.Timer is not null && clock.Frozen && now - clock.SeenAt <= FightClock.FreshFor;   // the 전분 on screen, standing still
        return stopped || Town(presence, now) ? FightState.Outside : FightState.Unknown;
    }

    /// <summary>The card shows whenever no fight runs (a stopped 전분, or no boss HP bar).</summary>
    public static bool MayShowCard(FightClockState clock, RaidPresence presence, TimeSpan now) => !FightClock.Running(clock, now, presence.BossUp(now));

    /// <summary>A size may change only with proof that no fight runs: no reads at all prove nothing.</summary>
    public static bool MayApplySize(FightClockState clock, RaidPresence presence, TimeSpan now) => Of(clock, presence, now) == FightState.Outside;

    /// <summary>HUD 크기 only on the channel box's gold arrow: a wrong HUD hides the boss bar, so "no boss" proves nothing.</summary>
    public static bool MayApplyHud(RaidPresence presence, TimeSpan now) => Town(presence, now);

    static bool Town(RaidPresence presence, TimeSpan now) => presence.OutSeen is { } o && now - o <= OutFor;
}
