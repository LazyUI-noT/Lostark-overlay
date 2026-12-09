namespace GaugeOverlay.Core.Domain;

/// <summary>Which part of the snapshot a window draws (decisions L3-L5): the one check it redraws on. <see cref="Always"/>:
/// no check (yours, 버프, 게이지, party): every new snapshot draws.</summary>
public enum DrawnWindow { Always, Meter, Support, Debuffs, Judgment, Amsu, Ring, Raid, NonCombat, Durability }

public static class DrawnCheck
{
    /// <summary>The window draws exactly these fields of the snapshot (and the settings), so equal ones draw the same picture while
    /// nothing moves. A part that shows the time must set the moving flags. 미터기: App builds MeterView once per status, so it is
    /// compared by reference. 단심 and the ring on 레이드에서만 also redraw when where the player is changes.</summary>
    public static bool Same(DrawnWindow window, Snapshot a, Snapshot b, bool judgmentRaidOnly, bool ringRaidOnly) => window switch
    {
        DrawnWindow.Meter => ReferenceEquals(a.MeterView, b.MeterView),
        DrawnWindow.Support => ReferenceEquals(a.SupportBars, b.SupportBars),
        DrawnWindow.Debuffs => Equals(a.Debuffs, b.Debuffs),
        DrawnWindow.Judgment => Equals(a.Judgment, b.Judgment) && (!judgmentRaidOnly || SameAutoShown(a, b)),
        DrawnWindow.Amsu => Equals(a.Amsu, b.Amsu) && a.AmsuTimed == b.AmsuTimed,
        DrawnWindow.Ring => Equals(a.Ring, b.Ring) && Equals(a.RingCue, b.RingCue) && (!ringRaidOnly || SameAutoShown(a, b)),
        DrawnWindow.Raid => Equals(a.Raid, b.Raid),
        DrawnWindow.NonCombat => ReferenceEquals(a.NonCombat, b.NonCombat),
        DrawnWindow.Durability => a.Durability == b.Durability && a.DurabilityInBattle == b.DurabilityInBattle,
        _ => false,
    };

    /// <summary>A window on 자동 redraws when where the player is changes, or the tray's 자동 → 항상 test.</summary>
    static bool SameAutoShown(Snapshot a, Snapshot b) => Equals(a.Presence, b.Presence) && a.AutoAsAlways == b.AutoAsAlways;
}
