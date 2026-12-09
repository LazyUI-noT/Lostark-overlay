namespace GaugeOverlay.Core.Domain;

/// <summary>Detected state of the weapon (sword) durability icon at the top-right HUD (pickaxe ignored).</summary>
public enum DurabilityLevel { None, Yellow, Red }

/// <summary>When the yellow (damaged weapon) overlay is shown.</summary>
public enum DurabilityYellowMode { OutOfCombat, Always, Off }

/// <summary>Debounces raw reads from <see cref="Vision.DurabilityReader"/> so a 1-frame glitch never flashes the overlay,
/// while clearing immediately once the icon disappears (weapon repaired).</summary>
public sealed record DurabilityState(DurabilityLevel Level, DurabilityLevel Pending = DurabilityLevel.None, int PendingHits = 0)
{
    public static readonly DurabilityState Clean = new(DurabilityLevel.None);

    /// <summary>2 agreeing non-None reads confirm Yellow/Red; a None read clears after 2 agreeing None reads (or 1 when pending)
    /// so a brief occlusion doesn't flicker while repair clears cleanly within ~1–2 s.</summary>
    public const int ConfirmHits = 2;

    public DurabilityState Step(DurabilityLevel raw)
    {
        if (raw == Level) return Pending == DurabilityLevel.None && PendingHits == 0 ? this : new(Level);
        int hits = raw == Pending ? PendingHits + 1 : 1;
        return hits >= ConfirmHits ? new(raw) : new(Level, raw, hits);
    }

    /// <summary>Which durability warning should actually be drawn right now, given settings and whether a fight is running
    /// (전분 countdown active).</summary>
    public static DurabilityLevel ShownLevel(DurabilityLevel level, bool enabled, DurabilityYellowMode yellowMode, bool redEnabled, bool inBattle)
    {
        if (!enabled) return DurabilityLevel.None;
        return level switch
        {
            DurabilityLevel.Yellow => yellowMode switch
            {
                DurabilityYellowMode.Always => DurabilityLevel.Yellow,
                DurabilityYellowMode.OutOfCombat => inBattle ? DurabilityLevel.None : DurabilityLevel.Yellow,
                _ => DurabilityLevel.None,
            },
            DurabilityLevel.Red => redEnabled ? DurabilityLevel.Red : DurabilityLevel.None,
            _ => DurabilityLevel.None,
        };
    }
}
