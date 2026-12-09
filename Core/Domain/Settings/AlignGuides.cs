namespace GaugeOverlay.Core.Domain;

/// <summary>A guide line on the canvas: vertical at x = <see cref="At"/> (else horizontal at y), from <see cref="From"/> to
/// <see cref="To"/> along it.</summary>
public readonly record struct Guide(bool Vertical, double At, double From, double To);

/// <summary>A moved or resized rect after 자석, and the guides where its lines meet the others'.</summary>
public sealed record Aligned(Cell Rect, IReadOnlyList<Guide> Guides);

/// <summary>Guide lines and 자석 across windows (canvas-quick-menu.plan.md 4): a rect's left, centre and right (top, middle,
/// bottom) against every other rect's, all in one space (the canvas's), whichever window each belongs to.</summary>
public static class AlignGuides
{
    /// <summary>How near (canvas px at 100%) a line snaps, as <see cref="FreeLayout.SnapDistance"/>.</summary>
    public const double Distance = FreeLayout.SnapDistance;

    const double Level = 0.5;   // lines this close are drawn as one guide

    /// <summary><paramref name="moving"/> moved onto the nearest line of <paramref name="others"/> within
    /// <paramref name="distance"/> on each axis (<paramref name="snap"/> off, Shift: it stays), and its guides.</summary>
    public static Aligned Move(Cell moving, IReadOnlyList<Cell> others, double distance, bool snap)
    {
        var r = moving;
        if (snap)
        {
            double sx = Nearest([moving.X, moving.X + moving.W / 2, moving.Right], others, vertical: true, distance);
            double sy = Nearest([moving.Y, moving.Y + moving.H / 2, moving.Bottom], others, vertical: false, distance);
            r = moving with { X = moving.X + sx, Y = moving.Y + sy };
        }
        return new(r, Guides(r, others, [r.X, r.X + r.W / 2, r.Right], [r.Y, r.Y + r.H / 2, r.Bottom]));
    }

    /// <summary><paramref name="moving"/> resized from its top-left: only its right and bottom edges snap and get guides.</summary>
    public static Aligned Resize(Cell moving, IReadOnlyList<Cell> others, double distance, bool snap, double minSize = 1)
    {
        var r = moving;
        if (snap)
        {
            double sx = Nearest([moving.Right], others, vertical: true, distance);
            double sy = Nearest([moving.Bottom], others, vertical: false, distance);
            r = moving with { W = Math.Max(minSize, moving.W + sx), H = Math.Max(minSize, moving.H + sy) };
        }
        return new(r, Guides(r, others, [r.Right], [r.Bottom]));
    }

    static (double A, double B, double C) XTuple(Cell c) => (c.X, c.X + c.W / 2, c.Right);
    static (double A, double B, double C) YTuple(Cell c) => (c.Y, c.Y + c.H / 2, c.Bottom);

    /// <summary>The smallest shift that puts one of <paramref name="mine"/> on one of <paramref name="others"/>' lines, 0 when
    /// none is within <paramref name="distance"/>.</summary>
    static double Nearest(ReadOnlySpan<double> mine, IReadOnlyList<Cell> others, bool vertical, double distance)
    {
        double best = 0, bestAbs = double.MaxValue;
        for (int i = 0; i < others.Count; i++)
        {
            var (a, b, c) = vertical ? XTuple(others[i]) : YTuple(others[i]);
            Check(a, mine, distance, ref best, ref bestAbs);
            Check(b, mine, distance, ref best, ref bestAbs);
            Check(c, mine, distance, ref best, ref bestAbs);
        }
        return best;
    }

    static void Check(double t, ReadOnlySpan<double> mine, double distance, ref double best, ref double bestAbs)
    {
        foreach (double m in mine)
        {
            double d = t - m, a = Math.Abs(d);
            if (a <= distance && a < bestAbs) (best, bestAbs) = (d, a);
        }
    }

    static List<Guide> Guides(Cell r, IReadOnlyList<Cell> others, ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        var guides = new List<Guide>();
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            var (ox0, ox1, ox2) = XTuple(o);
            MatchAxis(guides, vertical: true, xs, ox0, ox1, ox2, Math.Min(r.Y, o.Y), Math.Max(r.Bottom, o.Bottom));
            var (oy0, oy1, oy2) = YTuple(o);
            MatchAxis(guides, vertical: false, ys, oy0, oy1, oy2, Math.Min(r.X, o.X), Math.Max(r.Right, o.Right));
        }
        return guides;
    }

    static void MatchAxis(List<Guide> guides, bool vertical, ReadOnlySpan<double> mine, double o0, double o1, double o2, double from, double to)
    {
        foreach (double m in mine)
        {
            if (Math.Abs(m - o0) <= Level) Add(guides, new(vertical, o0, from, to));
            if (Math.Abs(m - o1) <= Level) Add(guides, new(vertical, o1, from, to));
            if (Math.Abs(m - o2) <= Level) Add(guides, new(vertical, o2, from, to));
        }
    }

    /// <summary>One guide per line: another at the same place widens it.</summary>
    static void Add(List<Guide> guides, Guide g)
    {
        int i = guides.FindIndex(h => h.Vertical == g.Vertical && Math.Abs(h.At - g.At) <= Level);
        if (i < 0) guides.Add(g);
        else guides[i] = guides[i] with { From = Math.Min(guides[i].From, g.From), To = Math.Max(guides[i].To, g.To) };
    }
}
