namespace GaugeOverlay.Core.Domain;

/// <summary>Each 직업각인's pool of 일반 skills (SkillPool, read when a greyed bar's 초각스 can't tell the 직업각인) fills on its
/// own (user, 2026-12-07: 스킬 등록 is work the user needn't know about): a 초각스 read in colour that tells, confirms or
/// registers the 직업각인 adds that frame's ready 일반 slots to its pool. Pure.</summary>
public static class SkillPoolLearning
{
    /// <summary>The ready 일반 slots a 초각스 capture offers to learn from, or null: none from a greyed bar (a poor picture of
    /// every skill) or from 테스트 모드's video (its character may not be the one picked), and none when nothing is ready.</summary>
    public static IReadOnlyList<T>? Offered<T>(bool greyed, bool testMode, IReadOnlyList<T> ready) =>
        greyed || testMode || ready.Count == 0 ? null : ready;

    /// <summary>Whether <paramref name="offered"/> goes into the 직업각인's pool: not for a class whose 직업각인 have the same
    /// skills (nothing to tell apart).</summary>
    public static bool Due<T>(bool sameSkills, IReadOnlyList<T>? offered) => !sameSkills && offered is { Count: > 0 };
}
