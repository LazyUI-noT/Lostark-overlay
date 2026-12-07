namespace GaugeOverlay.Core.Domain;

/// <summary>When the 캐릭 정보 오버레이 shows on its own (noncombat-overlay.plan.md; user, 2026-12-06). Never in a dungeon or a
/// fight. For N s after any loading screen, also one into a dungeon (not known yet when it ends), cut short and forgotten once a
/// dungeon or a fight is seen. With 변경점이 있을 때만 a loading screen alone starts nothing: an answer with a different build does
/// (<see cref="Found"/>; Claude's pick: such an answer starts the N s in either mode). The tray's 스킬 정보 shows it whatever this
/// says (App). Pure; <paramref name="LoadingEnded"/> is the running timer.</summary>
public sealed record NonCombatVisibility(TimeSpan? LoadingEnded = null)
{
    public NonCombatVisibility Loaded(TimeSpan at, NonCombatSettings set) => set.OnlyChanged ? this : new(at);

    /// <summary>An armory answer brought a build different from the saved one.</summary>
    public NonCombatVisibility Found(TimeSpan at) => new(at);

    /// <summary>The panel opened by hand (tray 스킬 정보 or its hotkey) closes after the same 보이는 시간 (user, 2026-12-06: was until
    /// pressed again), counted only while it is on screen: the tray click takes the game out of front.</summary>
    public static bool HandOpenOver(TimeSpan shownFor, NonCombatSettings set) => shownFor >= TimeSpan.FromSeconds(set.AfterLoadingSeconds);

    public (bool Show, NonCombatVisibility Next) Step(NonCombatSettings set, TimeSpan now, bool inDungeon, bool inFight)
    {
        if (inDungeon || inFight) return (false, new());
        var timer = LoadingEnded is { } t && now - t < TimeSpan.FromSeconds(set.AfterLoadingSeconds) ? this : new();
        if (!set.On) return (false, timer);
        return (timer.LoadingEnded is not null, timer);
    }
}
