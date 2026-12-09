using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Identifies 브레이커 수라의길's equipped 초각스 side from its ready icon colour, with zero heap allocations:
/// 천왕지무 (기력) is warm yellow/orange (warm 0.56–0.77, cool 0.00, R−B +64..+97 on reference/브레이커/수라 clips);
/// 성운멸쇄권 (충격) is cool light-blue/cyan (cool 0.76–0.77, warm 0.05–0.06, R−B −75 on reference/브레이커/권왕 clip);
/// cooldown/greyed icons have warm/cool ≤ 0.06 and return null. Pure.</summary>
public static class BreakerChogak
{
    const int Diff = 25;
    const int MinChannel = 70;
    const double MinPrimary = 0.30;
    const double MaxWarmAgainstCool = 0.15;
    const double MaxCoolAgainstWarm = 0.10;

    /// <summary>Returns <see cref="RingSide.기력"/> (천왕지무), <see cref="RingSide.충격"/> (성운멸쇄권), or null when
    /// greyed/on cooldown/ambiguous. Scans the inner 60 % of the slot (skipping key label at bottom and hold badge at top-left).</summary>
    public static RingSide? Read(Image slot)
    {
        if (slot.Width < 5 || slot.Height < 5) return null;
        int x0 = slot.Width / 5, x1 = slot.Width - x0;
        int y0 = slot.Height * 15 / 100, y1 = slot.Height * 75 / 100;
        int warm = 0, cool = 0, total = 0;
        var bgra = slot.Bgra;
        int stride = slot.Stride;
        for (int y = y0; y < y1; y++)
        {
            int row = y * stride;
            for (int x = x0; x < x1; x++)
            {
                int p = row + x * 4;
                int b = bgra[p], r = bgra[p + 2];
                total++;
                if (r - b > Diff && r > MinChannel) warm++;
                else if (b - r > Diff && b > MinChannel) cool++;
            }
        }
        if (total == 0) return null;
        double w = (double)warm / total, c = (double)cool / total;
        if (w >= MinPrimary && c <= MaxCoolAgainstWarm) return RingSide.기력;
        if (c >= MinPrimary && w <= MaxWarmAgainstCool) return RingSide.충격;
        return null;
    }
}
