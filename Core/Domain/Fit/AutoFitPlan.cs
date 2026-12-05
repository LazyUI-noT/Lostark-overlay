namespace GaugeOverlay.Core.Domain;

/// <summary>What to do now about a screen size with no saved fit.</summary>
public enum AutoFitAction { Wait, Fit, Notice }

/// <summary>One look at the screen: <paramref name="Eligible"/> (the game in front, no preview),
/// <paramref name="Outside"/> (the channel box's gold arrow twice) and the HUD a solve gave, if any.</summary>
public sealed record AutoFitLook(bool Eligible, bool Outside, double? Hud, TimeSpan At);

/// <summary>Where the unasked first fit stands: since when the game waits for it, the tries used and when the next may start, the HUD
/// a first solve gave, and whether the notice was shown.</summary>
public sealed record AutoFitState(TimeSpan? WaitingSince = null, int Tries = 0, TimeSpan? NextTry = null, double? Hud = null,
    TimeSpan HudAt = default, bool Noticed = false);

/// <summary>The first fit of a screen size, unasked (user, 2026-11-24): once the skill bar is seen outside a dungeon and two solves agree,
/// with a few retries, then the notice. A solve away from every HUD preset is no solve: town gave 102.5 on HUD 110 (scenario sweep, 2026-11-24). It keeps looking after the notice while tries are left. Pure.</summary>
public static class AutoFitPlan
{
    public const int MaxTries = 3;
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30), NoticeAfter = TimeSpan.FromSeconds(60), AgreeAfter = TimeSpan.FromSeconds(2);
    const double Agree = 0.5;   // HUD % between two solves of one bar

    /// <summary>Whether this game screen is fitted unasked (auto-fit.plan.md): 자동 맞춤 on, 스킬창 위치 자동 (no 직접 입력), a full-screen 16:9
    /// game. 21:9 bars and a window smaller than its monitor are left to the button, with the notice at once.</summary>
    public static bool Supported(bool on, bool manual, bool wide, bool windowed) => on && !manual && !wide && !windowed;

    public static (AutoFitState State, AutoFitAction Action) Step(AutoFitState s, AutoFitLook look)
    {
        if (!look.Eligible) return (s with { Hud = null, WaitingSince = null }, AutoFitAction.Wait);
        s = s with { WaitingSince = s.WaitingSince ?? look.At };
        bool retrying = s.NextTry is { } next && look.At < next;
        if (!s.Noticed && !retrying && (s.Tries >= MaxTries || s.Tries == 0 && look.At - s.WaitingSince >= NoticeAfter))
            return (s with { Noticed = true, Hud = null }, AutoFitAction.Notice);
        if (retrying || s.Tries >= MaxTries || !look.Outside || look.Hud is not { } hud || AutoFitHud.Preset(hud) is null) return (s with { Hud = null }, AutoFitAction.Wait);
        if (s.Hud is not { } before || Math.Abs(before - hud) > Agree) return (s with { Hud = hud, HudAt = look.At }, AutoFitAction.Wait);
        return look.At - s.HudAt < AgreeAfter ? (s, AutoFitAction.Wait)
            : (s with { Hud = null, Tries = s.Tries + 1, NextTry = look.At + RetryAfter }, AutoFitAction.Fit);
    }
}
