namespace GaugeOverlay.Core.Domain;

/// <summary>A skill's casts of mine in a phase.</summary>
public sealed record SkillUse(SlotId Slot, int Count);

/// <summary>One row of the per-phase table. <paramref name="PerSecond"/> and <paramref name="Damage"/> are the timeline's range figures
/// (<see cref="SpanMath"/>): DPS and 피해량, or 조피/s and 조피 when <paramref name="Support"/>; null/0 when I have no samples there.
/// <paramref name="BuffShare"/>: 공증 적용률 (<see cref="Timeline.BuffShare"/>). <paramref name="DamageInside"/> /
/// <paramref name="DamageOutside"/>: the damage in and out of 대난투 windows, <paramref name="SecondsInside"/> the time in them.</summary>
public sealed record PhaseRow(PhaseSpan Span, double? PerSecond, long Damage, bool Support, IReadOnlyList<SkillUse> Skills,
    double BuffShare, long DamageInside, long DamageOutside, double SecondsInside)
{
    public double Seconds => Span.Seconds;
}

/// <summary>The table under the timeline (phase-timeline.plan.md, job 3): one row per phase, from the record's own data with the
/// timeline's and the meter's formulas (SpanMath, Timeline.BuffShare); nothing is re-derived here. Pure.</summary>
public static class PhaseTable
{
    /// <param name="picked">The skills the timeline shows, in their order; each gets a count per phase (0 included).</param>
    public static IReadOnlyList<PhaseRow> Rows(FightRecord r, IReadOnlyList<PhaseSpan> phases, IReadOnlyCollection<SlotId> picked)
    {
        var zones = Timeline.GimmickZones(r);
        var rows = new List<PhaseRow>();
        for (int i = 0; i < phases.Count; i++)
        {
            var p = phases[i];
            bool last = i == phases.Count - 1;
            var figures = SpanMath.Of(r, r.Me, p.From, p.To);
            long damage = figures?.Amount ?? 0;
            var overlaps = zones.Select(z => (From: Math.Max(p.From, z.From), To: Math.Min(p.To, z.To))).Where(o => o.To > o.From).ToList();
            long inside = Math.Min(damage, overlaps.Sum(o => SpanMath.Of(r, r.Me, o.From, o.To)?.Amount ?? 0));
            var skills = picked.Select(s => new SkillUse(s, r.Events.Count(e => e.Name == r.Me && e.Kind == RecordEventKind.사용 && e.What == (int)s
                && e.T >= p.From && (e.T < p.To || last && e.T <= p.To)))).ToList();
            rows.Add(new(p, figures?.PerSecond, damage, SpanMath.IsSupport(r, r.Me), skills,
                p.To > p.From ? Timeline.BuffShare(r, BuffKind.공증, new TimeWindow(p.From, p.To)) ?? 0 : 0,
                inside, damage - inside, overlaps.Sum(o => o.To - o.From)));
        }
        return rows;
    }
}
