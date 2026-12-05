using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>A dead party member: the game swaps the slot's class icon for a red emblem (support-hp.plan.md part 4, dead.PNG).
/// Read on a cross of pixels (the two lines through the icon box's centre), so it costs a few dozen pixels per slot. The box
/// comes from <see cref="PartyPanelReader"/>, which places it from the panel's own frame: resolution, 21:9 and HUD 크기 are
/// the panel read's. The emblem's red is the game's own, the same on every class.</summary>
public static class DeadCheck
{
    // A strong red pixel. The emblem's reds sit at R 0x7c–0xb6 with G and B under 0x40 (dead_icon); live class icons have
    // none on their cross (12 icons over box_52_A, box_24_A, box_36_D).
    const int MinRed = 0x70, MinRedOverOthers = 0x50;
    // dim (layout C only, where the slot read also wants the dark empty bar): red by its own shade, not its level, G and B at
    // most DimOthersShare of R: the emblem at half its level when the panel dims (cut-0-18m.mp4 912 s: 5d140c, 4a1111). Layouts A
    // and B keep the strict test, their only gate (review).
    const int DimMinRed = 0x48, DimMinRedOverOthers = 0x28;
    const double DimOthersShare = 0.55;
    // Measured (DeadCheckTests): the emblem 0.23–0.50 with the box off by up to 4 px or 4 px too big or small; live icons 0.00.
    // The emblem is drawn smaller than the icon box, so "most of the cross" never holds; 0.15 leaves a margin each way.
    const double MinShare = 0.15;

    /// <summary>The share of the cross's pixels that are the emblem's red (0…1), over the part of the box inside the image;
    /// NaN when none of it is (unsure).</summary>
    public static double Share(Image img, PixelRect icon, bool dim = false)
    {
        int cx = icon.X + icon.Width / 2, cy = icon.Y + icon.Height / 2, hit = 0, all = 0;
        if (cy >= 0 && cy < img.Height)
            for (int x = Math.Max(icon.X, 0); x < Math.Min(icon.Right, img.Width); x++) { all++; if (IsRed(img, x, cy, dim)) hit++; }
        if (cx >= 0 && cx < img.Width)
            for (int y = Math.Max(icon.Y, 0); y < Math.Min(icon.Bottom, img.Height); y++) { all++; if (IsRed(img, cx, y, dim)) hit++; }
        return all == 0 ? double.NaN : (double)hit / all;
    }

    /// <summary>The slot shows the dead emblem. Unsure (box off the image) counts as alive. <paramref name="dim"/>: also the emblem
    /// a dimmed panel draws (layout C, with its empty bar checked by the caller).</summary>
    public static bool IsDead(Image img, PixelRect icon, bool dim = false) => Share(img, icon, dim) >= MinShare;

    static bool IsRed(Image img, int x, int y, bool dim)
    {
        int p = y * img.Stride + x * 4;
        int b = img.Bgra[p], g = img.Bgra[p + 1], r = img.Bgra[p + 2];
        return dim
            ? r >= DimMinRed && r - Math.Max(g, b) >= DimMinRedOverOthers && Math.Max(g, b) <= DimOthersShare * r
            : r >= MinRed && r - Math.Max(g, b) >= MinRedOverOthers;
    }
}
