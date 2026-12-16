namespace GaugeOverlay.Core.Domain;

/// <summary>One 구간 of the shared axis: the key of the line that starts it (null: the first), where it starts on the axis and how wide
/// it is, the slowest fight's seconds.</summary>
public sealed record AxisSlot(string? Key, double Start, double Width);

/// <summary>A fight at a point of the axis. <see cref="NotReached"/>: it failed before this 구간. <see cref="Missing"/>: it passed
/// over it or never had it (기록 없음).</summary>
public enum AxisState { Running, Finished, Failed, Missing, NotReached }

/// <summary><paramref name="Time"/> in seconds: running, the fight's clock there; finished or failed, the clock at which it ended
/// this 구간; missing or not reached, 0. The clock is the recorded fight time, or the seconds since the 구간 began when it restarts per 구간.</summary>
public sealed record AxisClock(AxisState State, double Time);

/// <summary>Several fights on one time axis (user's row 11a A). Phases are matched by the line that starts them; all start together,
/// as wide as the slowest fight's. Seconds keep their real length, so a faster fight leaves a gap; a phase only some fights have
/// keeps its own width. <see cref="Plain"/>: fights that can't be matched, x is the time itself. Pure.</summary>
public sealed class PhaseAxis
{
    readonly PhaseSpan?[][] _placed;   // [fight][slot]
    readonly bool[] _failed;

    PhaseAxis(bool linear, IReadOnlyList<AxisSlot> slots, PhaseSpan?[][] placed, IReadOnlyList<FightRecord> fights)
    {
        Linear = linear;
        Slots = slots;
        _placed = placed;
        _failed = [.. fights.Select(f => f.Cleared == false)];
        Total = slots.Count == 0 ? 0 : slots[^1].Start + slots[^1].Width;
    }

    /// <summary>True: no phase matching, x is the time itself.</summary>
    public bool Linear { get; }
    public IReadOnlyList<AxisSlot> Slots { get; }
    /// <summary>The axis' whole length.</summary>
    public double Total { get; }

    public static PhaseAxis Plain(IReadOnlyList<FightRecord> fights) =>
        new(true, [new(null, 0, fights.Max(f => f.Duration))], [.. fights.Select(f => new PhaseSpan?[] { new(null, 0, f.Duration) })], fights);

    /// <summary><paramref name="phases"/>: each fight's, in the fights' order; the fights are of one gate and difficulty.
    /// <paramref name="lineOf"/>: a key's HP line, which orders the fights that have no first 구간 (late records).</summary>
    public static PhaseAxis Of(IReadOnlyList<FightRecord> fights, IReadOnlyList<IReadOnlyList<PhaseSpan>> phases, Func<string, int?>? lineOf = null)
    {
        var order = new List<string?>();
        // Whole fights first, then late ones from the highest line down, so a late one's first 구간 never lands before the start.
        foreach (var p in phases.OrderByDescending(p => p.Count == 0 || p[0].Key is not { } first ? int.MaxValue : lineOf?.Invoke(first) ?? 0))
            order = Order(order, [.. p.Select(x => x.Key)]);
        var slots = new List<AxisSlot>();
        var placed = phases.Select(_ => new PhaseSpan?[order.Count]).ToArray();
        double x = 0;
        for (int s = 0; s < order.Count; s++)
        {
            double width = 0;
            for (int f = 0; f < phases.Count; f++)
            {
                placed[f][s] = phases[f].FirstOrDefault(p => p.Key == order[s]);
                width = Math.Max(width, placed[f][s]?.Seconds ?? 0);
            }
            slots.Add(new(order[s], x, width));
            x += width;
        }
        return new(false, slots, placed, fights);
    }

    /// <summary>Fight <paramref name="fight"/>'s own stretch of slot <paramref name="slot"/>, null where it has none.</summary>
    public PhaseSpan? SpanOf(int fight, int slot) => _placed[fight][slot];

    /// <summary>Why fight <paramref name="fight"/> has nothing in slot <paramref name="slot"/>: it failed before it, else it has no
    /// such 구간.</summary>
    public AxisState Absent(int fight, int slot) =>
        _failed[fight] && _placed[fight].Skip(slot).All(p => p is null) ? AxisState.NotReached : AxisState.Missing;

    /// <summary>Where fight <paramref name="which"/>'s second <paramref name="t"/> sits on the axis; a second where one phase ends
    /// and the next starts is the next one's. A second before the fight's first phase (a late record) sits where that one starts.</summary>
    public double X(int which, double t) => Place(which, t, end: false);

    /// <summary>As <see cref="X"/> for the end of a stretch: such a second is the ending phase's, so nothing reaches over a gap.</summary>
    public double XEnd(int which, double t) => Place(which, t, end: true);

    double Place(int which, double t, bool end)
    {
        int found = -1;
        for (int s = 0; s < Slots.Count; s++)
            if (_placed[which][s] is { } p && (found < 0 || (end ? p.From < t : p.From <= t))) found = s;
        if (found < 0)
        {
            for (int s = 0; s < Slots.Count; s++)
                if (_placed[which][s] is not null) return Slots[s].Start;
            return 0;
        }
        var span = _placed[which][found]!;
        return Slots[found].Start + Math.Clamp(t - span.From, 0, Math.Max(0, span.Seconds));
    }

    /// <summary>Fight <paramref name="which"/> at point <paramref name="x"/>; <paramref name="restart"/>: the clock starts per 구간.</summary>
    public AxisClock At(int which, double x, bool restart)
    {
        int slot = 0;
        for (int s = 1; s < Slots.Count; s++)
            if (Slots[s].Start <= x) slot = s;
        if (_placed[which][slot] is not { } span) return new(Absent(which, slot), 0);
        double into = Math.Max(0, x - Slots[slot].Start), from = restart ? 0 : span.From;
        if (into <= span.Seconds && span.Seconds > 0) return new(AxisState.Running, from + into);
        bool last = _placed[which].Skip(slot + 1).All(p => p is null);
        return new(last && _failed[which] ? AxisState.Failed : AxisState.Finished, from + span.Seconds);
    }

    /// <summary>The slots' keys in one order: <paramref name="a"/>'s, with <paramref name="b"/>'s own phases put before the shared
    /// phase that follows them in <paramref name="b"/> (at the end when none does).</summary>
    static List<string?> Order(List<string?> a, List<string?> b)
    {
        var inA = a.ToHashSet();
        var order = new List<string?>();
        int nextB = 0;
        foreach (var k in a)
        {
            int at = b.IndexOf(k);
            if (at >= nextB)
            {
                order.AddRange(b.Skip(nextB).Take(at - nextB).Where(x => !inA.Contains(x)));
                nextB = at + 1;
            }
            order.Add(k);
        }
        order.AddRange(b.Skip(nextB).Where(x => !inA.Contains(x)));
        return order;
    }
}
