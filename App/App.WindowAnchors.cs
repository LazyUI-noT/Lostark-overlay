using GaugeOverlay.App.Platform;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

/// <summary>Overlay windows keep their spot in the game, not on the screen (user, 2026-11-30, window-anchor.plan.md): each
/// placed window's middle is a share of the game's area (<see cref="WindowAnchor"/>), so a window at the game's centre stays at
/// the centre at another resolution, in a replay's video or on another monitor. Sizes follow too (user, 2026-12-05): drawn at the
/// game area's share of its monitor's height (GameAnchor.ScaleOf).</summary>
public partial class App
{
    GameArea? _gameArea;
    string? _gameDevice;

    /// <summary>The game area the windows follow, or null: none seen yet, or 표시 화면 set to another display than the game's
    /// (the windows then stand on that display by its own rule, DisplayMap).</summary>
    GameArea? FollowedArea()
    {
        var display = _settings.Screens.Display;
        return display.Length == 0 || display == DisplayMap.GameDisplay || display == _gameDevice ? _gameArea : null;
    }

    /// <summary>The scale the overlays are drawn at: the followed game area's height over its monitor's (a full-screen game: 1).</summary>
    internal double FollowScale()
    {
        if (FollowedArea() is not { Usable: true } area) return 1;
        var (cx, cy) = (area.Left + area.Width / 2, area.Top + area.Height / 2);
        return Displays.All().FirstOrDefault(d => d.Holds(cx, cy)) is { } d ? GameAnchor.ScaleOf(area, new GameArea(d.Left, d.Top, d.Width, d.Height)) : 1;
    }

    /// <summary>The game's area (the snapshot's <see cref="Snapshot.DetectView"/>) moved or changed size: every window moves to its
    /// share of the new one. No game (an empty view, a minimised game far off screen) keeps the last area and the windows where they
    /// are. Waits while a window is edited. True when the windows were placed again (the anchors to save).</summary>
    internal bool FollowGame(Viewport? view)
    {
        if (view is not { Width: > 0, Height: > 0 } v || v.X < -10000 || v.Y < -10000) return false;
        var area = ToDip(v);
        if (!GameAnchor.Moved(_gameArea, area)) return false;
        if (_overlay.EditMode || _overlay.Dragging || Others.Any(w => w.EditMode || w.Dragging)) return false;
        _gameArea = area;
        var (cx, cy) = (area.Left + area.Width / 2, area.Top + area.Height / 2);
        _gameDevice = Displays.All().FirstOrDefault(d => d.Holds(cx, cy))?.Device;
        _overlay.Replace();
        foreach (var w in Others) w.Replace();
        StackParty();   // 파티 묶기: the slots under the first one stand by the stack, not their own spots
        _settings.Screens.Anchored = true;   // every placed window has its share now: from here a spot without one is the game's
        return true;
    }

    /// <summary>A game area in screen pixels in the windows' units: the monitor's DPI scale, as <see cref="Displays.All"/> does; with
    /// the replays' off-screen display (GAUGE_OVERLAYS_OFFSCREEN) the same area on it, so the overlays stay off the video.</summary>
    static GameArea ToDip(Viewport v)
    {
        double scale = Displays.ScaleAt(v.X + v.Width / 2, v.Y + v.Height / 2);
        return new GameArea((v.X + Displays.OffscreenShift) / scale, v.Y / scale, v.Width / scale, v.Height / scale);
    }
}
