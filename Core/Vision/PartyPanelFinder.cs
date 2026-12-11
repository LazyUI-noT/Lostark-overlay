using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>A party panel's header bar: green (party 1, or the one party of 4-man content) or purple (party 2).</summary>
/// <param name="Gear">The gear button sits at its right: my panel (the other panel never carries one).</param>
/// <param name="LongTitle">The title names a party number (1번/2번 + 파티) rather than the 4-man title alone: its text
/// spans more than 1.4 header heights.</param>
public sealed record PanelHeader(PixelRect Rect, bool Purple, bool Gear, bool LongTitle);

/// <summary>A slot's HP bar (its dark frame included) or, in layout C, its thin teal bar.</summary>
internal readonly record struct PanelBar(int X0, int Y0, int X1, int Y1)
{
    public int W => X1 - X0;
    public int H => Y1 - Y0;
}

/// <summary>Finds the panel's parts by their colours and shape (party-panel.plan.md step 3). Nothing is placed from the
/// screen size: every size follows the panel's own header or bar, so it holds for any resolution, 21:9 and windowed
/// games, and HUD 크기 (the panel's only size setting). Sizes below are in header heights (h) or bar heights.</summary>
internal static class PartyPanelFinder
{
    /// <summary>Pixel sizes below are for a header about 21 px high (1080p, a small HUD 크기). A bigger screen or HUD
    /// 크기 is tried at these factors: every pixel limit (run length, gap, height, tolerance) is that size times the factor,
    /// so none stands for one resolution. A small factor can find a piece of a bigger header, so where the finds overlap the
    /// largest stays.</summary>
    static readonly double[] Scales = [1, 1.4, 2, 2.8, 4];

    /// <summary>Header bars, one per panel (the narrow other panel's is only 2.8 h wide). <paramref name="size"/>: the panel's
    /// size when HUD 크기 is known (<see cref="ScalesFor"/>, and the gear at one side); null tries every scale.</summary>
    public static List<PanelHeader> Headers(PanelMask m, PanelSize? size = null)
    {
        var found = new List<(PixelRect Rect, bool Purple)>();
        foreach (var hd in ScalesFor(size).SelectMany(sc => Headers(m, sc)).OrderByDescending(h => h.Rect.Width * h.Rect.Height))
            if (!found.Any(f => Overlap(f.Rect, hd.Rect))) found.Add(hd);
        // The gear and title matches are the costly part: only for the headers that stay.
        return [.. found.Select(f => new PanelHeader(f.Rect, f.Purple, Gear(m, f.Rect, size), LongTitle(m, f.Rect)))];
    }

    /// <summary>Panels up to this size (<see cref="PanelSize.Unit"/>) are searched at scale 1: the largest real fixture's size
    /// (3440x1440 at HUD 100 is 1.33).</summary>
    internal const double OneScaleUpTo = 1.34;

    /// <summary>The scale a search tries (party-gear-anchor.plan.md phase 3), one when the size is known (user, 2026-12-04: no
    /// search over sizes, also for big panels). Up to <see cref="OneScaleUpTo"/>: scale 1, which finds every fixture's headers,
    /// teal sets and gears as the five do (bars within 2 px; 1080p, 1440p 21:9 and 2560x1070, HUD 80–110, size 0.70–1.33).
    /// Larger (1440 rows at HUD 105–110, 4K): the size itself, so the panel looks to the search like a size-1 panel at scale 1,
    /// the middle of that range; tested on upscaled fixtures only until a real one arrives. Unknown: every scale.</summary>
    internal static IReadOnlyList<double> ScalesFor(PanelSize? size) => size switch
    {
        null => Scales,
        { Unit: <= OneScaleUpTo } => [1],
        { Unit: var u } => [u],
    };

    static List<(PixelRect Rect, bool Purple)> Headers(PanelMask m, double sc)
    {
        var found = new List<(PixelRect Rect, bool Purple)>();
        foreach (var (flag, purple) in new (ushort, bool)[] { (PanelMask.Green, false), (PanelMask.Purple, true) })
            foreach (var g in Group(HeaderRows(m, flag, sc), (int)Math.Round(4 * sc), starts: true))
            {
                var hd = Header(m, flag, g, sc);
                if (hd is { } r && !found.Any(f => Overlap(f.Rect, r))) found.Add((r, purple));
            }
        return found;
    }

    // Header rows: runs of the colour with the title's letters closed over (gaps up to 40 px); a row through the title is
    // only 35 % colour (exceptions2's small header), the whole header 60 %.
    static List<(int Y, int S, int E)> HeaderRows(PanelMask m, ushort flag, double sc)
    {
        var rows = new List<(int, int, int)>();
        for (int y = m.Y; y < m.Y + m.H; y++)
            foreach (var (s, e) in m.Runs(y, m.X, m.X + m.W, flag, (int)(36 * sc), (int)(40 * sc)))
                if (m.Share(s, y, e, y + 1, flag) >= 0.35) rows.Add((y, s, e));
        return rows;
    }

    static PixelRect? Header(PanelMask m, ushort flag, Rows g, double sc)
    {
        if (g.Count < 6 * sc) return null;
        // The start most rows share, not the top row's: a corner row can start late (1440p native.mp4, 925.5 s: 2626, the other 34 at 2622).
        int x0 = Median(g.Starts!), x1 = g.E, mid = (g.Y0 + g.Y1) / 2;
        if (HeaderAt(m, flag, x0, x1, mid, sc) is { } hit) return hit;
        // A scene in the header's colour above or below it merges into the group and moves its midpoint off the header
        // (belgardin 214 s, 512 s: purple mist above 2번 파티): retry through the group's densest row.
        int bestY = mid;
        double best = -1;
        for (int y = g.Y0; y <= g.Y1; y++)
            if (m.Share(x0, y, x1, y + 1, flag) is var sh && sh > best) (best, bestY) = (sh, y);
        return bestY != mid ? HeaderAt(m, flag, x0, x1, bestY, sc) : null;
    }

    static PixelRect? HeaderAt(PanelMask m, ushort flag, int x0, int x1, int cy, double sc)
    {
        int w = x1 - x0;
        // Height: the median vertical run through cy, over the columns that have the colour there (the
        // title's letters and the buttons on a purple bar break any one row or column).
        var tops = new List<int>();
        var bottoms = new List<int>();
        for (int x = x0; x < x1; x++)
        {
            if (!m.Is(x, cy, flag)) continue;
            int t = cy, b = cy;
            while (m.Is(x, t - 1, flag)) t--;
            while (m.Is(x, b + 1, flag)) b++;
            tops.Add(t);
            bottoms.Add(b);
        }
        if (tops.Count < 0.4 * w) return null;
        int y0 = Median(tops), y1 = Median(bottoms) + 1, h = y1 - y0;
        if (h < 12 * sc || h > 60 * sc || w < 2.5 * h || m.Share(x0, y0, x1, y1, flag) < 0.6) return null;
        return new PixelRect(x0, y0, w, h);
    }

    // The title: bright letters from the left, gaps up to 0.6 h. The 4-man title spans 0.9–1.0 h, a numbered one 1.8–2.1 h.
    static bool LongTitle(PanelMask m, PixelRect r)
    {
        int h = r.Height, y0 = r.Y + h / 5, y1 = Bottom(r) - h / 5, first = -1, last = -1;
        for (int x = r.X; x < r.X + r.Width; x++)
        {
            int bright = 0;
            for (int y = y0; y < y1; y++) if (m.In(x, y) && m.Luma(x, y) > 160) bright++;
            if (bright < 2) continue;
            if (first >= 0 && x - last > 0.6 * h) break;
            if (first < 0) first = x;
            last = x;
        }
        return first >= 0 && last - first > 1.4 * h;
    }

    // The gear cut from party box.mp4 24 s, matched at 0.6–1.15× (the buttons don't scale exactly with the header's
    // measured height: B's header counts its green frame). Mine scores 0.84–1.0, any other place 0.58 at most.
    const double MinGear = 0.75;

    internal static bool Gear(PanelMask m, PixelRect r, PanelSize? size = null) => GearBox(m.Img, r, size) is not null;

    /// <summary>The gear's box at the header <paramref name="r"/>'s right end, or null (none matches <see cref="MinGear"/>).
    /// <paramref name="size"/>: the gear at the one side it gives; null tries six sizes round the header's height.</summary>
    internal static PixelRect? GearBox(Image img, PixelRect r, PanelSize? size = null)
    {
        int h = r.Height;
        var area = new PixelRect(r.X + r.Width / 2, r.Y - (int)(0.4 * h), r.Width / 2 + 5 * h, (int)(1.8 * h));
        var (score, box) = size is { } s ? PanelGlyphs.GearOfSide(img, area, s.GearSide) : PanelGlyphs.GearAt(img, area, h / 24.0);
        return score >= MinGear ? box : null;
    }

    /// <summary>The slots under <paramref name="hd"/>, top to bottom (A, B, the other panel, its narrow form), or the four
    /// of layout D side by side: one HP bar each, equal heights at an equal pitch.</summary>
    public static (List<PanelBar> Bars, bool Sideways) Slots(PanelMask m, PixelRect hd)
    {
        int h = hd.Height;
        var columns = BarColumns(m, h, Bottom(hd), Bottom(hd) + 15 * h, hd.X - h, hd.X + 14 * h)
            .Where(c => c[0].X0 >= hd.X - h && c[0].X0 <= hd.X + 4 * h).ToList();
        List<PanelBar>? best = null;
        int bestOwn = 0;
        foreach (var col in columns)
        {
            var run = Complete(m, col, Regular(col, b => b.Y0, b => b.H), Bottom(hd), h);
            if (run.Count == 0 || run[0].Y0 - Bottom(hd) > 3 * h) continue;
            // Equal counts: more rows of their own (OwnRows, not bars: a locked bar has none), then the longer bars. A column through the class
            // emblems and the bars' start holds as many rows (belgardin at 68 s, cold start: x 4–124 beside the bars' 58–283), and the HP bars are the panel's longest shapes.
            if (best is not null && run.Count < best.Count) continue;
            int own = run.Sum(b => OwnRows(m, b, h));
            if (best is null || run.Count > best.Count || own > bestOwn
                || own == bestOwn && Median([.. run.Select(b => b.W)]) > Median([.. best.Select(b => b.W)]))
                (best, bestOwn) = (run, own);
        }
        if (best is null) return ([], false);
        // A column found inside the bars (right of the digit) can hold more of them than the bars' own left edge: the
        // bars start at the leftmost column that shares a bar and has a row of its own in a bar at one's height.
        int left = columns.Where(c => c.Any(b => best.Any(x => Math.Abs(b.Y0 - x.Y0) <= 2 && Math.Abs(b.X1 - x.X1) <= 6)))
            .Where(c => c.Any(b => best.Any(x => Math.Abs(b.Y0 - x.Y0) <= 2) && OwnRows(m, b, h) > 0))
            .Select(c => c[0].X0).DefaultIfEmpty(best[0].X0).Min();
        best = [.. best.Select(b => b with { X0 = Math.Min(b.X0, left) })];
        if (best.Count > 1) return (Extend(m, Snapped(m, best, h)), false);
        var first = best[0];
        var row = BarColumns(m, h, first.Y0 - 3, first.Y1 + 3, first.X1, m.X + m.W)
            .SelectMany(c => c)
            .Where(b => Math.Abs(b.Y0 - first.Y0) <= 3 && Math.Abs(b.H - first.H) <= 3 && Math.Abs(b.W - first.W) <= 0.12 * first.W)
            .Prepend(first).OrderBy(b => b.X0).ToList();
        var side = Regular(row, b => b.X0, b => b.H);
        // Snapped after the row search: a moved first bar would no longer match its neighbours' width and pitch.
        return side.Count > 1 && side[0] == first ? ([.. side.Select(b => b with { X0 = LeftEnd(m, b, h) })], true) : (Snapped(m, best, h), false);
    }

    // The bar's rows with a long run (3 h, as BarColumns asks) that starts within BarColumns' grouping tolerance of its left edge,
    // the group's median: a row further off in a long chain of starts isn't counted. BarColumns measures a column over the whole area under the header, so one made only of a red scene's rows below the panel takes in
    // the real bars and is wider (1440p native.mp4, 576 s: x 2587–3009 with 0 of 4 bars' rows, the bars' 2702–2945 with 4).
    static int OwnRows(PanelMask m, PanelBar b, int h)
    {
        double tol = Math.Max(3, 0.15 * h);
        return Enumerable.Range(b.Y0, b.H).Count(y => m.Runs(y, b.X0 - h, b.X1 + h, PanelMask.Bar, 3 * h, 1).Any(r => Math.Abs(r.Item1 - b.X0) <= tol));
    }

    // The bars' left end by their own rows (구원의 종탑, 2026-11-29): a red or dark scene past the bar's end stretches every
    // row's run to a different length and the rows through the name start where its letters end, so the column picked
    // can start inside the bar (54 px in on the 23:26 capture) and the icon box then lands on the red. Each row of the bar
    // that holds bar colour at 2/5 of its width is followed left (gaps of h/20 closed, 1 px at least) to where the colour
    // stops; the leftmost start that 20 % of the rows share (2 at least, within h/10, 2 px at least) is the bar's left end
    // when it lies more than that left of the found one. It only moves left: on a blurred stream (jong_other) or an away B bar (box_01_B) fewer
    // rows reach the true left than reach the name, so a move right would cut the bar. Rows that run on past 3 h (a scene
    // with no frame between) don't count; with no start shared the found end stays. A column of bars takes the median of
    // its bars' ends. Bars snapped to their dark frame move only past the snap's reach (0.8 bar heights, the 종탑 case): a red
    // scene left of the frame (belgardin's veins at 68 s, a cold start) carries the walk a few px past it where the frame blends.
    static List<PanelBar> Snapped(PanelMask m, List<PanelBar> bars, int h)
    {
        (bars, bool framed) = FrameSnapped(m, bars);
        var ends = bars.Select(b => LeftEnd(m, b, h)).ToList();
        int x0 = bars.Count == 1 ? ends[0] : Median([.. ends]);
        if (framed && bars[0].X0 - x0 <= 0.8 * bars[0].H) return bars;
        return [.. bars.Select(b => b with { X0 = x0 })];
    }

    /// <summary>The bars' left end at their dark frame, by exact colour (belgardin: the found end drifted 48–58 with the scene
    /// through the gap left of the bars): from 0.8 bar heights left to 1.6 right (veins can carry the found end 22 px out), the column whose left neighbour is near black on 70 % of the
    /// fill rows and which with the next two holds bar colour there; of several, the one matching on most rows, then the nearest
    /// (belgardin at 68 s: the emblem's and the veins' edges match on 16–21 of 22 rows, the frame on all 22). Every bar takes the median of those found when half of
    /// them or more have one; else the bars stay (a red scene through the gap: LeftEnd and the tracker's kept panel).</summary>
    static (List<PanelBar> Bars, bool Framed) FrameSnapped(PanelMask m, List<PanelBar> bars)
    {
        var found = new List<int>();
        foreach (var b in bars)
        {
            var (y1, y2) = PartyPanelReader.FillRows(b);
            int reach = (int)(0.8 * b.H), best = -1, bestScore = 0;
            for (int x = b.X0 - reach; x <= b.X0 + 2 * reach; x++)
            {
                int rows = y2 - y1 + 1, dark = 0, bar = 0;
                for (int y = y1; y <= y2; y++)
                {
                    if (FrameDark(m, x - 1, y)) dark++;
                    if (m.Is(x, y, PanelMask.Bar) && m.Is(x + 1, y, PanelMask.Bar) && m.Is(x + 2, y, PanelMask.Bar)) bar++;
                }
                int score = dark + bar;
                if (dark >= 0.7 * rows && bar >= 0.7 * rows
                    && (best < 0 || score > bestScore || score == bestScore && Math.Abs(x - b.X0) < Math.Abs(best - b.X0)))
                    (best, bestScore) = (x, score);
            }
            if (best >= 0) found.Add(best);
        }
        if (found.Count * 2 < bars.Count) return (bars, false);
        int x0 = Median(found);
        return ([.. bars.Select(b => b with { X0 = x0 })], true);
    }

    // The bar's dark frame (a pixel or two at 1080p) ends the walk: gaps are closed over letters, never over it (belgardin's
    // red veins left of the frame took the bars 21 px out).
    static bool FrameDark(PanelMask m, int x, int y)
    {
        if (!m.In(x, y)) return true;
        var (b, g, r) = m.Img.Pixel(x, y);
        return BarEnd.Frame(r, g, b);
    }

    internal static int LeftEnd(PanelMask m, PanelBar b, int h)
    {
        int at = b.X0 + b.W * 2 / 5, lo = b.X0 - 3 * h, tol = Math.Max(2, h / 10), gap = Math.Max(1, h / 20);
        var starts = new List<int>();
        for (int y = b.Y0; y < b.Y1; y++)
        {
            if (!m.Is(at, y, PanelMask.Bar)) continue;
            int x = at;
            while (x > lo)
            {
                int step = 1;
                while (step <= gap + 1 && !m.Is(x - step, y, PanelMask.Bar) && !FrameDark(m, x - step, y)) step++;
                if (step > gap + 1 || !m.Is(x - step, y, PanelMask.Bar)) break;
                x -= step;
            }
            if (x > lo) starts.Add(x);
        }
        int need = Math.Max(2, (int)Math.Ceiling(0.2 * b.H));
        starts.Sort();
        foreach (int s in starts)
            if (starts.Count(v => v >= s && v <= s + tol) >= need) return s < b.X0 - tol ? s : b.X0;
        return b.X0;
    }

    // A locked bar (광기, 세르카's missed gimmick: grey past the HP) isn't bar colour on its right part, so the row
    // measure loses it, and the bars left over sit at uneven pitches (세르카2: 165, 83) or start too far below the header
    // (광기). The pitch is the column's smallest between two like bars; the run grows up to the header and over gaps at
    // that pitch, each new bar passing the check Extend uses.
    static List<PanelBar> Complete(PanelMask m, List<PanelBar> col, List<PanelBar> run, int top, int h)
    {
        if (run.Count == 0) return run;
        // A faint slot is checked at the bars' own left end: a column found right of it (its rows broken by the digit) put the
        // digit box and the red start past where they are (벨가르딘 하드 4:29 at 274 s: x 88 for 72, a drained slot 2 under a
        // 15 % slot 3, the whole panel lost). The bars added keep the column's start; Snapped sets every bar's after.
        // At most 0.8 bar heights left, the frame snap's reach (review: a walk on into a red scene or the emblem would move
        // the dead test's icon box off the emblem).
        int x0 = Median([.. run.Select(b => LeftEnd(m, b, h))]) is var le && run[0].X0 - le <= 0.8 * run[0].H ? Math.Min(run[0].X0, le) : run[0].X0;
        bool Faint(PanelBar b) => PartyPanelFinder.Faint(m, b with { X0 = x0 });
        bool FaintEndSlot(PanelBar b) => PartyPanelFinder.FaintEndSlot(m, b with { X0 = x0 });
        var like = col.Where(b => Math.Abs(b.H - run[0].H) <= Math.Max(3, 0.2 * run[0].H)).OrderBy(b => b.Y0).ToList();
        int pitch = like.Zip(like.Skip(1), (a, b) => b.Y0 - a.Y0).Where(d => d >= run[0].H).DefaultIfEmpty(0).Min();
        if (pitch == 0) return run;
        pitch = Split(m, like, pitch, x0);
        int lastSeen = like[^1].Y0;
        int tol = Math.Max(3, (int)(0.08 * pitch));
        var first = run[0];
        for (int n = run.Count; n < 4 && first.Y0 - pitch > top && first with { Y0 = first.Y0 - pitch, Y1 = first.Y1 - pitch } is var up && (Fits(m, up) || FaintEndSlot(up)); n++)
            first = up;
        var bars = new List<PanelBar> { first };
        while (bars.Count < 4)
        {
            var next = bars[^1] with { Y0 = bars[^1].Y0 + pitch, Y1 = bars[^1].Y1 + pitch };
            var seen = like.FirstOrDefault(b => Math.Abs(b.Y0 - next.Y0) <= tol);
            if (seen.W > 0) bars.Add(seen);
            else if (Fits(m, next) || Gone(m, next, pitch, bars.Count + 2 <= 4) || next.Y0 < lastSeen && Faint(next) || FaintEndSlot(next)) bars.Add(next);
            else break;
        }
        return bars.Count >= run.Count ? bars : run;
    }

    /// <summary>Bars found two or three slots apart and none between (partypanel_ingame_test.mp4 77 s: slots 1 and 4 of four,
    /// slot 2 dead and slot 3 at 51 % lost to the row measure): the pitch is split where every slot between holds a bar that fits
    /// or a faint one, at no less than 1.2 bar heights (layout A: 104 px for 28).</summary>
    static int Split(PanelMask m, List<PanelBar> like, int pitch, int x0)
    {
        int i = Enumerable.Range(0, like.Count - 1).First(j => like[j + 1].Y0 - like[j].Y0 == pitch);
        var a = like[i];
        for (int k = 3; k >= 2; k--)
        {
            double sub = pitch / (double)k;
            if (sub < 1.2 * a.H) continue;
            if (Enumerable.Range(1, k - 1).Select(j => (int)Math.Round(j * sub))
                .All(d => a with { Y0 = a.Y0 + d, Y1 = a.Y1 + d } is var b && (Fits(m, b) || Faint(m, b with { X0 = Math.Min(b.X0, x0) }))))
                return (int)Math.Round(sub);
        }
        return pitch;
    }

    /// <summary>A slot the row measure loses, asked only between found bars at their pitch (partypanel_ingame_test.mp4): a live
    /// member's bar whose see-through lost HP shows a dark scene (77 s, slot 3 at 51 %: red, then (4,13,20)) or the dim grey of
    /// some bars' lost HP (616 s, slot 3 at 21 %: a few dark columns, then (69,69,69): PanelMask.Dim), or a dead member's,
    /// near black end to end (13,17,21) under the dead emblem. Hurt: HP red from the bar's left end on its fill rows and not just
    /// above or below it (a red scene is red there too), then bar colour or near black on the clean rows (above and below the
    /// name, whose letters would count as neither). Dead: near black on the clean rows past the digit, and the emblem.</summary>
    internal static bool Faint(PanelMask m, PanelBar b)
    {
        var (y1, y2) = PartyPanelReader.FillRows(b);
        int w = Math.Max(3, b.H / 2), from = b.X0 + 1, to = b.X0 + 1 + w;
        bool red = m.Share(from, y1, to, y2 + 1, PanelMask.Red) >= 0.7
            && m.Share(from, b.Y0 - 4, to, b.Y0 - 1, PanelMask.Red) < 0.3
            && m.Share(from, b.Y1 + 1, to, b.Y1 + 4, PanelMask.Red) < 0.3;
        if (red) return Clean(m, b, to, (r, g, bl) => (PanelMask.Classify(r, g, bl) & (PanelMask.Red | PanelMask.Grey)) != 0 || PanelMask.Dim(r, g, bl) && Math.Max(r, Math.Max(g, bl)) <= LostGreyMax || Math.Max(r, Math.Max(g, bl)) <= EmptyMax);
        int h = b.H;
        var icon = Rect(b.X0 - 2.1 * h, b.Y0 - 0.73 * h, 2.1 * h, 2.1 * h);   // layout A's icon, as the slot read places it
        return Clean(m, b, b.X0 + 2 * h, (r, g, bl) => Math.Max(r, Math.Max(g, bl)) <= EmptyMax) && DeadCheck.IsDead(m.Img, icon)
            || Drained(m, b);
    }

    /// <summary>A living member's bar drained to a sliver (user 2026-12-10, 벨가르딘 하드 4:29: 0.1 % HP; a search then lost the
    /// slot, or with a short bar above it the whole panel): too little red at its left end to read as hurt and no death emblem.
    /// The see-through empty bar is dark on its clean rows past the sliver (max channel 48 or less on 70 %: 0.86–1.0 on that
    /// clip's purple scene, 0.66 a frame where the scene brightens; the dead test's near black, 36, took 0.67) and its slot digit
    /// reads, which a dark scene alone doesn't give.</summary>
    static bool Drained(PanelMask m, PanelBar b) =>
        Clean(m, b, b.X0 + 1 + Math.Max(3, b.H / 2), (r, g, bl) => Math.Max(r, Math.Max(g, bl)) <= DrainedMax) && DimDigit(m, b);

    /// <summary>A faint slot past either end of the bars found (party-panel-red-dead.plan.md step 5: my own dead bar first, a
    /// dead or nearly dead last member): faint as between (<see cref="Faint"/>) and its slot digit read, bright or in the dim
    /// gold a dead or away bar draws it in. The emblem and a dark bar alone matched a red icon on the other panel (ex1_other);
    /// with the digit too, a slot that is not there isn't added.</summary>
    static bool FaintEndSlot(PanelMask m, PanelBar b) => Faint(m, b) && DimDigit(m, b);

    /// <summary>A kept layout A slot that shows a dead member however bright the scene behind its see-through bar: the emblem
    /// in its icon box and its digit in the dim gold a dead bar draws. <see cref="Faint"/> also wants the empty bar near black,
    /// which a bright scene breaks (partypanel_ingame_test 81 s, fire behind the dead bar). Asked only of a bar the kept panel
    /// already had, so a red icon elsewhere (ex1_other) isn't added; a member who left leaves neither.</summary>
    internal static bool DeadShows(PanelMask m, PanelBar b)
    {
        int h = b.H;
        return DeadCheck.IsDead(m.Img, Rect(b.X0 - 2.1 * h, b.Y0 - 0.73 * h, 2.1 * h, 2.1 * h)) && DimDigit(m, b);   // layout A's icon, as the slot read places it
    }

    /// <summary>A kept layout A slot whose member is still in the party, however its bar looks (user 2026-12-10, 종탑 1관문: a dead
    /// slot 3 above a slot 4 at 20 %, and both left the panel until they stood again): the class icon in its icon box (a class
    /// matched, PartyIcons) or the death emblem, and the slot digit, bright or dim. The bar's own colours are not asked: an empty,
    /// drained or dead bar, or a scene through it, doesn't take a member out; the icon gone (a member who left) does. Asked only of
    /// a bar the kept panel already had, as DeadShows.</summary>
    internal static bool IconShows(PanelMask m, PanelBar b)
    {
        // The digit first: its box is small, the class match (PartyIcons, every class at four sizes) is the costly part (review).
        var mark = PartyPanelReader.MarkBox(b);
        if (PanelGlyphs.ReadMark(m, mark).Digit is null && !DimDigit(m, mark)) return false;
        int h = b.H;
        var box = Rect(b.X0 - 2.1 * h, b.Y0 - 0.73 * h, 2.1 * h, 2.1 * h);   // layout A's icon, as the slot read places it
        return DeadCheck.IsDead(m.Img, box) || PartyIcons.Read(m.Img, box).Class is not null;
    }

    static bool DimDigit(PanelMask m, PanelBar b) => DimDigit(m, PartyPanelReader.MarkBox(b));

    static bool DimDigit(PanelMask m, PixelRect mark) =>
        PartyPanelReader.BarGround(m, mark) && PanelGlyphs.ReadMark(m, mark, dim: true).Digit is not null;

    // The share of a bar's clean rows (the first three and last three fill rows) from x on to its end that pass.
    static bool Clean(PanelMask m, PanelBar b, int x0, Func<int, int, int, bool> pass)
    {
        var (y1, y2) = PartyPanelReader.FillRows(b);
        int on = 0, all = 0;
        foreach (int y in new[] { y1, y1 + 1, y1 + 2, y2 - 2, y2 - 1, y2 })
            for (int x = x0; x < b.X1 - 2; x++)
            {
                if (!m.In(x, y)) continue;
                all++;
                var (bl, g, r) = m.Img.Pixel(x, y);
                if (pass(r, g, bl)) on++;
            }
        return all > 0 && on >= 0.7 * all;
    }

    // Bars the row measure lost at the pitch the others set (a red scene running into an away bar, party box.mp4 136 s):
    // 80 % of the predicted rows hold bar colour on the right 60 % (or the dim grey a lost-HP part shows on some
    // bars, exceptions2's slot 4), the bar starts with bar colour and a strip a quarter
    // to half a bar height left of it (past the bar's dark frame) mostly doesn't (a red scene would).
    static List<PanelBar> Extend(PanelMask m, List<PanelBar> bars)
    {
        int pitch = bars[1].Y0 - bars[0].Y0;
        while (bars.Count < 4)
        {
            var b = bars[^1] with { Y0 = bars[^1].Y0 + pitch, Y1 = bars[^1].Y1 + pitch };
            if (!Fits(m, b) && !Gone(m, b, pitch, bars.Count + 2 <= 4)) break;
            bars.Add(b);
        }
        return bars;
    }

    /// <summary>A dead member's bar, dimmed past the bar check, between two that fit (세르카 at 2 s: slot 3 dead, slot 4 lost
    /// below it): a bar fits a pitch further on, within the panel's four. A dead last member needs its digit too
    /// (<see cref="FaintEndSlot"/>): the emblem alone also matched a red icon on the other panel (ex1_other).</summary>
    static bool Gone(PanelMask m, PanelBar b, int pitch, bool between) =>
        between && Fits(m, b with { Y0 = b.Y0 + pitch, Y1 = b.Y1 + pitch });

    static bool Fits(PanelMask m, PanelBar b)
    {
        int rows = 0;
        for (int y = b.Y0; y < b.Y1; y++)
            if (m.ShareBarOrDim(b.X0 + b.W * 2 / 5, y, b.X1 - 1) >= 0.45 || HalfFull(m, b, y)) rows++;
        return rows >= 0.8 * b.H && m.In(b.X0, b.Y1 - 1) && m.In(b.X0, b.Y0)
            && m.Share(b.X0, b.Y0, b.X0 + 3, b.Y1, PanelMask.Bar) >= 0.6
            && m.Share(b.X0 - b.H / 2, b.Y0, b.X0 - b.H / 4, b.Y1, PanelMask.Bar) <= 0.5;
    }

    // A hurt bar with nothing grey behind its fill (the scene shows through: native.mp4 935.5 s, slot 4 at 61 %, 35 % bar
    // colour on the right 60 %): its fill runs unbroken from 40 to 50 % of the bar. A bar under half its HP is still lost.
    static bool HalfFull(PanelMask m, PanelBar b, int y) =>
        m.Share(b.X0 + b.W * 2 / 5, y, b.X0 + b.W / 2, y + 1, PanelMask.Bar) >= 0.9;

    // HP bars as columns. Unbroken rows of bar colour (red fill, grey lost HP, dark away bar) at least 3 h long give each
    // column's left edge and width (the rows above and below the name); then every row of the band is measured across
    // the right 60 % of that width (the slot digit and the name's start stay left of it), and runs of rows at least 45 % bar colour are the bars: the name's letters (white on red, dim on an
    // away bar) leave more than that, the thin gaps between B's stacked bars and the buff row under A much less.
    internal static List<List<PanelBar>> BarColumns(PanelMask m, int h, int ya, int yb, int xa, int xb)
    {
        ya = Math.Max(m.Y, ya);
        yb = Math.Min(m.Y + m.H, yb);
        var rows = new List<(int Y, int S, int E)>();
        for (int y = ya; y < yb; y++)
            foreach (var (s, e) in m.Runs(y, xa, xb, PanelMask.Bar, 3 * h, 1)) rows.Add((y, s, e));
        var columns = new List<List<PanelBar>>();
        foreach (var cluster in Cluster(rows, Math.Max(3, 0.15 * h)))
        {
            if (cluster.Count < 2) continue;
            int x0 = Median([.. cluster.Select(r => r.S)]), x1 = Median([.. cluster.Select(r => r.E)]);
            var bars = new List<PanelBar>();
            int start = -1;
            for (int y = ya; y <= yb; y++)
            {
                bool bar = y < yb && m.Share(x0 + (x1 - x0) * 2 / 5, y, x1 - 1, y + 1, PanelMask.Bar) >= 0.45;
                if (bar && start < 0) start = y;
                if (bar || start < 0) continue;
                if (y - start >= 0.5 * h && y - start <= 1.3 * h) bars.Add(new PanelBar(x0, start, x1, y));
                start = -1;
            }
            if (bars.Count > 0) columns.Add(bars);
        }
        return columns;
    }

    static IEnumerable<List<(int Y, int S, int E)>> Cluster(List<(int Y, int S, int E)> rows, double tol)
    {
        var cur = new List<(int Y, int S, int E)>();
        foreach (var r in rows.OrderBy(r => r.S))
        {
            if (cur.Count > 0 && r.S - cur[^1].S > tol) { yield return cur; cur = []; }
            cur.Add(r);
        }
        if (cur.Count > 0) yield return cur;
    }

    /// <summary>The longest run of up to four bars with equal sizes (<paramref name="sizeTol"/>: 20 %, a bar's frame may
    /// count or not) and an equal pitch (8 %, at least 3 px); with <paramref name="across"/>, lined up across the run as well
    /// (within 7 % of a bar's size, at least 3 px) and within <paramref name="spans"/> from the run's first bar.</summary>
    public static List<PanelBar> Regular(List<PanelBar> bars, Func<PanelBar, int> at, Func<PanelBar, int> size, double sizeTol = 0.2,
        Func<PanelBar, int>? across = null, Func<PanelBar, PanelBar, bool>? spans = null)
    {
        var best = new List<PanelBar>();
        for (int i = 0; i < bars.Count; i++)
        {
            var run = new List<PanelBar> { bars[i] };
            foreach (var b in bars.Skip(i + 1))
            {
                if (Math.Abs(size(b) - size(run[0])) > Math.Max(3, sizeTol * size(run[0]))) continue;
                if (across is not null && Math.Abs(across(b) - across(run[0])) > Math.Max(3, 0.07 * size(run[0]))) continue;
                if (spans is not null && !spans(run[0], b)) continue;
                if (run.Count == 1) { if (at(b) - at(run[0]) >= size(run[0])) run.Add(b); continue; }
                int pitch = at(run[1]) - at(run[0]), d = at(b) - at(run[^1]);
                if (Math.Abs(d - pitch) <= Math.Max(3, 0.08 * pitch)) run.Add(b);
            }
            if (run.Count > best.Count) best = run;
        }
        return [.. best.Take(4)];
    }

    const ushort Fill = PanelMask.TealFill | PanelMask.DimTeal;

    /// <summary>Layout C's thin HP bars (teal, orange or red fill, dim teal when away, a white shield) as a column or a sideways
    /// row, or none.</summary>
    // size: the panel's, when known (ScalesFor); null tries every scale.
    public static (List<PanelBar> Bars, bool Sideways) TealBars(PanelMask m, PanelSize? size = null)
    {
        // The factor that finds the most bars: a smaller one can find some of a bigger panel's.
        (List<PanelBar> Bars, bool Sideways) best = ([], false);
        // On a tie the set with more teal-started bars, then more fill along its bars (review: an any-colour set at one scale
        // must not beat a regular one at another).
        (int, int, int) Score(List<PanelBar> b) => (b.Count, b.Count(x => StartsTeal(m, x)), b.Sum(x => x.W));
        foreach (double sc in ScalesFor(size))
            if (TealBars(m, sc) is { Bars: var b } found && Score(b).CompareTo(Score(best.Bars)) > 0) best = found;
        // The column's missing slots only after the scale and the side are chosen: added slots must not tip either choice.
        return best.Sideways ? best : (Completed(m, best.Bars), false);
    }

    static (List<PanelBar> Bars, bool Sideways) TealBars(PanelMask m, double sc)
    {
        var loose = TealCandidates(m, sc, loose: true);
        // The regular set from teal-started bars only: orange and red (TealLow) are also gold digits and the A layout's red
        // fill, so a bar in those colours is only taken beside a teal set (WithShort).
        var bars = loose.Where(b => Shaped(b, sc) && StartsTeal(m, b)).ToList();
        // Widths within 30 %: where the grey (lost HP) end blurs, a row's run stops at the teal (party box 84 s at 4/3). Lined
        // up as the column is checked below: over a whole 8-man screen a run elsewhere between two of the column's bars set
        // the pitch (cut-0-18m.mp4 918 s: my column missed beside the other panel).
        // A column spans at most 3 pitches: gold digits lined up over 11 lengths (box_24_A) are not one.
        var column = Regular([.. bars.OrderBy(b => b.Y0)], b => b.Y0, b => b.W, 0.3, b => b.X0, InColumnSpan);
        // Fewer than two teal-started bars (the others orange or red: everyone hurt): a column of bar-shaped runs in any fill
        // colour, taken only where every gap is a whole number of pitches by both the bars' length and height (gold digits
        // and A's red bars don't keep that); the panel's gear still has to be there (PartyPanelReader.Locate, CGear).
        if (column.Count < 2) column = AnyFillColumn(m, [.. loose.Where(b => Shaped(b, sc) && b.H >= MinTealHeight * sc).OrderBy(b => b.Y0)]);
        var row = Regular([.. bars.OrderBy(b => b.X0)], b => b.X0, b => b.W, 0.3);
        // A hurt member's run stops where the dark lost HP starts (C_110.mp4 60 s: orange 26 px of 45), too short for the
        // widths above: taken back at the set's left edge and pitch, then every bar is the longest one's width (the game
        // draws them one length, and the slot read places the icon from it).
        column = Widest(WithShort(column, loose, b => b.Y0, b => b.X0, ColumnPitch));
        row = Widest(WithShort(row, loose, b => b.X0, b => b.Y0));
        bool aligned(List<PanelBar> l, Func<PanelBar, int> along) => l.Count >= 2 && l.All(b => Math.Abs(along(b) - along(l[0])) <= Math.Max(3, 0.07 * l[0].W));
        if (aligned(column, b => b.X0) && (!aligned(row, b => b.Y0) || column.Count >= row.Count)) return (column, false);
        return aligned(row, b => b.Y0) ? (row, true) : ([], false);
    }

    internal static List<PanelBar> WithShort(List<PanelBar> set, List<PanelBar> cands, Func<PanelBar, int> along, Func<PanelBar, int> across,
        Func<List<PanelBar>, int>? pitchOf = null)
    {
        if (set.Count < 2) return set;
        var first = set[0];
        int pitch = pitchOf?.Invoke(set) ?? set.Zip(set.Skip(1), (a, b) => along(b) - along(a)).Min();
        if (pitch <= 0) return set;
        int kMax = (int)Math.Round((along(set[^1]) - along(first)) / (double)pitch) + 1;   // within the set's span, one slot past each end
        // In a column any of the panel's 4 slots, and a bar longer than the set's up to the length its pitch gives (1440p
        // native.mp4 693 s: slots 1 and 2 of the column hurt, slot 3 orange, slot 4 longer and two pitches on; placed by the
        // pitch instead it was 1 px low, then lost). Past that length the run goes on into a light scene (C_110.mp4 82.5 s).
        double longest = pitchOf is null ? first.W - 1 : Math.Max(first.W - 1, pitch / PitchPerLength * (1 + PanelBarTable.GuessTol));
        int slots = pitchOf is null ? kMax : Math.Max(kMax, 3);
        var all = new List<PanelBar>(set);
        int Slot(PanelBar c) => (int)Math.Round((along(c) - along(first)) / (double)pitch);
        // Those only the wider limits allow come last: they never take the place of a bar the narrow ones take.
        foreach (var c in cands.OrderBy(c => c.W >= first.W || Slot(c) > kMax))
        {
            if (all.Contains(c) || c.W > longest || Math.Abs(across(c) - across(first)) > Math.Max(3, 0.07 * first.W)
                || Math.Abs(c.H - first.H) > Math.Max(3, 0.3 * first.H)) continue;
            int k = Slot(c);
            if (k == 0 || k < -1 || k > slots || Math.Abs(along(c) - along(first) - k * pitch) > Math.Max(3, 0.08 * pitch)) continue;
            // Those two only at the set's height: a small scale cuts a bar to 3–4 of its 6 rows (c80_27), a bigger one finds it whole.
            if ((c.W >= first.W || k > kMax) && Math.Abs(c.H - first.H) > 1) continue;
            if (all.Any(o => Math.Abs(along(o) - along(c)) < pitch / 2)) continue;
            if (pitchOf is not null && all.Any(o => Math.Abs(along(o) - along(c)) > 3.35 * pitch)) continue;   // at most 3 pitches, first to last
            all.Add(c);
        }
        return all.Count > 4 ? set : [.. all.OrderBy(along)];
    }

    /// <summary>Layout C's column pitch is 1.8 bar lengths at every HUD 크기 (party-hp-read.plan.md "Table": 58.5 / 32, 80.5 / 45,
    /// party box 81.5 / 46). The set's smallest gap split into the whole number of pitches it spans: a hurt member between two
    /// found ones leaves a gap of two (C_110.mp4 66 s: slots 1 and 3 found, slot 2 orange at a third).</summary>
    internal const double PitchPerLength = 1.8;
    const double PitchPerHeight = 10;

    /// <summary>Whether <paramref name="step"/> is one pitch, not two, by the bars' height, which HP doesn't change.</summary>
    internal static bool OnePitch(double step, IReadOnlyList<PanelBar> bars) =>
        step <= 1.5 * PitchPerHeight * bars.Select(b => b.H).Order().ElementAt(bars.Count / 2);

    /// <summary>Within 3 pitches of <paramref name="first"/> by the bars' length or their height (either may be off: a run cut
    /// short by lost HP, a 5–6 px bar a px off).</summary>
    static bool InColumnSpan(PanelBar first, PanelBar b)
    {
        int span = b.Y0 - first.Y0;
        return span <= 3.35 * PitchPerLength * Math.Max(first.W, b.W) || span <= 3.35 * PitchPerHeight * (first.H + b.H) / 2.0;
    }

    static int ColumnPitch(List<PanelBar> set) => (int)Math.Round(ColumnStep(set));

    /// <summary>The pitch over the set's whole span (the smallest gap alone is a px or two off: 80 and 82 at 81), split as above.</summary>
    internal static double ColumnStep(List<PanelBar> set)
    {
        int gap = set.Zip(set.Skip(1), (a, b) => b.Y0 - a.Y0).Min();
        double unit = PitchPerLength * set.Max(b => b.W);
        // The bars' height, which HP doesn't change, must agree on the split (about 10 heights a pitch: 58.5 / 5–6,
        // 80.5 / 8–9): bars all cut short by lost HP give too small a length unit and would halve a real pitch.
        int byHeight = Math.Max(1, (int)Math.Round(gap / (PitchPerHeight * set.Select(b => b.H).Order().ElementAt(set.Count / 2))));
        int k = Math.Max(1, (int)Math.Round(gap / unit));
        if (k != byHeight) k = 1;
        double one = k > 1 && Math.Abs(gap / (double)k - unit) <= 0.15 * unit ? gap / (double)k : gap;
        int span = set[^1].Y0 - set[0].Y0, n = Math.Max(1, (int)Math.Round(span / one));
        return Math.Abs(span / (double)n - one) <= Math.Max(2, 0.05 * one) ? span / (double)n : one;
    }

    /// <summary>The column's slots the bar runs missed, placed at its pitch (user, 2026-11-29: the icon tells a member near death
    /// from a dead one). A slot between two found ones is taken where its bar spot shows a fill's start or the dark empty bar
    /// (lost HP is drawn near black: a fill under 8 px or none, or a dead member's); one past either end also needs its slot
    /// digit or crown. At most 4 slots.</summary>
    static List<PanelBar> Completed(PanelMask m, List<PanelBar> set)
    {
        if (set.Count is < 2 or >= 4) return set;
        double step = ColumnStep(set);
        int pitch = (int)Math.Round(step), w = set[0].W, h = set[0].H;
        if (pitch < 2 * h) return set;
        int x0 = set.Select(b => b.X0).Order().ElementAt(set.Count / 2);
        int last = (int)Math.Round((set[^1].Y0 - set[0].Y0) / step);
        var all = new List<PanelBar>(set);
        bool Free(int y0) => y0 >= m.Y && y0 + h <= m.Y + m.H && !all.Any(b => Math.Abs(b.Y0 - y0) < pitch / 2);
        // The gaps inside the set first: a false end slot must not take the fourth place from a real gap.
        foreach (int k in Enumerable.Range(1, Math.Max(0, last - 1)))
        {
            if (all.Count >= 4) break;
            int y0 = set[0].Y0 + (int)Math.Round(k * step);
            if (!Free(y0)) continue;
            var bar = new PanelBar(x0, y0, x0 + w, y0 + h);
            // A dead member's bar is the empty one, so the emblem adds nothing here (a red scene reads as the emblem: 세르카's
            // fire); the slot read tells dead from near death by it.
            if (TealStarts(m, bar) || TealEmpty(m, bar)) all.Add(bar);
        }
        // Then past each end, one slot further each time one is found (a 2-bar find can miss both ends). The slot digit
        // seldom reads on a scaled stream (C_110.mp4: none of 15 missed end slots), so the bar's own shape stands in for it: a
        // fill at the slot's left end, ±2 px for the pitch's rounding, with no fill just above and below it (a thin bar, not a
        // teal scene). A dark empty bar alone still needs the digit or crown.
        for (int lo = -1, hi = last + 1, added = 1; added > 0 && all.Count < 4;)
        {
            added = 0;
            foreach (bool up in new[] { true, false })
            {
                if (all.Count >= 4) break;
                int k = up ? lo : hi;
                if (EndSlot(m, set[0].Y0 + (int)Math.Round(k * step), x0, w, h, Free) is { } bar)
                {
                    all.Add(bar);
                    added++;
                    if (up) lo--; else hi++;
                }
            }
        }
        return [.. all.OrderBy(b => b.Y0)];
    }

    static PanelBar? EndSlot(PanelMask m, int y0, int x0, int w, int h, Func<int, bool> free)
    {
        int reach = Math.Max(2, h / 4);   // the pitch's rounding, in px that follow the bars' size (2 at 1070 rows)
        foreach (int dy in Enumerable.Range(0, 2 * reach + 1).Select(i => (i + 1) / 2 * (i % 2 == 0 ? 1 : -1)))
        {
            var bar = new PanelBar(x0, y0 + dy, x0 + w, y0 + dy + h);
            if (free(bar.Y0) && ThinFill(m, bar) is { } start) return bar with { X0 = start, X1 = start + w };   // at its own fill, as a found bar is
        }
        var at = new PanelBar(x0, y0, x0 + w, y0 + h);
        return free(y0) && TealEmpty(m, at) && TealMark(m, at) ? at : null;
    }

    /// <summary>Where a bar's fill (any colour, or away's dim teal) starts near its left end, when it runs on along the middle row
    /// between the bar's dark frame rows (the thin bar itself); null otherwise.</summary>
    static int? ThinFill(PanelMask m, PanelBar b)
    {
        // Px windows follow the bar's height (the LayoutC clips are 3440x1440 scaled to 2560x1070: 8 px bars at HUD 110; a 1440
        // or 4K capture draws them 1.35 or 2 times bigger), with the measured 1070-row values as the least.
        int y = (b.Y0 + b.Y1) / 2, from = b.X0 - 2, start = Math.Max(5, (int)Math.Round(0.65 * b.H));
        // The fill's own left end: past the frame's blend, 40–44 in C_110.mp4; framed, so a teal scene left of the bar isn't it.
        while (from <= b.X0 + start && !(m.Is(from, y, Fill) && Framed(m, from, y, b))) from++;
        if (from > b.X0 + start) return null;
        int to = from + Math.Max(4, b.H / 2) - 1, on = 0, edge = 0, all = 0;
        for (int x = from; x <= to && x < b.X1; x++)
        {
            all++;
            if (m.Is(x, y, Fill)) on++;
            if (Framed(m, x, y, b)) edge++;
        }
        if (all == 0 || on < 0.75 * all || edge < 0.75 * all) return null;
        // And the rest of a bar (review: a 4 px glow or gold glyph is no member): the fill, or a white shield after it, runs on
        // to near the bar's length, or stops and the near black lost HP fills the rest.
        int end = from, fillEnd = from;
        for (int x = from, gap = 0; x < from + b.W && gap <= BarFill.TealBlend; x++)
            if (m.Is(x, y, Fill | PanelMask.Grey)) { (end, gap) = (x, 0); if (m.Is(x, y, Fill)) fillEnd = x; }
            else gap++;
        var bar = new PanelBar(from, b.Y0, from + b.W, b.Y1);
        // The fill's own brightness (not a white shield's or the scene's) sets how dark the lost HP must be.
        bool runsOn = end - from + 1 >= 0.85 * b.W || DimAfter(m, bar, end + 1, Max(m, fillEnd, y));
        return runsOn && IconThere(m, bar) ? from : null;
    }

    /// <summary>The bar's frame round column <paramref name="x"/>: a row within 3 px above the bar and one within 3 px below it
    /// clearly darker than the fill on the middle row. A teal scene is fill colour itself (C_110.mp4 46 s: 4ca09f round the bars,
    /// so "no fill above or below" lost them), but the frame stays dark there too (0f5f52 above, 073935 below a 00a074 fill).</summary>
    static bool Framed(PanelMask m, int x, int y, PanelBar b)
    {
        if (!m.In(x, y)) return false;
        int lit = Max(m, x, y);
        bool Dark(int from, int to)
        {
            for (int yy = from; yy <= to; yy++)
                if (m.In(x, yy) && Max(m, x, yy) <= FrameShade * lit) return true;
            return false;
        }
        int near = Math.Max(3, (int)Math.Round(0.4 * b.H));   // 3 at 1070 rows' 8 px bars
        return Dark(b.Y0 - near, b.Y0 - 1) && Dark(b.Y1, b.Y1 + near - 1);
    }

    static int Max(PanelMask m, int x, int y)
    {
        var (bl, g, r) = m.Img.Pixel(x, y);
        return Math.Max(r, Math.Max(g, bl));
    }

    const double FrameShade = 0.65;
    /// <summary>The lost HP is never brighter than this, whatever the fill (C_110.mp4 46 s over a teal scene: up to 0x72).</summary>
    const int LostCap = 0x78;

    /// <summary>Past the fill, the lost HP: dark grey on most of the middle row (C_110.mp4: 2e2e2b–3d392d, max channel up to 0x45 on
    /// the scaled stream; near black on a clean capture).</summary>
    static bool DimAfter(PanelMask m, PanelBar b, int past, int lit)
    {
        int y = (b.Y0 + b.Y1) / 2, dark = 0, all = 0;
        for (int x = past; x < b.X1 - 2; x++)
        {
            if (!m.In(x, y)) continue;
            all++;
            var (bl, g, r) = m.Img.Pixel(x, y);
            // Or clearly darker than the bar's own fill: over a teal scene the see-through lost HP takes its tint (C_110.mp4 46 s:
            // 2f5f59–487269 after a 14bd94 fill).
            int v = Math.Max(r, Math.Max(g, bl));
            if (v <= DimMax || v <= Math.Min(FrameShade * lit, LostCap)) dark++;
        }
        return all > 0 && dark >= 0.7 * all;
    }

    // Icons light 7–16 % of their box at 0xa0 (C_110 / C_80 frames), more at 0x90; a dark or grey scene none.
    const int DimMax = 0x48, IconLit = 0x90;
    const double IconShare = 0.04;

    /// <summary>The class icon above the bar: its white and gold emblem lights a share of the icon box (a dead member's red emblem
    /// too). A stroke of fill colour in the scene has none there.</summary>
    internal static bool IconThere(PanelMask m, PanelBar b)
    {
        // A class the icon matcher knows, or the dead emblem (review: lit pixels alone let a bright scene stand in for an
        // icon, and a phantom 4th slot turns a party of 3 into 4). One icon match, only for an end slot the runs missed.
        var icon = TealIcon(b);
        return DeadCheck.IsDead(m.Img, icon) || PartyIcons.Read(m.Img, icon).Class is not null;
    }

    /// <summary>The icon box is lit: its emblem lights at least IconShare of it at IconLit. A fade dims the icon with the bar, so a
    /// dim bar under a dim icon is the panel fading (cut-0-18m.mp4 474–483 s), not a member away (28 s: dim bars, lit icons).</summary>
    internal static bool IconLights(Image img, PixelRect icon)
    {
        int all = 0, lit = 0;
        for (int y = Math.Max(icon.Y, 0); y < Math.Min(icon.Bottom, img.Height); y++)
            for (int x = Math.Max(icon.X, 0); x < Math.Min(icon.Right, img.Width); x++)
            {
                int p = y * img.Stride + x * 4;
                all++;
                if (Math.Max(img.Bgra[p + 2], Math.Max(img.Bgra[p + 1], img.Bgra[p])) >= IconLit) lit++;
            }
        return all > 0 && lit >= IconShare * all;
    }

    /// <summary>Layout C's class icon above its bar, as the slot read places it.</summary>
    internal static PixelRect TealIcon(PanelBar b)
    {
        double w = b.W;
        int cx = (b.X0 + b.X1) / 2;
        return Rect(cx - 0.6 * w, b.Y0 - 1.15 * w, 1.2 * w, 1.1 * w);
    }

    static bool TealMark(PanelMask m, PanelBar b)
    {
        double w = b.W;
        int cx = (b.X0 + b.X1) / 2;
        var (number, _) = PanelGlyphs.ReadMark(m, Rect(cx + 0.1 * w, b.Y0 - 1.2 * w, 0.65 * w, 0.5 * w));
        return number is not null || PanelGlyphs.ReadMark(m, Rect(cx - 0.6 * w, b.Y0 - 1.25 * w, 0.55 * w, 0.4 * w)).Crown != PartyLeader.None;
    }

    static PixelRect Rect(double x, double y, double w, double h) =>
        new((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h));

    /// <summary>The bar's fill (any colour) or the away dim teal at its left end.</summary>
    static bool TealStarts(PanelMask m, PanelBar b)
    {
        int y = (b.Y0 + b.Y1) / 2;
        for (int x = b.X0; x <= b.X0 + Math.Max(3, b.H / 2) && x < b.X1; x++)
            if (m.Is(x, y, Fill)) return true;
        return false;
    }

    /// <summary>A teal bar's spot past its first few px is the near black lost HP on most of its middle row: an empty bar or one
    /// whose fill is a few px (C_110.mp4: 0b1119–1c0c0b, max channel 0x1c; the scene there is 0x27 and up). A dark scene can
    /// pass it too: it is only asked where a slot is expected.</summary>
    internal static bool TealEmpty(PanelMask m, PanelBar b, int? past = null)
    {
        int y = (b.Y0 + b.Y1) / 2, from = Math.Max(past ?? 0, b.X0 + Math.Max(3, b.H / 2)), to = b.X1 - 2, dark = 0, all = 0;
        for (int x = from; x < to; x++)
        {
            if (!m.In(x, y)) continue;
            all++;
            var (bl, g, r) = m.Img.Pixel(x, y);
            if (Math.Max(r, Math.Max(g, bl)) <= EmptyMax || m.Is(x, y, PanelMask.TealFill) && x < from + 8) dark++;
        }
        return all > 0 && dark >= 0.7 * all;
    }

    const int EmptyMax = 0x24;
    const int DrainedMax = 0x30;   // a drained living bar's see-through dark (Drained): a little over the dead bar's near black
    const int LostGreyMax = 0x60;   // the dim grey of a lost-HP part, 45 45 45 with a 58 58 58 top row (ig_616); a light scene is not it (review)

    /// <summary>Layout C's thinnest bar: 5–6 px at HUD 80 (C_80.mp4, 1070 rows), 7–10 at 110. A's red runs and gold digits
    /// that line up are 3–4 (box_190_A).</summary>
    const double MinTealHeight = 4.5;

    static List<PanelBar> AnyFillColumn(PanelMask m, List<PanelBar> cands)
    {
        // Every chain of up to 4 bars down the column is weighed, not the first that fits in y order (review: a stray run that
        // fits the pitch could shut out the real next bar): the most bars wins, then the one whose gaps sit closest to whole
        // pitches.
        cands = Capped(cands);
        List<PanelBar> best = [];
        double bestOff = double.MaxValue;
        var chain = new List<PanelBar>();
        void Grow(int from, double off)
        {
            if (chain.Count >= 2 && Acceptable(m, chain) && (chain.Count > best.Count || chain.Count == best.Count && off < bestOff))
                (best, bestOff) = ([.. chain], off);
            if (chain.Count == 4) return;
            for (int i = from; i < cands.Count; i++)
            {
                var c = cands[i];
                double add = 0;
                if (chain.Count > 0)
                {
                    if (Step(chain, c) is not { } dev) continue;
                    add = dev;
                }
                chain.Add(c);
                Grow(i + 1, off + add);
                chain.RemoveAt(chain.Count - 1);
            }
        }
        Grow(0, 0);
        return best;
    }

    /// <summary>The 24 widest candidates, in y order: a column of many aligned runs (a list, text) would make the chain search slow.</summary>
    static List<PanelBar> Capped(List<PanelBar> cands) =>
        cands.Count <= MaxChainCandidates ? cands : [.. cands.OrderByDescending(b => b.W).Take(MaxChainCandidates).OrderBy(b => b.Y0)];

    const int MaxChainCandidates = 24;


    /// <summary>How far <paramref name="c"/>'s gap below the chain's last bar is from a whole number (1–3) of pitches, or null when
    /// it doesn't fit: lined up with the first bar, about its height, the pitch by the bars' height (10 heights; the two bars'
    /// mean: a 5–6 px bar is a px off either way, C_80.mp4) and the length only bounding it from above (every run may be cut
    /// short by lost HP).</summary>
    static double? Step(List<PanelBar> chain, PanelBar c)
    {
        PanelBar first = chain[0], last = chain[^1];
        if (c.Y0 <= last.Y0 || Math.Abs(c.X0 - first.X0) > Math.Max(2, 0.05 * first.W) || Math.Abs(c.H - first.H) > Math.Max(2, 0.3 * first.H)) return null;
        int gap = c.Y0 - last.Y0;
        // A panel spans at most 3 pitches, first bar to last (review: gaps of up to 3 each could chain 4 bars over 9).
        if (c.Y0 - first.Y0 > 3.35 * PitchPerHeight * first.H) return null;
        double byLength = gap / (PitchPerLength * Math.Max(c.W, chain.Max(b => b.W))), byHeight = gap / (PitchPerHeight * (c.H + last.H) / 2.0);
        int k = (int)Math.Round(byHeight);
        double dev = Math.Abs(byHeight - k);
        return k is < 1 or > 3 || dev > 0.35 || byLength < k * 0.9 ? null : dev;
    }

    /// <summary>A bar cut short by lost HP runs on into the near black empty part (a red scene or the next glyph does not), and two
    /// same-length runs alone could be any UI row: at least one bar cut short, or three bars.</summary>
    static bool Acceptable(PanelMask m, List<PanelBar> set)
    {
        int full = set.Max(b => b.W);
        return set.All(b => b.W >= 0.85 * full || DarkAfter(m, b) || LostAfter(m, b, full)) && (set.Count >= 3 || set.Any(b => b.W < 0.85 * full));
    }

    /// <summary>The see-through lost HP over a lit scene, up to 0x42 and not near black (1440p native.mp4 694 s), so more of it is
    /// asked for than <see cref="DarkAfter"/> does: past the fill's blend, dark nearly all the way to the longest bar's end.</summary>
    static bool LostAfter(PanelMask m, PanelBar b, int full)
    {
        int y = (b.Y0 + b.Y1) / 2, from = b.X1 + BarFill.TealBlend, to = b.X0 + full, dark = 0;
        for (int x = from; x < to; x++)
            if (m.In(x, y) && Max(m, x, y) <= DimMax) dark++;
        return to - from >= 4 && dark >= 0.9 * (to - from);
    }

    static bool DarkAfter(PanelMask m, PanelBar b)
    {
        int y = (b.Y0 + b.Y1) / 2, dark = 0;
        int span = Math.Max(4, b.H / 2);
        for (int x = b.X1 + 1; x <= b.X1 + span; x++)
            if (m.In(x, y) && m.Img.Pixel(x, y) is var (bl, g, r) && Math.Max(r, Math.Max(g, bl)) <= EmptyMax) dark++;
        return dark >= 0.75 * span;
    }

    static List<PanelBar> Widest(List<PanelBar> bars)
    {
        if (bars.Count == 0) return bars;
        int w = bars.Max(o => o.W);
        return [.. bars.Select(b => b with { X1 = b.X0 + w })];
    }

    static bool StartsTeal(PanelMask m, PanelBar b)
    {
        int y = (b.Y0 + b.Y1) / 2;
        for (int x = b.X0; x <= b.X0 + Math.Max(3, b.H / 2) && x < b.X1; x++)   // past the bar's dark frame
            if (m.Is(x, y, PanelMask.Teal | PanelMask.DimTeal)) return true;
        return false;
    }

    // A bar's shape: not the bar's 1–2 px frame, not a blob. A short fill (a red member near death, 10 by 6 px) fails it
    // and is only taken beside a regular set (WithShort).
    static bool Shaped(PanelBar b, double sc) => b.W >= 12 * sc && b.H >= Math.Max(3 * sc, 0.1 * b.W) && b.H <= 0.35 * b.W && b.W <= 120 * sc;

    internal static List<PanelBar> TealCandidates(PanelMask m, double sc = 1, bool loose = false)
    {
        var rows = new List<(int Y, int S, int E)>();
        for (int y = m.Y; y < m.Y + m.H; y++)
            // Gaps up to 3 px a scale step: the teal and the white shield blend for a column or two (C_110.mp4 60 s: 6da79a). Runs from 8 px:
            // a red member near death shows only a short fill (150 s: 10 px of 45).
            foreach (var (s, e) in m.Runs(y, m.X, m.X + m.W, PanelMask.TealFill | PanelMask.DimTeal | PanelMask.Grey, (int)(8 * sc), (int)Math.Round(3 * sc)))
                if (m.Is(s, y, Fill) || m.Is(s + 1, y, Fill)) rows.Add((y, s, e));
        var bars = new List<PanelBar>();
        foreach (var g in Group(rows, (int)Math.Round(2 * sc), starts: true))
        {
            // Where most rows start: the first row can be the bar's blended edge (1440p native.mp4 27 s: 54, the others 52).
            var b = new PanelBar(Median(g.Starts!), g.Y0, g.E, g.Y1 + 1);
            if (loose ? b.H >= 3 * sc && b.W <= 120 * sc : Shaped(b, sc)) bars.Add(b);
        }
        return bars;
    }

    sealed class Rows
    {
        public int Y0, Y1, S, E, Count;
        public List<int>? Starts;   // each row's start, kept only when asked (TealCandidates)
    }

    // Consecutive rows whose runs start within ±tol and end within ±max(tol, 10 %): one bar or header.
    static List<Rows> Group(List<(int Y, int S, int E)> rows, int tol, bool starts = false)
    {
        var groups = new List<Rows>();
        foreach (var (y, s, e) in rows)
        {
            var g = groups.FirstOrDefault(g => g.Y1 >= y - 1 && g.Y1 < y && Math.Abs(g.S - s) <= tol
                && Math.Abs(g.E - e) <= Math.Max(tol, 0.1 * (e - s)));
            if (g is null) groups.Add(g = new Rows { Y0 = y, Y1 = y, S = s, E = e, Count = 1 });
            else { g.Y1 = y; g.Count++; }
            if (starts) (g.Starts ??= []).Add(s);
        }
        return groups;
    }

    static int Median(List<int> v)
    {
        v.Sort();
        return v[v.Count / 2];
    }

    public static int Bottom(PixelRect r) => r.Y + r.Height;

    static bool Overlap(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
}
