namespace GaugeOverlay.Core.Domain;

/// <summary>What 세팅 정보 remembers per game area (Geometry.ViewportKey; user, 2026-12-06): a read seen once stays green on the card, also
/// after a restart, until the fit or an in-game size (HUD, 버프, 타겟 UI 버프) changes, which the stamp holds. Not the 기능 맵's
/// <see cref="MapMemory"/>: the map keeps its own.</summary>
public sealed class CardSeen
{
    public string Stamp { get; set; } = "";
    public HashSet<string> Ids { get; set; } = [];
}

/// <summary>Pure rules for <see cref="CardSeen"/>.</summary>
public static class CardMemory
{
    /// <summary>The fit and the three sizes as set; null before the sizes are known (nothing is remembered then).</summary>
    public static string? Stamp(Fit? fit, SizeMarks? sizes) =>
        sizes is null ? null : $"{fit}|{sizes.Hud.Current}|{sizes.Buff.Current}|{sizes.Boss.Current}";

    /// <summary>Adds the readers read for certain now; another stamp starts the area afresh. True when it changed.</summary>
    public static bool Remember(Dictionary<string, CardSeen> seen, string area, string? stamp, IReadOnlyDictionary<string, Detection> live)
    {
        if (stamp is null) return false;
        var sure = live.Where(kv => kv.Value is { Mark: DetectMark.Concrete, Past: false }).Select(kv => kv.Key).ToList();
        var had = seen.GetValueOrDefault(area);
        if (had is not null && had.Stamp == stamp && sure.TrueForAll(had.Ids.Contains)) return false;
        if (had is null || had.Stamp != stamp)
        {
            if (sure.Count == 0 && had is null) return false;
            seen[area] = had = new CardSeen { Stamp = stamp };
        }
        had.Ids.UnionWith(sure);
        return true;
    }

    /// <summary>The readers remembered for the area under this stamp; none when the stamp changed or is unknown.</summary>
    public static IReadOnlySet<string> Seen(IReadOnlyDictionary<string, CardSeen> seen, string? area, string? stamp) =>
        area is not null && stamp is not null && seen.GetValueOrDefault(area) is { } c && c.Stamp == stamp ? c.Ids : new HashSet<string>();
}
