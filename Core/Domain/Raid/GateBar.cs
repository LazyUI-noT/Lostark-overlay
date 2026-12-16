using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>Where a label sits: its left edge, and its row under the bar (0 nearest).</summary>
public readonly record struct LabelSpot(double Left, int Row);

/// <summary>The line bar's decisions (설정 → 레이드 and 타임라인): the bar is the boss's HP, full at the left and 0 at the
/// right, so a line's number is its place on it, counted from the right end. Every change to a line goes through <see cref="GateLines"/>. Pure.</summary>
public static class GateBar
{
    /// <summary>A pointer this far past an end still means the end.</summary>
    public const double EndSlack = 8;

    /// <summary>A pointer this near a tick is on it.</summary>
    public const double TickReach = 6;

    public static double XOf(int number, int max, double width) => width * (1 - (double)Math.Clamp(number, 0, max) / max);

    /// <summary>The number at <paramref name="x"/> of a bar <paramref name="width"/> wide. Off the bar it is out of range
    /// (max + 1 left of it, 0 right of it), so the change is refused.</summary>
    public static int NumberAt(double x, double width, int max) =>
        width <= 0 || x > width + EndSlack ? 0 : x < -EndSlack ? max + 1 : Math.Clamp((int)Math.Round((1 - x / width) * max), 1, max);

    /// <summary>The line number whose tick is nearest to <paramref name="x"/>, at most <paramref name="reach"/> px away;
    /// null when none is. One rule for the hover and the press.</summary>
    public static int? Near(IEnumerable<int> numbers, double x, double width, int max, double reach = TickReach)
    {
        int? near = null;
        double best = reach;
        foreach (int n in numbers)
            if (Math.Abs(XOf(n, max, width) - x) is var d && d <= best) (near, best) = (n, d);
        return near;
    }

    /// <summary>Labels centred on their markers, kept inside the bar; one that would touch another goes a row down.</summary>
    public static IReadOnlyList<LabelSpot> Layout(IReadOnlyList<(double Center, double Width)> labels, double width, double gap)
    {
        var spots = new LabelSpot[labels.Count];
        var ends = new List<double>();   // each row's right edge
        foreach (var (label, i) in labels.Select((l, i) => (l, i)).OrderBy(x => x.l.Center))
        {
            double left = Math.Clamp(label.Center - label.Width / 2, 0, Math.Max(0, width - label.Width));
            int row = ends.FindIndex(end => end + gap <= left);
            if (row < 0) { row = ends.Count; ends.Add(0); }
            ends[row] = left + label.Width;
            spots[i] = new(left, row);
        }
        return spots;
    }

    /// <summary>An arrow key: <paramref name="delta"/> from <paramref name="from"/>, stopping at the ends and stepping over other
    /// lines' numbers; null when there is nowhere to go.</summary>
    public static int? Step(IReadOnlyCollection<int> taken, int from, int delta, int max)
    {
        int n = Math.Clamp(from + delta, 1, max), way = Math.Sign(delta);
        while (n != from && taken.Contains(n)) n += way;
        return n != from && n >= 1 && n <= max ? n : null;
    }

    /// <summary>A line's number as written: "240줄", "40%" on a ??? gate, "지역 명멸의 땅" for a place-only line.</summary>
    public static string Name(RaidGate gate, int? number, string? place = null) =>
        number is { } n ? gate.Hidden ? $"{n}%" : $"{n}줄" : $"지역 {place}";

    /// <summary>One line telling why a change was not made.</summary>
    public static string Why(LineRefusal refusal, RaidGate gate, int? number = null) => refusal switch
    {
        LineRefusal.Taken => number is { } n ? $"이미 {Name(gate, n)}{(gate.Hidden ? "가" : "이")} 있습니다." : "그 자리에는 이미 다른 줄이 있습니다.",
        LineRefusal.OutOfRange => $"1~{Name(gate, GateLines.MaxLine(gate))} 안에서 고르세요.",
        LineRefusal.PlaceOnly => "지역 줄은 줄 수가 없어 옮기거나 알림을 켤 수 없습니다.",
        LineRefusal.Shipped => "기본 줄은 삭제할 수 없습니다. 알림이나 타임라인을 끄세요.",
        LineRefusal.Own => "직접 추가한 줄은 기본값이 없습니다. 삭제하세요.",
        _ => "그 줄이 바뀌었습니다. 다시 고르세요.",
    };

    /// <summary>The memo of the line that glowed. <paramref name="firedAt"/> is the count that fired, the line plus the gate's
    /// ± 줄 (<see cref="BarCountState.FiredAt"/>).</summary>
    public static string? GlowMemo(RaidGate gate, RaidSettings raids, int? firedAt)
    {
        if (firedAt is not { } at) return null;
        int line = at - raids.OffsetOf(gate.Id);
        foreach (var l in GateLines.Of(gate, raids))
            if (l.Flash && l.Line == line) return l.Memo;
        return null;
    }

    /// <summary>Something about the gate's lines differs from what shipped.</summary>
    public static bool Edited(RaidSettings raids, RaidGate gate) =>
        raids.Gates.TryGetValue(gate.Id, out var g) && (g.Alerts is not null || g.Tiers is not null || g.LineEdits is not null);

    /// <summary>The gate's 기본값: every line back as it shipped (numbers, 알림, 타임라인, 단계, memos), the user's own removed.</summary>
    public static void ResetAll(RaidSettings raids, RaidGate gate)
    {
        if (!raids.Gates.TryGetValue(gate.Id, out var g)) return;
        (g.Alerts, g.Tiers, g.LineEdits) = (null, null, null);
    }
}
