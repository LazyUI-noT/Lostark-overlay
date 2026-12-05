using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>The last saved fight, waiting for the next 전분 record's boss to say 클리어 / 실패: a fight ended by a new record
/// (<see cref="NextRecord"/> set), or one saved as 클리어 (<see cref="NextRecord"/> null: the first record after
/// <see cref="EndedRecord"/>), so a wipe under the kill line turns 실패 when the same boss comes again (user, 2026-11-11).</summary>
public sealed record ToSettle(FightRecord Fight, int? NextRecord, int EndedRecord);

/// <summary>When a saved fight's verdict is waited for, dropped and given (전투 기록, ecc-audit fix 9). Pure; the file is App's.</summary>
public static class FightSettle
{
    /// <summary>What a fight that just ended waits for; null: its result stands. <paramref name="record"/>: the 전분 record now.</summary>
    public static ToSettle? After(FightRecord fight, bool restarted, int record) =>
        restarted ? new(fight, record, record) : fight.Cleared == true ? new(fight, null, record) : null;

    /// <summary>One read: what goes on waiting (null: dropped or judged) and whether the new boss judges it now. Dropped on
    /// leaving the dungeon or when a later record shows up. Not judged until the new boss has taken damage
    /// (<paramref name="bossHit"/>: the last boss's bar may still be read while the gate changes) and the fight is saved.</summary>
    public static (ToSettle? Next, bool Judge) Step(ToSettle s, bool inDungeon, int record, bool bossHit, bool saved)
    {
        if (!inDungeon) return (null, false);
        if (s.NextRecord is null)
        {
            if (record == s.EndedRecord) return (s, false);   // still the fight's own record
            s = s with { NextRecord = record };
        }
        if (record != s.NextRecord) return (null, false);
        return bossHit && saved ? (null, true) : (s, false);
    }

    /// <summary>The fight's new result by the next record's boss, null when it can't say or the result stands. By the new boss's
    /// max HP only: the recognised gate name still holds the last boss until the new name is read.</summary>
    public static bool? Change(FightRecord fight, long nextMax, IReadOnlyList<RaidGate> gates) =>
        FightVerdict.ByNext(fight, nextMax, null, gates) is { } cleared && cleared != fight.Cleared ? cleared : null;
}
