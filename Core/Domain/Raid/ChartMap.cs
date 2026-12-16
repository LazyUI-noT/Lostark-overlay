namespace GaugeOverlay.Core.Domain;

/// <summary>A stretch of a fight on the chart: its own seconds <paramref name="From"/> to <paramref name="To"/>, drawn from axis
/// point <paramref name="X"/>, one second one point wide.</summary>
public sealed record ChartPiece(double From, double To, double X)
{
    public double End => X + (To - From);
}

/// <summary>A clock row's tick: the axis point and the time written there.</summary>
public sealed record ClockTick(double X, double Time);

/// <summary>Where each fight's own seconds sit on the chart, so the records are drawn as they are (user's row 11a A): a fight that
/// finished a 구간 first leaves a gap, and nothing is drawn across it. From a <see cref="PhaseAxis"/>, or, where the gate has no
/// lines, the fights slid by their 비교 맞추기 offsets. Fight 0 is the opened one. Pure.</summary>
public sealed class ChartMap
{
    readonly ChartPiece[][] _pieces;   // per fight, one per 구간
    readonly ChartPiece[][] _runs;     // the same, joined where nothing separates them

    ChartMap(double total, ChartPiece[][] pieces)
    {
        Total = total;
        _pieces = pieces;
        _runs = [.. pieces.Select(Join)];
    }

    /// <summary>The chart's length.</summary>
    public double Total { get; }

    public static ChartMap Of(PhaseAxis axis, IReadOnlyList<FightRecord> fights) =>
        new(axis.Total, [.. Enumerable.Range(0, fights.Count).Select(f => Enumerable.Range(0, axis.Slots.Count)
            .Where(s => axis.SpanOf(f, s) is not null)
            .Select(s => new ChartPiece(axis.SpanOf(f, s)!.From, axis.SpanOf(f, s)!.To, axis.Slots[s].Start)).ToArray())]);

    /// <summary>No lines to match by: each fight's second <c>Offset</c> sits at 0.</summary>
    public static ChartMap Offsets(IReadOnlyList<(double Duration, double Offset)> fights) =>
        new(fights.Count == 0 ? 0 : Math.Max(0, fights.Max(f => f.Duration - f.Offset)),
            [.. fights.Select(f => new ChartPiece[] { new(0, f.Duration, -f.Offset) })]);

    /// <summary>Every fight's seconds sit at the same points of a chart of the same length, so a zoom or a dragged range (both in
    /// chart seconds) still shows what it did.</summary>
    public bool SameAs(ChartMap other) =>
        Close(Total, other.Total) && _runs.Length == other._runs.Length && _runs.Zip(other._runs).All(f =>
            f.First.Length == f.Second.Length && f.First.Zip(f.Second).All(r =>
                Close(r.First.From, r.Second.From) && Close(r.First.To, r.Second.To) && Close(r.First.X, r.Second.X)));

    static bool Close(double a, double b) => Math.Abs(a - b) < 1e-6;

    /// <summary>The fight's unbroken stretches: draw each curve once per run.</summary>
    public IReadOnlyList<ChartPiece> Runs(int fight) => _runs[fight];

    /// <summary>The fight's second <paramref name="t"/>; a second where one 구간 ends and the next starts is the next one's.</summary>
    public double X(int fight, double t) => Place(fight, t, end: false);

    /// <summary>As <see cref="X"/> for the end of a stretch: such a second is the ending 구간's.</summary>
    public double XEnd(int fight, double t) => Place(fight, t, end: true);

    double Place(int fight, double t, bool end)
    {
        var runs = _runs[fight];
        if (runs.Length == 0) return 0;
        var at = runs[0];
        foreach (var p in runs)
            if (end ? p.From < t : p.From <= t) at = p;
        return at.X + Math.Clamp(t - at.From, 0, Math.Max(0, at.To - at.From));
    }

    /// <summary>The fight's second at axis point <paramref name="x"/>, null in a gap or outside the fight.</summary>
    public double? TimeAt(int fight, double x)
    {
        foreach (var p in _runs[fight])
            if (x >= p.X && x <= p.End && x >= 0) return p.From + (x - p.X);
        return null;
    }

    /// <summary>The fight's stretch <paramref name="from"/> to <paramref name="to"/> (its own seconds) as it lies on the chart, cut
    /// at every gap.</summary>
    public IReadOnlyList<(double X0, double X1)> Spans(int fight, double from, double to)
    {
        var spans = new List<(double, double)>();
        foreach (var p in _runs[fight])
        {
            double x0 = Math.Max(0, p.X + Math.Max(from, p.From) - p.From), x1 = Math.Min(Total, p.X + Math.Min(to, p.To) - p.From);
            if (x1 > x0) spans.Add((x0, x1));
        }
        return spans;
    }

    /// <summary>The fight's own seconds between two axis points, the gaps left out; null when it has none there.</summary>
    public (double From, double To)? Own(int fight, double x0, double x1)
    {
        double from = double.MaxValue, to = double.MinValue;
        foreach (var p in _runs[fight])
        {
            double a = Math.Max(x0, p.X), b = Math.Min(x1, p.End);
            if (b <= a) continue;
            (from, to) = (Math.Min(from, p.From + a - p.X), Math.Max(to, p.From + b - p.X));
        }
        return to > from ? (from, to) : null;
    }

    /// <summary>The fight's clock row: every <paramref name="step"/> seconds of the fight's own time inside each 구간, or, with
    /// <paramref name="restart"/>, of the time since that 구간 began.</summary>
    public IReadOnlyList<ClockTick> Ticks(int fight, double step, bool restart)
    {
        var ticks = new List<ClockTick>();
        if (step <= 0) return ticks;
        foreach (var p in _pieces[fight])
        {
            double start = restart ? 0 : p.From, end = start + (p.To - p.From);
            for (double t = Math.Ceiling(start / step) * step; t <= end; t += step)
            {
                var tick = new ClockTick(p.X + (t - start), t);
                if (tick.X >= 0 && (ticks.Count == 0 || ticks[^1] != tick)) ticks.Add(tick);
            }
        }
        return ticks;
    }

    static ChartPiece[] Join(ChartPiece[] pieces)
    {
        var runs = new List<ChartPiece>();
        foreach (var p in pieces)
            if (runs.Count > 0 && Close(runs[^1].To, p.From) && Close(runs[^1].End, p.X)) runs[^1] = runs[^1] with { To = p.To };
            else runs.Add(p);
        return [.. runs];
    }
}
