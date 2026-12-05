using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Which class a party panel icon shows (party-panel.plan.md step 1). The panel's gold/white icons are the same
/// art as the shipped white emblems (Profiles/emblems, <see cref="PartyIconTemplates"/>), so they are matched against those:
/// the icon window in grey, shrunk to <see cref="Grid"/>², against each emblem at a few sizes and every shift, by
/// normalised correlation. The laurel some icons carry is left in: it lowers the score a little, never the order.</summary>
public static class PartyIcons
{
    public const int Grid = 32;

    // Emblem sizes tried in the grid: the icon fills 70–100 % of the window the panel read cuts.
    static readonly int[] Sizes = [22, 25, 28, 31];

    // Measured on 36 icons (party box, the belgardin and jongmak clips, exceptions 1–2; PartyIconsTests): the class shown
    // scores 0.61–0.94 and leads the next class by 0.16–0.43; four icons on compressed streams lead by 0.06–0.14 (the two
    // exceptions2 ones are 슬레이어 and 소서리스 by eye). Swept over 15 000 matches on 14 clips (1080p to 3440x1440, the
    // compressed serka ones, 8-man and layout C; PartyClassLeadSweep, 2026-12-03): a wrong class never led by more than
    // 0.015 (two reads, score 0.61; the rest of the "wrong" ones were the list shifting), while the right ones that were
    // refused led 0.05–0.15 (세르카's 기공사 over 서머너: 0.083–0.10 on every stream). 0.06 keeps four times the distance to
    // the wrong leads, and three agreeing reads still lock.
    public const double MinScore = 0.6;
    public const double MinLead = 0.06;

    /// <summary>One icon's match: <see cref="Class"/> is null (unknown) unless <see cref="Best"/> clears both bars.</summary>
    public sealed record Match(string? Class, string? Best, double Score, double Lead);

    public static IReadOnlyList<string> Classes => [.. PartyIconTemplates.All.Select(t => t.Class)];

    sealed record Template(string Class, int Size, float[] Zero, double Norm);

    static readonly Lazy<Template[]> Templates = new(() =>
    [
        .. PartyIconTemplates.All.SelectMany(t =>
        {
            var ink = Convert.FromBase64String(t.Ink).Select(b => (float)b).ToArray();
            return Sizes.Select(s => Zeroed(t.Class, s, Shrink(ink, Grid, Grid, s, s)));
        }),
    ]);

    static Template Zeroed(string cls, int size, float[] v)
    {
        float mean = v.Average();
        var z = v.Select(x => x - mean).ToArray();
        return new Template(cls, size, z, Math.Sqrt(z.Sum(x => (double)x * x)));
    }

    /// <summary>What the icon sits on where it overlaps its HP bar: the bar's rows, and the red fill's luma <paramref name="Left"/>
    /// and the lost part's (light neutral grey, the white shield) <paramref name="Right"/> from column <paramref name="FromX"/> on (the red's last column + 2: art over the red is left alone). The art is told from that light fill
    /// by colour: its flat pixels are set to the red's luma, so the match sees the icon on red whatever lies behind it
    /// (exceptions3: the red/grey step runs behind the icon, and on grey the art's own light strokes vanish).</summary>
    public sealed record Background(int BarY0, int BarY1, int FromX, float Left, float Right);

    const float FillTolerance = 14;   // luma and channel spread of the lost part's flat neutral grey

    /// <summary>What was last matched in one slot's icon place: the icon's grey and its match (party-class-cost.plan.md step 2).</summary>
    public sealed class Cell
    {
        internal float[]? Grey;
        internal Match? Match;
        internal int Streak;   // real matches in a row that gave this class, or clearly none
    }

    /// <summary>The icons last matched by place (panel, slot), so a recheck of an icon that looks as before costs no match: a class
    /// that <see cref="Confirm"/> real matches in a row gave is kept while the icon's grey correlates <see cref="SameLook"/> or more
    /// with the one it was matched from (the emblems correlate 0.57 at most with each other, so another class never passes). So is
    /// a clear "no class" (<see cref="ClearMiss"/> under the bars), but not a near miss: a slot whose read flips with the video's
    /// noise keeps getting its chances. One reader thread, like <see cref="PartyLock"/>.</summary>
    public sealed class Memory
    {
        readonly Dictionary<(bool Mine, int Index), Cell> _cells = [];

        /// <summary>How many icons were matched, and how many were kept from the last match (the cost probe's numbers).</summary>
        public int Matched { get; internal set; }
        public int Kept { get; internal set; }

        public Cell For(bool mine, int index) => _cells.TryGetValue((mine, index), out var c) ? c : _cells[(mine, index)] = new Cell();

        public void Clear() => _cells.Clear();
    }

    /// <summary>Real matches in a row that must agree before the class is kept for the next ones: the lock's votes
    /// (<see cref="PartyLock.Votes"/>) stay independent matches.</summary>
    public const int Confirm = PartyLock.Votes;

    /// <summary>The correlation of an icon's grey with the one last matched, from which it is taken as the same icon. Measured on
    /// 1440p native.mp4, 300 s: the same class 0.8 or more in 95 % of the rechecks, a different class 0.53 at most (party-class-cost.plan.md).</summary>
    public const double SameLook = 0.8;

    /// <summary>The same for a kept "no class": stricter, since a small change can make an icon readable (1440p native.mp4, other
    /// party's slot 2: a clear none at 0.8 delayed its lock from 34 s to 88 s).</summary>
    public const double SameLookNone = 0.97;

    /// <summary>How far under a bar (<see cref="MinScore"/>, <see cref="MinLead"/>) a no-class match is a clear one.</summary>
    public const double ClearMiss = 0.03;

    static bool Clear(Match m) => m.Class is not null || m.Score < MinScore - ClearMiss || m.Lead < MinLead - ClearMiss;

    /// <summary>Told each icon match as it is made (not a kept one), by the sweeps that measure the leads (class-lead).</summary>
    [ThreadStatic] internal static Action<PixelRect, Match>? Observed;

    /// <summary>The class of the icon in <paramref name="window"/> (clipped to the image). With a <paramref name="cell"/> (and
    /// <paramref name="memory"/> to count in): the match it holds when the window's grey is about the one it was made from.</summary>
    public static Match Read(Image img, PixelRect window, Background? bg = null, Cell? cell = null, Memory? memory = null)
    {
        var grey = Window(img, window, bg);
        if (grey is null)
        {
            if (cell is not null) cell.Streak = 0;
            return new Match(null, null, 0, 0);
        }
        if (cell is { Grey: { } was, Match: { } kept, Streak: >= Confirm } && Ncc(grey, was) >= (kept.Class is null ? SameLookNone : SameLook))
        {
            if (memory is not null) memory.Kept++;
            return kept;
        }
        var m = Matched(grey);
        Observed?.Invoke(window, m);
        if (memory is not null) memory.Matched++;
        if (cell is not null)
        {
            cell.Streak = !Clear(m) ? 0 : cell.Match is { } last && m.Class == last.Class && Clear(last) ? cell.Streak + 1 : 1;
            (cell.Grey, cell.Match) = (grey, m);
        }
        return m;
    }

    static double Ncc(float[] a, float[] b)
    {
        double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++) { double x = a[i] - ma, y = b[i] - mb; ab += x * y; aa += x * x; bb += y * y; }
        return aa < 1 || bb < 1 ? 0 : ab / Math.Sqrt(aa * bb);
    }

    static Match Matched(float[] grey)
    {
        var (sum, sq) = Integrals(grey);
        var best = new Dictionary<string, double>();
        foreach (var t in Templates.Value)
        {
            double s = BestShift(grey, sum, sq, t);
            if (!best.TryGetValue(t.Class, out var b) || s > b) best[t.Class] = s;
        }
        var order = best.OrderByDescending(kv => kv.Value).ToList();
        double lead = order[0].Value - order[1].Value;
        bool sure = order[0].Value >= MinScore && lead >= MinLead;
        return new Match(sure ? order[0].Key : null, order[0].Key, order[0].Value, lead);
    }

    /// <summary>The window's grey at <see cref="Grid"/>², or null when it is mostly off the image.</summary>
    static float[]? Window(Image img, PixelRect r, Background? bg)
    {
        int x0 = Math.Max(0, r.X), y0 = Math.Max(0, r.Y);
        int x1 = Math.Min(img.Width, r.X + r.Width), y1 = Math.Min(img.Height, r.Y + r.Height);
        if (x1 - x0 < r.Width * 3 / 4 || y1 - y0 < r.Height * 3 / 4 || x1 - x0 < 8) return null;
        var g = new float[(x1 - x0) * (y1 - y0)];
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                g[(y - y0) * (x1 - x0) + x - x0] = Ink(img, x, y, bg);
        return Shrink(g, x1 - x0, y1 - y0, Grid, Grid);
    }

    static float Ink(Image img, int x, int y, Background? bg)
    {
        int p = y * img.Stride + x * 4;
        float v = ImageOps.LumaPerceptual(img.Bgra, p);
        if (bg is null || y < bg.BarY0 || y >= bg.BarY1 || x < bg.FromX) return v;
        int b = img.Bgra[p], g = img.Bgra[p + 1], r = img.Bgra[p + 2];
        bool flat = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= FillTolerance;
        return flat && Math.Abs(v - bg.Right) <= FillTolerance ? bg.Left : v;
    }

    /// <summary>Best correlation of <paramref name="t"/> over every place it fits in the grid. The template is zero-mean,
    /// so only the patch's own sums are needed (integral images). A flat patch scores 0.</summary>
    static double BestShift(float[] g, double[] sum, double[] sq, Template t)
    {
        int n = Grid, s = t.Size, cells = s * s;
        double best = 0;
        for (int oy = 0; oy + s <= n; oy++)
            for (int ox = 0; ox + s <= n; ox++)
            {
                double ps = Box(sum, ox, oy, s), var = Box(sq, ox, oy, s) - ps * ps / cells;
                if (var < 1) continue;
                double dot = 0;
                for (int y = 0; y < s; y++)
                {
                    int gi = (oy + y) * n + ox, ti = y * s;
                    for (int x = 0; x < s; x++) dot += t.Zero[ti + x] * g[gi + x];
                }
                best = Math.Max(best, dot / (t.Norm * Math.Sqrt(var)));
            }
        return best;
    }

    static (double[] Sum, double[] Sq) Integrals(float[] g)
    {
        int n = Grid, m = n + 1;
        double[] sum = new double[m * m], sq = new double[m * m];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double v = g[y * n + x];
                int i = (y + 1) * m + x + 1;
                sum[i] = v + sum[i - 1] + sum[i - m] - sum[i - m - 1];
                sq[i] = v * v + sq[i - 1] + sq[i - m] - sq[i - m - 1];
            }
        return (sum, sq);
    }

    static double Box(double[] ii, int x, int y, int s)
    {
        int m = Grid + 1;
        return ii[(y + s) * m + x + s] - ii[y * m + x + s] - ii[(y + s) * m + x] + ii[y * m + x];
    }

    /// <summary>Resize a grey image: area averaging when shrinking (no aliasing from a 4K icon), bilinear when growing.</summary>
    public static float[] Shrink(float[] src, int sw, int sh, int w, int h)
    {
        if (sw < w || sh < h) return ImageOps.Resample(src, sw, sh, w, h);
        var dst = new float[w * h];
        double kx = (double)sw / w, ky = (double)sh / h;
        for (int y = 0; y < h; y++)
        {
            double fy0 = y * ky, fy1 = fy0 + ky;
            for (int x = 0; x < w; x++)
            {
                double fx0 = x * kx, fx1 = fx0 + kx, acc = 0;
                for (int sy = (int)fy0; sy < Math.Min(sh, (int)Math.Ceiling(fy1)); sy++)
                {
                    double wy = Math.Min(fy1, sy + 1) - Math.Max(fy0, sy);
                    for (int sx = (int)fx0; sx < Math.Min(sw, (int)Math.Ceiling(fx1)); sx++)
                        acc += src[sy * sw + sx] * wy * (Math.Min(fx1, sx + 1) - Math.Max(fx0, sx));
                }
                dst[y * w + x] = (float)(acc / (kx * ky));
            }
        }
        return dst;
    }
}
