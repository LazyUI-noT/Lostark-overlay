namespace GaugeOverlay.Core.Domain;

/// <summary>합쳐서 / 따로 (class-profiles.plan.md "합쳐서 / 따로"): the sizes the gauge window and the plate share. The switch itself
/// is <c>Buffs.Detached</c> (<see cref="ProfileEntry.BuffsDetached"/>, per profile per class).</summary>
public static class SplitLayout
{
    /// <summary>The gauge's length at scale 1: the fixed grid's width (7 boxes and 6 gaps).</summary>
    public const double GaugeLengthAtOne = 7 * FreeLayout.Box + 6 * FreeLayout.Gap;

    /// <summary>A box edge in DIPs for a Width/Height setting (<paramref name="min"/>: a party member's received size may be fitted lower).</summary>
    public static double BoxSize(double setting, double share = 1, double min = ClassProfiles.MinScale) =>
        Math.Round(FreeLayout.Box * Math.Clamp(setting, min, ClassProfiles.MaxScale) * share);

    /// <summary>The gauge's thickness in DIPs: the 두께 setting follows the box height <paramref name="boxHeight"/>, at least 2.</summary>
    public static double GaugeHeight(double thickness, double boxHeight) => Math.Max(2, Math.Round(thickness * boxHeight / FreeLayout.Box));

    /// <summary>The gauge window's length in DIPs for its length scale (<see cref="IWindowPlace.Width"/>).</summary>
    public static double GaugeLength(double scale) => Math.Round(GaugeLengthAtOne * Math.Clamp(scale, ClassProfiles.MinScale, ClassProfiles.MaxScale));

    /// <summary>The Width (length) and Height (thickness) scales that make the gauge window as big as the gauge was drawn on the plate:
    /// <paramref name="length"/> DIPs long, with the skill boxes <paramref name="boxHeight"/> DIPs tall (the thickness follows them).</summary>
    public static (double W, double H) HomeScales(double length, double boxHeight) =>
        (Math.Round(Math.Clamp(length / GaugeLengthAtOne, ClassProfiles.MinScale, ClassProfiles.MaxScale), 2),
         Math.Round(Math.Clamp(boxHeight / FreeLayout.Box, ClassProfiles.MinScale, ClassProfiles.MaxScale), 2));

    /// <summary>The gauge window's size on screen: length × thickness, swapped when upright.</summary>
    public static (double W, double H) GaugeSize(GaugeStyle g)
    {
        var (length, thickness) = (GaugeLength(g.Width), GaugeHeight(g.Thickness, BoxSize(g.Height)));
        return g.Upright ? (thickness, length) : (length, thickness);
    }
}
