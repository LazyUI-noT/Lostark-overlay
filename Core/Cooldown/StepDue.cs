using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Cooldown;

/// <summary>When each of the read step's cadences last captured a frame (MinValue = never), at <see cref="Due"/>: the step's
/// time judged half a step ahead (ReadSteps.Slack). <see cref="GaugeArmed"/>: the gauge filter wants every frame now.</summary>
public readonly record struct StepClock(TimeSpan Due, TimeSpan LastVote, TimeSpan LastLabel, TimeSpan LastPoll,
    TimeSpan LastBuff, TimeSpan LastBoss, TimeSpan LastGauge, TimeSpan LastRing, TimeSpan LastPreview, TimeSpan? CastAt,
    bool GaugeArmed);

/// <summary>What the settings and the engine's waits ask this step: the 스킬창 읽기 off vote, the 각성기 label, the gauge and
/// the ring (each set and not waiting for a raid), the 버프 크기 in 설정 (null: buffs off), the 보스 디버프 size, the debuff row
/// (on in this raid, as last read), and 위치 조정's live 버프 크기 and 테스트 모드's. <see cref="BuffEvery"/> and
/// <see cref="DebuffFrameEvery"/>: 버프 / 디버프 인식 (FeatureRates); null = the defaults.</summary>
public readonly record struct StepAsks(bool VoteOnly, bool Label, bool Gauge, bool Ring, int? BuffSize, bool BuffsWait,
    int DebuffSize, bool Debuffs, DebuffSlots DebuffRow, bool Previewing, int? PreviewBuffSize, int? TestBuffSize,
    TimeSpan? BuffEvery = null, TimeSpan? DebuffFrameEvery = null);

/// <summary>What one read step captures (Engine.Step, ecc-audit fix 8): each read due by its own cadence, the sizes the buff
/// and debuff rows are read at, and the debuff row's pass (cadence v2: frames, or the fast timers alone). Pure.</summary>
public readonly record struct StepDue(bool VoteOnly, bool Label, bool Poll, int? BuffSize, int DebuffSize, bool DebuffIcons,
    IReadOnlyList<int> FastTimers, bool Boss, int DebuffBoxes, bool Gauge, bool Ring, bool Preview)
{
    public static readonly TimeSpan LabelEvery = TimeSpan.FromMilliseconds(250), PollEvery = TimeSpan.FromMilliseconds(100),
        BuffEvery = TimeSpan.FromMilliseconds(50),   // the wait for a new buff halves (user, 2026-11-09, icon-gates Latency)
        BossEvery = TimeSpan.FromMilliseconds(500),   // the boss's counts change only on a swap
        PreviewEvery = TimeSpan.FromMilliseconds(200);

    /// <summary>The debuff row is read this step: a frame pass or a timer pass.</summary>
    public bool Debuffs => DebuffIcons || FastTimers.Count > 0;

    public static StepDue Of(in StepClock c, in StepAsks a)
    {
        var due = c.Due;
        // 위치 조정 tries a 버프 크기 live; 테스트 모드 has the one applied for the video; else 설정's. The debuff row follows it.
        int? tried = a.PreviewBuffSize ?? a.TestBuffSize;
        bool buffPoll = Elapsed(due, c.LastBuff, a.BuffEvery ?? BuffEvery);
        var pass = a.Debuffs ? DebuffSchedule.Due(a.DebuffRow, due, a.DebuffFrameEvery) : RowPass.None;
        bool icons = pass == RowPass.Frames;
        var pace = GaugePace.Every(due, c.CastAt);
        return new(
            VoteOnly: a.VoteOnly && Elapsed(due, c.LastVote, LabelEvery),
            Label: a.Label && Elapsed(due, c.LastLabel, LabelEvery),
            Poll: Elapsed(due, c.LastPoll, PollEvery),
            BuffSize: buffPoll && !a.BuffsWait && a.BuffSize is { } set ? tried ?? set : null,
            DebuffSize: tried ?? a.DebuffSize,
            DebuffIcons: icons,
            FastTimers: pass == RowPass.Timers ? DebuffSchedule.FastTimers(a.DebuffRow) : [],
            Boss: icons && Elapsed(due, c.LastBoss, BossEvery),
            DebuffBoxes: DebuffSchedule.Boxes(a.DebuffRow),
            Gauge: a.Gauge && Elapsed(due, c.LastGauge, c.GaugeArmed ? GaugePace.Fast : pace),
            Ring: a.Ring && Elapsed(due, c.LastRing, pace),
            Preview: a.Previewing && Elapsed(due, c.LastPreview, PreviewEvery));
    }

    /// <summary>Nothing to capture this step: no slot, cadence, judgment, raid or side read is due.</summary>
    public bool Idle(int slots, bool judging, bool raiding, bool sideReads) =>
        slots == 0 && !Label && BuffSize is null && !Gauge && !Ring && !Debuffs && !Preview && !judging && !raiding && !sideReads;

    /// <summary>True when <paramref name="every"/> has passed since <paramref name="last"/>, or <paramref name="last"/> is the
    /// "never" sentinel (subtracting MinValue overflows).</summary>
    public static bool Elapsed(TimeSpan now, TimeSpan last, TimeSpan every) => last == TimeSpan.MinValue || now - last >= every;
}
