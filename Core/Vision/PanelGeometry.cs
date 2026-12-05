using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The party panel's size: HUD 크기 (%, the fit's) and the game area's rows (it follows the resolution, 21:9 and
/// windowed games the same way). A search at a known size matches the gear at one side and tries one header and one teal
/// scale, not five and six (party-gear-anchor.plan.md phase 3; no size is searched, user 2026-12-04).</summary>
public readonly record struct PanelSize(double Hud, int Rows)
{
    /// <summary>1 at 1080 rows and HUD 100.</summary>
    public double Unit => Hud * Rows / 108000.0;

    /// <summary>The gear's side (px): <see cref="PanelGeometry.GearSide"/>.</summary>
    public int GearSide => PanelGeometry.GearSide(Hud, Rows);
}

/// <summary>Where my party panel's parts are, from its ⚙ and HUD 크기 alone (party-gear-anchor.plan.md phase 1). Every size is
/// in units of the bar length L the display style gives (<see cref="PanelBarTable.Guess"/>: HUD 크기 × the game area's rows), so it
/// follows the resolution, 21:9 and windowed games, and HUD 크기, the panel's only size setting. No size is searched: a wrong HUD
/// 크기 is the user's to fix (user, 2026-12-04). Ratios measured by <c>GearGeometrySweep</c> on Tests/Fixtures/party
/// (2026-12-04): the gear's top left from the first slot's bar (its left end and top), its side, the slot pitch and the bar
/// height. Pure.</summary>
public static class PanelGeometry
{
    /// <param name="GearX">The gear's left from the first bar's left end, in L.</param>
    /// <param name="GearY">The gear's top from the first bar's top, in L.</param>
    /// <param name="Pitch">One slot to the next, in L: down a column, or across a sideways row.</param>
    /// <param name="Height">The bar's height (its dark frame included), in L.</param>
    internal sealed record Shape(double GearX, double GearY, double Pitch, double Height, bool Sideways);

    // A: 31 panels, gear x 0.88–0.93, y −0.23…−0.20, pitch 0.36–0.40. B: box_64_B, ex2_mine. D: box_36_D (pitch 356 at L 204).
    // C column: 13 panels whose first slot showed, x −0.96…−0.87, y 1.34–1.38, pitch 1.71–1.82 by the measured L (1.79 by the
    // rule's: lc110 80 px at 44.7). C row: box_122_R (pitch 46.7 at L 34).
    static readonly Dictionary<PanelLayout, Shape> Shapes = new()
    {
        [PanelLayout.IconBarBuffs] = new(0.89, -0.22, 0.38, 0.11, false),
        [PanelLayout.Bar] = new(0.90, -0.135, 0.13, 0.118, false),
        [PanelLayout.Row] = new(0.88, -0.216, 1.745, 0.118, true),
        [PanelLayout.Column] = new(-0.91, 1.36, 1.79, 0.174, false),
        [PanelLayout.IconRow] = new(2.18, -1.71, 1.37, 0.176, true),
    };

    /// <summary>The layouts my panel can be in, each with a gear.</summary>
    public static IReadOnlyCollection<PanelLayout> Layouts => Shapes.Keys;

    /// <summary>The gear's side (px) at HUD 크기 <paramref name="hud"/> % in a game area <paramref name="rows"/> high: 0.11 L of
    /// layout A (0.57 of C's teal L is the same within 4 %): 23 px at 1080 rows, HUD 100.</summary>
    public static int GearSide(double hud, int rows) => (int)Math.Round(0.228 * hud * rows / 1080.0);

    /// <summary>The bar length (px) of <paramref name="layout"/> on my panel, or null (no rule).</summary>
    public static int? Length(PanelLayout layout, double hud, int rows) =>
        PanelBarTable.Guess(new PanelBarKey(0, rows, (int)Math.Round(hud), layout, true));

    /// <summary>The slots' bars expected for a gear at <paramref name="gear"/> (its box's top left), in <paramref name="layout"/>,
    /// <paramref name="count"/> slots from the first; empty when the layout has no rule.</summary>
    public static IReadOnlyList<PixelRect> Bars(PixelRect gear, PanelLayout layout, double hud, int rows, int count = 4)
    {
        if (!Shapes.TryGetValue(layout, out var s) || Length(layout, hud, rows) is not { } l) return [];
        double x0 = gear.X - s.GearX * l, y0 = gear.Y - s.GearY * l, step = s.Pitch * l;
        int h = (int)Math.Round(s.Height * l);
        return [.. Enumerable.Range(0, count).Select(i => new PixelRect(
            (int)Math.Round(x0 + (s.Sideways ? i * step : 0)), (int)Math.Round(y0 + (s.Sideways ? 0 : i * step)), l, h))];
    }

    /// <summary>Where the gear should be for a first bar at <paramref name="bar"/> (its left end and top), or null.</summary>
    public static PixelRect? Gear(PixelRect bar, PanelLayout layout, double hud, int rows)
    {
        if (!Shapes.TryGetValue(layout, out var s) || Length(layout, hud, rows) is not { } l) return null;
        int side = GearSide(hud, rows);
        return new PixelRect((int)Math.Round(bar.X + s.GearX * l), (int)Math.Round(bar.Y + s.GearY * l), side, side);
    }
}
