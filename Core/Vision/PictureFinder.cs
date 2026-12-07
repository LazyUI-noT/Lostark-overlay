using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>테스트 모드: the video picture inside a player window (영화 및 TV, YouTube, a Discord stream), so a window that isn't
/// fullscreen can stand in for the game's screen. Flat lines are trimmed from each edge (black bars, page margins, title and
/// control bars: nearly every pixel within the noise of the line's median); what is left is the picture when its shape is a
/// game's (16:9, 16:10, forced 21:9). Otherwise text under the video or thumbnails beside it are still inside, so the
/// pictures of those shapes that fit are offered, the ones inside the trimmed area first. The caller keeps the first one the
/// skill bar is found on. Pure; the coordinates are the image's.</summary>
public static class PictureFinder
{
    /// <summary>Share of a line's pixels within <see cref="FlatNoise"/> of its median for the line to be chrome (a bar, a margin),
    /// not picture. Measured on the full_* fixtures at ±5: a video's black bars ≥ 0.979 (Discord stream), the most even picture
    /// line ≤ 0.925 (1080p, the dark strip over the HP bar), so ±0.045 either side.</summary>
    public const double FlatShare = 0.97;

    /// <summary>Channel difference from a line's median still counted as the same colour: a compressed video's bars (1–3,
    /// Letterbox) and its blur.</summary>
    public const int FlatNoise = 5;

    /// <summary>How far a trimmed area's shape may be from a game's and still be taken as is.</summary>
    public const double AspectTolerance = 0.02;

    /// <summary>The game's shapes, most common first: 16:9, 16:10, the forced 21:9 (Letterbox: 1920 × 810), a 21:9 monitor
    /// (3440 × 1440, 2560 × 1080 is 64:27 too).</summary>
    static readonly double[] Aspects = [16.0 / 9, 16.0 / 10, 64.0 / 27, 43.0 / 18];

    /// <summary>The busy area must span this share of the window both ways: a smaller one is a dark scene's few lit parts or a
    /// tiny video (out of scope), and nothing is offered (the caller tries again later).</summary>
    public const double MinShare = 0.4;

    /// <summary>Pictures to try, best first: the busy area when it has a game's shape, then areas of each shape with its width
    /// (a hover bar or a dark sky makes its height the less sure one), then with its height. Empty for a blank window.</summary>
    public static IReadOnlyList<PixelRect> Candidates(Image img) => [.. Find(img).Select(c => c.Rect)];

    /// <summary><see cref="Candidates"/>, each marked Shaped when it is the busy area itself with a game's shape (snapped): a
    /// picture found, not guessed, so a fit on it may lock it. The others are guesses of where the picture lies in a bigger area,
    /// and the HP bar fits several of them alike (the caller locks one only when the 각성기 frame matched too).</summary>
    public static IReadOnlyList<(PixelRect Rect, bool Shaped)> Find(Image img)
    {
        if (Busy(img) is not { } b || b.Width < MinShare * img.Width || b.Height < MinShare * img.Height) return [];
        // Not a game's shape: a player's bars over the picture's top and bottom may cross its side bars. Judged on the middle
        // rows only, the side bars show; that area is taken when it has a game's shape (only then: a game picture's own dark
        // edge columns can be flat there too, 1080p fixture).
        // There the rows are sure (the picture fills the height: a player shows bars on two sides only) and the columns less
        // so, so the shape is taken at the busy height.
        bool sides = false;
        if (!Shapes(b).Any() && Busy(img, middle: true) is { } mid && Shapes(mid).Any() && mid.Width >= MinShare * img.Width) (b, sides) = (mid, true);
        var list = new List<PixelRect>();
        foreach (double a in Shapes(b)) list.Add(Snap(b, a, byHeight: sides, img));
        int shaped = list.Count;
        foreach (double a in Aspects) list.AddRange(ByWidth(b, a, img));
        foreach (double a in Aspects) list.AddRange(ByHeight(b, a, img));
        return [.. list.Select((r, i) => (r, i < shaped)).DistinctBy(c => c.r)];
    }

    /// <summary>The game's shapes <paramref name="b"/> is within <see cref="AspectTolerance"/> of, nearest first (64:27 and
    /// 43:18 are 1% apart).</summary>
    static IEnumerable<double> Shapes(PixelRect b)
    {
        double shape = (double)b.Width / b.Height;
        return Aspects.Where(a => Math.Abs(shape - a) <= a * AspectTolerance).OrderBy(a => Math.Abs(shape - a));
    }

    /// <summary>The area of shape <paramref name="a"/> inside the trimmed one, centred on it: its width when it is taller than the
    /// shape (the forced-21:9 rule of <see cref="Letterbox"/>: a video blurs the picture a row or two into its bars), else, or
    /// when <paramref name="byHeight"/>, its height.</summary>
    static PixelRect Snap(PixelRect b, double a, bool byHeight, Image img)
    {
        // No bar on either side of the cut: nothing blurred into one, so the busy area is the picture as it is (a game window or a
        // video near a game's shape, C_80 2560×1070: cut to 43:18, it lost 2 px each side and the party panel at the edge).
        if (b.X == 0 && b.Right == img.Width && b.Y == 0 && b.Bottom == img.Height) return b;
        int h = (int)Math.Round(b.Width / a);
        // Wider than the shape: the blur is in the side bars (a 43:18 video at the window's full height), so the height holds.
        if (h < b.Height && !byHeight) return new(b.X, b.Y + CutAbove(img, b, b.Height - h), b.Width, h);
        int w = Math.Min((int)Math.Round(b.Height * a), img.Width);   // up to 2% wider than the busy area: kept in the window
        return new(Math.Clamp(b.X + (b.Width - w) / 2, 0, img.Width - w), b.Y, w, b.Height);
    }

    /// <summary>How many of the <paramref name="excess"/> rows the busy area has over the shape are the top bar's: the cut that leaves
    /// out the rows most like the bar beside them (mean luma difference, pixel by pixel, from the flat row just outside). A video
    /// blurs its picture into the bars unevenly: v6's top bar took 2 rows of a bright sky's colour at 1600×900, its bottom bar
    /// none, and the centred cut put the picture 1.5 px high (HUD 98.4 for ~100.5; full_v6). Even (a tie) or a side with no bar
    /// beside it: centred, half a row rounding down the picture as Letterbox's bars do.</summary>
    const double ClearCut = 2;   // mean luma per pixel: below it, two cuts are the same

    static int CutAbove(Image img, PixelRect b, int excess)
    {
        int centred = (excess + 1) / 2;
        if (b.Y == 0 || b.Bottom >= img.Height) return centred;
        double[] top = [.. Enumerable.Range(0, excess).Select(i => Unlike(img, b, b.Y + i, b.Y - 1))];
        double[] bottom = [.. Enumerable.Range(0, excess).Select(i => Unlike(img, b, b.Bottom - 1 - i, b.Bottom))];
        // cut k rows above and excess - k below: the cost is how unlike its bar each cut row is
        double Cost(int k) => top.Take(k).Sum() + bottom.Take(excess - k).Sum();
        int best = Enumerable.Range(0, excess + 1).OrderBy(Cost).ThenBy(k => Math.Abs(k - centred)).First();
        // Only a clear difference moves the cut off centre (review): a dark scene's edge rows and the bars' compression noise give
        // near-equal costs on both sides, and noise must not pick the side.
        return Cost(centred) - Cost(best) >= Math.Max(ClearCut, Cost(centred) / 2) ? best : centred;
    }

    /// <summary>Mean luma difference of row <paramref name="y"/> from the bar row <paramref name="bar"/>, over the busy columns.</summary>
    static double Unlike(Image img, PixelRect b, int y, int bar)
    {
        var px = img.Bgra;
        long sum = 0;
        for (int x = b.X; x < b.Right; x++)
        {
            int p = (y * img.Width + x) * 4, q = (bar * img.Width + x) * 4;
            sum += Math.Abs(px[p] + px[p + 1] + px[p + 2] - px[q] - px[q + 1] - px[q + 2]);
        }
        return sum / (3.0 * b.Width);
    }

    /// <summary>Areas of shape <paramref name="a"/> with the busy width: at its top, centre, bottom, kept inside the image.</summary>
    static IEnumerable<PixelRect> ByWidth(PixelRect b, double a, Image img)
    {
        int h = (int)Math.Round(b.Width / a);
        if (h <= 0 || h > img.Height || h == b.Height) yield break;
        foreach (int y in new[] { b.Y, b.Y + (b.Height - h) / 2, b.Bottom - h })
            yield return new(b.X, Math.Clamp(y, 0, img.Height - h), b.Width, h);
    }

    /// <summary>Areas of shape <paramref name="a"/> with the busy height: at its left, centre, right, kept inside the image.</summary>
    static IEnumerable<PixelRect> ByHeight(PixelRect b, double a, Image img)
    {
        int w = (int)Math.Round(b.Height * a);
        if (w <= 0 || w > img.Width || w == b.Width) yield break;
        foreach (int x in new[] { b.X, b.X + (b.Width - w) / 2, b.Right - w })
            yield return new(Math.Clamp(x, 0, img.Width - w), b.Y, w, b.Height);
    }

    /// <summary>The picture's extent: the longest unbroken run of busy (not flat) rows, then of busy columns over those rows, and
    /// again until it settles. A title, a seek line or text under the video is a short run of its own, cut off by the flat
    /// lines around it; a picture is busy line after line. <paramref name="middle"/>: columns are judged on the middle half of
    /// those rows only, for a player's title and control bars that lie over the top and bottom of the picture and across its
    /// side bars (미디어 플레이어 at 3440 × 1380, user 2026-12-05). Null when no line is busy.</summary>
    internal static PixelRect? Busy(Image img, bool middle = false)
    {
        var r = new PixelRect(0, 0, img.Width, img.Height);
        for (int pass = 0; pass < 4; pass++)
        {
            var rows = LongestRun(r.Y, r.Bottom, y => !Flat(img, r.X, y, 1, 0, r.Width));
            if (rows.Length == 0) return null;
            var (midTop, midRows) = middle ? (rows.Start + rows.Length / 4, Math.Max(1, rows.Length / 2)) : (rows.Start, rows.Length);
            var cols = LongestRun(r.X, r.Right, x => !Flat(img, x, midTop, 0, 1, midRows));
            if (cols.Length == 0) return null;
            var next = new PixelRect(cols.Start, rows.Start, cols.Length, rows.Length);
            if (next == r) break;
            r = next;
        }
        return r;
    }

    static (int Start, int Length) LongestRun(int from, int to, Func<int, bool> busy)
    {
        (int Start, int Length) best = (from, 0);
        for (int i = from, start = from; i <= to; i++)
        {
            if (i < to && busy(i)) continue;
            if (i - start > best.Length) best = (start, i - start);
            start = i + 1;
        }
        return best;
    }

    /// <summary>Whether the <paramref name="n"/> pixels from (x, y) stepping (dx, dy) are chrome: at least <see cref="FlatShare"/>
    /// of them within <see cref="FlatNoise"/> of the line's median in every channel.</summary>
    static bool Flat(Image img, int x, int y, int dx, int dy, int n)
    {
        Span<int> hist = stackalloc int[3 * 256];
        var px = img.Bgra;
        int step = (dy * img.Width + dx) * 4, start = (y * img.Width + x) * 4;
        for (int i = 0, p = start; i < n; i++, p += step)
            for (int c = 0; c < 3; c++) hist[c * 256 + px[p + c]]++;
        Span<int> median = stackalloc int[3];
        for (int c = 0; c < 3; c++)
        {
            int seen = 0, v = 0;
            while ((seen += hist[c * 256 + v]) * 2 < n) v++;
            median[c] = v;
        }
        int near = 0;
        for (int i = 0, p = start; i < n; i++, p += step)
            if (Math.Abs(px[p] - median[0]) <= FlatNoise && Math.Abs(px[p + 1] - median[1]) <= FlatNoise && Math.Abs(px[p + 2] - median[2]) <= FlatNoise) near++;
        return near >= FlatShare * n;
    }
}
