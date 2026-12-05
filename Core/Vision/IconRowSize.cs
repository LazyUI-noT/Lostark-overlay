using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The size an icon row is drawn at, from its icons' frames alone, whatever the icons are (auto-fit.plan.md, phase 0). Each
/// game size puts the frames' four lines elsewhere (3 px apart at 1080p), so the size whose boxes have all four lines in place
/// for the most icons is the one drawn. Needs the right HUD: a fit 5 off gave clear wrong sizes, 1 off none. Pure.</summary>
public static class IconRowSize
{
    /// <summary>How many icons of the row have their frame where <paramref name="Size"/> puts it.</summary>
    public sealed record Found(int Size, int Icons);

    /// <summary>A frame line: at least this share of its pixels in the frame's colours. 0.45 to 0.6 gave no clear wrong size on 16 clips.</summary>
    const double MinLine = 0.5;
    /// <summary>The share of frame colour a line <see cref="Out"/> px above or below a boss icon may have: a red floor is all "frame".
    /// The buff row isn't checked: gold scenery behind it costs reads and gave no wrong one.</summary>
    const double MaxOutside = 0.3;
    const int Out = 3;
    const int Slack = 1;   // px a line may sit off its rounded place
    /// <summary>A clear size has this many icons in place, and this many more than any other size (one more gave 7 wrong ones).</summary>
    internal const int MinIcons = 2, MinLead = 2;

    /// <summary>The buff row's size in <paramref name="area"/> (a capture of <paramref name="rect"/>); null when none is clear.</summary>
    public static Found? Buffs(Image area, PixelRect rect, Viewport vp, Fit fit) =>
        Clear(Rank(size => Count(area, rect, Geometry.BuffBoxes(vp, fit, size, Geometry.MaxIconsAny).Select(b => b.Icon), BuffReader.FramePixel, 1)));

    /// <summary>The boss row's size: its red debuffs and the boss's own green buffs together; null when none is clear.</summary>
    public static Found? Boss(Image area, PixelRect rect, Viewport vp, Fit fit) =>
        Clear(Rank(size => Count(area, rect, Geometry.BossDebuffSlots(vp, fit, size).Select(s => s.Icon), Red, MaxOutside)
            + Count(area, rect, Geometry.BossBuffSlots(vp, fit, size).Select(s => s.Icon), Green, MaxOutside)));

    /// <summary>One capture serving every size's buff boxes, with a px of room for the slack.</summary>
    public static PixelRect BuffArea(Viewport vp, Fit fit) =>
        Around(vp, Settings.BuffSizes.SelectMany(s => Geometry.BuffBoxes(vp, fit, s, Geometry.MaxIconsAny)).Select(b => b.Icon));

    /// <summary>One capture serving every size's boss slots, both zones, with room for the lines above and below.</summary>
    public static PixelRect BossArea(Viewport vp, Fit fit) => Around(vp,
        Settings.BuffSizes.SelectMany(s => Geometry.BossDebuffSlots(vp, fit, s).Concat(Geometry.BossBuffSlots(vp, fit, s))).Select(s => s.Icon));

    static PixelRect Around(Viewport vp, IEnumerable<PixelRect> boxes)
    {
        var all = boxes.ToList();
        int x = Math.Max(vp.X, all.Min(b => b.X) - Slack), y = Math.Max(vp.Y, all.Min(b => b.Y) - Out);
        int right = Math.Min(vp.X + vp.Width, all.Max(b => b.Right) + Slack), bottom = Math.Min(vp.Y + vp.Height, all.Max(b => b.Bottom) + Out);
        return new(x, y, right - x, bottom - y);
    }

    static IReadOnlyList<Found> Rank(Func<int, int> icons) => [.. Settings.BuffSizes.Select(s => new Found(s, icons(s))).OrderByDescending(f => f.Icons)];

    static Found? Clear(IReadOnlyList<Found> ranked) =>
        ranked[0].Icons >= MinIcons && ranked[0].Icons - ranked[1].Icons >= MinLead ? ranked[0] : null;

    /// <summary>Icons in place from the row's start, one miss passed (a flash over one icon), two in a row end it.</summary>
    static int Count(Image area, PixelRect rect, IEnumerable<PixelRect> boxes, Func<int, int, int, bool> frame, double maxOutside)
    {
        int icons = 0, missed = 0;
        foreach (var box in boxes)
        {
            if (InPlace(area, box with { X = box.X - rect.X, Y = box.Y - rect.Y }, frame, maxOutside)) (icons, missed) = (icons + 1, 0);
            else if (++missed == 2) break;
        }
        return icons;
    }

    /// <summary>All four lines in the frame's colours, each within <see cref="Slack"/> of its place, and the scenery above or below not.
    /// One side is enough: a stack's green bar sits just above some icons.</summary>
    static bool InPlace(Image area, PixelRect b, Func<int, int, int, bool> frame, double maxOutside)
    {
        double Across(int y) => Enumerable.Range(y - Slack, 2 * Slack + 1).Max(at => Line(area, b.X, at, b.Width, 1, frame));
        double Down(int x) => Enumerable.Range(x - Slack, 2 * Slack + 1).Max(at => Line(area, at, b.Y, 1, b.Height, frame));
        return Down(b.X) >= MinLine && Across(b.Y) >= MinLine && Down(b.Right - 1) >= MinLine && Across(b.Bottom - 1) >= MinLine
            && (maxOutside >= 1 || Math.Min(Line(area, b.X, b.Y - Out, b.Width, 1, frame), Line(area, b.X, b.Bottom - 1 + Out, b.Width, 1, frame)) <= maxOutside);
    }

    // Video chroma thins the 1 px boss frames, so these are looser than DebuffReader's: (123, 189, 83) and (77, 12, 4) both occur.
    static bool Red(int b, int g, int r) => r >= 70 && r - Math.Max(g, b) >= 30;
    static bool Green(int b, int g, int r) => g >= 55 && g - Math.Max(r, b) >= 15;

    static double Line(Image area, int x, int y, int w, int h, Func<int, int, int, bool> frame)
    {
        if (x < 0 || y < 0 || x + w > area.Width || y + h > area.Height) return 0;
        int n = 0;
        for (int j = y; j < y + h; j++)
            for (int i = x; i < x + w; i++)
            {
                var (b, g, r) = area.Pixel(i, j);
                if (frame(b, g, r)) n++;
            }
        return n / (double)(w * h);
    }
}
