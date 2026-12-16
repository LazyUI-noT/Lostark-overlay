using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A place a line can be put at: its number there and the chart's point.</summary>
public sealed record LineStop(int Number, double X);

/// <summary>Lines moved on the timeline to try another split (user, 2026-12-15): only until the fight is left, never saved, and the
/// same number in every fight compared. The lasting change is in 설정 → 레이드. "Moved" is the number by line key. Pure.</summary>
public static class LineTrial
{
    /// <summary>The settings with <paramref name="moved"/> applied, for this gate's lines only: the saved ones are left as they are.
    /// Its 알림 goes with a line.</summary>
    public static RaidSettings With(RaidSettings saved, RaidGate gate, IReadOnlyDictionary<string, int> moved)
    {
        if (moved.Count == 0) return saved;
        var edits = new Dictionary<string, GateLineEdit>();
        foreach (var (key, e) in saved.Gates.GetValueOrDefault(gate.Id)?.LineEdits ?? [])
            edits[key] = new() { Line = e.Line, Timeline = e.Timeline, Memo = e.Memo };
        var alerts = saved.AlertsOf(gate).ToList();
        foreach (var line in GateLines.Of(gate, saved))
        {
            if (line.Line is not { } was || !moved.TryGetValue(line.Key, out int now) || now == was) continue;
            if (!edits.TryGetValue(line.Key, out var e)) edits[line.Key] = e = new() { Timeline = line.Own ? line.Timeline : null };
            (e.Line, e.AtLine) = (now, true);
            if (alerts.IndexOf(was) is >= 0 and var i) alerts[i] = now;
        }
        return new() { Gates = { [gate.Id] = new() { LineEdits = edits, Alerts = alerts } } };
    }

    /// <summary>Puts a line at <paramref name="number"/>; its saved number means it isn't moved.</summary>
    public static void Put(Dictionary<string, int> moved, RaidSettings saved, RaidGate gate, string key, int number)
    {
        if (GateLines.Of(gate, saved).FirstOrDefault(l => l.Key == key)?.Line is not { } home) return;
        if (number == home) moved.Remove(key); else moved[key] = number;
    }

    /// <summary>The scene with each moved line told where it is saved. <paramref name="fights"/>: as recorded, the opened one first.</summary>
    public static PhaseScene Tell(PhaseScene scene, IReadOnlyList<FightRecord> fights, RaidGate gate, RaidSettings saved, PhaseLook look,
        IReadOnlyDictionary<string, int> moved)
    {
        if (moved.Count == 0) return scene;
        var homes = GateLines.Of(gate, saved).ToDictionary(l => l.Key, l => l.Line);
        var splits = new Dictionary<int, PhaseSplitResult>();
        PhaseLine Told(PhaseLine l)
        {
            if (!moved.ContainsKey(l.Key) || homes.GetValueOrDefault(l.Key) is not { } home || home == l.Line) return l;
            if (!splits.TryGetValue(l.Fight, out var split)) splits[l.Fight] = split = PhaseSplit.Of(fights[l.Fight], gate, saved, look);
            double? at = split.Marks.FirstOrDefault(m => m.Key == l.Key)?.T;
            return l with { Saved = home, SavedAt = at is { } t ? scene.Axis?.X(l.Fight, t) ?? t : null };
        }
        return scene with { Lines = [.. scene.Lines.Select(Told)] };
    }

    /// <summary>Where <paramref name="line"/> can go, in chart order: each second of its fight at which the bar crossed a number,
    /// between the lines that split before and after it. One number a second: the saved one, else the lowest, which is what the bar
    /// showed. <paramref name="now"/>: the settings the scene was made with (<see cref="With"/>).</summary>
    public static IReadOnlyList<LineStop> Stops(PhaseScene scene, PhaseLine line, IReadOnlyList<FightRecord> fights, RaidGate gate, RaidSettings now,
        PhaseLook look)
    {
        if (!line.Movable || line.Line is not { } number || line.Fight >= fights.Count) return [];
        var fight = fights[line.Fight];
        var others = GateLines.Of(gate, now).Where(l => l.Key != line.Key && l.Line is not null).ToList();
        var splitting = others.Where(l => l.Timeline).Select(l => l.Line!.Value).ToList();
        int high = splitting.Where(n => n > number).DefaultIfEmpty(GateLines.MaxLine(gate) + 1).Min() - 1;
        int low = splitting.Where(n => n < number).DefaultIfEmpty(0).Max() + 1;
        var cuts = PhaseSplit.Of(fight, gate, now, look).Marks.Where(m => m.Cuts && m.Key != line.Key && m.Line is not null).ToList();
        double after = cuts.Where(m => m.Line > number).Select(m => m.T).DefaultIfEmpty(0).Max();
        double before = cuts.Where(m => m.Line < number).Select(m => m.T).DefaultIfEmpty(double.PositiveInfinity).Min();

        double X(double t) => scene.Axis?.X(line.Fight, t) ?? t;
        var taken = others.Select(l => l.Line!.Value).ToHashSet();
        int home = line.Saved ?? number;
        var stops = PhaseSplit.Crossings(fight, gate, low, high).Where(c => c.T > after && c.T < before && !taken.Contains(c.Number) && c.Number != home && c.Number != number)
            .GroupBy(c => c.T).Select(g => new LineStop(g.Min(c => c.Number), X(g.Key))).ToList();
        // Where the line is, and where it is saved: as drawn (an A line's saved place is its place change).
        if ((line.Saved is null ? line.T : line.SavedAt) is { } at) Own(home, at);
        if (line.Saved is not null) Own(number, line.T);
        return [.. stops.OrderBy(s => s.X).ThenByDescending(s => s.Number)];

        void Own(int n, double x)
        {
            if (stops.Any(s => s.Number == home && s.X == x)) return;
            stops.RemoveAll(s => s.X == x);
            stops.Add(new(n, x));
        }
    }

    /// <summary>The stop nearest to a chart point; null with none.</summary>
    public static LineStop? Near(IReadOnlyList<LineStop> stops, double x) => stops.MinBy(s => Math.Abs(s.X - x));

    /// <summary>The stop <paramref name="steps"/> later on the chart (earlier when negative) than the line; null at the end.</summary>
    public static LineStop? Next(IReadOnlyList<LineStop> stops, PhaseLine line, int steps)
    {
        int at = 0;
        while (at < stops.Count && stops[at].Number != line.Line) at++;
        if (at == stops.Count) return null;
        int to = Math.Clamp(at + steps, 0, stops.Count - 1);
        return to == at ? null : stops[to];
    }
}
