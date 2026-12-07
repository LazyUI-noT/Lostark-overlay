namespace GaugeOverlay.Core.Domain;

/// <summary>The meter's 비교 line (lostark-api.plan.md phase 6): a saved fight of the same raid (<see cref="Timeline.SameRaid"/>)
/// and character, its my-DPS drawn dashed under my live line on the same 전분 seconds. 자동 = the most recent, failed fights
/// included; 선택 = one picked with 「미터기 비교」, kept per character × raid (<see cref="Settings.MeterCompare"/>) until
/// 「자동으로」. Pure.</summary>
public static class MeterCompare
{
    public enum Kind { 자동, 선택 }

    /// <summary>The <see cref="Settings.MeterCompare"/> key of a character's raid.</summary>
    public static string Key(string character, string gate, string? difficulty) => $"{character}|{gate}|{difficulty}";

    /// <summary>The fight to compare with: <paramref name="chosen"/> (the one ticked 비교 in the list) while it is still a
    /// candidate, else the most recent one while 실시간 비교 is on (<paramref name="newest"/>, user 2026-12-06); null with no
    /// character, no gate or no candidate (then no line and no label).</summary>
    public static (string File, FightRecord Record, Kind How)? Pick(IReadOnlyList<(string File, FightRecord Record)> records,
        string? character, string? gate, string? difficulty, string? chosen, bool newest = true)
    {
        if (string.IsNullOrEmpty(character) || string.IsNullOrEmpty(gate)) return null;
        var candidates = records.Where(x => x.Record.Character == character && x.Record.Gate == gate && x.Record.Difficulty == difficulty).ToList();
        if (chosen is not null && candidates.FirstOrDefault(x => x.File == chosen) is { Record: not null } picked) return (picked.File, picked.Record, Kind.선택);
        if (!newest) return null;
        return candidates.OrderByDescending(x => x.Record.StartedAt).FirstOrDefault() is { Record: not null } last ? (last.File, last.Record, Kind.자동) : null;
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

    /// <summary>The file the meter compares with for <paramref name="r"/>'s character × gate × difficulty: its pick, else the
    /// newest while <paramref name="newest"/> (실시간 비교 on).</summary>
    public static string? InUse(IReadOnlyList<(string File, FightRecord Record)> records, IReadOnlyDictionary<string, string> picks, FightRecord r, bool newest = true) =>
        CanChoose(r) ? Pick(records, r.Character, r.Gate, r.Difficulty, picks.GetValueOrDefault(KeyOf(r)), newest)?.File : null;

    /// <summary>The list's 비교 clicked on <paramref name="row"/> (user, 2026-12-06: the per-row 실시간 비교 is gone; the fight
    /// ticked 비교 is the meter's pick for its character × raid, kept). <paramref name="compare"/>: the rows ticked for the
    /// timeline now; <paramref name="name"/>: the row's file in its store; <paramref name="pickedRow"/>: the row of the raid's
    /// saved pick when listed; <paramref name="canPick"/>: false for an imported or unsaved fight. A ticked row (in the list or
    /// the saved pick) is unticked and stops being the pick. An unticked one is added; with nothing ticked yet, the raid's pick
    /// joins it first (so the second tick opens the timeline as before), and with no pick listed it becomes the pick.</summary>
    public static (List<string> Compare, Dictionary<string, string> Picks) Click(IReadOnlyList<string> compare,
        IReadOnlyDictionary<string, string> picks, FightRecord r, string row, string name, string? pickedRow, bool canPick)
    {
        var list = compare.ToList();
        bool chosen = canPick && IsChosen(picks, r, name);
        if (list.Contains(row) || chosen)
        {
            list.Remove(row);
            return (list, chosen ? Auto(picks, r) : new(picks));
        }
        if (list.Count == 0 && pickedRow is not null && pickedRow != row) list.Add(pickedRow);
        list.Add(row);
        return (list, canPick && CanChoose(r) && pickedRow is null ? Choose(picks, r, name) : new(picks));
    }

    /// <summary>The raid's pick dropped, in a new map.</summary>
    public static Dictionary<string, string> Auto(IReadOnlyDictionary<string, string> picks, FightRecord r)
    {
        var next = new Dictionary<string, string>(picks);
        if (CanChoose(r)) next.Remove(KeyOf(r));
        return next;
    }

    /// <summary>The text beside the graph.</summary>
    public static string Label(Kind how) => $"비교 · {how}";
}

/// <summary>What the meter's graph draws for 비교: the saved fight's my-DPS and how it was picked.</summary>
public sealed record MeterGhost(IReadOnlyList<(TimeSpan At, long Dps)> Points, MeterCompare.Kind How);
