using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The colours the party panel is drawn in, classified once per pixel of a search area (party-panel.plan.md).
/// Thresholds measured on Tests/Fixtures/party (party box, the belgardin and jongmak clips, exceptions 1–3), each with the
/// colour it was cut on.</summary>
internal sealed class PanelMask : IDisposable
{
    public const ushort Green = 1, Purple = 2, Red = 4, Dark = 8, Grey = 16, Gold = 32, Crown = 64, Teal = 128, DimTeal = 256, TealLow = 512, DimGold = 1024;

    /// <summary>Layout C's HP fill in any of its colours: teal, then orange and red as HP drops (reference/LayoutC).</summary>
    public const ushort TealFill = Teal | TealLow;
    public const ushort Bar = Red | Dark | Grey;

    public readonly Image Img;
    public readonly int X, Y, W, H;
    ushort[] _f;   // rented (a whole 1080p search area is 4 MB): returned by Dispose; longer than W × H

    public PanelMask(Image img, PixelRect area)
    {
        Img = img;
        X = Math.Max(0, area.X);
        Y = Math.Max(0, area.Y);
        W = Math.Max(0, Math.Min(img.Width, area.X + area.Width) - X);
        H = Math.Max(0, Math.Min(img.Height, area.Y + area.Height) - Y);
        _f = System.Buffers.ArrayPool<ushort>.Shared.Rent(Math.Max(1, W * H));
        Array.Clear(_f, 0, W * H);   // classified on first use: a step that only reads a panel touches a few percent of the area
    }

    const ushort Done = 0x8000;

    ushort F(int x, int y)   // image coordinates inside the area
    {
        int i = (y - Y) * W + x - X;
        ushort v = _f[i];
        if (v != 0) return v;
        int p = y * Img.Stride + x * 4;
        return _f[i] = (ushort)(Classify(Img.Bgra[p + 2], Img.Bgra[p + 1], Img.Bgra[p]) | Done);
    }

    public void Dispose()
    {
        System.Buffers.ArrayPool<ushort>.Shared.Return(_f);
        _f = [];
    }

    public static ushort Classify(int r, int g, int b)
    {
        int lo = Math.Min(r, Math.Min(g, b)), hi = Math.Max(r, Math.Max(g, b));
        ushort f = 0;
        if (g > 55 && g * 10 > 16 * r && g > 3 * b + 10) f |= Green;           // header 1번 / 파티 (34,84,3)
        if (r > 60 && b > 60 && g * 10 < 6 * Math.Min(r, b)) f |= Purple;   // header 2번 (120,20,170)
        if (r > 110 && r * 10 > 20 * g && r * 10 > 20 * b) f |= Red;           // HP fill (200,40,30)
        else if (r > 35 && r * 10 > 18 * g && r * 10 > 18 * b) f |= Dark;     // away bar (80,25,30), before entering (42,17,14)
        if (lo > 140 && hi - lo < 45) f |= Grey;                               // HP lost, white text (200,200,200), (218,231,252)
        if (r >= 80 && g * 2 >= r && g >= b + 25) f |= Gold;                   // slot number, gold crown (240,170,60)
        else if (r >= 45 && g >= 30 && g * 10 >= 6 * r && g >= b + 20) f |= DimGold;   // an away slot's digit, under Gold's red 80: (72,54,4), (58,38,0) on (42,17,14)
        if (b >= 110 && r >= 80 && g * 10 <= 7 * r && g * 10 <= 6 * b) f |= Crown;   // purple crown
        if (g > 120 && b > 90 && r < 100 && g > r + 60 && g < b + 80) f |= Teal;     // C layout's HP fill (11,166,119)
        else if (g >= 28 && g < 120 && g >= r + 20 && g >= b + 5 && r < 40) f |= DimTeal;   // C, member away (5,38,26)
        if (r > 180 && r > g + 40 && r > b + 90) f |= TealLow;   // C's fill at lower HP: orange (240,166,49), red (220,52,70) (C_110.mp4 60 / 150 s)
        return f;
    }

    /// <summary>The support plus (9,216,85): brighter and greener than a buff's frame (139,200,102) or the C bar's teal.</summary>
    public static bool Plus(int r, int g, int b) => g >= 150 && r < 110 && g >= b + 80;

    public bool In(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H;

    /// <summary>Whether image pixel (x, y) has any of <paramref name="flags"/>; false outside the area.</summary>
    public bool Is(int x, int y, ushort flags) => In(x, y) && (F(x, y) & flags) != 0;

    /// <summary>Share of pixels in image rect [x0,x1)×[y0,y1) with any of <paramref name="flags"/> (0 when empty).</summary>
    public double Share(int x0, int y0, int x1, int y1, ushort flags)
    {
        x0 = Math.Max(x0, X); y0 = Math.Max(y0, Y); x1 = Math.Min(x1, X + W); y1 = Math.Min(y1, Y + H);
        if (x1 <= x0 || y1 <= y0) return 0;
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if ((F(x, y) & flags) != 0) n++;
        return n / (double)((x1 - x0) * (y1 - y0));
    }

    /// <summary>Share of row <paramref name="y"/> in [x0, x1) that is bar colour or the dim grey (70,69,67) some bars show
    /// for lost HP: too common in scenes to count as bar colour anywhere else.</summary>
    public double ShareBarOrDim(int x0, int y, int x1)
    {
        x0 = Math.Max(x0, X); x1 = Math.Min(x1, X + W);
        if (x1 <= x0 || y < Y || y >= Y + H) return 0;
        int n = 0;
        for (int x = x0; x < x1; x++)
        {
            if ((F(x, y) & Bar) != 0) { n++; continue; }
            int p = y * Img.Stride + x * 4;
            if (Dim(Img.Bgra[p + 2], Img.Bgra[p + 1], Img.Bgra[p])) n++;
        }
        return n / (double)(x1 - x0);
    }

    /// <summary>The dim grey (70,69,67) some bars show for lost HP (and lighter neutral greys): see <see cref="ShareBarOrDim"/>.</summary>
    public static bool Dim(int r, int g, int b)
    {
        int lo = Math.Min(r, Math.Min(g, b)), hi = Math.Max(r, Math.Max(g, b));
        return lo >= 55 && hi - lo <= 12;
    }

    public float Luma(int x, int y) => ImageOps.LumaPerceptual(Img.Bgra, y * Img.Stride + x * 4);

    /// <summary>Runs of <paramref name="flags"/> along image row <paramref name="y"/> within [x0, x1), gaps of up to
    /// <paramref name="gap"/> pixels closed, at least <paramref name="min"/> long.</summary>
    public List<(int S, int E)> Runs(int y, int x0, int x1, ushort flags, int min, int gap)
    {
        var runs = new List<(int, int)>();
        x0 = Math.Max(x0, X); x1 = Math.Min(x1, X + W);
        if (y < Y || y >= Y + H) return runs;
        int s = -1, last = -1;
        for (int x = x0; x < x1; x++)
        {
            if ((F(x, y) & flags) == 0) continue;
            if (s >= 0 && x - last - 1 > gap) { if (last - s + 1 >= min) runs.Add((s, last + 1)); s = -1; }
            if (s < 0) s = x;
            last = x;
        }
        if (s >= 0 && last - s + 1 >= min) runs.Add((s, last + 1));
        return runs;
    }
}
