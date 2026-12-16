using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>One fight's line in a 구간: "9.8억 dps" and, with a skill picked, "Z 3.3/m".</summary>
public sealed record FigureLine(string Rate, string? Skill)
{
    public string Joined => Skill is null ? Rate : $"{Rate} · {Skill}";
}

/// <summary>How a 구간's figures fit its width: on one line, DPS over skill, or not at all.</summary>
public enum FigureFit { Joined, Stacked, None }

/// <summary>A hatched stretch after fight <paramref name="Fight"/> finished a 구간, until the slowest one does (axis points).</summary>
public sealed record GapSpan(int Fight, double From, double To);

/// <summary>A row of the 구간 card: a value per fight, and the opened fight's difference.</summary>
public sealed record PhaseCardRow(string Name, IReadOnlyList<string> Values, string Diff);

/// <summary>What the comparison's chart, figures and card say, and where they sit (plan job 6). App only draws. Pure.</summary>
public static class PhaseView
{
    const string Dash = "–";

    // Which fights the lanes and figures show

    /// <summary>The compared fight the second lanes and the figures follow, of a chart of <paramref name="fights"/> (the opened one
    /// first, the compared ones in the order they were pressed): the one pressed last; null with none compared.</summary>
    public static int? Followed(int fights) => fights > 1 ? fights - 1 : null;

    public static IReadOnlyList<int> FigureFights(int fights) => Followed(fights) is { } last ? [0, last] : [0];

    // Clocks and flags

    public static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    public static string HoverClock(AxisClock c) => c.State switch
    {
        AxisState.Running => Clock(c.Time),
        AxisState.Finished => $"{Clock(c.Time)}에 구간 끝",
        AxisState.Failed => $"실패 {Clock(c.Time)}",
        _ => Absent(c.State).Rate,
    };

    /// <summary>"구간 2 · 31초째": the 구간 at axis point <paramref name="x"/> and the seconds into it.</summary>
    public static string HoverSlot(IReadOnlyList<ComparedSlot> slots, double x)
    {
        int at = 0;
        for (int i = 1; i < slots.Count; i++)
            if (slots[i].Start <= x) at = i;
        return slots.Count == 0 ? "" : $"구간 {at + 1} · {(int)Math.Max(0, x - slots[at].Start)}초째";
    }

    /// <summary>A fight's end flag: the whole fight's time, whatever the clock rows restart at.</summary>
    public static string EndFlag(bool? cleared, double duration) =>
        (cleared switch { true => "클리어 ", false => "실패 ", _ => "" }) + Clock(duration);

    /// <summary>The gaps to hatch. A failed fight's line stops; nothing is hatched after it.</summary>
    public static IReadOnlyList<GapSpan> Gaps(PhaseComparison c)
    {
        var gaps = new List<GapSpan>();
        foreach (var slot in c.Slots)
            for (int f = 0; f < slot.Fights.Count; f++)
                if (slot.Fights[f] is { State: AxisState.Finished, Gap: >= 1 } part)
                    gaps.Add(new(f, slot.Start + slot.Width - part.Gap, slot.Start + slot.Width));
        return [.. gaps.OrderBy(g => g.Fight).ThenBy(g => g.From)];
    }

    /// <summary>Written in a fight's gap: how much sooner it finished that 구간.</summary>
    public static string GapText(double seconds) => $"{Span(seconds)} 빠름";

    /// <summary>The 구간 to hatch for a record that began late: all of each one before the 구간 it starts in (axis points).</summary>
    public static IReadOnlyList<GapSpan> Unrecorded(PhaseComparison c)
    {
        var spans = new List<GapSpan>();
        for (int f = 0; f < c.Splits.Count; f++)
            if (c.Splits[f].Marks.FirstOrDefault(m => m.Late) is { } late && c.Slots.Any(s => s.Key == late.Key))
                foreach (var slot in c.Slots.TakeWhile(s => s.Key != late.Key).Where(s => s.Fights[f] is null && s.Width > 0))
                    spans.Add(new(f, slot.Start, slot.Start + slot.Width));
        return spans;
    }

    /// <summary>What a press on a line's circle switches its 타임라인 to: the other of what is saved now, since the drawn line is
    /// stale when a second press comes before the redraw.</summary>
    public static bool SplitAfterPress(RaidGate gate, RaidSettings raids, PhaseLine drawn) =>
        !(GateLines.Of(gate, raids).FirstOrDefault(l => l.Key == drawn.Key)?.Timeline ?? drawn.Splits);

    /// <summary>At the arrow where a late record starts: "280줄 전은 기록 없음".</summary>
    public static string LateStartText(RaidGate gate, int line) => $"{GateBar.Name(gate, line)} 전은 기록 없음";

    /// <summary>In the tooltip of a line that is on but doesn't split the compared fights.</summary>
    public static string NoSplitText(NoSplit why) => why switch
    {
        NoSplit.NoPlace => "비교하는 전투 중에 이 지역이 기록되지 않은 전투가 있어 여기서는 나누지 않습니다.",
        NoSplit.SameSecond => "비교하는 전투 중에 다른 줄과 같은 초에 이 줄을 지난 전투가 있어 여기서는 나누지 않습니다.",
        _ => "비교하는 전투 중에 이 줄을 지난 때를 읽지 못한 전투가 있어 여기서는 나누지 않습니다.",
    };

    // Figures

    /// <summary>A rate on the timeline page: "3.3/m".</summary>
    public static string Rate(double? perMinute) => perMinute is { } n ? FormattableString.Invariant($"{n:0.0}/m") : Dash;

    /// <summary>A fight's figures in a 구간 or in all. <paramref name="skill"/>: the one the timeline shows for that fight's class.</summary>
    public static FigureLine Figure(FightFigures f, SlotId? skill, Func<SlotId, string> key)
    {
        string rate = f.PerSecond is { } v ? $"{AmountText.Dps(v)} {(f.Support ? "조력/s" : "dps")}" : Dash;
        string? used = skill is { } s && f.UsesPerMinute is not null
            ? $"{key(s)} {Rate(f.Skills.FirstOrDefault(x => x.Slot == s)?.PerMinute ?? 0)}" : null;
        return new(rate, used);
    }

    /// <summary>A fight with no figures in a 구간, and why.</summary>
    public static FigureLine Absent(AxisState state) => new(state == AxisState.NotReached ? "도달 못 함" : "기록 없음", null);

    /// <param name="joined">The widest line with both parts.</param>
    /// <param name="widest">The widest single part.</param>
    public static FigureFit Fit(double room, double joined, double widest) =>
        room >= joined ? FigureFit.Joined : room >= widest ? FigureFit.Stacked : FigureFit.None;

    /// <summary>The part of a 구간 (<paramref name="x0"/> to <paramref name="x1"/>) inside the view: where its figures start and
    /// the room they have; no room when it is out of view.</summary>
    public static (double At, double Room) Visible(double x0, double x1, double left, double right)
    {
        double at = Math.Max(x0, left);
        return (at, Math.Min(x1, right) - at);
    }

    /// <summary>What a screen reader says for a 구간.</summary>
    public static string ReadOut(int number, string start, IReadOnlyList<(string Name, FigureLine Line)> fights) =>
        $"구간 {number}, {start}. " + string.Join(" ", fights.Select(f => $"{f.Name} {f.Line.Rate}{(f.Line.Skill is { } s ? $", {s}" : "")}."));

    /// <summary>What starts a 구간: the first one 시작, a numbered line "280줄", a place line the place.</summary>
    public static string StartOf(string? key)
    {
        if (key is null) return "시작";
        return key.StartsWith("place:", StringComparison.Ordinal) ? $"지역 {key["place:".Length..]}"
            : int.TryParse(key, out _) ? $"{key}줄" : "추가한 줄";
    }

    /// <summary>The same for a 구간 of a comparison, by the number its line has now: a moved line keeps the key it shipped with.</summary>
    public static string StartOf(string? key, PhaseComparison c) =>
        key is not null && c.Splits.SelectMany(s => s.Marks).FirstOrDefault(m => m.Key == key)?.Line is { } n ? $"{n}줄" : StartOf(key);

    // 대난투 (decisions meter-timeline: its own figures, read like a 구간's)

    /// <summary>A 대난투 zone's own figures, the formulas of a 구간 (<see cref="PhaseCompare"/>); no DPS with none of my samples in
    /// it (SpanMath would draw a line across the zone from the samples around it).</summary>
    public static FightFigures Gimmick(FightRecord r, (double From, double To) zone)
    {
        var f = PhaseCompare.PhaseFigures(new(r), [new(null, zone.From, zone.To)])[0];
        return r.Samples.Any(s => s.Name == r.Me && s.T >= zone.From && s.T <= zone.To) ? f : f with { PerSecond = null, Damage = null };
    }

    /// <summary>The hover's tags in a zone: DPS (조력/s), then every skill cast in it by its key with its count, five a tag so a
    /// long list isn't cut.</summary>
    public static IReadOnlyList<string> GimmickTags(FightFigures f, Func<SlotId, string> key) =>
        [$"대난투 · {Figure(f, null, key).Rate}", .. f.Skills.Chunk(5).Select(c => string.Join(" · ", c.Select(s => $"{key(s.Slot)} {s.Count}회")))];

    /// <summary>What a zone <paramref name="room"/> wide shows: its name if that fits, and the figures under it only if the widest
    /// of them and the name both do.</summary>
    public static (bool Name, bool Figures) GimmickFit(double room, double name, double widest) =>
        (room >= name, room >= Math.Max(name, widest));

    // The header

    /// <summary>Who was faster and by how much. <paramref name="names"/> end in "전투"; <paramref name="durations"/>: each fight's
    /// own. Null with one fight.</summary>
    public static string? Verdict(IReadOnlyList<string> names, IReadOnlyList<bool?> cleared, (int Fight, double Seconds)? winner, IReadOnlyList<double> durations)
    {
        if (names.Count < 2) return null;
        if (winner is var (fight, lead)) return $"{names[fight]}가 {Span(Math.Max(1, lead))} 빠릅니다.";
        var wiped = Enumerable.Range(0, names.Count).Where(i => cleared[i] == false).ToList();
        if (wiped.Count == 0 && cleared.Any(c => c is null)) return "결과를 알 수 없는 전투가 있어 빠른 쪽을 표시하지 않습니다.";
        return wiped.Count == 0 ? $"{(names.Count == 2 ? "두" : "가장 빠른")} 전투의 시간이 같습니다."
            : string.Join(" ", wiped.Select(i => $"{names[i]}는 {Clock(durations[i])}에 실패했습니다.")) + " 시간 차이는 끝낸 구간에만 표시합니다.";
    }

    static string Span(double seconds)
    {
        int s = (int)Math.Round(seconds, MidpointRounding.AwayFromZero);
        return s < 60 ? $"{s}초" : s % 60 == 0 ? $"{s / 60}분" : $"{s / 60}분 {s % 60}초";
    }

    static string Signed(double value, Func<double, string> write) => (value < 0 ? "−" : "+") + write(Math.Abs(value));

    // The card

    /// <summary>A 구간's card: time, 피해량 (조피 for supports), 공증 and 낙인 (<paramref name="buffs"/>), every skill cast by its
    /// key, and what was inside a 대난투. <paramref name="fights"/>: the opened one first, then the compared one, null without the
    /// 구간.</summary>
    public static IReadOnlyList<PhaseCardRow> Card(IReadOnlyList<SlotFight?> fights, IReadOnlyList<AxisState> states, PhaseDiff? diff,
        Func<SlotId, string> key, bool buffs)
    {
        var rows = new List<PhaseCardRow>();
        List<string> Values(Func<SlotFight, string> of) => [.. fights.Select(f => f is null ? Dash : of(f))];
        rows.Add(new("시간", [.. fights.Select((f, i) => f is null ? Absent(states[i]).Rate : Clock(f.Figures.Seconds))],
            diff?.Seconds is { } time ? Signed(time, Span) : Dash));
        var here = fights.Where(f => f is not null).ToList();
        rows.Add(new(here.Count > 0 && here.All(f => f!.Figures.Support) ? "조피" : "피해량",
            Values(f => f.Figures.Damage is { } d ? AmountText.Damage(d) : Dash), diff?.Damage is { } damage ? Signed(damage, AmountText.Damage) : Dash));
        if (buffs)
        {
            rows.Add(new("공증", Values(f => f.Figures.AttackBuff?.Text ?? Dash), Buff(diff?.AttackBuff)));
            rows.Add(new("낙인", Values(f => f.Figures.Brand?.Text ?? Dash), Buff(diff?.Brand)));
        }
        foreach (var slot in here.SelectMany(f => f!.Figures.Skills).Select(s => s.Slot).Distinct().Order())
        {
            var d = diff?.Skills?.FirstOrDefault(s => s.Slot == slot);
            rows.Add(new(key(slot), Values(f => f.Figures.Skills.FirstOrDefault(s => s.Slot == slot) is { } s ? $"{s.Count}회 · {Rate(s.PerMinute)}" : "0회"),
                d is null ? Dash : Signed(d.Count, n => $"{n}회") + (d.PerMinute is { } p ? " · " + Signed(p, x => Rate(x)) : "")));
        }
        if (here.Any(f => f!.Figures.SecondsInside > 0))
            rows.Add(new("대난투 안", Values(f => f.Figures.SecondsInside > 0 ? $"{AmountText.Damage(f.Figures.DamageInside)} · {(int)f.Figures.SecondsInside}초" : Dash), Dash));
        return rows;
    }

    static string Buff(BuffDiff? d)
    {
        if (d?.Points is not { } p) return Dash;
        string points = Signed(Math.Round(p * 100, MidpointRounding.AwayFromZero), n => $"{n:0}%p");
        return d.Bound switch { BuffBound.AtLeast => $"{points} 이상", BuffBound.AtMost => $"{points} 이하", _ => points };
    }

    // The buff lock

    /// <summary>A fight's own cap under the buff lock: none when unlocked or proven here; an imported fight isn't proven.</summary>
    public static double? CapOfFight(bool locked, bool imported, bool proven, double? cap) => locked && (imported || !proven) ? cap : null;
}
