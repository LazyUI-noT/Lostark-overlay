using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A line of the opened fight as the timeline draws it (구간 비교): its second on the chart's clock, its look, and whether the
/// 줄 수 창 flashes at it. <paramref name="Splits"/>: the line's 타임라인 switch (the circle is filled). <paramref name="Cuts"/>: it
/// does split here (the line down the chart). <paramref name="Why"/>: why one that is on doesn't, else null. <paramref name="Fight"/>:
/// whose line this is, 0 the opened fight, else a compared one for a line the opened one doesn't have.</summary>
public sealed record PhaseLine(string Key, int? Line, int Tier, LineKind Kind, double T, bool Cuts, bool Pushed, string Colour, PhaseDash Dash, double Width,
    bool Flash, bool Splits, NoSplit? Why = null, int Fight = 0)
{
    /// <summary>The line is moved for this fight only (<see cref="LineTrial"/>): the number it is saved at, and where that is on the
    /// chart (null: not in this fight).</summary>
    public int? Saved { get; init; }
    public double? SavedAt { get; init; }
    /// <summary>It can be dragged: it has a number and is on the timeline.</summary>
    public bool Movable => Splits && Line is not null;
}

/// <summary>A compared fight whose record began under a line: it starts at that line, axis point <paramref name="T"/>, with nothing
/// recorded before (<see cref="PhaseView.LateStartText"/>).</summary>
public sealed record LateStart(int Fight, string Key, int Line, double T);

/// <summary>A phase's number and where it sits on the chart's clock.</summary>
public sealed record PhaseNumber(int No, double From, double To);

/// <summary>What the timeline needs beyond the records: from the records, the gate's lines and the look (phase-timeline.plan.md, job 4).
/// Compared fights of the opened one's gate and difficulty are put on one axis (<see cref="Aligned"/>, <see cref="Axis"/>), each
/// phase as wide as the slowest fight's in real seconds, their records moved by <see cref="RecordWarp"/> — 구간 비교 on or off.
/// Off (<see cref="PhaseLook.On"/> false): nothing is drawn. On: the lines to draw, one that doesn't split too, the phase numbers, the cutscene pennants and the table's rows. Pure.</summary>
public sealed record PhaseScene(
    FightRecord Opened, IReadOnlyList<FightRecord> Compared, IReadOnlyList<PhaseLine> Lines, IReadOnlyList<PhaseNumber> Numbers,
    IReadOnlyList<CutsceneTag> Tags, IReadOnlyList<PhaseRow> Rows, bool On, bool Aligned, bool NoPlaces, string Key)
{
    /// <summary>The shared axis while <see cref="Aligned"/>, else null.</summary>
    public PhaseAxis? Axis { get; init; }
    public IReadOnlyList<LateStart> LateStarts { get; init; } = [];

    /// <summary>A place note is only worth saying for a gate with a line that needs places (an A line, a place-only line).</summary>
    public static bool NeedsPlaces(RaidGate gate) => gate.Phases.Any(p => p.Kind == LineKind.A || p.Line is null);

    public static PhaseScene Off(FightRecord opened, IReadOnlyList<FightRecord> compared) =>
        new(opened, compared, [], [], [], [], false, false, false, "off");

    /// <param name="picked">The skills the timeline averages (the table counts their uses).</param>
    public static PhaseScene Of(FightRecord opened, IReadOnlyList<FightRecord> compared, RaidGate? gate, RaidSettings raids, PhaseLook look, IReadOnlyCollection<SlotId> picked)
    {
        bool aligned = compared.Count > 0 && compared.All(c => Timeline.SameRaid(opened, c));
        if (!look.On && !aligned) return Off(opened, compared);

        List<FightRecord> fights = aligned ? [opened, .. compared] : [opened];
        var (splits, made, why) = PhaseCompare.Align(fights, gate, raids, look);
        var axis = aligned ? made : null;
        var shown = axis is null ? opened : Moved(opened, axis, 0);
        IReadOnlyList<FightRecord> others = axis is null ? compared : [.. compared.Select((c, i) => Moved(c, axis, i + 1))];
        string key = (look.On ? "on" : "off") + (axis is null ? "" : "|" + string.Join(";", splits.Select(s => string.Join(",", s.Phases.Select(p =>
            FormattableString.Invariant($"{p.From:0.#}-{p.To:0.#}"))))));
        if (!look.On) return new(shown, others, [], [], [], [], false, true, false, key) { Axis = axis };

        var split = splits[0];
        var lines = new List<PhaseLine>();
        if (gate is not null)
        {
            var facts = GateLines.Of(gate, raids).ToDictionary(l => l.Key);
            var have = new HashSet<string>();
            for (int f = 0; f < splits.Count; f++)
                foreach (var m in splits[f].Marks)
                {
                    if (!have.Add(m.Key)) continue;   // the opened fight's, else the first compared one that has it
                    facts.TryGetValue(m.Key, out var fact);
                    var one = look.LineLook;
                    lines.Add(new(m.Key, m.Line, m.Tier, m.Kind, axis?.X(f, m.T) ?? m.T, m.Cuts, m.Pushed, one.Colour, one.Dash, one.Width,
                        fact?.Flash == true, fact?.Timeline == true, why.TryGetValue(m.Key, out var no) ? no : null, f));
                }
        }
        var late = axis is null ? [] : splits.SelectMany((s, f) => s.Marks.Where(m => m.Late && m.Line is not null)
            .Select(m => new LateStart(f, m.Key, m.Line!.Value, axis.X(f, m.T)))).ToList();
        var numbers = gate is null ? []
            : axis is null ? split.Phases.Select((p, i) => new PhaseNumber(i + 1, p.From, p.To)).ToList()
            : axis.Slots.Select((s, i) => new PhaseNumber(i + 1, s.Start, s.Start + s.Width)).ToList();
        var rows = PhaseTable.Rows(opened, split.Phases, picked);
        bool noPlaces = gate is not null && NeedsPlaces(gate) && opened.Places is not { Count: > 0 };
        return new(shown, others, lines, numbers, CutsceneTags.Of(shown.Cutscenes), rows, true, axis is not null, noPlaces, key) { Axis = axis, LateStarts = late };
    }

    static FightRecord Moved(FightRecord r, PhaseAxis axis, int fight) => RecordWarp.Of(r, t => axis.X(fight, t), t => axis.XEnd(fight, t));
}
