using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Cooldown;

/// <summary>What the debuff row read last: how many boxes from the left hold a debuff, what each is, each timed box's
/// seconds (null: none or unread), and when each pass last ran. Immutable.</summary>
public sealed record DebuffSlots(int Filled, IReadOnlyList<DebuffKind?> Kinds, IReadOnlyList<double?> Seconds,
    TimeSpan FramesAt, TimeSpan TimersAt)
{
    public static readonly DebuffSlots None = new(0, [], [], TimeSpan.MinValue, TimeSpan.MinValue);
}

/// <summary>Your debuff row on the shared cadence (<see cref="RowCadence"/>, the user's spec 2026-10-30): its boxes, the timed
/// kinds (번개, 교체, 결투자) and their timers. Pure.</summary>
public static class DebuffSchedule
{
    /// <summary>The pass due at <paramref name="now"/>; <paramref name="frameEvery"/>: 디버프 인식 (null: 5/s). The fast timers keep 10/s.</summary>
    public static RowPass Due(DebuffSlots s, TimeSpan now, TimeSpan? frameEvery = null) =>
        RowCadence.Due(s.FramesAt, s.TimersAt, FastTimers(s).Count > 0, now, frameEvery);

    /// <summary>The boxes the frame pass captures: the filled ones and the next.</summary>
    public static int Boxes(DebuffSlots s) => Math.Min(Geometry.DebuffBoxCount, s.Filled + 1);

    public static bool Timed(DebuffKind? kind) => kind is DebuffKind.번개 or DebuffKind.교체 or DebuffKind.결투자;

    /// <summary>The boxes whose timer the timer pass reads: timed, read last under <see cref="RowCadence.FastUnder"/>; and the 결투자
    /// always, its 4 → 0 dated from the tick it sees (DebuffTracker.DuelTimer: at 5/s up to 0.2 s late, review 2026-11-01).</summary>
    public static IReadOnlyList<int> FastTimers(DebuffSlots s) =>
        [.. Enumerable.Range(0, s.Filled).Where(i => s.Kinds[i] == DebuffKind.결투자 || Timed(s.Kinds[i]) && RowCadence.Fast(s.Seconds[i]))];

    /// <summary>After a frame pass: each filled box's debuff (identified on change, the engine's <c>IconGate</c>, icon-gates
    /// step 2) and the seconds read on the timed boxes.</summary>
    public static DebuffSlots Frames(DebuffSlots s, int filled, IReadOnlyList<DebuffKind?> kinds, IReadOnlyList<double?> seconds, TimeSpan now) =>
        new(filled, kinds, seconds, now, now);

    /// <summary>After a timer pass: the seconds read per box (null: unread).</summary>
    public static DebuffSlots Timers(DebuffSlots s, IReadOnlyDictionary<int, double?> seconds, TimeSpan now) =>
        s with { Seconds = [.. s.Seconds.Select((v, i) => seconds.TryGetValue(i, out var read) ? read : v)], TimersAt = now };
}
