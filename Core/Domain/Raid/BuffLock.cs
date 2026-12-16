using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A level band: a fight whose entry item level is <paramref name="UpTo"/> or less is capped at <paramref name="Cap"/> %.</summary>
public sealed record BuffBand(int UpTo, int Cap);

/// <summary>The buff lock's caps (Profiles/raids.json "buffCaps"; user, 2026-11-13, numbers 2026-11-18): the first band a fight's entry level fits, else
/// <paramref name="Fallback"/> % (the top band). A gate's own "buffCap" goes over the bands. <paramref name="Unknown"/> %: a fight whose raid,
/// difficulty or level isn't known, or whose raid was picked by hand (레이드 수동; user, 2026-12-08: 90 / 85).</summary>
public sealed record BuffCapRules(int Fallback, IReadOnlyList<BuffBand> Bands, int Unknown = BuffCapRules.UnknownCap)
{
    public const int UnknownCap = 90;
    public static readonly BuffCapRules Default = new(95, []);
}

/// <summary>What the buff lock leaves of 버프 적용률 on this PC's screen (buff-lock.design.md; user, 2026-11-12): 공증 and 낙인 (its own
/// figure under the same cap, user 2026-11-15), shown
/// as "95+%" from 95% up; the cap is per fight since 2026-11-13 (<see cref="CapFor"/>: 90, 95 or no lock). The live buff bars, saved fights and what a party member sends stay complete.</summary>
public static class BuffLock
{
    /// <summary>The cap (0 → 1) on a locked PC for a fight in <paramref name="gate"/> at <paramref name="difficulty"/>: the gate's own
    /// cap for it, else the band of its entry level (싱글 and 매칭 use 노말's); not known: the rules' Unknown; null: no lock in it.</summary>
    public static double? CapFor(RaidGate? gate, string? difficulty, BuffCapRules rules)
    {
        if (gate is null || difficulty is null) return rules.Unknown / 100.0;
        if (gate.BuffCaps.TryGetValue(difficulty, out var own) && own is null or (> 0 and <= 100)) return own / 100.0;   // else: a bad value, the bands
        string levelKey = difficulty is "싱글" or "매칭" ? "노말" : difficulty;
        if (!gate.Levels.TryGetValue(levelKey, out var level)) return rules.Unknown / 100.0;
        return (rules.Bands.OrderBy(b => b.UpTo).FirstOrDefault(b => level <= b.UpTo)?.Cap ?? rules.Fallback) / 100.0;
    }

    /// <summary>A locked fight's 아덴 피증 and 초각스 피증 lines show this long after the fight's end, so it can't be checked between tries.</summary>
    public static readonly TimeSpan AdenAfter = TimeSpan.FromMinutes(10);

    /// <summary>The cap for a fight: the rules' Unknown when the raid was picked by hand (<paramref name="byHand"/>, 레이드 수동; user,
    /// 2026-12-08), else its gate and difficulty by the boss's exact max HP, else <paramref name="named"/> (recognised by name) at the dungeon
    /// panel's <paramref name="difficulty"/>.</summary>
    public static double? CapFor(IReadOnlyList<RaidGate> gates, BuffCapRules rules, long? bossMax, RaidGate? named, string? difficulty, bool byHand = false) =>
        byHand ? rules.Unknown / 100.0
        : RaidData.ByHp(gates, bossMax) is { } byHp ? CapFor(byHp.Gate, byHp.Difficulty, rules) : CapFor(named, difficulty, rules);

    /// <summary>How far 공증's cap sits under the fight's cap, which is 낙인's (user, 2026-12-08: 95 / 90 from entry level 1740, 90 / 85 under it).</summary>
    public const double AttackBelowBrand = 0.05;

    /// <summary>The cap of <paramref name="kind"/>'s figure and bar in a fight capped at <paramref name="cap"/> (null: unlocked): 공증
    /// <see cref="AttackBelowBrand"/> under it, the rest at it.</summary>
    public static double? CapOf(BuffKind kind, double? cap) =>
        cap is { } c && kind == BuffKind.공증 ? Math.Round(Math.Max(0, c - AttackBelowBrand), 6) : cap;

    /// <summary>A share as the label shows it: "95+%" once it would read the <paramref name="cap"/> (here 95%) or more; null: unlocked.</summary>
    public static string Figure(double share, double? cap)
    {
        double percent = Math.Round(Math.Clamp(share, 0, 1) * 100, MidpointRounding.AwayFromZero);   // as "{x:0}" rounds
        return cap is { } c && percent >= Math.Round(c * 100) ? $"{c * 100:0}+%" : $"{percent:0}%";
    }

    /// <summary>A bar's filled part, 0 → 1; locked it stops at the <paramref name="cap"/>.</summary>
    public static double Bar(double share, double? cap) => Math.Min(Math.Clamp(share, 0, 1), cap ?? 1);

    /// <summary>The kinds 버프 적용률 counts, in its rows' order (MeterHistory's lists); locked, the ones kept.</summary>
    public static IReadOnlyList<BuffKind> MeterKinds(bool locked) => locked ? Kept : Counted;

    /// <summary>The rows the meter draws, as indices into <see cref="MeterKinds"/>(locked) and the view's buff lists: the
    /// <paramref name="ticked"/> ones (<see cref="MeterSettings.RowTicked"/>). The tick starts no read; 낙인's is its own switch
    /// (<see cref="MeterSettings.BrandRead"/>).</summary>
    public static IReadOnlyList<int> MeterRows(bool locked, Func<BuffKind, bool> ticked) =>
        [.. MeterKinds(locked).Select((k, i) => (k, i)).Where(p => ticked(p.k)).Select(p => p.i)];

    static readonly BuffKind[] Counted = [BuffKind.공증, BuffKind.아덴피증, BuffKind.초각스피증, BuffKind.낙인];
    static readonly BuffKind[] Kept = [BuffKind.공증, BuffKind.낙인];

    /// <summary>The meter's buff rows cut to <see cref="MeterKinds"/>(locked) and marked with the cap; null: unlocked.</summary>
    public static MeterView Apply(MeterView v, double? cap) => cap is null ? v : v with
    {
        BuffCap = cap,
        BuffCover = KeptOf(v.BuffCover),
        BuffParty = KeptOf(v.BuffParty),
        BuffSplit = KeptOf(v.BuffSplit),
        BuffTime = KeptOf(v.BuffTime),
    };

    static List<T>? KeptOf<T>(IReadOnlyList<T>? rows) =>
        rows is null ? null : [.. rows.Where((_, i) => i < Counted.Length && Kept.Contains(Counted[i]))];

    /// <summary>Whether a buff's line (and its hover tag) is drawn for <paramref name="r"/> at <paramref name="now"/> (local, as
    /// <see cref="FightRecord.StartedAt"/>).</summary>
    public static bool LineShown(BuffKind kind, bool locked, FightRecord r, DateTime now) => !locked || kind switch
    {
        BuffKind.공증 or BuffKind.낙인 => true,
        BuffKind.아덴피증 or BuffKind.초각스피증 => now >= r.StartedAt.AddSeconds(r.Duration) + AdenAfter,
        _ => false,
    };

    /// <summary>Locked, only 공증 and 낙인 keep a % (capped by <see cref="Figure"/>).</summary>
    public static bool PercentShown(BuffKind kind, bool locked) => !locked || Kept.Contains(kind);
}
