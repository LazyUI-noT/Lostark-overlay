namespace GaugeOverlay.Core.Domain;

/// <summary>기능 맵's memory (auto-fit.plan.md, phase 3; user, 2026-11-24): a reader that worked once on a game area stays lit from then on,
/// until a read that should work fails or a game size no longer matches. Only the map and its chips: the 감지 page keeps the live marks. Pure.</summary>
public static class MapMemory
{
    /// <summary>Adds the readers ✓ now on <paramref name="area"/> (Geometry.ViewportKey); true when one is new.</summary>
    public static bool Remember(Dictionary<string, HashSet<string>> seen, string area, IReadOnlyDictionary<string, Detection> live)
    {
        var sure = live.Where(kv => kv.Value is { Mark: DetectMark.Concrete, Past: false }).Select(kv => kv.Key)
            .Where(id => seen.GetValueOrDefault(area)?.Contains(id) != true).ToList();
        if (sure.Count == 0) return false;
        if (!seen.TryGetValue(area, out var ids)) seen[area] = ids = [];
        ids.UnionWith(sure);
        return true;
    }

    /// <summary>The readers remembered for <paramref name="area"/>; with no game on screen (null), those of any area.</summary>
    public static IReadOnlySet<string> Seen(IReadOnlyDictionary<string, HashSet<string>> seen, string? area) =>
        area is null ? seen.Values.SelectMany(ids => ids).ToHashSet() : seen.GetValueOrDefault(area) ?? [];

    /// <summary>Whether a remembered reader is on with no game to ask (콘텐츠 인식 has no switch of its own: the meter's; 파티 창
    /// 읽기 is always on, user 2026-11-29).</summary>
    public static bool On(Settings s, string id) => id switch
    {
        "dungeon" => s.Meter.On,
        "partypanel" => true,
        _ => FeatureMap.State(s, id) != BoxState.Off,
    };

    /// <summary>The marks the map shows: a reader still looking (?) that worked before is ✓ from the past, one whose game size is ✗ is !.
    /// A ✓ or ! read now stays as it is. With no game running (<paramref name="live"/> empty) the remembered readers that are
    /// <paramref name="on"/> light; a reader that is off never does.</summary>
    public static IReadOnlyDictionary<string, Detection> Board(IReadOnlyDictionary<string, Detection> live, IReadOnlySet<string> seen, SizeMarks? sizes, Func<string, bool> on)
    {
        if (live.Count == 0) return seen.Where(on).ToDictionary(id => id, _ => new Detection(DetectMark.Concrete, TimeSpan.Zero, Past: true));
        return live.ToDictionary(kv => kv.Key, kv => kv.Value.Mark != DetectMark.Waiting ? kv.Value
            : Misfit(kv.Key, sizes) is { } why ? kv.Value with { Mark = DetectMark.Failed, Why = why }
            : seen.Contains(kv.Key) ? kv.Value with { Mark = DetectMark.Concrete, Past = true }
            : kv.Value);
    }

    /// <summary>Why <paramref name="id"/> can't read: the game size it is placed by looks different on screen; null when none does.</summary>
    static string? Misfit(string id, SizeMarks? sizes)
    {
        (GameSize Size, string Name)? placed = id switch
        {
            "skill" or "aden" => (GameSize.Hud, "HUD 크기"),
            "buff" or "judg" => (GameSize.Buff, "버프 크기"),
            "amsu" => (GameSize.Boss, "타겟 UI 버프 크기"),
            _ => null,
        };
        if (placed is not { } p || sizes?[p.Size] is not { Mark: SizeMark.Wrong } s) return null;
        return s.Rival is { } r ? $"{p.Name}가 게임과 다릅니다. 게임 화면은 {r}%로 보입니다. 인게임 설정에서 맞추세요."
            : $"{p.Name}가 게임과 다릅니다. 인게임 설정에서 맞추세요.";
    }
}
