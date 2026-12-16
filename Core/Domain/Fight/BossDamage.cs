namespace GaugeOverlay.Core.Domain;

/// <summary>Boss damage taken so far: <see cref="Done"/> from finished segments, the current segment from
/// <see cref="SegmentStart"/> down to <see cref="Last"/> (the filtered HP) on a bar of <see cref="Max"/>, and the last two raw
/// reads for the filter. <see cref="LastShield"/> is the shield inside <see cref="Last"/>: the bracket of the same read, so the two
/// always subtract to a real bar value.</summary>
/// <see cref="Whole"/>: the HP the record counts down from (the bar's max when its first read was the pull; null: segments only), and
/// <see cref="Raised"/> the shield that appeared on it since, which <see cref="BossDamage.Taken"/> adds back. <see cref="NewMax"/>:
/// another max seen once (with that read), held until a second read agrees, so a one-read misread of the max changes nothing.
public sealed record BossDamageState(long Done, long? SegmentStart, long? Last, long? Max, long? Read1, long? Read2, long LastShield = 0, long Shield1 = 0, long Shield2 = 0,
    long? Whole = null, long Raised = 0, long? NewMax = null, long NewBar = 0, long NewShield = 0)
{
    public static readonly BossDamageState None = new(0, null, null, null, null, null);
}

/// <summary>Boss damage taken since the 전분 record started (spec § C, the user's choice (a)): from a full-HP start, max − current
/// plus the shields broken (<see cref="Taken"/>); else the HP bar's drop, summed over segments. A new bar (another max: the next phase) or a rise within one (a shield, a heal) starts a segment from its first
/// value, so a record that starts mid-fight counts from the HP it saw first. Reads within a bar pass a median of three, so a
/// one-read misread neither counts nor splits; a phase is closed with its last raw read (often 0). The caller starts from
/// <see cref="BossDamageState.None"/> at each new 전분 record. Pure.</summary>
public static class BossDamage
{
    public static BossDamageState Update(BossDamageState s, (long Current, long Max)? hp) => Update(s, hp, 0);

    /// <summary>As <see cref="Update(BossDamageState, ValueTuple{long, long}?)"/> with a shield in brackets ("60/100(+40)"): it
    /// counts as HP (its appearing is a rise, its breaking is damage, as the 전분 counts it), so HP + shield may pass the max.
    /// <paramref name="underway"/>: the 전분 already showed damage when this record began (the app started or looked late, user
    /// 2026-12-03): the panel counts from the pull, so the boss's max − current does too, however low the first read.</summary>
    public static BossDamageState Update(BossDamageState s, (long Current, long Max)? hp, long shield, bool underway = false)
    {
        if (hp is not var (bar, max) || max <= 0 || bar < 0 || bar > max || shield < 0) return s;
        long cur = bar + shield;
        // Whole: from full HP or a fight already underway, the bar's max; a record started lower with the 전분 at 0 (a gate that
        // starts mid-bar) counts from what it saw first.
        if (s.Max is not { } was || s.SegmentStart is not { } start || s.Last is not { } last)
            return new(s.Done, cur, cur, max, cur, null, shield, shield, shield, underway || cur * 100 >= max * FullFrom ? max : cur, shield);
        if (max != was && Near(max, was)) return Update(s, (Math.Min(bar, was), was), shield);   // a digit misread in the max: the same bar
        if (max != was)
        {
            if (s.NewMax != max) return s with { NewMax = max, NewBar = bar, NewShield = shield };   // once: maybe a misread
            // Another phase, confirmed: its segment from the held read, then this one. Whole is kept and counts again if the max returns.
            var phase = new BossDamageState(s.Done + start - Math.Min(last, s.Read1 ?? last), s.NewBar + s.NewShield, s.NewBar + s.NewShield, max,
                s.NewBar + s.NewShield, null, s.NewShield, s.NewShield, s.NewShield, s.Whole, s.Raised);
            return Update(phase, hp, shield);
        }
        long f = s.Read2 is { } r2 ? Median(r2, s.Read1!.Value, cur) : Math.Max(s.Read1 ?? cur, cur);
        long picked = f == cur ? shield : f == s.Read1 ? s.Shield1 : s.Shield2;
        var next = s with
        {
            Read2 = s.Read1,
            Read1 = cur,
            Shield2 = s.Shield1,
            Shield1 = shield,
            LastShield = picked,
            NewMax = null,
            Raised = s.Raised + Math.Max(0, picked - s.LastShield)
        };   // a shield appearing isn't HP back: Taken adds it, so its breaking counts as damage
        // A confirmed rise closes the segment at the last read before it (the filter lags a read behind a fall), as a phase does.
        return f > last ? next with { Done = s.Done + start - Math.Min(last, s.Read2 ?? last), SegmentStart = f, Last = f } : next with { Last = f };
    }

    const long FullFrom = 98;   // percent of the bar: a first read this high is the pull (the first read comes up to a second after it)

    /// <summary>The boss's HP lost: max − current while the record started at full HP and is on that bar (user, 2026-12-02: the meter's
    /// % is my damage ÷ (max HP − current HP), as the game's meter and the timeline show it; summing segments lost what fell before the
    /// first read and across a misread), with a shield's damage added (it appeared as HP: <see cref="BossDamageState.Raised"/>); a heal
    /// lowers it. The same when the 전분 already showed damage at the record's start (Update's underway). Otherwise (another phase's
    /// bar, a record started lower with the 전분 at 0) the segments summed.</summary>
    public static long Taken(BossDamageState s) => s is { Whole: { } whole, Max: { } max, Last: { } now } && max == whole
        ? Math.Max(0, whole - now + s.Raised)
        : s.Done + (s.SegmentStart is { } start && s.Last is { } last ? start - last : 0);

    /// <summary>Two maxes this close are one bar read with a wrong last digit or two (serka-g1-g2 at 324-326 s: …268 read as …263
    /// three times, taken for a new phase, and the meter's % jumped past 100 for 3 s; user, 2026-12-03). A real phase's bar differs
    /// by far more.</summary>
    public static bool Near(long a, long b) => Math.Abs(a - b) <= Math.Max(a, b) / 100_000;   // within 0.001 %; no overflow on garbage reads

    static long Median(long a, long b, long c) => Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
}
