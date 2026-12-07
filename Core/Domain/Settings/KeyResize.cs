namespace GaugeOverlay.Core.Domain;

public enum ArrowKey { None, Left, Right, Up, Down }

/// <summary>Arrow keys on the 전투 캔버스 canvas (decision S30, user 2026-11-13).</summary>
public static class KeyResize
{
    /// <summary>The way an arrow points on screen, <paramref name="step"/> long: a nudge's (dx, dy); (0, 0) for no arrow.</summary>
    public static (double Dx, double Dy) Arrow(ArrowKey key, double step) => key switch
    {
        ArrowKey.Left => (-step, 0),
        ArrowKey.Right => (step, 0),
        ArrowKey.Up => (0, -step),
        ArrowKey.Down => (0, step),
        _ => (0, 0),
    };

    /// <summary>With Ctrl: ← and ↑ grow towards the arrow (a positive size change), → and ↓ shrink; what
    /// <see cref="WindowSizing.ByKey(SizeMode, ValueTuple{double, double}, ValueTuple{double, double}, double, double)"/> takes.</summary>
    public static (double Dx, double Dy) Grow(ArrowKey key, double step)
    {
        var (dx, dy) = Arrow(key, step);
        return (-dx, -dy);
    }
}
