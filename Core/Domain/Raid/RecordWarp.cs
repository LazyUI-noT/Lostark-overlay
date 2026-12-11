namespace GaugeOverlay.Core.Domain;

/// <summary>A record with its clock bent (phase-timeline.plan.md, job 4): every second in it moved through one function, so two fights
/// aligned by <see cref="PhaseAxis"/> can be drawn by the timeline as it is, one shared axis. Figures (damage, DPS) stay; only times move.
/// Pure.</summary>
public static class RecordWarp
{
    public static FightRecord Of(FightRecord r, Func<double, double> at) => r with
    {
        Duration = at(r.Duration),
        Phases = [.. r.Phases.Select(at)],
        Samples = [.. r.Samples.Select(s => s with { T = at(s.T) })],
        Boss = [.. r.Boss.Select(b => b with { T = at(b.T) })],
        Events = [.. r.Events.Select(e => e with { T = at(e.T) })],
        Assumed = r.Assumed is null ? null : [.. r.Assumed.Select(a => new RecordSpan(at(a.From), at(a.To)))],
        Places = r.Places is null ? null : [.. r.Places.Select(p => p with { T = at(p.T) })],
        Cutscenes = r.Cutscenes is null ? null : [.. r.Cutscenes.Select(c => c with { From = at(c.From), To = at(c.To) })],
    };
}
