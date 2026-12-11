using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The place name label left of the channel box (location-read.plan.md): when to capture it, how big to enlarge it for
/// OCR, and whether its pixels changed (<see cref="PlaceHash"/>), so OCR runs only on a new name. Pure.</summary>
public static class PlaceLabel
{
    /// <summary>The label is looked at once a second at most.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>The label's area (<see cref="Geometry.PlaceLabel"/>) this step, or null: in a dungeon with the HUD up (a hidden HUD
    /// hides the label too), once a <see cref="Every"/> since <paramref name="last"/>, when OCR is there to read it
    /// (<paramref name="ocrReady"/>: no Korean OCR, no read; none already running) and when it lies inside the game area.</summary>
    public static PixelRect? Area(in StepView v, TimeSpan last, bool ocrReady) =>
        ocrReady && v.HudVisible == true && v.InDungeon && StepDue.Elapsed(v.Due, last, Every)
        && Geometry.PlaceLabel(v.Vp) is var r && r.Inside(v.Vp) ? r : null;

    /// <summary>How many times the strip is scaled for OCR: Windows OCR reads this font best near 64 px tall, so a small strip is
    /// enlarged (1–6×) and a tall one is left alone (measured on the frames of 2026-12-11: the 4K label, 69 px, read 그늘진 언덕 as is and
    /// 기느지 어디 at 2×; the 1440 one, 46 px, reads either way).</summary>
    public static int Factor(int height) => Math.Clamp((int)Math.Round(64.0 / Math.Max(1, height)), 1, 6);

    /// <summary>Reads that follow a change of the label (the changed one included): the reads vote
    /// (<see cref="PlaceVotes.Next"/>), so a new name needs <see cref="PlaceVotes.Need"/> of them to agree. None while the label
    /// stays as it is.</summary>
    public const int Burst = 3;
}

/// <summary>Tells whether the label's pixels changed since the last time it was looked at, without allocating: the bright (text)
/// pixels counted in a 24×4 grid of cells. A scene moving behind the label's translucent box changes few bright pixels; another
/// name changes many. The grid is kept between calls (one instance, the engine thread's).</summary>
public sealed class PlaceHash
{
    const int Cols = 24, Rows = 4, Bright = 150;   // luma over this is text; the box and the scene behind are darker
    /// <summary>The share of the strip's pixels that must differ between two grids to count as another label (two different names of the 720 p frames differ by 0.017–0.034; a few sparks behind the box by well under 0.01).</summary>
    public const double Change = 0.01;

    readonly int[] _last = new int[Cols * Rows], _now = new int[Cols * Rows];
    bool _has;

    /// <summary>The strip looked different from the one before (the first strip always does).</summary>
    public bool Changed(Image strip)
    {
        if (strip.Width == 0 || strip.Height == 0) return false;
        Array.Clear(_now);
        var px = strip.Bgra;
        for (int y = 0; y < strip.Height; y++)
        {
            int row = y * Rows / strip.Height * Cols;
            for (int x = 0; x < strip.Width; x++)
            {
                int i = (y * strip.Width + x) * 4;
                if ((px[i] + 2 * px[i + 1] + px[i + 2]) / 4 > Bright) _now[row + x * Cols / strip.Width]++;
            }
        }
        bool changed = !_has;
        if (_has)
        {
            int diff = 0;
            for (int i = 0; i < _now.Length; i++) diff += Math.Abs(_now[i] - _last[i]);
            changed = diff > Change * strip.Width * strip.Height;
        }
        if (changed) { Array.Copy(_now, _last, _now.Length); _has = true; }
        return changed;
    }

    /// <summary>Forget the last label: the next one counts as changed (a loading screen, leaving a dungeon).</summary>
    public void Reset() => _has = false;
}
