namespace GaugeOverlay.Core.Domain;

/// <summary>A record with its clock bent (phase-timeline.plan.md, job 4): every second in it moved through one function, so two fights
/// aligned by <see cref="PhaseAxis"/> can be drawn by the timeline as it is, one shared axis. Figures (damage, DPS) stay; only times move.
/// Pure.</summary>
public static class RecordWarp
{
    /// <param name="end">For a second that ends a stretch (the fight's end too), where it differs: <see cref="PhaseAxis.XEnd"/>.</param>
    public static FightRecord Of(FightRecord r, Func<double, double> at, Func<double, double>? end = null)
    {
        end ??= at;
        return r with
        {
            Duration = end(r.Duration),
            Phases = [.. r.Phases.Select(at)],
            Samples = [.. r.Samples.Select(s => s with { T = at(s.T) })],
            Boss = [.. r.Boss.Select(b => b with { T = at(b.T) })],
            Events = [.. r.Events.Select(e => e with { T = Ends(e.Kind) ? end(e.T) : at(e.T) })],
            Assumed = r.Assumed is null ? null : [.. r.Assumed.Select(a => new RecordSpan(at(a.From), end(a.To)))],
            Places = r.Places is null ? null : [.. r.Places.Select(p => p with { T = at(p.T) })],
            Cutscenes = r.Cutscenes is null ? null : [.. r.Cutscenes.Select(c => c with { From = at(c.From), To = c.To > c.From ? end(c.To) : at(c.To) })],
        };
    }

    static bool Ends(RecordEventKind kind) => kind is RecordEventKind.버프끝 or RecordEventKind.암수끝 or RecordEventKind.대난투종료;
}
