using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>One block of a stacked menu picture: the 1080p reference rect it shows (its areas' bounding box) and the rows it holds.</summary>
public sealed record MenuBand(PixelRect Ref, int Top, int Height);

/// <summary>Only what a menu read needs, in one picture for one OCR (menu-read-cost.plan.md 3): the OCR's cost follows the picture's
/// size, and the whole panel is ~830k pixels at 1080p. Each group of areas becomes one block, stacked under the one before on black (the
/// menu's own background). Inside a block the areas keep their places and the rest is black: the cards read as one grid, as in the
/// whole panel; cut apart, the OCR misread names it reads right in the grid (매우아파요살살, homework_minor.mp4, 2026-12-08). Areas
/// are placed by <see cref="Geometry.MenuArea"/> (the game area's height and centre only). Pure.</summary>
public static class MenuCrops
{
    const int RefGap = 16;

    /// <param name="panel">The capture of <paramref name="panelArea"/> (screen pixels).</param>
    /// <param name="groups">Areas in 1080p reference pixels; each group one block. Empty groups are skipped.</param>
    public static (Image Picture, IReadOnlyList<MenuBand> Bands) Stack(Image panel, PixelRect panelArea, Viewport vp, IReadOnlyList<IReadOnlyList<PixelRect>> groups)
    {
        double s = vp.Height / Geometry.ReferenceHeight;
        int gap = Math.Max(8, (int)Math.Round(RefGap * s));
        var used = groups.Where(g => g.Count > 0).ToList();
        var boxes = used.Select(Bounds).ToList();
        var screens = boxes.Select(b => Clip(Geometry.MenuArea(vp, b), panelArea)).ToList();
        int width = Math.Max(1, screens.Select(r => r.Width).DefaultIfEmpty(0).Max());
        int height = Math.Max(1, screens.Sum(r => r.Height) + gap * (screens.Count + 1));
        var img = new Image(width, height);
        for (int i = 3; i < img.Bgra.Length; i += 4) img.Bgra[i] = 255;
        var bands = new List<MenuBand>(used.Count);
        int top = gap;
        for (int k = 0; k < used.Count; k++)
        {
            var box = screens[k];
            foreach (var r in used[k].Select(r => Clip(Geometry.MenuArea(vp, r), box)))
                for (int y = 0; y < r.Height; y++)
                    Array.Copy(panel.Bgra, ((r.Y - panelArea.Y + y) * panel.Width + r.X - panelArea.X) * 4,
                        img.Bgra, ((top + r.Y - box.Y + y) * width + r.X - box.X) * 4, r.Width * 4);
            bands.Add(new MenuBand(boxes[k], top, box.Height));
            top += box.Height + gap;
        }
        return (img, bands);
    }

    /// <summary>A word read at (x, y, w, h) in the stacked picture, in 1080p reference pixels; null in a gap.</summary>
    public static MenuWord? ToRef(IReadOnlyList<MenuBand> bands, Viewport vp, string text, double x, double y, double w, double h, bool gold = false)
    {
        double s = vp.Height / Geometry.ReferenceHeight, cy = y + h / 2;
        var band = bands.FirstOrDefault(b => cy >= b.Top && cy < b.Top + b.Height);
        return band is null ? null : new MenuWord(text, band.Ref.X + x / s, band.Ref.Y + (y - band.Top) / s, w / s, h / s, gold);
    }

    static PixelRect Bounds(IReadOnlyList<PixelRect> g)
    {
        int x = g.Min(r => r.X), y = g.Min(r => r.Y);
        return new PixelRect(x, y, g.Max(r => r.X + r.Width) - x, g.Max(r => r.Y + r.Height) - y);
    }

    static PixelRect Clip(PixelRect r, PixelRect within)
    {
        int x = Math.Max(r.X, within.X), y = Math.Max(r.Y, within.Y);
        int right = Math.Min(r.X + r.Width, within.X + within.Width), bottom = Math.Min(r.Y + r.Height, within.Y + within.Height);
        return new PixelRect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }
}
