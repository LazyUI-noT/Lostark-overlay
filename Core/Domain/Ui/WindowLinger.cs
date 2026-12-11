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
    /// dungeon, it hides at once.
    /// In a dungeon it shows only once the stay is a confirmed dungeon (<see cref="Confirmed"/>) or the meter read in it: the
    /// in-game 전분 panel left open in town or the field starts a presence too, and must show neither the waiting screen nor an
    /// earlier fight's figures (user, 2026-12-11).</summary>
    public static bool MeterInUse(TimeSpan? lastRead, TimeSpan? dungeonRead, RaidPresence presence, TimeSpan now) =>
        presence.InDungeon(now) && (ThisStay(dungeonRead, presence) || ThisStay(lastRead, presence))
        || !(lastRead <= presence.OutSeen + RaidPresence.OutBlock) && InUse(lastRead, now);

    /// <summary>In a confirmed dungeon (<see cref="Confirmed"/>) with no meter read in this stay yet (the entrance, 전분 at --:--):
    /// the window says it waits instead of drawing figures, which would be an earlier fight's. Never in town or the field (user,
    /// 2026-12-11): the 전분 panel alone is no dungeon. At the entrance it waits from the first dungeon-name read (a few seconds,
    /// DungeonPace.Fast); before that the window stays hidden.</summary>
    public static bool Waiting(TimeSpan? lastRead, TimeSpan? dungeonRead, RaidPresence presence, TimeSpan now) =>
        Confirmed(dungeonRead, presence, now) && !ThisStay(lastRead, presence);

    /// <summary>In a dungeon whose name panel was read in this stay (<paramref name="dungeonRead"/>: the last step with
    /// a new Snapshot.Dungeon read, from <see cref="DungeonRead"/>). Held for the stay, so the panel forgotten in a long cutscene doesn't drop it.</summary>
    public static bool Confirmed(TimeSpan? dungeonRead, RaidPresence presence, TimeSpan now) =>
        presence.InDungeon(now) && ThisStay(dungeonRead, presence);

    /// <summary>The last dungeon-name read after this step: a new panel read is a new <see cref="DungeonInfo"/> instance (DungeonPanel.Next
    /// builds one per read), so only a changed reference counts. A panel the engine still remembers from the last stay (kept up to
    /// 60 s, Engine.DungeonForget) is the same instance and confirms no later stay, such as the 전분 opened in town.</summary>
    public static TimeSpan? DungeonRead(TimeSpan? last, DungeonInfo? was, DungeonInfo? now, TimeSpan t) =>
        now is not null && !ReferenceEquals(now, was) ? t : last;

    /// <summary>One step of the latch: the last read (<see cref="DungeonRead"/>) and the panel to compare the next step with. A step
    /// with no panel (no snapshot, the meter off, the panel forgotten) keeps the panel compared, so the engine's remembered one coming
    /// back is not taken for a new read (review, 2026-12-11). A new read is always a new instance, so keeping it never hides one.</summary>
    public static (TimeSpan? Read, DungeonInfo? Was) StepDungeon(TimeSpan? last, DungeonInfo? was, DungeonInfo? now, TimeSpan t) =>
        (DungeonRead(last, was, now, t), now ?? was);

    /// <summary>The dungeon-name read <see cref="MeterInUse"/>, <see cref="Waiting"/> and <see cref="Confirmed"/> go by. With no name read
    /// possible (<paramref name="nameReadable"/> false: Windows has no Korean OCR; the read has no switch of its own, it runs with the
    /// meter) the stay's start counts as one, so the old rule holds: shown and waiting from <see cref="RaidPresence.InDungeon"/> alone,
    /// the 전분 panel in town included (user, 2026-12-11).</summary>
    public static TimeSpan? NameRead(TimeSpan? dungeonRead, bool nameReadable, RaidPresence presence) =>
        nameReadable ? dungeonRead : presence.Since;

    static bool ThisStay(TimeSpan? at, RaidPresence presence) => at is { } t && presence.Since is { } since && t >= since;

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
