using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Where one bar's two HP rows lie (as <see cref="BarFill.Read"/> takes them): x0–x1 along rows y1 and y2, bar
/// height h. Once the panel read found the bars, the fast HP read grabs only these rows (support-hp.plan.md, part 5).
/// <paramref name="Teal"/>: layout C's thin teal bar, read along one row (y1 = y2).</summary>
public readonly record struct HpBar(int X0, int X1, int Y1, int Y2, int H, bool Teal = false)
{
    public HpBar Moved(int dx, int dy) => this with { X0 = X0 + dx, X1 = X1 + dx, Y1 = Y1 + dy, Y2 = Y2 + dy };

    /// <summary>The rect holding both rows.</summary>
    public PixelRect Rows => new(X0, Y1, X1 - X0, Y2 - Y1 + 1);

    /// <summary>The bar's parts from <paramref name="img"/>, a capture whose top left is at (<paramref name="left"/>,
    /// <paramref name="top"/>) in the bar's coordinates.</summary>
    public BarFill Read(Image img, int left, int top) => Teal
        ? BarFill.ReadTeal(img, X0 - left, X1 - left, Y1 - top)
        : BarFill.Read(img, X0 - left, X1 - left, Y1 - top, Y2 - top, H);
}

/// <summary>One HP bar's parts as shares of the bar's whole length, left to right: HP (red), shield (white), empty (dark,
/// see-through) and lock (flat grey: 광기, or 세르카's missed gimmick, caps the max HP). They add up to 1.</summary>
public readonly record struct BarFill(double Hp, double Shield, double Empty, double Lock)
{
    /// <summary>HP of what the member can have now: the lock's start is the cap (support-hp.plan.md, thresholds).</summary>
    public double HpOfCap => Lock > 0 && Lock < 1 ? Math.Min(1, Hp / (1 - Lock)) : Hp;

    /// <summary>The parts of bar x0–x1 from its rows y1–y2, the whole row at once (user, 2026-11-29; party-hp-read.plan.md
    /// "Row read"). Every pixel is labelled HP (the bar's own red, learned at its left end), shield (white, flat along the row),
    /// lock (the learned flat grey) or other (the empty part, which shows the scene; letters' outlines). Each row's columns are
    /// split into HP, a shield after it, empty, a shield from the end and lock, in that order, where the fewest labels
    /// disagree; the name and the slot digit cover the middle rows, never the top and bottom few, so the rows that split
    /// cleanly carry the read. A red scene through the see-through empty part (구원의 종탑, 세르카, belgardin's veins) or a
    /// bright one past the HP is a minority of pixels off the learned colours, so it moves no boundary. Colours measured on
    /// Tests/Fixtures/party, 구원의 종탑 and 세르카: red cd3f37, c42d19 or b8221b, shield e0e4e4 shaded, empty 3c424c–4b3f4a
    /// (near black over a dark scene), lock 444646–48443e (a stream's tints it warm).</summary>
    public static BarFill Read(Image img, int x0, int x1, int y1, int y2, int barHeight)
    {
        int len = x1 - x0, rows = y2 - y1 + 1;
        if (len <= 0 || rows <= 0) return new BarFill(0, 0, 1, 0);
        var red = LearnRed(img, x0, x1, y1, y2, barHeight);
        var lockAt = LearnLock(img, x0, x1, y1, y2);
        var labels = new byte[rows][];
        var cost = new int[rows];
        for (int r = 0; r < rows; r++)
        {
            labels[r] = new byte[len];
            for (int i = 0; i < len; i++) labels[r][i] = Label(Px(img, x0 + i, y1 + r), Px(img, x0 + i - 1, y1 + r), Px(img, x0 + i + 1, y1 + r), red, lockAt, i, len);
            cost[r] = RowCost(labels[r]);
        }
        // Every row votes. The clean ones (within a few pixels of the cleanest row's own split; the name's rows disagree on
        // dozens) count three times, and together at least as much as the others (lock_serka: 4 clean rows, 17 under the
        // name); on them a pixel off its stretch costs in full, on the name's rows less. A frame row (mostly near black) is no
        // part of the bar; a row with no HP, shield or lock pixel (the shaded highlight under the frame) isn't clean.
        var frame = labels.Select(l => l.Count(x => x == FrameRow) >= FrameShare * len).ToArray();
        var told = labels.Select(l => l.Any(x => x is HpPart or ShieldPart or LockPart)).ToArray();
        int best = Enumerable.Range(0, rows).Where(r => !frame[r] && told[r]).Select(r => cost[r]).DefaultIfEmpty(cost.Min()).Min();
        int slack = Math.Max(2, (int)Math.Ceiling(CleanSlack * len));
        bool Clean(int r) => !frame[r] && told[r] && cost[r] <= best + slack;
        int cleanRows = Enumerable.Range(0, rows).Count(Clean), others = Enumerable.Range(0, rows).Count(r => !frame[r] && !Clean(r));
        int weight = cleanRows == 0 ? 1 : Math.Max(CleanWeight, (int)Math.Ceiling(others / (double)cleanRows));
        var weights = Enumerable.Range(0, rows).Select(r => frame[r] ? 0 : Clean(r) ? weight : 1).ToArray();
        if (weights.All(w => w == 0)) Array.Fill(weights, 1);
        var strict = Enumerable.Range(0, rows).Select(r => cleanRows == 0 || Clean(r)).ToArray();
        var (hp, shield, empty, _) = Split(labels, weights, strict);
        // An empty stretch of a few pixels between the HP and a shield is their blend (the red darkens, then the white
        // starts: box_190_A, added_12), half to each; a real one (27 px at 세르카 130 s) is far wider.
        if (shield > 0 && empty > 0 && empty <= Math.Max(3, (int)Math.Round(BlendShare * barHeight)))
            (hp, shield, empty) = (hp + empty / 2, shield + empty - empty / 2, 0);
        int lockStart = hp + shield + empty;
        if (len - lockStart < Math.Max(MinLock, MinLockShare * len) || !HasLockInUpperZone(labels, frame, Math.Max(lockStart, (int)(LockZoneFrom * len)), len))
            (empty, lockStart) = (len - hp - shield, len);   // specks or no grey in the 60%+ zone: empty
        return new BarFill(hp / (double)len, shield / (double)len, empty / (double)len, (len - lockStart) / (double)len);
    }

    /// <summary>Only check whether the bar has lock grey in the 60% and above zone (user, 2026-12-16).</summary>
    const double LockZoneFrom = 0.60;

    static bool HasLockInUpperZone(byte[][] labels, bool[] frame, int from, int to)
    {
        for (int r = 0; r < labels.Length; r++)
        {
            if (frame[r]) continue;
            var row = labels[r];
            for (int i = from; i < to; i++)
                if (row[i] == LockPart) return true;
        }
        return false;
    }

    /// <summary>A row may disagree with its own split on this share of the bar and still count as clean, beyond the cleanest
    /// row's (compression noise, the red-white blend, the frame's blend at the ends).</summary>
    const double CleanSlack = 0.03;
    const double BlendShare = 0.4;
    const int MinLock = 4;
    const double MinLockShare = 0.04;

    const byte AnyPart = 0, HpPart = 1, ShieldPart = 2, OtherPart = 3, LockPart = 4, DimGrey = 6, FrameRow = 7, LabelCount = 8;
    const double FrameShare = 0.8;
    const int CleanWeight = 3;

    /// <summary>What a label costs inside each stretch (HP, shield, empty, shield, lock). The shield and the lock are solid: anything
    /// else inside them costs 2. Inside the HP anything else costs 2 on a clean row and 1 on the name's
    /// (its letters: white fill, dark outlines, blurred to ≈ 8c3c32 in a scaled video); inside the empty part a dark or off-red pixel (the scene through it)
    /// costs nothing on a clean row and 1 on the name's (an outline or the empty part alike: the clean rows decide), anything
    /// else 1. So a white scene past an empty stretch stays empty, a red scene past
    /// the HP isn't HP. A scaled video's blurred letters (added.mp4) need no label of their own: the clean rows above and below
    /// the name carry the split (the label was dropped 2026-11-29, no read moved on 세르카, belgardin or the fixtures).</summary>
    static int Miss(int stretch, byte label, bool clean) => (stretch, label) switch
    {
        (_, AnyPart) => 0,
        (0, HpPart) => 0,
        (0, _) => clean ? 2 : 1,
        (1 or 3, ShieldPart) => 0,
        (1 or 3, _) => 2,
        (2, OtherPart or DimGrey or FrameRow) => clean ? 0 : 1,
        (2, _) => 1,
        (4, LockPart or DimGrey) => 0,
        _ => 2,
    };

    /// <summary>HP, a shield right after it, empty, a shield at the end, lock (user, 2026-11-29: the game draws the shield
    /// from the bar's end, or the lock's start, inwards; 세르카 at 130 s: red 167, empty 27, white 26 to the end). With
    /// empty showing the HP is the member's own; white to the end with no empty hides how far the HP runs under it
    /// (SupportHpTracker keeps the HP read before). The shield right after the HP is kept for bars read so before
    /// (lock_serka2: red, white, lock).</summary>
    const int Stretches = 5;

    /// <summary>A pixel's part. The bar's two end columns blend into the dark frame: they fit any part.</summary>
    static byte Label((int R, int G, int B) p, (int R, int G, int B) left, (int R, int G, int B) right, (int R, int G, int B)? red, (int R, int G, int B)? lockAt, int i, int len)
    {
        var (r, g, b) = p;
        if ((i < EndBlend || i >= len - EndBlend) && BarEnd.Frame(r, g, b)) return AnyPart;
        if (r + g + b < 3 * 0x18) return FrameRow;   // near black: the frame row's, or a black scene through the empty part
        if (red is { } c && Math.Abs(r - c.R) <= RedTol && Math.Abs(g - c.G) <= RedTol && Math.Abs(b - c.B) <= RedBlueTol) return HpPart;
        if ((PanelMask.Classify(r, g, b) & PanelMask.Grey) != 0 && (Near(p, left) || Near(p, right))) return ShieldPart;
        if (lockAt is { } k && LockGrey(r, g, b) && Math.Abs(r - k.R) <= LockTol && Math.Abs(g - k.G) <= LockTol && Math.Abs(b - k.B) <= LockTol) return LockPart;
        if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= DimNeutral && Math.Min(r, Math.Min(g, b)) >= DimLo && Math.Max(r, Math.Max(g, b)) < LockLo) return DimGrey;
        return OtherPart;
    }

    const int EndBlend = 2;

    /// <summary>The shield is drawn flat along each row (shaded top to bottom only): a white pixel counts as shield next to one
    /// within ±16, where a bright scene through the empty part changes from column to column.</summary>
    static bool Near((int R, int G, int B) a, (int R, int G, int B) b) =>
        Math.Abs(a.R - b.R) <= ShieldFlat && Math.Abs(a.G - b.G) <= ShieldFlat && Math.Abs(a.B - b.B) <= ShieldFlat;

    const int ShieldFlat = 16;
    // The learned red: ±32 holds the fixtures' and the videos' compression noise (fill c0–d0, ±12 a pixel), and the blue ±40
    // a scaled video's colour subsampling (0–58 down one column, added.mp4); the empty part's scene, darkened by the panel,
    // stays 60+ away.
    const int RedTol = 32, RedBlueTol = 40;

    /// <summary>The HP's red: the median of the red pixels at the bar's left end (1.5 bar heights, the HP always starts there;
    /// the slot digit's white and gold don't count), or none when too few show there (no HP).</summary>
    static (int R, int G, int B)? LearnRed(Image img, int x0, int x1, int y1, int y2, int barHeight)
    {
        int to = Math.Min(x1, x0 + Math.Max(6, (int)(1.5 * barHeight)));
        var rs = new List<int>();
        var gs = new List<int>();
        var bs = new List<int>();
        for (int y = y1; y <= y2; y++)
            for (int x = x0 + EndBlend; x < to; x++)
                if (Px(img, x, y) is var (r, g, b) && (PanelMask.Classify(r, g, b) & PanelMask.Red) != 0) { rs.Add(r); gs.Add(g); bs.Add(b); }
        if (rs.Count < Math.Max(6, 0.1 * (to - x0 - EndBlend) * (y2 - y1 + 1))) return null;
        rs.Sort(); gs.Sort(); bs.Sort();
        return (rs[rs.Count / 2], gs[gs.Count / 2], bs[bs.Count / 2]);
    }

    /// <summary>The lock's grey: the median of the lock-grey pixels in the bar's last tenth (it runs from the end), or none.
    /// Labels then match it within ±10: an uneven grey tail (a scene) matches on part of its pixels only.</summary>
    static (int R, int G, int B)? LearnLock(Image img, int x0, int x1, int y1, int y2)
    {
        int from = Math.Max(x0, x1 - EndBlend - Math.Max(4, (x1 - x0) / 10));
        var px = new List<(int R, int G, int B)>();
        for (int y = y1; y <= y2; y++)
            for (int x = from; x < x1 - EndBlend; x++)
                if (Px(img, x, y) is var p && LockGrey(p.R, p.G, p.B)) px.Add(p);
        if (px.Count < 4) return null;
        int Med(Func<(int R, int G, int B), int> c) => px.Select(c).Order().ElementAt(px.Count / 2);
        return (Med(p => p.R), Med(p => p.G), Med(p => p.B));
    }

    // Matched within ±10 of the learned grey: a stream's lock tints warm on its top rows (ex2_mine: 77,74,69 against 70,70,70).
    const int LockTol = 10;

    /// <summary>A lock-ish grey: near neutral (spread 14 at most: the stream's tint) and in the lock's brightness. The empty
    /// part's bluish 3c424c (spread 16) isn't.</summary>
    static bool LockGrey(int r, int g, int b)
    {
        int lo = Math.Min(r, Math.Min(g, b)), hi = Math.Max(r, Math.Max(g, b));
        return hi - lo <= 14 && lo >= 0x38 && hi <= 0x64;
    }
    // The bar's shaded top rows: the lock's grey darker (ex2_mine: 2–3 rows), neutral still. Lock or empty alike.
    const int DimLo = 0x20, DimNeutral = 6;

    /// <summary>What <see cref="Miss"/> gives, by strict (clean row) or not, stretch and label: looked up per pixel.</summary>
    static readonly int[,,] MissTable = BuildMissTable();

    static int[,,] BuildMissTable()
    {
        var t = new int[2, Stretches, LabelCount];
        for (int s = 0; s < 2; s++)
            for (int st = 0; st < Stretches; st++)
                for (byte l = 0; l < LabelCount; l++) t[s, st, l] = Miss(st, l, s == 1);
        return t;
    }

    /// <summary>One row's own best split cost (strict), on five rolling sums: no split kept, no allocation.</summary>
    static int RowCost(byte[] row)
    {
        Span<int> dp = stackalloc int[Stretches];
        for (int i = 0; i < row.Length; i++)
        {
            int run = int.MaxValue;
            for (int t = 0; t < Stretches; t++)
            {
                run = Math.Min(run, dp[t]);   // the best of this stretch or an earlier one, before column i
                dp[t] = run + MissTable[1, t, row[i]];
            }
        }
        int best = int.MaxValue;
        foreach (int v in dp) best = Math.Min(best, v);
        return best;
    }

    /// <summary>The split of the rows' columns into HP, shield, other (empty) and lock stretches, in that order, where the fewest
    /// labels disagree (an any-part label agrees with all): the stretches' lengths and the disagreements. Ties keep the
    /// earlier part going.</summary>
    static (int Hp, int Shield, int Empty, int Cost) Split(IReadOnlyList<byte[]> rows, int[] weights, bool[] strict)
    {
        int len = rows[0].Length;
        var dp = new int[Stretches, len + 1];
        var from = new byte[Stretches, len + 1];
        Span<int> miss = stackalloc int[Stretches];
        for (int i = 0; i < len; i++)
        {
            miss.Clear();
            for (int r = 0; r < rows.Count; r++)
            {
                byte l = rows[r][i];
                int w = weights[r], s = strict[r] ? 1 : 0;
                if (w == 0) continue;
                for (int t = 0; t < Stretches; t++) miss[t] += w * MissTable[s, t, l];
            }
            for (int t = 0; t < Stretches; t++)
            {
                int bestS = t, best = dp[t, i];
                for (int s = t - 1; s >= 0; s--)
                {
                    int c = dp[s, i];
                    if (c < best) (bestS, best) = (s, c);
                }
                dp[t, i + 1] = best + miss[t];
                from[t, i + 1] = (byte)bestS;
            }
        }
        int end = 0;
        for (int t = 1; t < Stretches; t++) if (dp[t, len] < dp[end, len]) end = t;
        var count = new int[Stretches];
        for (int i = len, t = end; i > 0; i--) { count[t]++; t = from[t, i]; }
        return (count[0], count[1] + count[3], count[2], dp[end, len]);
    }

    /// <summary>Layout C's thin bar along row <paramref name="y"/>: HP to the last fill (teal, or orange and red at lower HP), a
    /// shield where white follows it, the rest empty (drawn dark). White to the end hides the HP under it, as on the red bars
    /// (the 서포터 창 keeps the last HP then). reference/LayoutC; party box.mp4 84 s (teal, then white to the end on every
    /// member). No lock read: not seen on a teal bar.</summary>
    /// <summary>The columns where layout C's fill and white shield blend (C_110.mp4 60 s: 6da79a).</summary>
    internal const int TealBlend = 2;

    /// <summary>Layout C's lost HP is darker than this share of the fill's brightness (its brightest channel).</summary>
    internal const double LostShare = 0.65;

    static int Brightness(Image img, int x, int y)
    {
        var (r, g, b) = Px(img, x, y);
        return Math.Max(r, Math.Max(g, b));
    }

    public static BarFill ReadTeal(Image img, int x0, int x1, int y)
    {
        int len = x1 - x0, fill = x0;
        if (len <= 0) return new BarFill(0, 0, 1, 0);
        var bright = new List<int>();
        for (int x = x0; x < x1; x++)
            if (Has(img, x, y, PanelMask.TealFill)) { fill = x + 1; bright.Add(Brightness(img, x, y)); }
        // After the fill the bar is lit or dark: lost HP is drawn dark (darker than LostShare of the fill's own brightness,
        // the line PartyPanelFinder draws too), the shield light: white, or white blending with the fill while it fades in or
        // out (C_80.mp4 27 s: 8ceed1 9dcbbc before the white, read as lost HP before); a run with no white in it is the fill's
        // edge. It runs unbroken from the fill but for
        // the 1–2 px blend; a bright scene through the dark lost HP further on is not a shield (it would hide the HP).
        bright.Sort();
        int lit = bright.Count > 0 ? (int)(LostShare * bright[bright.Count / 2]) : 0x78;
        // A lit pixel that isn't white counts only near the fill's end or the last white (the blend while the shield fades):
        // a bright scene through the lost HP further on never walks the bar (review).
        int shield = fill, anchor = fill;
        bool white = false;
        for (int x = fill, gap = 0; x < x1 && gap <= TealBlend; x++)
            if (Has(img, x, y, PanelMask.Grey)) (shield, gap, white, anchor) = (x + 1, 0, true, x + 1);
            else if (x - anchor <= TealBlend + 2 && !Has(img, x, y, PanelMask.TealFill) && Brightness(img, x, y) > lit) (shield, gap) = (x + 1, 0);
            else gap++;
        if (!white) shield = fill;   // lit but never white: the fill's own lighter edge (e2bf88 after orange), not a shield
        double hp = (fill - x0) / (double)len, sh = (shield - fill) / (double)len;
        return new BarFill(hp, sh, Math.Max(0, 1 - hp - sh), 0);
    }

    // Lock: flat neutral grey. On doubt it is empty: a wrong lock would make the cap where the grey starts and a low member
    // look near full (support-hp.plan.md).
    const int LockLo = 0x3c, LockHi = 0x58, Neutral = 4;

    static bool LockLike(int r, int g, int b)
    {
        int lo = Math.Min(r, Math.Min(g, b)), hi = Math.Max(r, Math.Max(g, b));
        return hi - lo <= Neutral && lo >= LockLo && hi <= LockHi;
    }

    static bool Has(Image img, int x, int y, ushort flag)
    {
        var (r, g, b) = Px(img, x, y);
        return (PanelMask.Classify(r, g, b) & flag) != 0;
    }

    internal static bool LockLike(Image img, int x, int y)
    {
        var (r, g, b) = Px(img, x, y);
        return LockLike(r, g, b);
    }

    static (int R, int G, int B) Px(Image img, int x, int y)
    {
        if (x < 0 || y < 0 || x >= img.Width || y >= img.Height) return (0, 0, 0);
        int p = y * img.Stride + x * 4;
        return (img.Bgra[p + 2], img.Bgra[p + 1], img.Bgra[p]);
    }
}
