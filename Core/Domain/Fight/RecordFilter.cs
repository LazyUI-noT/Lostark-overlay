using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A raid filter chip: its key (a 숙제 raid's id, a content name, or <see cref="RecordFilter.Other"/>), its name and its fights.</summary>
public sealed record RaidChip(string Key, string Name, int Count);

/// <summary>The 전투 기록 list's raid filter (user, 2026-12-07; it replaced the 관문 · 난이도 filter of 2026-12-06). Null: 모든 레이드. Pure.</summary>
public static class RecordFilter
{
    /// <summary>The chip of fights saved with no gate or content name.</summary>
    public const string Other = "기타";

    /// <summary>The raid filter (user, 2026-12-07, roster-timeline.plan.md): the raids among <paramref name="fights"/> with their counts,
    /// 숙제 raids in <see cref="RaidOrder.Raids"/> order (<paramref name="userOrder"/> first, else highest entry level first), then
    /// other content by its name in the order it first shows, then <see cref="Other"/>.</summary>
    public static IReadOnlyList<RaidChip> Raids<T>(IEnumerable<T> fights, Func<T, FightRecord> record, IReadOnlyList<RaidGate> gates,
        IReadOnlyList<HomeworkRaid> raids, IReadOnlyList<string>? userOrder = null)
    {
        var keys = fights.Select(x => Key(record(x), gates, raids)).ToList();
        var counts = keys.GroupBy(k => k.Key).ToDictionary(g => g.Key, g => (g.First().Name, Count: g.Count()));
        var chips = RaidOrder.Raids(raids, userOrder ?? []).Where(r => counts.ContainsKey(r.Id)).Select(r => new RaidChip(r.Id, r.Name, counts[r.Id].Count)).ToList();
        var known = raids.Select(r => r.Id).ToHashSet();
        chips.AddRange(keys.Select(k => k.Key).Distinct().Where(k => !known.Contains(k) && k != Other).Select(k => new RaidChip(k, counts[k].Name, counts[k].Count)));
        if (counts.TryGetValue(Other, out var other)) chips.Add(new RaidChip(Other, Other, other.Count));
        return chips;
    }

    /// <summary>The fights of the chip <paramref name="raid"/> (<see cref="RaidChip.Key"/>), any difficulty and gate; null: all.</summary>
    public static List<T> ByRaid<T>(IEnumerable<T> fights, Func<T, FightRecord> record, IReadOnlyList<RaidGate> gates,
        IReadOnlyList<HomeworkRaid> raids, string? raid) =>
        raid is null ? [.. fights] : [.. fights.Where(x => Key(record(x), gates, raids).Key == raid)];

    /// <summary>A fight's chip: the 숙제 raid its gate belongs to (<see cref="RaidOrder.Of"/>), else its gate's content in
    /// raids.json, else the name it was saved with; <see cref="Other"/> without one.</summary>
    public static (string Key, string Name) Key(FightRecord r, IReadOnlyList<RaidGate> gates, IReadOnlyList<HomeworkRaid> raids)
    {
        if (string.IsNullOrWhiteSpace(r.Gate)) return (Other, Other);
        if (RaidOrder.Of(r.Gate, gates, raids) is { } at) return (at.Raid.Id, at.Raid.Name);
        string name = gates.FirstOrDefault(g => RaidData.Label(g) == r.Gate)?.Raid ?? r.Gate;
        return (name, name);
    }
}
