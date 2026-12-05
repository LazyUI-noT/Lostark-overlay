using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>클래스 인식 (class-detect.plan.md). 끄기: the class only by picking. 수동: on request (스킬창 다시 맞추기). 자동: 수동, and a
/// check whenever the skill bar comes back outside a dungeon.</summary>
public enum ClassDetectMode { 끄기, 수동, 자동 }

/// <summary>A class read from the skill bar, to switch to. <see cref="Subclass"/> null: the library doesn't say.</summary>
public sealed record ClassPick(string Class, string? Subclass);

/// <summary>What 클래스 인식 does with a read. Unsure always keeps the class: never 기본 on its own, never a guess. Pure.</summary>
public static class ClassDetect
{
    /// <summary>Tries for one return of the bar, <see cref="RetryAfter"/> apart: then it waits for the next return.</summary>
    public const int MaxTries = 3;
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);

    /// <summary>The bar came back: read the class? 자동 only, not in a dungeon or raid, not in 테스트 모드 (a video isn't a character)
    /// unless the dev flag asks for it. The bar first seen by an unasked fit (자동 맞춤) is no return: it never reads the class.</summary>
    public static bool OnBarBack(ClassDetectMode mode, bool inDungeon, bool testMode, bool devFlag, bool afterAutoFit = false) =>
        mode == ClassDetectMode.자동 && !inDungeon && (!testMode || devFlag) && !afterAutoFit;

    /// <summary>How long after an unasked fit that found the bar hidden its return still counts as the fit's own.</summary>
    public static readonly TimeSpan AutoFitBarWindow = TimeSpan.FromSeconds(10);

    /// <summary>Whether a bar return now belongs to the unasked fit made at <paramref name="fittedAt"/> (null: none waiting). A fit
    /// whose bar never came back (game closed, loading) doesn't make a much later real return skip its class read.</summary>
    public static bool AfterAutoFit(TimeSpan? fittedAt, TimeSpan now) => fittedAt is { } t && now - t <= AutoFitBarWindow;

    /// <summary>The class to switch to, or null to keep <paramref name="active"/>. In colour the 일반 slots must confirm; on a greyed
    /// bar they can't, so <see cref="SkillClassFinder.Find"/>'s stricter greyed gate stands alone.</summary>
    public static ClassPick? Switch(SkillClassFinder.Found found, SkillClassFinder.Verdict slots, string? active, bool greyed) =>
        found.Class is { } cls && cls != active && (greyed || slots == SkillClassFinder.Verdict.Confirmed) ? new(cls, found.Subclass) : null;

    /// <summary>The 직업각인 to change to when the read is the active class with another one (권왕파천무 → 수라의길), else null.</summary>
    public static string? NewSubclass(SkillClassFinder.Found found, string? active, string? activeSub) =>
        found.Class == active && found.Subclass is { } s && s != activeSub ? s : null;

    /// <summary>The same class, no 직업각인 read, and its orb colour tells one (<see cref="OrbHue.For"/>): ask the orb.</summary>
    public static bool AskOrb(SkillClassFinder.Found found, string? active, bool orbTells) =>
        orbTells && found.Class is not null && found.Class == active && found.Subclass is null;

    /// <summary>Worth another read: it couldn't tell, or it saw another class it couldn't confirm.</summary>
    public static bool Unsure(SkillClassFinder.Found found, ClassPick? pick, string? active) =>
        pick is null && found.Class != active;
}
