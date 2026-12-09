using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Reads the weapon (sword) durability icon from <see cref="Geometry.DurabilitySword"/>.
/// Distinguishes Yellow (damaged) and Red (broken, -90% dmg) from a healthy white sword or raw background (e.g. red lava in 지옥)
/// by requiring a contiguous vertical blade core flanked on both sides by the icon's crisp dark outline.
/// The pickaxe sits below the cropped rect and is completely ignored. Zero heap allocations per call.</summary>
public static class DurabilityReader
{
    const double MinFill = 0.55;
    const double MinBorder = 0.65;
    const double MinScore = 0.45;

    public static DurabilityLevel Read(Image crop)
    {
        int w = crop.Width, h = crop.Height;
        if (w < 6 || h < 10 || crop.Bgra.Length < w * h * 4) return DurabilityLevel.None;

        double redScore = BestBladeScore(crop, w, h, isRed: true);
        double yellowScore = BestBladeScore(crop, w, h, isRed: false);

        if (redScore >= MinScore && redScore >= yellowScore) return DurabilityLevel.Red;
        if (yellowScore >= MinScore) return DurabilityLevel.Yellow;
        return DurabilityLevel.None;
    }

    static double BestBladeScore(Image crop, int w, int h, bool isRed)
    {
        double best = 0;
        // Try each candidate blade center column c leaving room for dark borders left & right.
        for (int c = 2; c <= w - 3; c++)
        {
            int l0 = Math.Max(0, c - 5), l1 = Math.Max(1, c - 1);
            int r0 = Math.Min(w - 1, c + 2), r1 = Math.Min(w, c + 6);

            int filledRows = 0, leftDarkRows = 0, rightDarkRows = 0;
            for (int y = 0; y < h; y++)
            {
                var row = crop.Row(y);
                bool core = MatchRowRange(row, c - 1, c + 2, isRed);
                if (!core) continue;

                filledRows++;
                if (HasDarkInRange(row, l0, l1)) leftDarkRows++;
                if (HasDarkInRange(row, r0, r1)) rightDarkRows++;
            }

            if (filledRows == 0) continue;
            double fill = (double)filledRows / h;
            if (fill < MinFill) continue;

            double border = Math.Min((double)leftDarkRows / filledRows, (double)rightDarkRows / filledRows);
            if (border < MinBorder) continue;

            double score = fill * border;
            if (score > best) best = score;
        }
        return best;
    }

    static bool MatchRowRange(ReadOnlySpan<byte> row, int x0, int x1, bool isRed)
    {
        for (int x = x0; x < x1; x++)
        {
            int i = x * 4;
            byte b = row[i], g = row[i + 1], r = row[i + 2];
            if (isRed ? IsRed(r, g, b) : IsYellow(r, g, b)) return true;
        }
        return false;
    }

    static bool HasDarkInRange(ReadOnlySpan<byte> row, int x0, int x1)
    {
        for (int x = x0; x < x1; x++)
        {
            int i = x * 4;
            if (row[i] < 75 && row[i + 1] < 75 && row[i + 2] < 75) return true;
        }
        return false;
    }

    static bool IsRed(byte r, byte g, byte b) => r > 130 && r - g > 55 && r - b > 55 && g < 120;

    static bool IsYellow(byte r, byte g, byte b) => r > 130 && g > 115 && r - b > 45 && g - b > 35 && Math.Abs(r - g) < 45;
}
