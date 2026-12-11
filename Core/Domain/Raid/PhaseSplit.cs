using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A gate line found in a record (구간 비교): when it happened, in fight seconds. <paramref name="Cuts"/>: it splits the
/// fight (its tier cuts, and it is not T4); a mark without it is drawn only. <paramref name="Pushed"/>: the cut was inside a 대난투
/// window and moved to its end.</summary>
public sealed record PhaseMark(string Key, int? Line, int Tier, LineKind Kind, double T, bool Cuts, bool Pushed);

/// <summary>One phase of a fight, in fight seconds. <paramref name="Key"/>: the key of the line that starts it (<see cref="GatePhase.Key"/>),
/// null for the first phase (T0): what two fights are matched by.</summary>
public sealed record PhaseSpan(string? Key, double From, double To)
{
    public double Seconds => To - From;
}

/// <summary>A fight cut into phases: every line found (<see cref="Marks"/>, in time order) and the phases the cutting ones make.</summary>
public sealed record PhaseSplitResult(IReadOnlyList<PhaseMark> Marks, IReadOnlyList<PhaseSpan> Phases);

/// <summary>Cuts a record into phases at its gate's lines (phase-timeline.plan.md, job 3). Pure; the lines and their tiers come from
/// <see cref="GateLines"/>, the look's 구간 계산 decides which tiers cut. Needs: the boss reads (HP lines), <see cref="FightRecord.Places"/>
/// (A lines, place-only lines; older records have none), the 대난투 events.</summary>
public static class PhaseSplit
{
    /// <summary>A line is crossed at the first of this many agreeing reads (one read can be a misread).</summary>
    public const int AgreeingReads = 2;

    /// <summary>An A line's cut waits this long for the place to change; later than that the line itself cuts (user, 2026-12-11).</summary>
    public const double PlaceWithin = 120;

    public static PhaseSplitResult Of(FightRecord r, RaidGate gate, RaidSettings raids, PhaseLook look)
    {
        var reads = LinesLeft(r, gate);
        var zones = Timeline.GimmickZones(r);
        var marks = new List<PhaseMark>();
        foreach (var line in GateLines.Of(gate, raids))
        {
            double? found = line.Line is { } n ? Crossing(reads, n) is { } at ? AtPlace(r.Places, line, at) : null : PlaceChange(r.Places, line.Place);
            if (found is not { } t) continue;
            bool cuts = line.Tier <= PhaseLook.Tiers && look.Of(line.Tier)?.Cuts == true;
            bool pushed = false;
            if (cuts)
                while (zones.Where(z => z.From <= t && t < z.To).Select(z => (double?)z.To).FirstOrDefault() is { } end) { t = end; pushed = true; }
            if (t > r.Duration || cuts && t >= r.Duration) continue;   // the fight ended before it
            marks.Add(new(line.Key, line.Line, line.Tier, line.Kind, t, cuts, pushed));
        }
        marks = [.. marks.OrderBy(m => m.T)];
        var phases = new List<PhaseSpan>();
        string? key = null;
        double from = 0;
        foreach (var m in marks.Where(m => m.Cuts))
        {
            if (m.T <= from) continue;   // two cuts at one second make one phase
            phases.Add(new(key, from, m.T));
            (key, from) = (m.Key, m.T);
        }
        phases.Add(new(key, from, Math.Max(from, r.Duration)));
        return new(marks, phases);
    }

    /// <summary>The boss bar's count at each read (BossHpGraph.LinesLeft of the read's HP and the gate's lines), in time order; bars
    /// under ??? and reads without HP are left out. Null lines: the gate counts no HP lines.</summary>
    static List<(double T, int Left)> LinesLeft(FightRecord r, RaidGate gate)
    {
        var list = new List<(double, int)>();
        if (gate.Lines is not { } lines) return list;
        foreach (var b in r.Boss.OrderBy(b => b.T))
            if (b.Current is { } hp && b.Max is { } max && max > 0 && !FightRegions.IsHidden(max))
                list.Add((b.T, BossHpGraph.LinesLeft(hp, (double)max / lines)));
        return list;
    }

    /// <summary>When the bar first showed <paramref name="line"/> or fewer in two reads running. Not when the record's first read is
    /// there already (the line was crossed before it began), and not on one read alone.</summary>
    static double? Crossing(List<(double T, int Left)> reads, int line)
    {
        if (reads.Count == 0 || reads[0].Left <= line) return null;
        for (int i = 1; i + AgreeingReads - 1 < reads.Count; i++)
            if (Enumerable.Range(i, AgreeingReads).All(j => reads[j].Left <= line)) return reads[i].T;
        return null;
    }

    /// <summary>An A line: the first change of place after the line (to the line's place when it has one) within
    /// <see cref="PlaceWithin"/>; else, and in a record without places, the line itself.</summary>
    static double AtPlace(IReadOnlyList<RecordPlace>? places, GateLine line, double at)
    {
        if (line.Kind != LineKind.A || places is not { Count: > 1 }) return at;
        var p = places.OrderBy(x => x.T).ToList();
        for (int i = 1; i < p.Count; i++)
        {
            if (p[i].T < at || Same(p[i].Name, p[i - 1].Name)) continue;
            if (p[i].T - at > PlaceWithin) break;
            if (line.Place is null || Same(p[i].Name, line.Place)) return p[i].T;
        }
        return at;
    }

    /// <summary>A place-only line: the first change to <paramref name="place"/>, never from the HP.</summary>
    static double? PlaceChange(IReadOnlyList<RecordPlace>? places, string? place)
    {
        if (place is null || places is not { Count: > 1 }) return null;
        var p = places.OrderBy(x => x.T).ToList();
        for (int i = 1; i < p.Count; i++)
            if (Same(p[i].Name, place) && !Same(p[i - 1].Name, place)) return p[i].T;
        return null;
    }

    static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.Ordinal);
}
