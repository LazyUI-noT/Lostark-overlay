using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>One fight to compare. <paramref name="Cap"/>: its own buff lock's cap (<see cref="BuffLock.CapFor"/>; null: unlocked —
/// a locked PC keeps the cap on a fight without a valid 서포터 확인, imported ones too). <paramref name="Excluded"/>: its
/// 보스 타격 불가 stretches in its own seconds, left out of the skill rates.</summary>
public sealed record CompareFight(FightRecord Record, double? Cap = null, IReadOnlyList<(double From, double To)>? Excluded = null);

/// <summary>A 버프 적용률: <paramref name="Share"/> 0 → 1, never above <paramref name="Cap"/> (this kind's cap, null: unlocked).</summary>
public sealed record BuffFigure(double Share, double? Cap, bool AtCap)
{
    /// <summary>낙인 in a fight it wasn't read through (<see cref="BrandRecord"/>): no share, no difference.</summary>
    public bool NotRead { get; init; }

    public static BuffFigure Unread { get; } = new(0, null, false) { NotRead = true };

    /// <summary>"52%", or "95+%" at the cap; "N/A" when not read.</summary>
    public string Text => NotRead ? BrandRecord.NotRead : BuffLock.Figure(AtCap ? Cap!.Value : Share, Cap);
}

/// <summary>My casts of a slot; <paramref name="PerMinute"/> without 보스 타격 불가 time and the casts in it, null with no time left.</summary>
public sealed record SkillFigure(SlotId Slot, int Count, double? PerMinute);

/// <summary>One fight's figures in a 구간 or in all. <paramref name="PerSecond"/> and <paramref name="Damage"/>: DPS and 피해량, or
/// 조력/s and 조피 when <paramref name="Support"/>; with no samples they and the buffs are null. <paramref name="Skills"/>: the slots
/// cast, in slot order. <paramref name="DamageInside"/> and <paramref name="SecondsInside"/>: the 대난투 part.</summary>
public sealed record FightFigures(double Seconds, double? PerSecond, long? Damage, bool Support, BuffFigure? AttackBuff, BuffFigure? Brand,
    IReadOnlyList<SkillFigure> Skills, int Uses, double? UsesPerMinute, long DamageInside, double SecondsInside);

/// <summary>How far a buff difference can be trusted: a side at its cap only says "that much or more".</summary>
public enum BuffBound { Exact, AtLeast, AtMost, Unknown }

/// <summary>A difference of two buff shares (0 → 1), opened − compared. <see cref="BuffBound.AtLeast"/> / <see cref="BuffBound.AtMost"/>:
/// one side is at its cap and counted as the cap; <see cref="BuffBound.Unknown"/> (both are): no number.</summary>
public sealed record BuffDiff(double? Points, BuffBound Bound);

/// <summary>Casts and casts a minute of a slot, opened − compared.</summary>
public sealed record SkillDiff(SlotId Slot, int Count, double? PerMinute);

/// <summary>Opened − compared. <paramref name="Seconds"/> null: a side failed there. <paramref name="PerSecond"/> and
/// <paramref name="Damage"/> null: a dealer against a support, or no samples. <paramref name="Skills"/> null: another class.</summary>
public sealed record PhaseDiff(double? Seconds, double? PerSecond, long? Damage, BuffDiff? AttackBuff, BuffDiff? Brand, IReadOnlyList<SkillDiff>? Skills);

/// <summary>A fight's part of a 구간: its own seconds <paramref name="From"/> to <paramref name="To"/>, the <paramref name="Gap"/> it
/// leaves in the slot's width, and whether it finished it or failed in it.</summary>
public sealed record SlotFight(double From, double To, double Gap, AxisState State, FightFigures Figures);

/// <summary>One 구간. <paramref name="Fights"/>: one per fight, null where it has none. <paramref name="States"/>: one per fight,
/// which also says why (<see cref="AxisState.NotReached"/> or <see cref="AxisState.Missing"/>). <paramref name="Diffs"/>: the opened fight against
/// each compared one, null where either has no 구간.</summary>
public sealed record ComparedSlot(string? Key, double Start, double Width, IReadOnlyList<SlotFight?> Fights, IReadOnlyList<AxisState> States,
    IReadOnlyList<PhaseDiff?> Diffs);

/// <summary>Where one fight has a line: its own second and the axis point.</summary>
public sealed record LineAt(int Fight, double T, double X);

/// <summary>A line only some of the fights have a mark for.</summary>
public sealed record PartialLine(string Key, int? Line, int Tier, IReadOnlyList<LineAt> Marks);

/// <summary>Why a line that is on doesn't split the compared fights. <see cref="Unread"/>: a fight went past it at a time that wasn't
/// read. <see cref="NoPlace"/>: a place-only line, and a fight has no such place change. <see cref="SameSecond"/>: a fight passed it
/// in the same second as the line before.</summary>
public enum NoSplit { Unread, NoPlace, SameSecond }

/// <summary>The fights' splits after the shared cut rule, and the axis they make. <paramref name="Why"/>: by line key, the lines
/// the rule took the cut from.</summary>
public sealed record PhaseAlignment(IReadOnlyList<PhaseSplitResult> Splits, PhaseAxis Axis, IReadOnlyDictionary<string, NoSplit> Why);

/// <summary>Up to <see cref="PhaseCompare.MaxFights"/> fights side by side; fight 0 is the opened one. <paramref name="Failed"/>: per
/// fight. <paramref name="Winner"/>: the fastest of the cleared fights (an unknown result may be a cut-off record) and its lead in seconds over the next, null with
/// fewer than two or a tie.</summary>
public sealed record PhaseComparison(PhaseAxis Axis, IReadOnlyList<ComparedSlot> Slots, IReadOnlyList<PhaseSplitResult> Splits,
    IReadOnlyList<FightFigures> Totals, IReadOnlyList<PhaseDiff?> TotalDiffs, IReadOnlyList<bool> Failed, (int Fight, double Seconds)? Winner,
    IReadOnlyList<PartialLine> PartialLines, bool ClockPerPhase)
{
    /// <summary>Fight <paramref name="fight"/> at axis point <paramref name="x"/>, its clock as the clock switch says.</summary>
    public AxisClock At(int fight, double x) => Axis.At(fight, x, ClockPerPhase);
}

/// <summary>The comparison's maths. Pure; the figures come from the timeline's formulas (<see cref="PhaseTable"/>).</summary>
public static class PhaseCompare
{
    public const int MaxFights = TimelineCompare.MaxShown;

    /// <summary>Null: no fight, more than <see cref="MaxFights"/>, or one that is not of the opened one's gate and difficulty.</summary>
    public static PhaseComparison? Of(IReadOnlyList<CompareFight> fights, RaidGate? gate, RaidSettings raids, PhaseLook look)
    {
        if (fights.Count is 0 or > MaxFights) return null;
        var records = fights.Select(f => f.Record).ToList();
        if (records.Skip(1).Any(r => !Timeline.SameRaid(records[0], r))) return null;

        var (splits, axis, _) = Align(records, gate, raids, look);
        var perFight = fights.Select((f, i) => PhaseFigures(f, splits[i].Phases)).ToList();
        var totals = fights.Select(f => PhaseFigures(f, [new(null, 0, f.Record.Duration)])[0]).ToList();
        var failed = records.Select(r => r.Cleared == false).ToList();
        bool SameClass(int i) => RecordCharacter.ClassOf(records[i]) == RecordCharacter.ClassOf(records[0]);

        var slots = new List<ComparedSlot>();
        for (int s = 0; s < axis.Slots.Count; s++)
        {
            var slot = axis.Slots[s];
            var parts = new SlotFight?[fights.Count];
            for (int f = 0; f < fights.Count; f++)
            {
                if (axis.SpanOf(f, s) is not { } span) continue;
                int own = splits[f].Phases.TakeWhile(p => p.Key != span.Key).Count();
                var state = failed[f] && own == splits[f].Phases.Count - 1 ? AxisState.Failed : AxisState.Finished;
                parts[f] = new(span.From, span.To, slot.Width - span.Seconds, state, perFight[f][own]);
            }
            var diffs = Enumerable.Range(1, fights.Count - 1).Select(j => parts[0] is { } a && parts[j] is { } b
                ? Diff(a.Figures, b.Figures, a.State != AxisState.Failed && b.State != AxisState.Failed, SameClass(j)) : null).ToList();
            slots.Add(new(slot.Key, slot.Start, slot.Width, parts, [.. parts.Select((p, f) => p?.State ?? axis.Absent(f, s))], diffs));
        }

        var totalDiffs = Enumerable.Range(1, fights.Count - 1)
            .Select(j => (PhaseDiff?)Diff(totals[0], totals[j], !failed[0] && !failed[j], SameClass(j))).ToList();
        return new(axis, slots, splits, totals, totalDiffs, failed, Winner(records), Partial(splits, axis), look.ClockPerPhase);
    }

    /// <summary>Splits each fight and puts them on one axis. The cut rule with several fights: a line cuts only if every fight that
    /// reached it cuts there. A finished fight reaches every line. A failed one reaches no line it has no mark for, so ending
    /// before a line doesn't stop it cutting the others; one with an unknown result reaches them all unless its last boss read is
    /// above the line. A record that began under a line another fight has (<see cref="PhaseSplitResult.Passed"/>) starts there
    /// (a late mark, user 2026-12-14). Fights of different gates or difficulties are not matched.</summary>
    public static PhaseAlignment Align(IReadOnlyList<FightRecord> fights, RaidGate? gate, RaidSettings raids, PhaseLook look)
    {
        var splits = fights.Select(r => gate is null ? new PhaseSplitResult([], [new(null, 0, r.Duration)]) : PhaseSplit.Of(r, gate, raids, look)).ToList();
        var why = new Dictionary<string, NoSplit>();
        if (fights.Count > 1)
        {
            if (fights.Skip(1).Any(r => !Timeline.SameRaid(fights[0], r))) return new(splits, PhaseAxis.Plain(fights), why);
            var cuts = splits.Select(s => s.Marks.Where(m => m.Cuts).ToList()).ToList();
            why = Unmarked(fights, splits, cuts);
            // A veto can take the line a late record was to start at: pick again until no more are taken.
            List<PhaseMark?> late;
            int vetoed;
            do
            {
                vetoed = why.Count;
                late = [.. fights.Select((r, i) => Late(r, i, splits[i], cuts, why))];
                SameSecond(cuts.Select((c, i) => late[i] is { } m ? c.Append(m).OrderBy(x => x.T).ToList() : c), why);
            } while (why.Count > vetoed);
            splits = [.. splits.Select((s, i) =>
            {
                var marks = s.Marks.Select(m => why.ContainsKey(m.Key) ? m with { Cuts = false } : m);
                if (late[i] is { } begin) marks = marks.Append(begin).OrderBy(m => m.T);
                PhaseMark[] all = [.. marks];
                return s with { Marks = all, Phases = PhaseSplit.Spans(all, fights[i].Duration) };
            })];
        }
        var numbers = splits.SelectMany(s => s.Marks).DistinctBy(m => m.Key).ToDictionary(m => m.Key, m => m.Line);
        return new(splits, PhaseAxis.Of(fights, [.. splits.Select(s => s.Phases)], numbers.GetValueOrDefault), why);
    }

    /// <summary>The lines some fight cuts at that another went past with no mark: they cut for nobody.</summary>
    static Dictionary<string, NoSplit> Unmarked(IReadOnlyList<FightRecord> fights, IReadOnlyList<PhaseSplitResult> splits,
        IReadOnlyList<List<PhaseMark>> cuts)
    {
        var why = new Dictionary<string, NoSplit>();
        var lines = new Dictionary<string, int?>();
        foreach (var m in cuts.SelectMany(c => c)) lines[m.Key] = m.Line;   // one gate's list: the same number in every fight
        for (int i = 0; i < fights.Count; i++)
            foreach (var (key, line) in lines)
                if (!splits[i].Passed.Contains(key) && !cuts[i].Any(m => m.Key == key) && WentPast(fights[i].Cleared, splits[i].EndedAt, line))
                    why.TryAdd(key, line is null ? NoSplit.NoPlace : NoSplit.Unread);
        return why;
    }

    /// <summary>Where fight <paramref name="which"/> starts if its record began under lines the others have: at the last of them
    /// (the lowest count), where its bar begins. Null: it began under none of them.</summary>
    static PhaseMark? Late(FightRecord r, int which, PhaseSplitResult split, IReadOnlyList<List<PhaseMark>> cuts, Dictionary<string, NoSplit> why)
    {
        if (split.Began is not { } began) return null;
        var line = cuts.Where((_, i) => i != which).SelectMany(c => c)
            .Where(m => split.Passed.Contains(m.Key) && !why.ContainsKey(m.Key)).OrderBy(m => m.Line).FirstOrDefault();
        if (line is null) return null;
        var (t, pushed) = PhaseSplit.AfterGimmick(Timeline.GimmickZones(r), began);
        return t < r.Duration ? line with { T = t, Pushed = pushed, Late = true } : null;
    }

    /// <summary>Two cuts at one second make one phase: where a fight loses the later one that way, nobody cuts there.</summary>
    static void SameSecond(IEnumerable<List<PhaseMark>> fights, Dictionary<string, NoSplit> why)
    {
        var cuts = fights.ToList();
        bool again = true;
        while (again)
        {
            again = false;
            foreach (var marks in cuts)
            {
                double from = 0;
                foreach (var m in marks.Where(m => !why.ContainsKey(m.Key)))
                {
                    if (m.Late) from = m.T;   // where the record begins, second 0 too: no 구간 before it to be empty
                    else if (m.T <= from) again |= why.TryAdd(m.Key, NoSplit.SameSecond);
                    else from = m.T;
                }
            }
        }
    }

    /// <summary>Whether a fight with no mark at a line has gone past it all the same: finished, yes; failed, no; result unknown,
    /// unless its last boss read is above the line (a place-only line has no number to be above).</summary>
    static bool WentPast(bool? cleared, int? endedAt, int? line) => cleared ?? !(endedAt > line);

    /// <summary>A fight's figures in each of <paramref name="phases"/>.</summary>
    internal static List<FightFigures> PhaseFigures(CompareFight fight, IReadOnlyList<PhaseSpan> phases)
    {
        var r = fight.Record;
        var mine = r.Events.Where(e => e.Name == r.Me && e.Kind == RecordEventKind.사용).ToList();
        SlotId[] slots = [.. mine.Select(e => (SlotId)e.What).Distinct().Order()];
        var excluded = fight.Excluded ?? [];
        var rows = PhaseTable.Rows(r, phases, slots);
        var list = new List<FightFigures>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var p = row.Span;
            bool last = i == rows.Count - 1;
            double seconds = p.Seconds - excluded.Sum(x => Math.Max(0, Math.Min(x.To, p.To) - Math.Max(x.From, p.From)));
            var counted = mine.Where(e => e.T >= p.From && (e.T < p.To || last && e.T <= p.To) && !excluded.Any(x => e.T >= x.From && e.T < x.To)).ToList();
            double? PerMinute(int casts) => seconds > 0 ? casts * 60 / seconds : null;
            var skills = row.Skills.Where(s => s.Count > 0)
                .Select(s => new SkillFigure(s.Slot, s.Count, PerMinute(counted.Count(e => e.What == (int)s.Slot)))).ToList();
            var window = new TimeWindow(p.From, p.To);
            BuffFigure? Buff(BuffKind kind) => row.PerSecond is null ? null
                : Timeline.BuffShare(r, kind, window) is { } share ? Figure(share, BuffLock.CapOf(kind, fight.Cap)) : BuffFigure.Unread;
            list.Add(new(p.Seconds, row.PerSecond, row.PerSecond is null ? null : row.Damage, row.Support, Buff(BuffKind.공증), Buff(BuffKind.낙인),
                skills, skills.Sum(s => s.Count), PerMinute(counted.Count), row.DamageInside, row.SecondsInside));
        }
        return list;
    }

    static BuffFigure Figure(double share, double? cap)
    {
        share = Math.Clamp(share, 0, 1);
        if (cap is not { } c) return new(share, null, false);
        bool at = Math.Round(share * 100, MidpointRounding.AwayFromZero) >= Math.Round(c * 100);   // as BuffLock.Figure writes "95+%"
        return new(Math.Min(share, c), c, at);
    }

    static PhaseDiff Diff(FightFigures a, FightFigures b, bool timed, bool sameClass)
    {
        bool sameRole = a.Support == b.Support;
        List<SkillDiff>? skills = null;
        if (sameClass)
        {
            SkillFigure Of(FightFigures f, SlotId slot) => f.Skills.FirstOrDefault(s => s.Slot == slot) ?? new(slot, 0, f.UsesPerMinute is null ? null : 0);
            skills = [.. a.Skills.Concat(b.Skills).Select(s => s.Slot).Distinct().Order()
                .Select(slot => new SkillDiff(slot, Of(a, slot).Count - Of(b, slot).Count, Of(a, slot).PerMinute - Of(b, slot).PerMinute))];
        }
        return new(timed ? a.Seconds - b.Seconds : null, sameRole ? a.PerSecond - b.PerSecond : null, sameRole ? a.Damage - b.Damage : null,
            Diff(a.AttackBuff, b.AttackBuff), Diff(a.Brand, b.Brand), skills);
    }

    static BuffDiff? Diff(BuffFigure? a, BuffFigure? b) => a is null or { NotRead: true } || b is null or { NotRead: true } ? null : (a.AtCap, b.AtCap) switch
    {
        (false, false) => new(a.Share - b.Share, BuffBound.Exact),
        (true, false) => new(a.Cap - b.Share, BuffBound.AtLeast),
        (false, true) => new(a.Share - b.Cap, BuffBound.AtMost),
        _ => new(null, BuffBound.Unknown),
    };

    static (int Fight, double Seconds)? Winner(IReadOnlyList<FightRecord> fights)
    {
        var finished = fights.Select((r, i) => (r, i)).Where(x => x.r.Cleared == true).OrderBy(x => x.r.Duration).ToList();
        return finished.Count > 1 && finished[1].r.Duration > finished[0].r.Duration
            ? (finished[0].i, finished[1].r.Duration - finished[0].r.Duration) : null;
    }

    static List<PartialLine> Partial(IReadOnlyList<PhaseSplitResult> splits, PhaseAxis axis) =>
        [.. splits.SelectMany((s, i) => s.Marks.Select(m => (Fight: i, Mark: m))).GroupBy(x => x.Mark.Key).Where(g => g.Count() < splits.Count)
            .Select(g => new PartialLine(g.Key, g.First().Mark.Line, g.First().Mark.Tier,
                [.. g.Select(x => new LineAt(x.Fight, x.Mark.T, axis.X(x.Fight, x.Mark.T)))]))];
}
