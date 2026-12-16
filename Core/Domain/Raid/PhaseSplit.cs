using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A gate line found in a record (구간 비교): when it happened, in fight seconds. <paramref name="Cuts"/>: it splits the
/// fight (the line's 타임라인); a mark without it is drawn only. <paramref name="Pushed"/>: the cut was inside a 대난투
/// window and moved to its end. <paramref name="Late"/>: the record began under the line, so this is where it began
/// (<see cref="PhaseCompare"/>) and the fight has no 구간 before it.</summary>
public sealed record PhaseMark(string Key, int? Line, int Tier, LineKind Kind, double T, bool Cuts, bool Pushed, bool Late = false);

/// <summary>One phase of a fight, in fight seconds. <paramref name="Key"/>: the key of the line that starts it (<see cref="GatePhase.Key"/>),
/// null for the first phase (T0): what two fights are matched by.</summary>
public sealed record PhaseSpan(string? Key, double From, double To)
{
    public double Seconds => To - From;
}

/// <summary>A fight cut into phases: every line found (<see cref="Marks"/>, in time order) and the phases the cutting ones make.</summary>
public sealed record PhaseSplitResult(IReadOnlyList<PhaseMark> Marks, IReadOnlyList<PhaseSpan> Phases)
{
    /// <summary>Cutting lines with no mark although the boss bar was at or under them: the record began there, so the fight
    /// passed the line all the same (<see cref="PhaseCompare"/> starts it there).</summary>
    public IReadOnlySet<string> Passed { get; init; } = new HashSet<string>();
    /// <summary>The fight second of the first boss read that counts lines: where the record's bar begins. A record's clock is
    /// the 전분's, from the pull, so one that began late has it well after 0. Null with no such read.</summary>
    public double? Began { get; init; }
    /// <summary>The bar's count at the last boss read; null with no read that counts lines.</summary>
    public int? EndedAt { get; init; }
}

/// <summary>Cuts a record into phases at its gate's lines (phase-timeline.plan.md, job 3). Pure; the lines and which of them
/// split come from <see cref="GateLines"/> (phase-lines.plan.md). Needs: the boss reads (HP lines), <see cref="FightRecord.Places"/>
/// (A lines, place-only lines; older records have none), the 대난투 events.</summary>
public static class PhaseSplit
{
    /// <summary>A line is crossed at the first of this many agreeing reads (one read can be a misread).</summary>
    public const int AgreeingReads = 2;

    /// <summary>And only when the bar stays there this many reads, or to the last one: a garbled HP read lasts up to 3 and the bar
    /// is back after it (a 2 s read of nearly 0 marked every later line, record 2026-12-09).</summary>
    public const int HeldReads = 4;

    /// <summary>The hold ends after this long too: with the bar unread for a while, what it shows next says nothing about the
    /// crossing.</summary>
    public const double HeldSeconds = 10;

    /// <summary>An A line's cut waits this long for the place to change; later than that the line itself cuts (user, 2026-12-11).</summary>
    public const double PlaceWithin = 120;

    public static PhaseSplitResult Of(FightRecord r, RaidGate gate, RaidSettings raids, PhaseLook look)
    {
        var reads = LinesLeft(r, gate);
        var zones = Timeline.GimmickZones(r);
        var marks = new List<PhaseMark>();
        var passed = new HashSet<string>();
        foreach (var line in GateLines.Of(gate, raids))
        {
            bool cuts = line.Timeline;
            double? found;
            if (line.Line is { } n)
            {
                var (at, reached) = Crossing(reads, n);
                if (at is null && reached && cuts) passed.Add(line.Key);
                found = at is { } a ? AtPlace(r.Places, line, a) : null;
            }
            else found = PlaceChange(r.Places, line.Place);
            if (found is not { } t) continue;
            bool pushed = false;
            if (cuts) (t, pushed) = AfterGimmick(zones, t);
            if (t > r.Duration || cuts && t >= r.Duration) continue;   // the fight ended before it
            marks.Add(new(line.Key, line.Line, line.Tier, line.Kind, t, cuts, pushed));
        }
        marks = [.. marks.OrderBy(m => m.T)];
        return new(marks, Spans(marks, r.Duration))
        {
            Passed = passed, Began = reads.Count > 0 ? reads[0].T : null, EndedAt = reads.Count > 0 ? reads[^1].Left : null,
        };
    }

    /// <summary>The second each number from <paramref name="low"/> to <paramref name="high"/> would cut at, a 대난투 left as a cut leaves
    /// it; a number the record didn't see crossed, or only at its end, has none.</summary>
    internal static IReadOnlyList<(int Number, double T)> Crossings(FightRecord r, RaidGate gate, int low, int high)
    {
        var reads = LinesLeft(r, gate);
        var found = new List<(int, double)>();
        if (reads.Count == 0) return found;
        var zones = Timeline.GimmickZones(r);
        for (int n = Math.Min(high, reads.Max(x => x.Left)); n >= Math.Max(low, reads.Min(x => x.Left)); n--)
            if (Crossing(reads, n).At is { } at && AfterGimmick(zones, at).T is var t && t < r.Duration) found.Add((n, t));
        return found;
    }

    /// <summary>A cut inside a 대난투 window moves to its end; true when it moved.</summary>
    internal static (double T, bool Pushed) AfterGimmick(IReadOnlyList<(double From, double To)> zones, double t)
    {
        bool pushed = false;
        while (zones.Where(z => z.From <= t && t < z.To).Select(z => (double?)z.To).FirstOrDefault() is { } end) { t = end; pushed = true; }
        return (t, pushed);
    }

    /// <summary>The phases the cutting marks make of a fight this long; <paramref name="marks"/> in time order.</summary>
    public static IReadOnlyList<PhaseSpan> Spans(IReadOnlyList<PhaseMark> marks, double duration)
    {
        var phases = new List<PhaseSpan>();
        string? key = null;
        double from = 0;
        foreach (var m in marks.Where(m => m.Cuts))
        {
            if (m.Late) { (key, from) = (m.Key, m.T); continue; }   // unread before it: no phase
            if (m.T <= from) continue;   // two cuts at one second make one phase
            phases.Add(new(key, from, m.T));
            (key, from) = (m.Key, m.T);
        }
        phases.Add(new(key, from, Math.Max(from, duration)));
        return phases;
    }

    /// <summary>One boss read as the lines see it. <paramref name="Left"/>: the bar's count, any shield on it included;
    /// <paramref name="Hp"/>: the boss's own HP, the shield left out.</summary>
    readonly record struct LineRead(double T, long Max, long Hp, int Left);

    /// <summary>The boss bar's count at each read (BossHpGraph.LinesLeft of the read's HP and the gate's lines), in time order; bars
    /// under ??? and reads without HP are left out. Null lines: the gate counts no HP lines.</summary>
    static List<LineRead> LinesLeft(FightRecord r, RaidGate gate)
    {
        var list = new List<LineRead>();
        if (gate.Lines is not { } lines) return list;
        foreach (var b in r.Boss.OrderBy(b => b.T))
            if (b.Current is { } hp && b.Max is { } max && max > 0 && !FightRegions.IsHidden(max))
                list.Add(new(b.T, max, hp - Math.Max(0, b.Shield ?? 0), BossHpGraph.LinesLeft(hp, (double)max / lines)));
        return list;
    }

    /// <summary>When the bar first showed <paramref name="line"/> or fewer and stayed there (<see cref="Stays"/>); low reads it
    /// bounced back from count nowhere. None when the record began there (the line was crossed before it): the bar must have been
    /// over the line in its first read, or in <see cref="AgreeingReads"/> reads running (one high misread is no start).
    /// <c>Reached</c>: the bar did get there and stay, crossed in this record or before it.</summary>
    static (double? At, bool Reached) Crossing(List<LineRead> reads, int line)
    {
        bool over = reads.Count > 0 && reads[0].Left > line;
        long overHp = long.MaxValue;   // the boss's HP when the bar was last over the line
        for (int i = 0, running = 0; i < reads.Count; i++)
        {
            if (Stays(reads, i, line, overHp)) return (over ? reads[i].T : null, true);
            if (reads[i].Left > line) overHp = reads[i].Hp;
            running = reads[i].Left > line ? running + 1 : 0;
            over |= running >= AgreeingReads;
        }
        return (null, false);
    }

    /// <summary><see cref="AgreeingReads"/> reads from <paramref name="i"/> at the line or under, and no bounce back over it within
    /// <see cref="HeldReads"/> reads and <see cref="HeldSeconds"/>. Back over it means the boss's own HP rose too (a shield put up
    /// is no bounce). Up to <paramref name="overHp"/>, the HP before the low reads, is a bounce (they were misreads); above it, a
    /// heal, which leaves the crossing. The record's end, or another bar (another max), ends the wait.</summary>
    static bool Stays(List<LineRead> reads, int i, int line, long overHp)
    {
        if (i + AgreeingReads > reads.Count) return false;
        for (int j = i; j < i + AgreeingReads; j++)
            if (reads[j].Left > line) return false;
        var low = reads[i + AgreeingReads - 1];
        for (int j = i + AgreeingReads; j < i + HeldReads && j < reads.Count; j++)
        {
            var next = reads[j];
            if (next.Max != reads[i].Max || next.T - reads[i].T > HeldSeconds) break;
            if (next.Left > line && next.Hp > low.Hp) return next.Hp > overHp;
        }
        return true;
    }

    /// <summary>An A line: the first change of place after the line (to the line's place when it has one) within
    /// <see cref="PlaceWithin"/>; else, and in a record without places, the line itself.</summary>
    static double AtPlace(IReadOnlyList<RecordPlace>? places, GateLine line, double at)
    {
        if (line.Kind != LineKind.A || line.AtLine || places is not { Count: > 1 }) return at;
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
