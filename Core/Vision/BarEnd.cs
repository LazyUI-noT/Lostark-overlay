using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Where a party HP bar's colour ends, by exact colours (party-hp-read.plan.md): HP red, shield white and lock grey run
/// left to right, and the bar's dark frame (a few px near black) follows the last of them. A run that reaches the frame
/// within <see cref="FrameGap"/> px is closed: its end is the bar's length. One that ends in the dark-but-not-black empty part
/// or the scene is not. Colours measured on Tests/Fixtures/party and added.mp4 (red c42d19–cd3f37, shield dddddd–ece6e5,
/// frame 0a0000–1f0f0e, empty 3c424c–4b3f4a); the ranges leave 20+ on each side.</summary>
public static class BarEnd
{
    /// <summary>The widest gap (px) at a 1080p bar (H ≈ 24) between colour and frame or inside the colour (the red-white blend);
    /// it grows with the bar (<see cref="Gap"/>).</summary>
    public const int FrameGap = 2;

    /// <summary>The gap for a bar <paramref name="barHeight"/> px high: 2 px up to 1080p, scaled above.</summary>
    public static int Gap(int barHeight) => Math.Max(FrameGap, (int)Math.Round(barHeight / 12.0));

    public static bool Red(int r, int g, int b) => r is >= 0xa8 and <= 0xe8 && g is >= 0x18 and <= 0x55 && b is >= 0x08 and <= 0x4a;

    public static bool White(int r, int g, int b) =>
        Math.Min(r, Math.Min(g, b)) >= 0xc8 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 0x1c;

    /// <summary>The frame: darker than any empty part (3c424c, sum 202) and lock grey (444646).</summary>
    public static bool Frame(int r, int g, int b) => r + g + b < 3 * 0x38;

    /// <summary>The bar's colour along rows <paramref name="y1"/> and <paramref name="y2"/> from <paramref name="x0"/>, looked at up to
    /// <paramref name="max"/>: its end (x past the last coloured column, <paramref name="x0"/> with none) and whether the frame
    /// follows it. Left of <paramref name="from"/> (the slot digit and the name: white letters with dark outlines) nothing ends
    /// the run; past it a column of neither colour nor frame for more than <paramref name="gap"/> px (the empty part, the
    /// blend between red and white is one) ends it open.</summary>
    public static (int End, bool Closed) Find(Image img, int x0, int from, int y1, int y2, int max, int gap = FrameGap)
    {
        int last = -1;
        for (int x = x0; x < max; x++)
        {
            bool colour = false, dark = true;
            foreach (int y in (ReadOnlySpan<int>)[y1, y2])
            {
                var (r, g, b) = Px(img, x, y);
                if (Red(r, g, b) || White(r, g, b) || BarFill.LockLike(img, x, y)) colour = true;
                if (!Frame(r, g, b)) dark = false;
            }
            if (colour || x < from) { if (colour) last = x; continue; }
            if (last < 0) return (x0, false);
            if (dark && x - last <= gap) return (last + 1, true);
            if (x - last > gap) return (last + 1, false);
        }
        return (last < 0 ? x0 : last + 1, false);
    }

    static (int R, int G, int B) Px(Image img, int x, int y)
    {
        if (x < 0 || y < 0 || x >= img.Width || y >= img.Height) return (0, 0, 0);
        int p = y * img.Stride + x * 4;
        return (img.Bgra[p + 2], img.Bgra[p + 1], img.Bgra[p]);
    }
}
