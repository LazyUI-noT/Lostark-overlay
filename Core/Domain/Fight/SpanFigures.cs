namespace GaugeOverlay.Core.Domain;

/// <summary>A dragged range on the timeline (user, 2026-12-06): a player's amount in it and its average per second, on the record's
/// clock. A support's amount is 조력 피해량, shown as 조피 and 조피/s instead of 피해량 and DPS.</summary>
public sealed record SpanFigures(double From, double To, long Amount, double PerSecond, bool Support)
{
    public double Seconds => To - From;
}

/// <summary>The timeline's range figures and the words a player's role uses for them. Pure.</summary>
public static class SpanMath
{
    /// <summary>A range shorter than this has no figures ("—"): the samples are 1 Hz.</summary>
    public const double MinSeconds = 1;

    /// <summary><paramref name="name"/>'s amount between two seconds of the record, from its running totals (linear between
    /// samples). The range is cut to the seconds the player has samples for, so time after the last one doesn't lower the
    /// per-second figure. Null: no samples there, or less than <see cref="MinSeconds"/> left.</summary>
    public static SpanFigures? Of(FightRecord r, string name, double from, double to)
    {
        if (from > to) (from, to) = (to, from);
        var line = r.Samples.Where(s => s.Name == name).OrderBy(s => s.T).Select(s => (s.T, (double)s.Damage)).ToList();
        if (line.Count == 0) return null;
        (from, to) = (Math.Max(from, line[0].T), Math.Min(to, line[^1].T));
        if (to - from < MinSeconds) return null;
        long amount = (long)Math.Round(Math.Max(0, Timeline.At(line, to) - Timeline.At(line, from)));
        return new(from, to, amount, amount / (to - from), IsSupport(r, name));
    }

    /// <summary>The player shared figures as a support (their figure is 조력 피해량).</summary>
    public static bool IsSupport(FightRecord r, string name) => r.Members.FirstOrDefault(m => m.Name == name)?.Role == MeterRole.서포터;

    /// <summary>"DPS", or "조피/s" for a support.</summary>
    public static string RateWord(bool support) => support ? "조피/s" : "DPS";

    /// <summary>"피해량", or "조피" for a support.</summary>
    public static string AmountWord(bool support) => support ? "조피" : "피해량";
}
