using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>When and where the overlay's meter reads, on the step's view (step-view refactor; the engine's MeterRects keeps the
/// switch, the panel spot and the dungeon panel): the 전분 panel and the boss HP once a second, the HP alone in between at its
/// own pace (Config.BossHpEvery: 보스 체력 읽기 주기, 0.5 s unless the user turns the dial, so the last HP before the bar
/// goes is fresh: a kill reads as one under 500억, FightRecorder), and the whole game area when a 전분 search is due. Pure.</summary>
public static class MeterAreas
{
    /// <summary>전분 updates once a second; the whole-area search runs at most every <see cref="SearchEvery"/>.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(1), SearchEvery = TimeSpan.FromSeconds(3);

    /// <summary>A full read is due: the 전분 panel with the HP, every <see cref="Every"/> since <paramref name="last"/>.</summary>
    public static bool Full(in StepView v, TimeSpan last) => StepDue.Elapsed(v.Due, last, Every);

    /// <summary>The meter reads nothing while the HUD is voted hidden: a cutscene or loading screen hides the boss bar and 전분
    /// with it (user, 2026-12-03: the boss HP read ran on through them). The engine still steps the meter once a second as a read
    /// that found nothing, so its hold and clear go as before. An HUD not voted yet reads as before. The raid reads
    /// (<see cref="RaidReadPlan.Areas"/>) and 암수 (<see cref="Amsu.Watched"/>) pause on it too.</summary>
    public static bool Paused(in StepView v) => v.HudVisible == false;

    /// <summary>The boss bar's text row for the HP (<see cref="Geometry.BossTextRow"/>, wherever 21:9 or the HUD puts it): on a
    /// full read, else every <paramref name="every"/> (the dial, faster in the 그림자 gimmick) since <paramref name="last"/>;
    /// never while <see cref="Paused"/>.</summary>
    public static PixelRect? Hp(in StepView v, bool full, TimeSpan last, TimeSpan every) =>
        !Paused(v) && (full || StepDue.Elapsed(v.Due, last, every)) ? Geometry.BossTextRow(v.Vp, v.Fit!) : null;

    /// <summary>The whole game area when a search for the 전분 panel is due (<see cref="PanelSearch.Due"/>: no spot, or one that
    /// stopped reading while in a dungeon, <paramref name="dungeonRead"/> or a boss bar lately) and <see cref="SearchEvery"/> has
    /// passed since <paramref name="last"/>; else null. Never while the HUD is voted hidden (a cutscene or loading screen hides
    /// 전분 too; user, 2026-12-03: it was searched every 3 s through them) or in non-raid content that has no 전분 panel
    /// (<paramref name="noMeter"/>: 천상, 지옥, 나락, 카던); an HUD not voted yet doesn't stop it.</summary>
    public static PixelRect? Search(in StepView v, bool hasSpot, int misses, bool dungeonRead, TimeSpan last, bool noMeter = false) =>
        !noMeter && !Paused(v) && PanelSearch.Due(hasSpot, misses, v.Presence.BossSeen, dungeonRead || v.InDungeon, v.Due) && StepDue.Elapsed(v.Due, last, SearchEvery)
            ? new PixelRect(v.Vp.X, v.Vp.Y, v.Vp.Width, v.Vp.Height) : null;
}
