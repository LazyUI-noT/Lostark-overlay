using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>The gate recognised from the boss's name (<see cref="Gate"/>, null: none), a different read waiting for a second to
/// agree, and when the recognised gate was last read.</summary>
public sealed record RaidRecognitionState(string? Gate, string? Pending, TimeSpan SeenAt)
{
    public static readonly RaidRecognitionState None = new(null, null, TimeSpan.Zero);
}

/// <summary>설정 → 레이드 자동 인식: a gate is recognised once two name reads in a row agree, and kept through misses (a cutscene,
/// a cast effect over the name) for <see cref="Keep"/>. Pure.</summary>
public static class RaidRecognition
{
    public static readonly TimeSpan Keep = TimeSpan.FromSeconds(10);

    /// <param name="daenantu">대난투 is up: it shows no boss name (user, 2026-11-09), so a miss then keeps the gate as a read would.</param>
    public static RaidRecognitionState Update(RaidRecognitionState s, string? matched, TimeSpan now, bool daenantu = false)
    {
        if (matched is null && daenantu && s.Gate is not null) return s with { Pending = null, SeenAt = now };
        if (matched is null) return s.Gate is not null && now - s.SeenAt > Keep ? RaidRecognitionState.None : s with { Pending = null };
        if (matched == s.Gate) return s with { Pending = null, SeenAt = now };
        return s.Pending == matched ? new(matched, null, now) : s with { Pending = matched };
    }
}

/// <summary>What the engine reads for 설정 → 레이드 this frame: the boss's name (only while a window on 자동 waits for it), the
/// bar count (the gate's 줄 수 창 is on), and the gate whose alerts apply: picked by hand, recognised, or the one gate whose
/// 줄 수 창 shows without waiting. Nothing when no window is on. Pure.</summary>
public static class RaidReadPlan
{
    /// <summary>The boss name's read pace: a gate changes only between fights.</summary>
    public static readonly TimeSpan NameEvery = TimeSpan.FromSeconds(1);

    /// <summary>What to capture for the raid reads this step (Engine.RaidRects), on a poll step only: the name strip every
    /// <see cref="NameEvery"/> since <paramref name="lastName"/> while recognition waits for it in a dungeon
    /// (<paramref name="readName"/>), or anywhere the boss HP label wants the name's end (<paramref name="labelWantsName"/>); the
    /// bar's whole text row for the count in a dungeon (<paramref name="readCount"/>), and for the max HP with the name. Both
    /// count and HP come from the text row wherever a 21:9 screen or the HUD size puts it. Nothing while the HUD is voted hidden
    /// (<see cref="MeterAreas.Paused"/>: the boss bar is hidden with it; user, 2026-12-03).</summary>
    public static (PixelRect? Name, PixelRect? Count, PixelRect? Hp) Areas(in StepView v, bool readName, bool readCount,
        bool labelWantsName, bool poll, TimeSpan lastName)
    {
        if (!poll || MeterAreas.Paused(v)) return (null, null, null);
        bool name = (readName && v.InDungeon || labelWantsName) && StepDue.Elapsed(v.Due, lastName, NameEvery);
        var row = Geometry.BossTextRow(v.Vp, v.Fit!);
        bool count = readCount && v.InDungeon;
        return (name ? Geometry.BossName(v.Vp, v.Fit!) : null, count ? row : null, name ? row : null);
    }

    public static (bool ReadName, bool ReadCount, RaidGate? Gate) Of(RaidSettings s, IReadOnlyList<RaidGate> gates, string? recognised)
    {
        GateSettings Row(RaidGate g) => s.Gates.GetValueOrDefault(g.Id) ?? Defaults;   // a gate without a row has the defaults
        bool count = s.CountRead;   // the main 줄 수 읽기 turns every gate on (the window may be hidden: the read goes on)
        bool debuffAuto = s.DebuffsAuto && gates.Any(g => g.DebuffRaid != Raid.없음);   // 디버프 창 자동 waits for a gate with debuffs
        if (!debuffAuto && !(count && gates.Count > 0)) return (false, false, null);
        bool readName = s.Auto && (debuffAuto || (count && gates.Any(g => Row(g).CountAuto)));
        // 자동: the recognised gate, else the gate whose 줄 수 창 shows without waiting.
        var seen = RaidData.Find(gates, recognised);
        var fixedGate = count ? gates.FirstOrDefault(g => !Row(g).CountAuto) : null;
        var gate = !s.Auto ? RaidData.Find(gates, s.ManualGate)
            : count && seen is not null ? seen : fixedGate ?? seen;
        return (readName, count && gate is not null, gate);
    }

    static readonly GateSettings Defaults = new();

    /// <summary>The debuff window's raid (user, 2026-11-03): the raid picked in the tray (<paramref name="picked"/>), else with
    /// 디버프 창 자동 the recognised gate's (or the gate picked by hand), else 없음; never outside a dungeon (it showed in 지옥).</summary>
    public static Raid DebuffRaid(RaidSettings s, IReadOnlyList<RaidGate> gates, string? recognised, bool inDungeon, Raid picked) =>
        !inDungeon ? Raid.없음
        : picked != Raid.없음 ? picked
        : s.DebuffsAuto && RaidData.Find(gates, s.Auto ? recognised : s.ManualGate) is { } g ? g.DebuffRaid
        : Raid.없음;
}
