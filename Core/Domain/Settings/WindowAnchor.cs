namespace GaugeOverlay.Core.Domain;

/// <summary>Where a window stands in the game (user, 2026-11-30, `window-anchor.plan.md`): its middle as a share of the game's
/// area (0.5 = the middle), so it keeps that spot at another resolution, in a video or on another monitor. <paramref name="Width"/>
/// and <paramref name="Height"/> are the window's size when anchored: the spot is placed from them, so a window that grows or
/// shrinks with what it draws (from its top-left corner) doesn't drift. <paramref name="Left"/> and <paramref name="Top"/> are the
/// pixel spot (DIP) the share was taken at or last placed to: a saved spot that differs was moved by pixels since (an older
/// version, the canvas), and the share is taken again from there.</summary>
/// <paramref name="Scale"/>: the size the windows were drawn at then (<see cref="GameAnchor.ScaleOf"/>), so the size kept is the
/// one at today's scale.
public sealed record WindowAnchor(double X, double Y, double Left, double Top, double Width = 0, double Height = 0, double Scale = 1);

/// <summary>A game area in the units of the windows' Left and Top (DIP).</summary>
public readonly record struct GameArea(double Left, double Top, double Width, double Height)
{
    public bool Usable => Width > 0 && Height > 0 && double.IsFinite(Width + Height + Left + Top);
}

/// <summary>Places a window by its <see cref="WindowAnchor"/> (window-anchor.plan.md), and the size every window is drawn at
/// (<see cref="ScaleOf"/>, user 2026-12-05).</summary>
public static class GameAnchor
{
    /// <summary>Overlays are never drawn smaller than this share of their size (a tiny player window).</summary>
    public const double MinScale = 0.3;

    /// <summary>The size every overlay is drawn at (user, 2026-12-05): the game area's height over its monitor's, so the overlays
    /// keep the game's proportions over a video in a player window or a windowed game, as their places do. A game filling its
    /// monitor: 1, the sizes as set. Never above 1, nor below <see cref="MinScale"/>.</summary>
    public static double ScaleOf(GameArea game, GameArea? monitor) =>
        monitor is { Usable: true } m && game.Usable ? Math.Clamp(game.Height / m.Height, MinScale, 1) : 1;

    /// <summary>A saved pixel spot within this many DIP of the anchor's is the same spot (WPF rounds a window's Left and Top).</summary>
    public const double Same = 0.75;

    /// <summary>The window's spot (<paramref name="width"/> × <paramref name="height"/> now) and its anchor afterwards. No game area:
    /// the saved pixel spot as it is. A default spot (NaN) stays default. A spot never anchored, or moved by pixels since its anchor
    /// (the 설정 canvas, an older version), with <paramref name="display"/> given, was placed for the game filling the monitor it
    /// stands on: its share of that monitor, placed into the game (full screen:
    /// the same spot; a replay's video or a windowed game: the same spot in it). Else the spot comes from the anchor, at the
    /// anchor's size times the change of <paramref name="scale"/> (<see cref="ScaleOf"/>). Every window is kept inside the game area, whatever its spot or share (user, 2026-12-05: the DPS 미터기 stood
    /// beside a test-mode video at share 1.54 of its width; the overlays stay over the game or the video): a share outside it is
    /// taken as the nearest edge.</summary>
    /// <param name="strip">The top of the window that keeps its size at any scale (편집 모드's label row): not scaled with the rest.</param>
    public static (double Left, double Top, WindowAnchor? At) Place(double left, double top, WindowAnchor? at, double width, double height, GameArea? game,
        GameArea? display = null, double scale = 1, double strip = 0)
    {
        if (double.IsNaN(left) || double.IsNaN(top) || game is not { Usable: true } g) return (left, top, at);
        // A spot with no share, or moved by pixels since (the 설정 canvas, which shows the monitor; an older version): it was
        // placed for the game filling its monitor (user, 2026-12-05: the meter's spot from before anchors stood mid-video).
        bool pixels = at is null || !double.IsFinite(at.X + at.Y) || Math.Abs(at.Left - left) > Same || Math.Abs(at.Top - top) > Same;
        if (pixels)
        {
            if (display is not { Usable: true } d) return Kept(left, top, width, height, g, scale);
            at = Of(left, top, width / scale, strip + (height - strip) / scale, d);   // at the size it had there, the game filling the monitor
        }
        at = at! with { X = Math.Clamp(at.X, 0, 1), Y = Math.Clamp(at.Y, 0, 1) };
        double k = at.Scale > 0 ? scale / at.Scale : 1;   // drawn larger or smaller since: the same window at today's scale
        double w = at.Width > 0 ? at.Width * k : width, h = at.Height > 0 ? strip + (at.Height - strip) * k : height;
        double l = Inside(g.Left + at.X * g.Width - w / 2, g.Left, g.Width, width), t = Inside(g.Top + at.Y * g.Height - h / 2, g.Top, g.Height, height);
        return (l, t, at with { Left = l, Top = t, Width = w, Height = h, Scale = scale });
    }

    /// <summary>Where the 설정 canvas draws a window: it shows the monitor (창 위치는 모니터 기준), the game filling it, at the sizes as set.
    /// A window last placed by its share (over a video, a windowed game) is drawn at that share of the monitor, at its size there
    /// (its anchored size over its <see cref="WindowAnchor.Scale"/>), not at the pixel spot it stood at over the video. A spot
    /// moved by pixels since, or never anchored, is drawn where it is: &lt;see cref="Place"/&gt; reads it as the monitor's share too.</summary>
    public static (double Left, double Top) OnMonitor(double left, double top, WindowAnchor? at, GameArea monitor, double strip = 0)
    {
        if (double.IsNaN(left) || double.IsNaN(top) || at is null || !double.IsFinite(at.X + at.Y) || !monitor.Usable || at.Width <= 0 || at.Height <= 0
            || Math.Abs(at.Left - left) > Same || Math.Abs(at.Top - top) > Same) return (left, top);
        double s = at.Scale > 0 ? at.Scale : 1, w = at.Width / s, h = strip + (at.Height - strip) / s;
        return (monitor.Left + Math.Clamp(at.X, 0, 1) * monitor.Width - w / 2, monitor.Top + Math.Clamp(at.Y, 0, 1) * monitor.Height - h / 2);
    }

    /// <summary>A window standing at a pixel spot: kept inside <paramref name="game"/>, and its share taken there.</summary>
    public static (double Left, double Top, WindowAnchor At) Kept(double left, double top, double width, double height, GameArea game, double scale = 1)
    {
        double l = Inside(left, game.Left, game.Width, width), t = Inside(top, game.Top, game.Height, height);
        return (l, t, Of(l, t, width, height, game, scale));
    }

    /// <summary>The anchor of a window standing at <paramref name="left"/>, <paramref name="top"/> in <paramref name="game"/>.</summary>
    public static WindowAnchor Of(double left, double top, double width, double height, GameArea game, double scale = 1) =>
        new((left + width / 2 - game.Left) / game.Width, (top + height / 2 - game.Top) / game.Height, left, top, width, height, scale);

    /// <summary>The game area moved or changed size by more than a couple of DIP (a resize, another monitor, a video): not the
    /// pixel or two a windowed game's frame reports differently between reads.</summary>
    public static bool Moved(GameArea? before, GameArea now) =>
        before is not { } b || Math.Abs(b.Left - now.Left) > 2 || Math.Abs(b.Top - now.Top) > 2 || Math.Abs(b.Width - now.Width) > 2 || Math.Abs(b.Height - now.Height) > 2;

    // Math.Clamp throws when the window is larger than the area: it then starts at the area's edge.
    static double Inside(double at, double start, double length, double size) => Math.Max(start, Math.Min(at, start + length - size));
}
