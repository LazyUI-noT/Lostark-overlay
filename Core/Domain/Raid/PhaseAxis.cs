namespace GaugeOverlay.Core.Domain;

/// <summary>One stretch of the shared axis: the phase's key (null: the first) and its width in seconds-of-axis.</summary>
public sealed record AxisSlot(string? Key, double Width);

/// <summary>Two fights on one time axis (phase-timeline.plan.md, job 3). Of the same gate, phases are matched by the line that starts
/// them and share the slower fight's width, the faster one stretched into it; a phase only one fight has keeps its own width (the
/// other fight has a gap there). Fights of different gates, or of an unknown gate, are plain linear time.</summary>
public sealed class PhaseAxis
{
    readonly (PhaseSpan Span, double Start, double Width)[][] _placed;
    readonly double[] _durations;

    PhaseAxis(bool linear, IReadOnlyList<AxisSlot> slots, (PhaseSpan, double, double)[][] placed, double[] durations)
    {
        Linear = linear;
        Slots = slots;
        _placed = placed;
        _durations = durations;
        Total = linear ? durations.Max() : slots.Sum(s => s.Width);
    }

    /// <summary>True: no phase matching, x is the time itself.</summary>
    public bool Linear { get; }
    public IReadOnlyList<AxisSlot> Slots { get; }
    /// <summary>The axis' whole length.</summary>
    public double Total { get; }

    public static PhaseAxis Of(FightRecord a, IReadOnlyList<PhaseSpan> pa, FightRecord b, IReadOnlyList<PhaseSpan> pb)
    {
        double[] durations = [a.Duration, b.Duration];
        if (string.IsNullOrEmpty(a.Gate) || a.Gate != b.Gate) return new(true, [], [[], []], durations);

        var order = Order(pa, pb);
        var slots = new List<AxisSlot>();
        var placed = new List<(PhaseSpan, double, double)>[] { [], [] };
        double x = 0;
        foreach (var key in order)
        {
            var sa = pa.FirstOrDefault(p => p.Key == key);
            var sb = pb.FirstOrDefault(p => p.Key == key);
            double w = Math.Max(sa?.Seconds ?? 0, sb?.Seconds ?? 0);
            slots.Add(new(key, w));
            if (sa is not null) placed[0].Add((sa, x, w));
            if (sb is not null) placed[1].Add((sb, x, w));
            x += w;
        }
        return new(false, slots, [[.. placed[0]], [.. placed[1]]], durations);
    }

    /// <summary>Where fight <paramref name="which"/> (0 or 1) second <paramref name="t"/> sits on the axis.</summary>
    public double X(int which, double t)
    {
        if (Linear) return t;
        var phases = _placed[which];
        if (phases.Length == 0) return 0;
        var p = phases.LastOrDefault(p => t >= p.Span.From);   // a zero-length phase gives way to the one that starts at the same second
        if (p.Span is null) return phases[0].Start;
        double len = p.Span.Seconds;
        return p.Start + (len <= 0 ? 0 : Math.Clamp((t - p.Span.From) / len, 0, 1) * p.Width);
    }

    /// <summary>The slots' keys in one order: the first fight's, with the second's own phases put before the shared phase that follows
    /// them in the second fight (at the end when none does).</summary>
    static List<string?> Order(IReadOnlyList<PhaseSpan> pa, IReadOnlyList<PhaseSpan> pb)
    {
        var keysB = pb.Select(p => p.Key).ToList();
        var inA = pa.Select(p => p.Key).ToHashSet();
        var order = new List<string?>();
        int nextB = 0;
        foreach (var k in pa.Select(p => p.Key))
        {
            int at = keysB.IndexOf(k);
            if (at >= nextB)
            {
                order.AddRange(keysB.Skip(nextB).Take(at - nextB).Where(x => !inA.Contains(x)));
                nextB = at + 1;
            }
            order.Add(k);
        }
        order.AddRange(keysB.Skip(nextB).Where(x => !inA.Contains(x)));
        return order;
    }
}
