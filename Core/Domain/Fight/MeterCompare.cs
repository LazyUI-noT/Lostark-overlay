namespace GaugeOverlay.Core.Domain;

/// <summary>Which saved fight is compared with (user, 2026-12-15), one for all: per character × raid · gate · difficulty, the
/// newest clear (최근), the clear with the highest DPS (최고DPS), or the one the user pressed (선택,
/// <see cref="Settings.MeterCompare"/>).</summary>
public enum CompareMode { 최근, 최고DPS, 선택 }

/// <summary>The meter's 비교 line (lostark-api.plan.md phase 6): a saved fight of the same raid (<see cref="Timeline.SameRaid"/>)
/// and character, its my-DPS drawn dashed under my live line on the same 전분 seconds. Which one is the
/// <see cref="CompareMode"/>'s; the list's gold icon, the timeline's ★ and its gold ring follow the same choice. Pure.</summary>
public static class MeterCompare
{
    /// <summary>The <see cref="Settings.MeterCompare"/> key of a character's raid.</summary>
    public static string Key(string character, string gate, string? difficulty) => $"{character}|{gate}|{difficulty}";

    /// <summary>The fight to compare with: in 선택 <paramref name="chosen"/> (the one pressed) while it is still a candidate, else
    /// the <see cref="Best{T}"/> clear; null with no character, no gate or nothing that fits (then no line and no label).</summary>
    public static (string File, FightRecord Record)? Pick(IReadOnlyList<(string File, FightRecord Record)> records,
        string? character, string? gate, string? difficulty, string? chosen, CompareMode mode)
    {
        if (string.IsNullOrEmpty(character) || string.IsNullOrEmpty(gate)) return null;
        var candidates = records.Where(x => x.Record.Character == character && x.Record.Gate == gate && x.Record.Difficulty == difficulty);
        if (mode != CompareMode.선택)
            return Best(candidates.Where(x => x.Record.Cleared == true).OrderByDescending(x => x.Record.StartedAt), mode);
        return candidates.FirstOrDefault(x => x.File == chosen) is { Record: not null } picked ? picked : null;
    }

    /// <summary>A 자동 choice among clears given newest first: the first (최근), or the one where my DPS ended highest (최고DPS,
    /// the newer of two alike; a fight without my figures is none).</summary>
    internal static (string File, FightRecord Record)? Best(IOrderedEnumerable<(string File, FightRecord Record)> clears, CompareMode mode)
    {
        var best = mode == CompareMode.최고DPS
            ? clears.Select(x => (Fight: x, Dps: Timeline.MyDps(x.Record))).Where(x => x.Dps is not null).OrderByDescending(x => x.Dps).Select(x => x.Fight)   // stable: the newer first
            : clears.AsEnumerable();
        return best.FirstOrDefault() is { Record: not null } found ? found : null;
    }

    /// <summary>My DPS per 전분 second in <paramref name="r"/>, in time order: the samples are on the 전분 timer, as the live graph.</summary>
    public static IReadOnlyList<(TimeSpan At, long Dps)> Ghost(FightRecord r) =>
        [.. r.Samples.Where(s => s.Name == r.Me).OrderBy(s => s.T).Select(s => (TimeSpan.FromSeconds(s.T), s.Dps))];

    /// <summary>How long 비교 keeps the last raid known while the live one isn't (the boss bar's max missing a few reads).</summary>
    public static readonly TimeSpan RaidHold = TimeSpan.FromSeconds(10);

    /// <summary>The raid 비교 compares with at <paramref name="now"/>: <paramref name="live"/> when its gate is known, else the one
    /// <paramref name="held"/> for up to <see cref="RaidHold"/> after it was last known (a max that misses a read re-keyed 비교,
    /// cleared its line and read every record again: 구원의 종탑, 2026-12-04). Gives the hold to pass next time.</summary>
    public static ((string? Gate, string? Difficulty) Raid, (string Gate, string? Difficulty, TimeSpan At)? Held) Hold(
        (string? Gate, string? Difficulty) live, (string Gate, string? Difficulty, TimeSpan At)? held, TimeSpan now)
    {
        if (live.Gate is { } gate) return (live, (gate, live.Difficulty, now));
        if (held is { } h && now - h.At <= RaidHold) return ((h.Gate, h.Difficulty), held);
        return (live, null);
    }

    /// <summary>A fight 비교 can pick for the meter: one with its character and gate known.</summary>
    public static bool CanChoose(FightRecord r) => !string.IsNullOrEmpty(r.Character) && !string.IsNullOrEmpty(r.Gate);

    static string KeyOf(FightRecord r) => Key(r.Character!, r.Gate!, r.Difficulty);

    /// <summary>Whether <paramref name="file"/> is the fight picked for its character's raid.</summary>
    public static bool IsChosen(IReadOnlyDictionary<string, string> picks, FightRecord r, string file) =>
        CanChoose(r) && picks.TryGetValue(KeyOf(r), out var f) && f == file;

    /// <summary><paramref name="file"/> picked for its character's raid, in a new map.</summary>
    public static Dictionary<string, string> Choose(IReadOnlyDictionary<string, string> picks, FightRecord r, string file) =>
        new(picks) { [KeyOf(r)] = file };

    /// <summary>Every file of <paramref name="records"/> (one store's) the meter would compare with now, one per character × gate ×
    /// difficulty at most.</summary>
    public static IReadOnlySet<string> InUse(IReadOnlyList<(string File, FightRecord Record)> records, IReadOnlyDictionary<string, string> picks, CompareMode mode) =>
        records.Where(x => CanChoose(x.Record)).GroupBy(x => (x.Record.Character!, x.Record.Gate!, x.Record.Difficulty))
            .Select(g => Pick([.. g], g.Key.Item1, g.Key.Item2, g.Key.Difficulty, picks.GetValueOrDefault(Key(g.Key.Item1, g.Key.Item2, g.Key.Difficulty)), mode)?.File)
            .OfType<string>().ToHashSet();

    /// <summary>The list's compare icon pressed on a fight: during a 자동 choice it turns to 선택 with that fight; in 선택 it is
    /// <see cref="Toggle"/>. A fight without its character or gate changes nothing.</summary>
    public static (CompareMode Mode, Dictionary<string, string> Picks) Press(CompareMode mode, IReadOnlyDictionary<string, string> picks, FightRecord r, string name) =>
        !CanChoose(r) ? (mode, new(picks))
        : mode == CompareMode.선택 ? (mode, Toggle(picks, r, name))
        : (CompareMode.선택, Choose(picks, r, name));

    /// <summary>A press in 선택 (user, 2026-12-08: the list's tick is the meter's pick only; timeline
    /// 비교 lives on the timeline page): the picked fight lets go, another becomes its character × raid's pick, in a new map.
    /// <paramref name="name"/>: the fight's file in its store.</summary>
    public static Dictionary<string, string> Toggle(IReadOnlyDictionary<string, string> picks, FightRecord r, string name) =>
        IsChosen(picks, r, name) ? Auto(picks, r) : CanChoose(r) ? Choose(picks, r, name) : new(picks);

    /// <summary>A saved fight written anew under another file name (편집): a pick on it follows while it is of the same character and
    /// raid. A new map.</summary>
    public static Dictionary<string, string> Renamed(IReadOnlyDictionary<string, string> picks, FightRecord before, string oldName, FightRecord after, string newName) =>
        IsChosen(picks, before, oldName) && CanChoose(after) && KeyOf(after) == KeyOf(before) ? Choose(picks, after, newName) : new(picks);

    /// <summary>The raid's pick dropped, in a new map.</summary>
    public static Dictionary<string, string> Auto(IReadOnlyDictionary<string, string> picks, FightRecord r)
    {
        var next = new Dictionary<string, string>(picks);
        if (CanChoose(r)) next.Remove(KeyOf(r));
        return next;
    }

    /// <summary>The text beside the graph.</summary>
    public static string Label(CompareMode how) => $"비교 · {(how == CompareMode.최고DPS ? "최고 DPS" : how.ToString())}";
}

/// <summary>What the meter's graph draws for 비교: the saved fight's my-DPS and how it was picked.</summary>
public sealed record MeterGhost(IReadOnlyList<(TimeSpan At, long Dps)> Points, CompareMode How);
