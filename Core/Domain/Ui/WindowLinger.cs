namespace GaugeOverlay.Core.Domain;

/// <summary>When the DPS 미터기 and the 줄 수 창 show (user, 2026-11-01): they read all the time, but show only from a read (boss
/// HP or the 전분 panel; a boss bar count) until <see cref="For"/> after the last one, so a cutscene doesn't blink them out.
/// 편집 모드 and 설정 show them regardless (App). Pure.</summary>
public static class WindowLinger
{
    public static readonly TimeSpan For = TimeSpan.FromSeconds(10);

    /// <summary>Whether a window last read at <paramref name="lastRead"/> (null: never) shows at <paramref name="now"/>.</summary>
    public static bool InUse(TimeSpan? lastRead, TimeSpan now) => lastRead is { } t && now - t <= For;

    /// <summary>The DPS 미터기 window: on while the player is in a dungeon (<paramref name="presence"/>: the in-game meter or a
    /// boss bar seen), from the entrance on, waiting until the first hit (<see cref="Waiting"/>; support-hp.plan.md item 9, user
    /// 2026-11-23), so a long phase change or cutscene doesn't hide it either. Outside, from a read (a boss hit) until
    /// <see cref="For"/> after the last. A read from before the channel box's gold arrow, or from within
    /// <see cref="RaidPresence.OutBlock"/> after it (the last frames inside), shows nothing (channel-cue.plan.md): out of the
    /// dungeon, it hides at once.</summary>
    public static bool MeterInUse(TimeSpan? lastRead, RaidPresence presence, TimeSpan now) =>
        presence.InDungeon(now) || !(lastRead <= presence.OutSeen + RaidPresence.OutBlock) && InUse(lastRead, now);

    /// <summary>In a dungeon with no meter read in this stay yet (the entrance, 전분 at --:--): the window says it waits instead
    /// of drawing figures, which would be an earlier fight's.</summary>
    public static bool Waiting(TimeSpan? lastRead, RaidPresence presence, TimeSpan now) =>
        presence.InDungeon(now) && !(lastRead is { } r && presence.Since is { } since && r >= since);
    /// <summary>The last read after this step.</summary>
    public static TimeSpan? Seen(TimeSpan? lastRead, bool readNow, TimeSpan now) => readNow ? now : lastRead;

    /// <summary>The meter stopped showing because its linger ran out (it fades, overlay-motion.plan.md), not because its source
    /// went: no read at all (the meter off), or the channel box's gold arrow after the last read (out of the dungeon).</summary>
    public static bool LingerEnded(TimeSpan? lastRead, RaidPresence presence) =>
        lastRead is not null && !(lastRead <= presence.OutSeen + RaidPresence.OutBlock);

    /// <summary>The meter's last read: the later of its 전분 panel and boss HP reads (null: neither yet).</summary>
    public static TimeSpan? LastRead(MeterStatus? status)
    {
        if (status is null) return null;
        var t = status.LastRead > status.HpAt ? status.LastRead : status.HpAt;
        return t > TimeSpan.Zero ? t : null;
    }
}
