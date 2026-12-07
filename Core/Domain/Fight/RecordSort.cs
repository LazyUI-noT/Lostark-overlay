namespace GaugeOverlay.Core.Domain;

/// <summary>The fights' order (user, 2026-12-07): 날짜순, 순서: DPS/찬조, 기여도 %, 전투력.</summary>
public enum RecordOrder { Date, Dps, Share, Power }

/// <summary>원정대 · 타임라인's sort buttons (roster-timeline.plan.md). Every order but <see cref="RecordOrder.Date"/> puts one role's
/// fights first (dealers unless the button was flipped), then within it the highest value first; a fight without the value
/// goes last in its role; ties, and 날짜순, newest first. Pure.</summary>
public static class RecordSort
{
    /// <summary>The fights in <paramref name="order"/>. <paramref name="isSupport"/>: the fight was played as a support (the role of
    /// its 직업각인, as the 조 · 숭조 · 찬조 tag decides it). <see cref="RecordOrder.Dps"/> sorts a dealer's fight by its DPS
    /// (<see cref="Timeline.MyDps"/>) and a support's by its 조력 share (<see cref="FightRecord.MyShare"/>, the value behind
    /// 조 · 숭조 · 찬조).</summary>
    public static List<T> Sort<T>(IEnumerable<T> fights, Func<T, FightRecord> record, RecordOrder order, bool supportFirst,
        Func<FightRecord, bool> isSupport)
    {
        var list = fights.Select(x => (Item: x, Record: record(x))).ToList();
        if (order == RecordOrder.Date) return [.. list.OrderByDescending(x => x.Record.StartedAt).Select(x => x.Item)];
        double? Value(FightRecord r, bool support) => order switch
        {
            RecordOrder.Dps => support ? r.MyShare : Timeline.MyDps(r),
            RecordOrder.Share => r.MyShare,
            _ => r.CombatPower,
        };
        return [.. list.Select(x => (x.Item, x.Record, Support: isSupport(x.Record)))
            .Select(x => (x.Item, x.Record, x.Support, Value: Value(x.Record, x.Support)))
            .OrderBy(x => x.Support != supportFirst)
            .ThenBy(x => x.Value is null)
            .ThenByDescending(x => x.Value ?? 0)
            .ThenByDescending(x => x.Record.StartedAt)
            .Select(x => x.Item)];
    }
}
