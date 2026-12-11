using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>The 줄 수 창's line marks (phase-timeline.plan.md): one per numbered line of the gate, white while its 알림 is on, dimmed while off. Shown only with 구간 비교 on; the same alert list the timeline and 설정 edit.</summary>
public static class RaidMarks
{
    public readonly record struct Mark(int Line, bool On);

    public static IReadOnlyList<Mark> Of(RaidGate? gate, RaidSettings raids, bool phasesOn)
    {
        if (!phasesOn || gate is null) return [];
        return [.. GateLines.Of(gate, raids).Where(l => l.Line is not null && l.Tier <= 3)
            .GroupBy(l => l.Line!.Value).Select(g => new Mark(g.Key, g.Any(l => l.Flash))).OrderByDescending(m => m.Line)];
    }
}
