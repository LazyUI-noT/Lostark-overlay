namespace GaugeOverlay.Core.Domain;

/// <summary>A solved HUD as one of the game's presets (auto-fit.plan.md): only a solve within <see cref="Same"/> of a preset counts as
/// a HUD read, and only a fit that close places the icon rows well enough to read sizes.</summary>
public static class AutoFitHud
{
    /// <summary>How far a solve may be from a preset, or from the fit, and still be the same HUD.</summary>
    public const double Same = 1.0;

    public static int? Preset(double hud) =>
        Settings.HudSizes.Cast<int?>().FirstOrDefault(p => Math.Abs(p!.Value - hud) <= Same);
}
