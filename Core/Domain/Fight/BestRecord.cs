namespace GaugeOverlay.Core.Domain;

/// <summary>A character's highest-DPS clear of one raid · gate · difficulty, as the user last knew it (Settings.SeenBests).</summary>
public sealed record SeenBest(DateTime StartedAt, double Dps);

/// <summary>A clear that beat the one the user knew. <paramref name="OldFile"/>: the beaten fight's file, null when it is no longer
/// saved (then only its DPS is left; user, 2026-12-15: the old record is not kept for this).</summary>
public sealed record BestChange(string Key, string Character, string Gate, string? Difficulty, string File, DateTime At, double Dps, SeenBest Old, string? OldFile)
{
    /// <summary>One change's identity: a still newer best is another one.</summary>
    public string Id => $"{Key}@{At.Ticks}";

    /// <summary>"69.8억 → 73.2억"; one number when both round to the same.</summary>
    public string Amounts => AmountText.Dps(Old.Dps) is var was && AmountText.Dps(Dps) is var now && was == now ? now : $"{was} → {now}";
}

/// <summary>최고 DPS 기록 바뀜 (user, 2026-12-15): a new highest-DPS clear, whatever 자동 비교 is set to. Worked out from the saved fights
/// and what was last seen, so a result settled to 실패 or a deleted fight takes its change back by itself. Pure.</summary>
public static class BestRecord
{
    /// <summary>The changes not seen yet (newest first) and the seen bests brought up to date, a new map. A raid's first clear is what
    /// there is to beat, not a change. A seen fight that is gone and not beaten lets the best one left take its place, but not while
    /// a file couldn't be read (<paramref name="skipped"/>): it may be that one, and would come back as a new best.</summary>
    public static (Dictionary<string, SeenBest> Seen, IReadOnlyList<BestChange> Changes) Step(
        IReadOnlyDictionary<string, SeenBest>? seen, IReadOnlyList<(string File, FightRecord Record)> fights, bool skipped = false)
    {
        var next = skipped && seen is not null ? new Dictionary<string, SeenBest>(seen) : [];
        var changes = new List<BestChange>();
        var clears = fights.Where(x => x.Record.Cleared == true && MeterCompare.CanChoose(x.Record))
            .Select(x => (x.File, x.Record, Dps: Timeline.MyDps(x.Record) ?? 0)).Where(x => x.Dps > 0);
        foreach (var raid in clears.GroupBy(x => MeterCompare.Key(x.Record.Character!, x.Record.Gate!, x.Record.Difficulty)))
        {
            var best = raid.OrderByDescending(x => x.Dps).ThenBy(x => x.Record.StartedAt).First();   // of two alike the older keeps the place
            var known = seen?.GetValueOrDefault(raid.Key);
            var old = known is null ? default : raid.FirstOrDefault(x => x.Record.StartedAt == known.StartedAt);
            if (old.File is not null) known = known! with { Dps = old.Dps };   // its figures as they are now: a part joined to it, an edit
            if (skipped && known is not null && old.File is null && best.Dps <= known.Dps) continue;
            if (known is null || known.StartedAt == best.Record.StartedAt || best.Dps <= known.Dps)
            {
                next[raid.Key] = new(best.Record.StartedAt, best.Dps);
                continue;
            }
            next[raid.Key] = known;
            changes.Add(new(raid.Key, best.Record.Character!, best.Record.Gate!, best.Record.Difficulty, best.File, best.Record.StartedAt, best.Dps, known, old.File));
        }
        return (next, [.. changes.OrderByDescending(c => c.At)]);
    }

    /// <summary>The user opened the new record or closed its line: it is the one to beat now. A new map.</summary>
    public static Dictionary<string, SeenBest> Seen(IReadOnlyDictionary<string, SeenBest>? seen, BestChange change) =>
        new(seen ?? new Dictionary<string, SeenBest>()) { [change.Key] = new(change.At, change.Dps) };

    /// <summary>Whether the two maps say the same.</summary>
    public static bool Same(IReadOnlyDictionary<string, SeenBest>? a, IReadOnlyDictionary<string, SeenBest> b) =>
        a is not null && a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var other) && other == p.Value);
}
