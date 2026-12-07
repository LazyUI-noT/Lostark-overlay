namespace GaugeOverlay.Core.Domain;

/// <summary>설정 → 시스템 성능: each read's own most reads a second (user, 2026-12-06), under 인식 속도 상한, the shared clock
/// (<see cref="ReadSteps"/>): one capture a step, every due read on it; a lower rate only makes a read skip steps. The defaults
/// are the speeds before these settings, so nothing changes until a slider moves. One for all (game → app). Pure.</summary>
public static class FeatureRates
{
    /// <summary>스킬창 인식: a floor between one slot's reads. 30 (or the 상한) = none (every step its schedule asks for, as before). A ready
    /// slot's use flash (about 117 ms) is seen twice only from <see cref="SkillSafe"/> up.</summary>
    public const int SkillMin = 10, SkillMax = 30, SkillDefault = 30, SkillSafe = 17;

    /// <summary>버프 인식: the buff row's poll, 20 = every 50 ms as before.</summary>
    public const int BuffMin = 5, BuffMax = 30, BuffDefault = 20;

    /// <summary>디버프 인식: the debuff row's frame pass, 5 = every 200 ms as before. Its timers under 2 s stay 10/s.</summary>
    public const int DebuffMin = 1, DebuffMax = 10, DebuffDefault = 5;

    public static int ClampSkill(int perSecond) => Math.Clamp(perSecond, SkillMin, SkillMax);
    public static int ClampBuff(int perSecond) => Math.Clamp(perSecond, BuffMin, BuffMax);
    public static int ClampDebuff(int perSecond) => Math.Clamp(perSecond, DebuffMin, DebuffMax);

    /// <summary>The least time between one skill slot's reads, in whole steps of the read clock (<paramref name="stepsPerSecond"/>):
    /// as many as fit in one 1/N s, so a slot is read at least <paramref name="perSecond"/> times a second, never fewer (review:
    /// 17 at 30 steps would otherwise read every second step, 15/s). The scheduler compares it against the step's due time,
    /// which is half a step ahead (ReadSteps.Slack), so frame jitter doesn't slip a whole step. Zero at <see cref="SkillMax"/>.</summary>
    public static TimeSpan SkillFloor(int perSecond, int stepsPerSecond)
    {
        int n = ClampSkill(perSecond);
        if (n >= SkillMax || n >= stepsPerSecond) return TimeSpan.Zero;
        return TimeSpan.FromSeconds((stepsPerSecond / n) / (double)stepsPerSecond);
    }

    /// <summary>인식 속도 상한 (user, 2026-12-06): no read's own rate goes over the shared clock; a saved rate above it is kept
    /// and comes back when the 상한 is raised.</summary>
    public static int Capped(int perSecond, int cap) => Math.Min(perSecond, ReadSteps.Clamp(cap));

    public static TimeSpan BuffEvery(int perSecond) => TimeSpan.FromSeconds(1.0 / ClampBuff(perSecond));

    public static TimeSpan DebuffFrameEvery(int perSecond) => TimeSpan.FromSeconds(1.0 / ClampDebuff(perSecond));
}
