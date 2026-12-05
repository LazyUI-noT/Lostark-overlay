using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The party panel's small marks: the gear button, the gold slot digit 1–4 and the crown (party-panel.plan.md).</summary>
internal static class PanelGlyphs
{
    // The gear of party box.mp4 24 s, 23×23 at (234, 382), header height 24: perceptual luma, base64.
    const string GearGrey =
        "Qh0NFyAjKC4wJikjFRYmHBwdGRwmKCk/Gw4XHCMqLTEuNFFpaTwgHyEYFB0iKD4ZFyMbICgzOi8l1u7yYh4aJSMZGykiQRknGBcXVjUpHyjm5fBuGRseWTgYKCVBGRIbLXbxxEN1y+7x9uFpJHfdzk4PJkEYGx5o5ezr7fHt59/e7drj6ufzsh0gPxkfIDfW5+Xq5OHCkcnk4ezy59VXGB4+GSAiFFPo7N6qMg8UISWE3uzknR4fHjsYHiQgd+XjdiEeERMUFBZO4e+eERofOhghFiTOzK4rHSEyUywUGBiRy7Y7GhE7G2y21NzJZyQgNcXFu0gYGE/T2dbLnTwcZtDV1MpSHR9t0crViRkZLsrV19GuPB9uytDYw2AbHXPJycWDHR010dfVyp8+IUduiK+5gSAhJJmngjwaH12srJqKSkEoLCEoqK+hLhgSFBcZIREgqLSQJRIVQyotJRdLva+JMhsbGhoZJpCurH4OIyBILic8KG+2tKyQOi8dEkmLprCvkSweH0wxMCZErKuuq6qnpKCerqWonZWdaykZUDQ9J0KorKWfn5+opqqwlW6WpphuEBlSNTknGTuSVRYXYKarr3IoEy2KcygPGlc4MCwkHxsYExEfnaugVRAYFQ8eJQ4ZWDgzLyklJCQkHx56hYtBIh8YFBcVEhRaMS4qJyUhHxspJy08LiUgIRsXFBUVFg==";
    const int GearSide = 23;

    static readonly float[] Gear = [.. Convert.FromBase64String(GearGrey).Select(b => (float)b)];

    /// <summary>Best correlation of the gear in <paramref name="area"/> at 0.6–1.15× <paramref name="scale"/> (1 = a 1080p
    /// panel at a large HUD 크기), 0 when nothing fits.</summary>
    public static double FindGear(Image img, PixelRect area, double scale) => GearAt(img, area, scale).Score;

    /// <summary>The gear at one size, <paramref name="side"/> px (<see cref="PanelGeometry.GearSide"/>: HUD 크기 gives it, no size
    /// is searched; party-gear-anchor.plan.md): its best correlation in <paramref name="area"/> and its box.</summary>
    public static (double Score, PixelRect Box) GearOfSide(Image img, PixelRect area, int side)
    {
        int x0 = Math.Max(0, area.X), y0 = Math.Max(0, area.Y);
        int x1 = Math.Min(img.Width, area.X + area.Width), y1 = Math.Min(img.Height, area.Y + area.Height);
        int w = x1 - x0, h = y1 - y0;
        if (side < 9 || w < side || h < side) return (0, default);
        var g = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) g[y * w + x] = ImageOps.LumaPerceptual(img.Bgra, (y0 + y) * img.Stride + (x0 + x) * 4);
        var (score, bx, by) = Ncc.BestAt(g, w, h, PartyIcons.Shrink(Gear, GearSide, GearSide, side, side), side, side);
        return (score, new PixelRect(x0 + bx, y0 + by, side, side));
    }

    /// <summary>As <see cref="FindGear"/>, with the gear's box in the image where it scored best.</summary>
    public static (double Score, PixelRect Box) GearAt(Image img, PixelRect area, double scale)
    {
        int x0 = Math.Max(0, area.X), y0 = Math.Max(0, area.Y);
        int x1 = Math.Min(img.Width, area.X + area.Width), y1 = Math.Min(img.Height, area.Y + area.Height);
        int w = x1 - x0, h = y1 - y0;
        if (w < 9 || h < 9) return (0, default);
        var g = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) g[y * w + x] = ImageOps.LumaPerceptual(img.Bgra, (y0 + y) * img.Stride + (x0 + x) * 4);
        (double Score, PixelRect Box) best = (0, default);
        foreach (double s in (double[])[0.6, 0.7, 0.8, 0.9, 1.0, 1.15])
        {
            int n = (int)Math.Round(GearSide * s * scale);
            if (n < 9 || n > w || n > h) continue;
            var (score, x, y) = Ncc.BestAt(g, w, h, PartyIcons.Shrink(Gear, GearSide, GearSide, n, n), n, n);
            if (score > best.Score) best = (score, new PixelRect(x0 + x, y0 + y, n, n));
        }
        return best;
    }

    // The slot digits as they render in each layout and size (PanelDigitTemplates: A big, A small at 21:9, C big and
    // small; big and small are two HUD 크기, the panel has no size option), each shrunk to DigitW × DigitH; a digit scores its best template.
    internal const int DigitW = 6, DigitH = 9;

    static readonly (int Digit, float[] Cells)[] Digits = [.. PanelDigitTemplates.All.Select(t =>
        (t.Digit, t.Cells.Select(c => (c - '0') / 9f).ToArray()))];

    // Held-out digits (bel, ex1, ex2, box 36–190, the jongmak other panel) score 0.66–0.96 for the digit shown and lead
    // the next by 0.18 or more. A broken dim digit (party box 1 s, an away 4 whose diagonal is lost) still scores 0.66 as a
    // 1 with a lead of 0.16: shape alone can't tell a lone stroke from a 1. The panel's numbering rules catch it (a 4-slot
    // panel holds 1–4 once each: PartyPanelCombine), so that frame gives no read rather than a wrong one.
    const double MinDigit = 0.62, DigitLead = 0.15;

    /// <summary>The slot mark in <paramref name="box"/>: a gold digit 1–4, a crown (gold or purple: wider than tall, or
    /// purple), or neither. The biggest gold/purple blob decides; one smaller than a quarter of the box's height is noise.
    /// <paramref name="dim"/>: the dim gold of an away bar's digit counts too (<see cref="PanelMask.DimGold"/>).</summary>
    public static (int? Digit, PartyLeader Crown) ReadMark(PanelMask m, PixelRect box, bool dim = false)
    {
        var blob = Biggest(m, box, (ushort)(PanelMask.Gold | PanelMask.Crown | (dim ? PanelMask.DimGold : 0)));
        if (blob is null) return (null, PartyLeader.None);
        var (px, bx0, by0, bx1, by1) = blob.Value;
        int bw = bx1 - bx0, bh = by1 - by0;
        if (bh < Math.Max(3, box.Height / 4) || px.Count < 5) return (null, PartyLeader.None);
        int purple = px.Count(p => m.Is(p.X, p.Y, PanelMask.Crown) && !m.Is(p.X, p.Y, PanelMask.Gold));
        if (purple * 2 >= px.Count) return (null, PartyLeader.Purple);
        if (bw >= 0.95 * bh) return (null, PartyLeader.Gold);
        var scores = DigitScores(px, bx0, by0, bw, bh);
        int best = Array.IndexOf(scores, scores.Max());
        double next = scores.Where((_, i) => i != best).Max();
        return scores[best] >= MinDigit && scores[best] - next >= DigitLead ? (best + 1, PartyLeader.None) : (null, PartyLeader.None);
    }

    /// <summary>The blob's correlation with each digit 1–4, scaled to the digits' grid.</summary>
    internal static double[] DigitScores(List<(int X, int Y)> px, int x0, int y0, int w, int h)
    {
        var cell = Cell(px, x0, y0, w, h);
        return [.. Enumerable.Range(1, 4).Select(d => Digits.Where(t => t.Digit == d)
            .Select(t => ImageOps.Correlate(cell, t.Cells)).DefaultIfEmpty(0).Max())];
    }

    /// <summary>The blob as ink shares on the digits' grid.</summary>
    internal static float[] Cell(List<(int X, int Y)> px, int x0, int y0, int w, int h)
    {
        var grid = new float[w * h];
        foreach (var (x, y) in px) grid[(y - y0) * w + x - x0] = 1;
        return PartyIcons.Shrink(grid, w, h, DigitW, DigitH);
    }

    /// <summary>The biggest 8-connected blob of <paramref name="flags"/> inside <paramref name="box"/>.</summary>
    public static (List<(int X, int Y)> Px, int X0, int Y0, int X1, int Y1)? Biggest(PanelMask m, PixelRect box, ushort flags)
    {
        var seen = new HashSet<(int, int)>();
        List<(int X, int Y)>? best = null;
        for (int y = box.Y; y < box.Y + box.Height; y++)
            for (int x = box.X; x < box.X + box.Width; x++)
            {
                if (!m.Is(x, y, flags) || !seen.Add((x, y))) continue;
                var blob = new List<(int X, int Y)>();
                var stack = new Stack<(int X, int Y)>([(x, y)]);
                while (stack.Count > 0)
                {
                    var (cx, cy) = stack.Pop();
                    blob.Add((cx, cy));
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = cx + dx, ny = cy + dy;
                            if (nx < box.X || ny < box.Y || nx >= box.X + box.Width || ny >= box.Y + box.Height) continue;
                            if (m.Is(nx, ny, flags) && seen.Add((nx, ny))) stack.Push((nx, ny));
                        }
                }
                if (best is null || blob.Count > best.Count) best = blob;
            }
        if (best is null) return null;
        return (best, best.Min(p => p.X), best.Min(p => p.Y), best.Max(p => p.X) + 1, best.Max(p => p.Y) + 1);
    }
}

/// <summary>Normalised cross-correlation of a template over every place in a grey image (integral images for the patch).</summary>
internal static class Ncc
{
    public static double Best(float[] g, int w, int h, float[] tpl, int tw, int th) => BestAt(g, w, h, tpl, tw, th).Score;

    /// <summary>As <see cref="Best"/>, with the template's top left where it scored best.</summary>
    public static (double Score, int X, int Y) BestAt(float[] g, int w, int h, float[] tpl, int tw, int th)
    {
        int n = tw * th;
        float mean = tpl.Average();
        var z = tpl.Select(v => v - mean).ToArray();
        double norm = Math.Sqrt(z.Sum(v => (double)v * v));
        if (norm < 1e-6) return (0, 0, 0);
        int m = w + 1;
        double[] sum = new double[m * (h + 1)], sq = new double[m * (h + 1)];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double v = g[y * w + x];
                int i = (y + 1) * m + x + 1;
                sum[i] = v + sum[i - 1] + sum[i - m] - sum[i - m - 1];
                sq[i] = v * v + sq[i - 1] + sq[i - m] - sq[i - m - 1];
            }
        (double Score, int X, int Y) best = (0, 0, 0);
        for (int oy = 0; oy + th <= h; oy++)
            for (int ox = 0; ox + tw <= w; ox++)
            {
                double ps = Box(sum, m, ox, oy, tw, th), var = Box(sq, m, ox, oy, tw, th) - ps * ps / n;
                if (var < 1) continue;
                double dot = 0;
                for (int y = 0; y < th; y++)
                {
                    int gi = (oy + y) * w + ox, ti = y * tw;
                    for (int x = 0; x < tw; x++) dot += z[ti + x] * g[gi + x];
                }
                double score = dot / (norm * Math.Sqrt(var));
                if (score > best.Score) best = (score, ox, oy);
            }
        return best;
    }

    static double Box(double[] ii, int m, int x, int y, int w, int h) =>
        ii[(y + h) * m + x + w] - ii[y * m + x + w] - ii[(y + h) * m + x] + ii[y * m + x];
}
