namespace GaugeOverlay.Core.Domain;

/// <summary>The slide of a folding section in 설정 (user, 2026-12-03): the body's height runs between 0 and its natural height when
/// a header is clicked, open or shut. Off (<see cref="Motion.Runs"/>, or the click came from the keyboard) the end state comes at
/// once, as every 설정 animation does. Also the width a section page keeps while every section is folded.</summary>
public static class FoldSlide
{
    public const int MinMs = 160, MaxMs = 280;
    const double MsPerPx = 0.2;

    /// <summary>The height to run from and to, and the time; null when nothing moves (motion off, already there, nothing inside).
    /// <paramref name="current"/> is the height on screen now (partway when a click reverses a slide).</summary>
    public static (double From, double To, int Ms)? Plan(bool open, double current, double natural, bool motion)
    {
        if (!motion) return null;
        double to = open ? natural : 0;
        if (Math.Abs(current - to) < 1) return null;
        return (current, to, Duration(Math.Abs(to - current)));
    }

    /// <summary>Longer for a taller body, but always inside <see cref="MinMs"/>–<see cref="MaxMs"/>.</summary>
    public static int Duration(double distance) => (int)Math.Clamp(MinMs + distance * MsPerPx, MinMs, MaxMs);

    /// <summary>The width of the page's form: what the viewport leaves after the form's margins, so folding every section does not
    /// narrow the headers' rows to their text. Null before the first layout (nothing to set).</summary>
    public static double? FormWidth(double viewport, double sides) => viewport - sides > 0 ? viewport - sides : null;
}
