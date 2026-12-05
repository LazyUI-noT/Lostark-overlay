namespace GaugeOverlay.Core.Domain;

/// <summary>What one read step's "is this read due, and where" rules look at, taken once per step by the engine
/// (step-view refactor): the game area (<see cref="Vp"/>, the resolution and screen ratio), the skill-bar fit (HUD 크기;
/// null before one), the HUD vote (null: not known yet), where the player is (<see cref="Presence"/>), the overlay's meter on,
/// a raid read on that needs a dungeon (Engine.RaidReadsOn), and <see cref="Due"/>: the step's time judged half a step ahead
/// (ReadSteps.Slack), which every cadence counts against. A struct passed by <c>in</c>: nothing allocated per step. Pure.</summary>
public readonly record struct StepView(Viewport Vp, Fit? Fit, bool? HudVisible, RaidPresence Presence, bool MeterOn,
    bool RaidReadsOn, TimeSpan Due)
{
    /// <summary>In a dungeon at the step's due time (<see cref="RaidPresence.InDungeon"/>).</summary>
    public bool InDungeon => Presence.InDungeon(Due);
}
