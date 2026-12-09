namespace GaugeOverlay.Core.Domain;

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
}
