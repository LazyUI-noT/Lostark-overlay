using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The party size when the dungeon read doesn't give it (user, 2026-11-23): once my panel has shown for
/// <see cref="After"/> with no other party's panel (one with a 1파티/2파티 header), the content is taken as 4-man. Without
/// it, layout C (no header) gives no read at all in an unknown dungeon. A find without a header is not the other party's
/// panel (8-man content always numbers it), so a stray find doesn't stop the guess.
/// ponytail: with a saved spot the read looks only near my panel, so in an unrecognised 8-man raid the other panel may go
/// unseen and the guess says 4-man (my party number then reads as none); add the raid gate to RaidData when that shows.</summary>
public sealed class FourManGuess
{
    public static readonly TimeSpan After = TimeSpan.FromSeconds(10);

    TimeSpan? _soloSince;

    /// <summary>The size to use this step: <paramref name="eightMan"/> when known, else false once only my panel has shown
    /// for <see cref="After"/> and it has no header, else null. A panel with a header says its party itself, so it is never
    /// guessed for (a guess there would drop an 8-man read whenever the other panel goes unseen). A step that misses my
    /// panel doesn't restart the wait: the panel is missed now and then while it shows.</summary>
    public bool? Observe(bool? eightMan, PanelRead? mine, IReadOnlyList<PanelRead> others, TimeSpan at)
    {
        if (eightMan is not null)
        {
            _soloSince = null;   // the wait starts afresh if the dungeon read drops out later
            return eightMan;
        }
        if (others.Any(o => o.PartyKnown && o.Party is not null)) _soloSince = null;
        else if (mine is not null) _soloSince ??= at;
        return mine is { PartyKnown: false } && _soloSince is { } since && at - since >= After ? false : null;
    }

    public void Reset() => _soloSince = null;
}
