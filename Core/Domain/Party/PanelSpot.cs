using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>Where my party panel sits in the game window (party-order-meter.plan.md, step 6): its rect relative to the game
/// area, the layout it showed and the game area's size when it was saved. Saved by the first-run setup in a 가디언 토벌 (the
/// only panel on screen), then searched near only. <paramref name="Hud"/>: HUD 크기 when it was saved, 0 when not kept (my
/// spot, saved before 2026-12-04); the other party's spot (<see cref="OtherSpotKeeper"/>) keeps it.</summary>
public sealed record PanelSpot(PixelRect Area, PanelLayout Layout, int ViewWidth, int ViewHeight, int Hud = 0)
{
    /// <summary>How far past the saved rect a search reaches, in the rect's own width and height: a layout change or a nudged
    /// panel still lands inside.</summary>
    public const double Margin = 0.5;

    /// <summary>The ratio of the game area may differ this much from the saved one before the spot stops meaning anything.</summary>
    const double RatioTolerance = 0.02;

    /// <summary>The rect to search in a game area of <paramref name="width"/> × <paramref name="height"/> (relative to it), or
    /// null when the area has another shape than when it was saved (windowed, 21:9 switched): then the whole area is searched.</summary>
    public PixelRect? SearchArea(int width, int height) => Scaled(width, height, Margin);

    /// <summary>The saved rect itself in a game area of <paramref name="width"/> × <paramref name="height"/> (relative to it), for
    /// 화면 인식 설정's box; null as <see cref="SearchArea"/>.</summary>
    public PixelRect? AreaIn(int width, int height) => Scaled(width, height, 0);

    PixelRect? Scaled(int width, int height, double margin)
    {
        if (ViewWidth <= 0 || ViewHeight <= 0 || width <= 0 || height <= 0) return null;
        if (Math.Abs((double)width / height / ((double)ViewWidth / ViewHeight) - 1) > RatioTolerance) return null;
        double k = (double)height / ViewHeight;
        // A layout C column is narrow (its bars) and found by the gear left of it: sideways it reaches as far as down, or the gear
        // can fall outside and the search round the spot finds nothing. Not proven on footage yet (HANDOFF, step place).
        int mx = (int)Math.Round((Layout == PanelLayout.Column ? Area.Height : Area.Width) * k * margin), my = (int)Math.Round(Area.Height * k * margin);
        int x0 = Math.Max(0, (int)Math.Round(Area.X * k) - mx), y0 = Math.Max(0, (int)Math.Round(Area.Y * k) - my);
        int x1 = Math.Min(width, (int)Math.Round((Area.X + Area.Width) * k) + mx), y1 = Math.Min(height, (int)Math.Round((Area.Y + Area.Height) * k) + my);
        return x1 > x0 && y1 > y0 ? new PixelRect(x0, y0, x1 - x0, y1 - y0) : null;
    }
}

public enum SpotAction
{
    None,
    /// <summary>The first setup: a spot was saved.</summary>
    Saved,
    /// <summary>The panel cannot be told from another (two with the gear, or two near the spot), or the one with the gear is not
    /// at the saved spot (for <see cref="PanelSpotKeeper.MissFor"/>): ask the user, read nothing. The spot never moves by itself.</summary>
    Ask,
}

/// <summary>Keeps <see cref="PanelSpot"/> (one reader thread). Fed the panels each search found (relative to the game area):
/// tells which is mine, when to make one slow search of the whole area (the panel not seen at the spot for
/// <see cref="MissFor"/> while the HUD shows), and what to do with the spot. Pure.</summary>
public sealed class PanelSpotKeeper(PanelSpot? saved)
{
    /// <summary>Not seen at the spot this long, with the HUD visible, and the whole area is searched once.</summary>
    public static readonly TimeSpan MissFor = TimeSpan.FromSeconds(10);

    TimeSpan? _missSince;
    bool _asked;

    public PanelSpot? Spot { get; private set; } = saved;

    /// <summary>A slow search of the whole area is due now (nothing near the saved spot for <see cref="MissFor"/>).</summary>
    public bool WantsFull(TimeSpan at, bool hudVisible) =>
        Spot is not null && hudVisible && _missSince is { } since && (at - since >= MissFor || at < since);

    /// <summary>Forgets what was seen (a stay ended).</summary>
    public void Reset() => (_missSince, _asked) = (null, false);

    /// <summary>Takes one search's panels (<paramref name="reads"/>, relative to the game area <paramref name="width"/> ×
    /// <paramref name="height"/>). <paramref name="mine"/> is my panel, or null: none found, or not told apart.
    /// <paramref name="full"/>: the search covered the whole area. <paramref name="guardian"/>: a 가디언 토벌, where only my
    /// panel shows (the first setup).</summary>
    public SpotAction Observe(IReadOnlyList<PanelRead> reads, bool full, int width, int height, bool hudVisible, bool guardian,
        TimeSpan at, out PanelRead? mine)
    {
        mine = null;
        if (!hudVisible) { _missSince = null; return SpotAction.None; }
        var mines = reads.Where(r => r.Mine).ToList();
        if (Spot is not { } spot)
        {
            if (mines.Count != 1) return SpotAction.None;
            mine = mines[0];
            if (!guardian || reads.Count != 1) return SpotAction.None;
            Spot = new PanelSpot(mine.Area, mine.Layout, width, height);
            return SpotAction.Saved;
        }
        var near = spot.SearchArea(width, height) is { } area ? mines.Where(r => Overlaps(area, r.Area)).ToList() : mines;
        if (near.Count == 1)
        {
            (mine, _missSince, _asked) = (near[0], null, false);
            return SpotAction.None;
        }
        if (near.Count > 1) return Ask();
        _missSince ??= at;
        // A panel with the gear away from the saved spot disagrees with it: nothing is read, and once it has gone on for MissFor
        // (the slow search that finds it elsewhere in 4-man content comes after MissFor already) the user is asked.
        if (mines.Count > 0) return at - _missSince >= MissFor || at < _missSince ? Ask() : SpotAction.None;
        if (full) _missSince = at;   // nothing anywhere: wait another MissFor before the next slow search
        return SpotAction.None;
    }

    SpotAction Ask()
    {
        if (_asked) return SpotAction.None;
        _asked = true;
        return SpotAction.Ask;
    }

    internal static bool Overlaps(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
}

/// <summary>Keeps the other party's panel spot in 8인 content (party-gear-anchor.plan.md phase 4; user, 2026-12-04: saved across
/// sessions like mine, per game area and HUD 크기). It has no ⚙ and players place it anywhere (7–11 of my bar lengths away,
/// left, right or below), so it is saved from a search that placed it beside mine, and moves with the next such find elsewhere
/// (no question: nothing else claims it). Not seen near it for <see cref="PanelSpotKeeper.MissFor"/>: the whole area is searched
/// once. Pure, one reader thread.</summary>
public sealed class OtherSpotKeeper(PanelSpot? saved)
{
    TimeSpan? _missSince;

    public PanelSpot? Spot { get; private set; } = saved;

    /// <summary>The rect to capture for the other panel in a game area of <paramref name="width"/> × <paramref name="height"/>
    /// at HUD 크기 <paramref name="hud"/>, or null: no spot, saved at another HUD 크기 or game area shape, or missed for
    /// <see cref="PanelSpotKeeper.MissFor"/> (the whole area is due).</summary>
    public PixelRect? SearchArea(int width, int height, int hud, TimeSpan at)
    {
        if (Spot is not { } spot || spot.Hud != hud) return null;
        if (_missSince is { } since && (at - since >= PanelSpotKeeper.MissFor || at < since)) return null;
        return spot.SearchArea(width, height);
    }

    /// <summary>Forgets what was seen (a stay ended); the saved spot stays.</summary>
    public void Reset() => _missSince = null;

    /// <summary>Takes one 8인 step's other panels (<paramref name="others"/>, relative to the game area). <paramref name="placed"/>:
    /// the step placed the panel with one of them beside mine (so it isn't a false find). <paramref name="full"/>: the whole
    /// area was searched. <paramref name="mineSeen"/>: my panel was read this step; without it nothing was really looked at
    /// (loading, a fade), so it is no miss. Returns true when the spot was saved or moved.</summary>
    public bool Observe(IReadOnlyList<PanelRead> others, bool placed, bool full, int width, int height, int hud, TimeSpan at, bool mineSeen = true)
    {
        if (hud <= 0) return false;
        if (placed && others.Count == 1)
        {
            _missSince = null;
            var o = others[0];
            if (Spot is { } spot && spot.Hud == hud && spot.SearchArea(width, height) is { } near && PanelSpotKeeper.Overlaps(near, o.Area)) return false;
            Spot = new PanelSpot(o.Area, o.Layout, width, height, hud);
            return true;
        }
        // Nothing placed beside mine. After a whole search the clock restarts, found or not (two other panels, a numbering
        // refused, or none at all): another MissFor before the next one, never a whole search each step.
        if (full) _missSince = at;
        else if (others.Count == 0 && mineSeen) _missSince ??= at;   // seen but not placed is no miss; mine unseen looked at nothing
        return false;
    }
}
