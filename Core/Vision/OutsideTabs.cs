using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The two tabs at the game area's left edge (location-read.plan.md): a blue one (timer icon, "0") with an orange one
/// (megaphone) right below it. The game shows them in town, field and 영지 and never in a raid, its prep area, a guardian raid
/// or 몽환의 화원, so both together mean outside any dungeon, like the channel box's gold arrow (<see cref="ChannelBox"/>), and
/// say it where that arrow is grey (영지). Measured on locations-2026-12-11 (1280×720 and 1280×536 frames: 08 09 11 20 25 28 29),
/// 내 영지.png and other영지.png (3440×1440), 4k_screenshot_bard.jpg and 4k_21_9_screenshot_bard.png (forced 21:9): at 1080
/// scale the blue tab is x 0–27 × 138–197, the orange one x 0–27 × 199–259; in 영지 both sit 99 px lower (blue 237–296), so the
/// area is a tall strip and the pair is looked for in it. They follow the game area's left edge and its height only (HUD 크기
/// never moved them on the 100 % shots; no fixture of another HUD 크기 shows a town). A menu over the tabs (18.png) hides them:
/// no pair, so no read, never "inside". Looked for as shapes, not an icon match: the icons change ("0", the count).</summary>
public static class OutsideTabs
{
    // The strip in 1080 px from the game area's left edge: 100–380 down covers 138–259 (town) and 237–359 (영지) with margin.
    const double Top = 100, Bottom = 380, Wide = 40;
    // Columns of a tab that its icon never covers (the icon sits x 9–22): x 3–8 and 24–26. The border at 0–2 is lighter.
    const double LeftFrom = 3, LeftTo = 8, RightFrom = 24, RightTo = 26;
    // A tab is 58–61 px tall; its icon rows still pass at the edge columns.
    const double MinRun = 44, MaxRun = 72;
    const double Gap = 10;                 // rows that may break a run (the "0" text, the gap between the tabs)
    const double RunFill = 0.7;            // orange: 1.0 on every in-frame row at the edge columns; none of 01–29 had a run this tall except the in-frames
    const double BlueFill = 0.75;          // the 52 rows above the orange run: 0.98–1.0 on the in-frames
    const double BlueWindow = 52, BlueSkip = 2;

    /// <summary>The strip for the tabs, or null: read with the channel corner (<paramref name="channel"/>, the same step), when
    /// it lies inside the game area.</summary>
    public static PixelRect? Area(in StepView v, PixelRect? channel) =>
        channel is not null && Geometry.OutsideTabs(v.Vp) is var r && r.Inside(v.Vp) ? r : null;

    /// <summary>The blue tab with the orange one right below it, in a capture of <see cref="Geometry.OutsideTabs"/>.</summary>
    public static bool IsOutside(Image strip, double scale)
    {
        if (strip.Width == 0 || strip.Height == 0 || scale <= 0) return false;
        int h = strip.Height, gap = (int)Math.Ceiling(Gap * scale);
        int u = -1, last = -1;
        for (int y = 0; y < h; y++)
        {
            if (Fill(strip, y, scale, orange: true) >= RunFill)
            {
                if (u < 0) u = y;
                last = y;
            }
            else if (u >= 0 && y - last > gap)
            {
                if (Pair(strip, u, last + 1, scale)) return true;
                u = -1;
            }
        }
        return u >= 0 && Pair(strip, u, last + 1, scale);
    }

    // An orange run of a tab's height with the blue tab filling the rows above it.
    static bool Pair(Image strip, int u, int v, double scale)
    {
        double rows = (v - u) / scale;
        if (rows < MinRun || rows > MaxRun) return false;
        int w1 = u - (int)Math.Round(BlueSkip * scale), w0 = w1 - (int)Math.Round(BlueWindow * scale);
        if (w0 < 0) return false;
        double sum = 0;
        for (int y = w0; y < w1; y++) sum += Fill(strip, y, scale, orange: false);
        return sum / (w1 - w0) >= BlueFill;
    }

    /// <summary>The share of the edge columns' pixels in one row that are the tab's colour.</summary>
    static double Fill(Image strip, int y, double scale, bool orange)
    {
        int a0 = Col(LeftFrom, scale), a1 = Col(LeftTo, scale), b0 = Col(RightFrom, scale), b1 = Col(RightTo, scale);
        a1 = Math.Min(a1, strip.Width - 1);
        b1 = Math.Min(b1, strip.Width - 1);
        int n = 0, total = 0;
        var bgra = strip.Bgra;
        int row = y * strip.Stride;
        for (int x = a0; x <= a1; x++, total++) n += Hit(bgra, row + x * 4, orange);
        for (int x = b0; x <= b1; x++, total++) n += Hit(bgra, row + x * 4, orange);
        return total == 0 ? 0 : n / (double)total;
    }

    static int Col(double at, double scale) => (int)Math.Round(at * scale);

    static int Hit(byte[] p, int i, bool orange)
    {
        int b = p[i], g = p[i + 1], r = p[i + 2];
        return (orange ? Orange(b, g, r) : Blue(b, g, r)) ? 1 : 0;
    }

    /// <summary>The blue tab's body, dark to bright (R 0–45, G 38–95, B 62–180 measured): blue well over red, and over green.
    /// Water (65, 105, 129) is not in it (R and B−G); where it still is, the orange run below decides.</summary>
    static bool Blue(int b, int g, int r) => b >= 55 && b - r >= 45 && b - g >= 20;

    /// <summary>The orange tab's body, dark brown at the left to gold at the right (88,72,49 … 213,192,135 measured).</summary>
    static bool Orange(int b, int g, int r) => r >= 60 && r - b >= 28 && g - b >= 15 && r - g >= 5;
}
