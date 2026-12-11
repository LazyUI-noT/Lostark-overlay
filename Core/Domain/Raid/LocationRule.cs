namespace GaugeOverlay.Core.Domain;

/// <summary>What a settled place name changes (location-read.plan.md, precedence: outside cue &gt; fight evidence &gt; known name &gt;
/// unknown name). The outside cue (gold arrow, left-edge tabs) is <see cref="RaidPresence.Outside"/>, ahead of all of this. Pure.</summary>
public static class LocationRule
{
    /// <summary>The gate a known name gives raid recognition when no boss read decides (rows 8–10): the gate of a walk or a boss's
    /// area, null for a name two gates share (the boss name tells them apart) and for any other place. With the boss bar up and a gate
    /// already recognised, the fight decides, whatever the name says.</summary>
    public static string? GateHint(Place? shown, bool bossUp, string? recognised) =>
        shown is { Kind: PlaceKind.Prep or PlaceKind.Fight, Gate: { } gate } && !(bossUp && recognised is not null) ? gate : null;

    /// <summary>카던's name (row 13) ends a stay like the tabs do, unless a boss bar shows (fight evidence). A field, town or 영지
    /// name (row 14) does nothing: the tabs and the arrow decide outside, and no name starts a stay.</summary>
    public static bool EndsStay(Place? shown, bool bossUp) => shown is { Kind: PlaceKind.NonRaid } && !bossUp;

    /// <summary>An unknown name is logged for the user (row 11) when the arrow is grey and nothing outside shows and no fight does:
    /// "some instance". It confirms nothing.</summary>
    public static bool LogUnknown(PlaceRead? shown, bool outsideCue, bool bossUp) =>
        shown is { Place: null } && !outsideCue && !bossUp;
}
