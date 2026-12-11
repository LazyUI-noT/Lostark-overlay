using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A shield the bar shows but the app can't read (구원의 종탑 1관문, user 2026-12-09: precalculated, not read): the bar
/// turns white and its digits don't read (BossDigits.WhiteBar), so the read stands in from the gate's shield rule. The shield is a
/// share of the max (<see cref="GateShield.Lines"/> of the gate's <see cref="RaidGate.Lines"/> bars: 13 of 200 showed as
/// +74,251,160,527 on 1,142,325,546,571, exact), over the HP last read, which the shield holds still. BossDamage takes its appearing
/// as a rise; the bar's "X n" line count lowers it as it breaks (ShieldWatch.StandIn), and the bar's next read without it ends it.
/// Pure.</summary>
public static class ShieldStandIn
{
    /// <summary>Bars between the rule's count and the bar's: the shield comes as the bar crosses it (91 → 90.1 bars in the clip).</summary>
    public const int Near = 2;

    /// <summary>The shield left when the bar shows <paramref name="count"/> lines over <paramref name="current"/> HP: the middle
    /// of the count's line, less the HP, held to [0, <paramref name="full"/>].</summary>
    public static long FromCount(int count, long current, long max, int lines, long full) =>
        (long)Int128.Clamp((Int128)(2 * count + 1) * max / (2 * lines) - current, 0, full);

    /// <summary>The shield the gate puts on a bar of <paramref name="max"/> at <paramref name="current"/>, with its rule: the rule
    /// whose bar count is within <see cref="Near"/> of the bar's, else the nearest rule that holds at any bar count
    /// (<see cref="GateShield.AnyBar"/>), or null (no such rule, or no bar count for the gate).</summary>
    public static (GateShield Rule, long Shield)? Of(RaidGate? gate, long current, long max)
    {
        if (gate is not { Lines: int lines and > 0 } || gate.Shields.Count == 0 || max <= 0 || current < 0 || current > max) return null;
        long at = (long)Math.Ceiling((double)current * lines / max);
        var near = gate.Shields.MinBy(s => Math.Abs(s.At - at))!;
        var rule = Math.Abs(near.At - at) <= Near ? near : gate.Shields.Where(s => s.AnyBar).MinBy(s => Math.Abs(s.At - at));
        return rule is null ? null : (rule, (long)((Int128)rule.Lines * max / lines));
    }
}

/// <summary>The stand-in over a fight (one per boss bar; reset with it): the last real HP read (<see cref="Base"/>, with its time),
/// the rule standing in now, and the rules already spent: each stands in once a fight, so a later white flash or misread adds no
/// second shield. A stand-in starts only on a base read within <see cref="Fresh"/> (the cutscene before the 종탑 shield hides the bar
/// for about 8 s) and goes on while the bar stays white; the bar's next real read spends it.</summary>
public sealed record ShieldWatch((long Current, long Max, TimeSpan At)? Base, GateShield? Active, IReadOnlySet<GateShield> Spent)
{
    /// <summary>The shield left on the stand-in going on: the rule's whole shield, then lowered by each bar count read (option B,
    /// user 2026-12-10: the shield is boss HP and drains on the timeline). Never rises within one shield.</summary>
    public long Left { get; init; }

    public static readonly ShieldWatch None = new(null, null, new HashSet<GateShield>());
    public static readonly TimeSpan Fresh = TimeSpan.FromSeconds(20);

    /// <summary>A real read, checked against the fight (BossHpFight; never a stand-in): the base, and a stand-in going on is spent.</summary>
    public ShieldWatch Saw(long current, long max, TimeSpan now) =>
        new((current, max, now), null, Active is { } done ? new HashSet<GateShield>(Spent) { done } : Spent);

    /// <summary>Why <see cref="StandIn"/> gives no read on this poll, or "stands in" when it does (the [shield] log line, once
    /// per change).</summary>
    public string Why(bool whiteBar, RaidGate? gate, TimeSpan now)
    {
        if (!whiteBar) return "no white bar";
        if (Base is not var (c, m, at)) return "no HP read yet";
        if (Active is null && now - at > Fresh) return $"last HP read {(now - at).TotalSeconds:0} s ago (over {Fresh.TotalSeconds:0} s)";
        string bars = gate is { Lines: int lines } && m > 0 ? $"{(double)((Int128)c * lines * 10 / m) / 10:0.0}" : "?";
        if (ShieldStandIn.Of(gate, c, m) is not var (rule, _)) return $"no rule within {ShieldStandIn.Near} bars of {bars}";
        if (Spent.Contains(rule)) return $"the rule at {rule.At} bars is spent";
        return Active is { } a && a != rule ? $"the rule at {a.At} bars stands in" : "stands in";
    }

    /// <summary>With no read this poll: on a white bar, the base HP with the shield left, and the state standing in; else null.
    /// <paramref name="readCount"/> reads the bar's line count "X n" between two bounds (BossDigits.ReadWhiteCount; null when it
    /// can't). The game shows floor((HP + shield) / line), so the shield left is (n + ½) lines less the base HP, held to [0, left]:
    /// a misread that rises is ignored and an unread poll keeps the last value.</summary>
    public (ShieldWatch Next, (long Current, long Max, long Shield)? Read) StandIn(bool whiteBar, RaidGate? gate, TimeSpan now,
        Func<int, int, int?>? readCount = null)
    {
        if (!whiteBar || Base is not var (c, m, at)) return (this, null);
        if (Active is null && now - at > Fresh) return (this, null);
        if (ShieldStandIn.Of(gate, c, m) is not var (rule, shield) || Spent.Contains(rule) || Active is { } a && a != rule) return (this, null);
        long left = Active is null ? shield : Left;
        if (left > 0 && gate is { Lines: int lines } && readCount is not null
            && readCount((int)((Int128)c * lines / m), (int)(((Int128)(c + shield) * lines + m - 1) / m) + 1) is int n)
            left = Math.Min(left, ShieldStandIn.FromCount(n, c, m, lines, shield));
        return (this with { Active = rule, Left = left }, (c, m, left));
    }
}
