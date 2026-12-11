using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A line of the opened fight as the timeline draws it (구간 비교): its second on the chart's clock, its look, and whether the
/// 줄 수 창 flashes at it. <paramref name="Event"/>: a T4 mark (small, never cuts, no look); <paramref name="Edited"/>: its tier is the
/// user's own, not the shipped one.</summary>
public sealed record PhaseLine(string Key, int? Line, int Tier, LineKind Kind, double T, bool Cuts, bool Pushed, bool Event, string Colour, PhaseDash Dash, double Width,
    bool Flash, bool Edited);

/// <summary>A phase's number and where it sits on the chart's clock.</summary>
public sealed record PhaseNumber(int No, double From, double To);

/// <summary>Everything 구간 비교 adds to the timeline, from the records, the gate's lines and the look (phase-timeline.plan.md, job 4).
/// Off (<see cref="PhaseLook.On"/> false): nothing is added and the records are the ones given. On: the lines to draw (a tier with 표시
/// off is left out; a tier with 구간 계산 off still draws but doesn't cut), the phase numbers, the cutscene pennants and the table's rows;
/// two fights of one gate are drawn on one axis, each phase as wide as the slower fight's (<see cref="PhaseAxis"/>), their records
/// bent by <see cref="RecordWarp"/> (<see cref="Aligned"/>). Pure.</summary>
public sealed record PhaseScene(
    FightRecord Opened, IReadOnlyList<FightRecord> Compared, IReadOnlyList<PhaseLine> Lines, IReadOnlyList<PhaseNumber> Numbers,
    IReadOnlyList<CutsceneTag> Tags, IReadOnlyList<PhaseRow> Rows, bool On, bool Aligned, bool NoPlaces, string Key)
{
    /// <summary>A place note is only worth saying for a gate with a line that needs places (an A line, a place-only line).</summary>
    public static bool NeedsPlaces(RaidGate gate) => gate.Phases.Any(p => p.Kind == LineKind.A || p.Line is null);

    public static PhaseScene Off(FightRecord opened, IReadOnlyList<FightRecord> compared) =>
        new(opened, compared, [], [], [], [], false, false, false, "off");

    /// <param name="picked">The skills the timeline averages (the table counts their uses).</param>
    public static PhaseScene Of(FightRecord opened, IReadOnlyList<FightRecord> compared, RaidGate? gate, RaidSettings raids, PhaseLook look, IReadOnlyCollection<SlotId> picked)
    {
        if (!look.On) return Off(opened, compared);
        var split = gate is null ? null : PhaseSplit.Of(opened, gate, raids, look);
        IReadOnlyList<PhaseSpan> phases = split?.Phases ?? [new PhaseSpan(null, 0, opened.Duration)];
        var rows = PhaseTable.Rows(opened, phases, picked);

        PhaseAxis? axis = null;
        if (gate is not null && compared.Count == 1 && !string.IsNullOrEmpty(opened.Gate) && opened.Gate == compared[0].Gate)
        {
            var other = PhaseSplit.Of(compared[0], gate, raids, look);
            var made = PhaseAxis.Of(opened, phases, compared[0], other.Phases);
            if (!made.Linear) axis = made;
        }
        Func<double, double> at0 = axis is null ? t => t : t => axis.X(0, t);
        var shown = axis is null ? opened : RecordWarp.Of(opened, at0);
        IReadOnlyList<FightRecord> others = axis is null ? compared : [RecordWarp.Of(compared[0], t => axis.X(1, t))];

        var lines = new List<PhaseLine>();
        if (split is not null)
        {
            var facts = GateLines.Of(gate!, raids).ToDictionary(l => l.Key);
            foreach (var m in split.Marks)
            {
                facts.TryGetValue(m.Key, out var fact);
                var tier = look.Of(m.Tier);
                if (tier is { Shown: false }) continue;
                lines.Add(new(m.Key, m.Line, m.Tier, m.Kind, at0(m.T), m.Cuts, m.Pushed, tier is null, tier?.Colour ?? "#c8ccd4", tier?.Dash ?? PhaseDash.Solid, tier?.Width ?? 1,
                    fact?.Flash == true, fact?.TierEdited == true));
            }
        }
        var numbers = split is null ? [] : phases.Select((p, i) => new PhaseNumber(i + 1, at0(p.From), at0(p.To))).ToList();
        bool noPlaces = gate is not null && NeedsPlaces(gate) && opened.Places is not { Count: > 0 };
        string key = "on" + (axis is null ? "" : "|" + string.Join(",", axis.Slots.Select(s => s.Width.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))));
        return new(shown, others, lines, numbers, CutsceneTags.Of(shown.Cutscenes), rows, true, axis is not null, noPlaces, key);
    }
}
