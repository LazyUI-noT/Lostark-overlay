using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The game menu's ink colour under an OCR word: the portrait's "Lv.70" is drawn gold and the name beside it white
/// (user, 2026-12-06), so the colour tells them apart however the OCR spells "Lv.". Measured on Tests/Fixtures/menu/portrait_3440.png
/// (3440x1440): every bright pixel of the level is gold (R - B 60 or more), every one of the name grey-white (|R - B| under 30). Pure.</summary>
public static class MenuInk
{
    const int Bright = 150;   // the text, not the dark panel behind it
    const int GoldSpread = 60;   // R over B
    const int MinBright = 8;   // too few lit pixels to say

    /// <summary>Whether most of the bright pixels in the box (pixels of <paramref name="img"/>) are gold.</summary>
    public static bool Gold(Image img, double x, double y, double w, double h)
    {
        int x0 = Math.Max(0, (int)x), y0 = Math.Max(0, (int)y);
        int x1 = Math.Min(img.Width, (int)Math.Ceiling(x + w)), y1 = Math.Min(img.Height, (int)Math.Ceiling(y + h));
        int bright = 0, gold = 0;
        for (int py = y0; py < y1; py++)
            for (int px = x0; px < x1; px++)
            {
                var (b, g, r) = img.Pixel(px, py);
                if (Math.Max(r, Math.Max(g, b)) < Bright) continue;
                bright++;
                if (r - b >= GoldSpread) gold++;
            }
        return bright >= MinBright && gold * 10 >= bright * 6;
    }
}
