namespace GaugeOverlay.Core.Domain;

/// <summary>The timeline's 자동 비교 box of before <see cref="CompareMode"/> replaced it; still written for older versions
/// (<see cref="Settings.TimelineAuto"/>).</summary>
public enum AutoCompare { 끄기, 최근클리어, 최고DPS }

/// <summary>The timeline page's 비교 (user, 2026-12-08): the side list's buttons add fights of the opened one's raid to its
/// chart. One at a time unless 동시 비교 is on, then up to <see cref="MaxShown"/> fights on the chart in all. Pure.</summary>
public static class TimelineCompare
{
    /// <summary>Fights on one chart, the opened one included (user, 2026-12-08: 4 in total).</summary>
    public const int MaxShown = 4;

    /// <summary>비교 pressed on <paramref name="file"/>: a pressed one lets go; another joins, replacing the one before unless
    /// <paramref name="together"/> (동시 비교), the oldest dropping past <see cref="MaxShown"/>. A new list.</summary>
    public static List<string> Click(IReadOnlyList<string> compared, string file, bool together)
    {
        var list = compared.ToList();
        if (list.Remove(file)) return list;
        if (!together) list.Clear();
        list.Add(file);
        while (list.Count > MaxShown - 1) list.RemoveAt(0);
        return list;
    }

    /// <summary>동시 비교 turned off keeps the last one pressed; on keeps them all. A new list.</summary>
    public static List<string> Together(IReadOnlyList<string> compared, bool together) =>
        together || compared.Count <= 1 ? [.. compared] : [compared[^1]];

    /// <summary>The gold ring for <paramref name="opened"/> (user, 2026-12-15), from its character's fights
    /// <paramref name="mine"/> of the same raid · gate · difficulty: in 선택 the fight <paramref name="pick"/> (the meter's pick),
    /// else <see cref="MeterCompare.Best"/> of the clears. Never the opened fight or another file of its run; null when nothing
    /// fits. It only marks: 비교 stays the user's.</summary>
    public static string? Suggest((string File, FightRecord Record) opened, IReadOnlyList<(string File, FightRecord Record)> mine, CompareMode mode, string? pick)
    {
        var run = FightRegions.Chain(opened.Record, mine.Select(x => x.Record)).Select(f => f.StartedAt).ToHashSet();
        var others = mine.Where(x => x.File != opened.File && Timeline.SameRaid(opened.Record, x.Record) && !run.Contains(x.Record.StartedAt));
        if (mode == CompareMode.선택) return others.FirstOrDefault(x => x.File == pick).File;
        return MeterCompare.Best(others.Where(x => x.Record.Cleared == true).OrderByDescending(x => x.Record.StartedAt), mode)?.File;
    }

    /// <summary>How far the compared fight <paramref name="other"/> is from the opened one, for its locked copy (user, 2026-12-15):
    /// DPS only between two dealers or two supports, the time only between two clears (a wipe's length says nothing).
    /// <paramref name="openedTime"/> and <paramref name="otherTime"/>: the whole runs' lengths, as on the chart.</summary>
    public static FightGap Gap(FightRecord opened, FightRecord other, double openedTime, double otherTime) => new(
        SpanMath.IsSupport(opened, opened.Me) == SpanMath.IsSupport(other, other.Me) ? Timeline.MyDps(other) - Timeline.MyDps(opened) : null,
        opened.Cleared == true && other.Cleared == true ? (int)Math.Round(otherTime) - (int)Math.Round(openedTime) : null);
}

/// <summary>A compared fight against the opened one: how much higher its DPS is and how many seconds longer it took; null: not comparable.</summary>
public sealed record FightGap(double? Dps, int? Seconds)
{
    /// <summary>"+4.3억", "−4.3억"; null when not comparable.</summary>
    public string? DpsText => Dps is not { } d ? null : AmountText.Dps(Math.Abs(d)) is var size && size == AmountText.Dps(0) ? "DPS 같음" : (d > 0 ? "+" : "−") + size;

    /// <summary>"8초 느림", "8초 빠름"; null when not comparable.</summary>
    public string? TimeText => Seconds switch { null => null, 0 => "시간 같음", > 0 and var s => $"{s}초 느림", var s => $"{-s}초 빠름" };

    /// <summary>1 higher, −1 lower, 0 the same or not comparable: the DPS text's colour.</summary>
    public int Side => DpsText is null or "DPS 같음" ? 0 : Math.Sign(Dps!.Value);
}
