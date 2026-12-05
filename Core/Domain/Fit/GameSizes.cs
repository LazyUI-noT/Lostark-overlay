using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>The game's % sizes 설정 keeps: the HUD, 버프 크기 and 타겟 UI 버프 크기 (보스).</summary>
public enum GameSize { Hud, Buff, Boss }

/// <summary>값 직접 조정 (user, 2026-11-05): a size picks from the game's presets; with it on, − + step by 1% within FitAdjust's
/// ranges, as a video may show any size. Pure.</summary>
public static class GameSizes
{
    /// <summary>Its name as 설정 writes it.</summary>
    public static string Name(GameSize kind) => kind switch
    {
        GameSize.Hud => "HUD 크기",
        GameSize.Buff => "버프 크기",
        _ => "타겟 UI 버프 크기",
    };

    public static IReadOnlyList<int> Presets(GameSize kind) => kind switch
    {
        GameSize.Hud => Settings.HudSizes,
        _ => Settings.BuffSizes,
    };

    /// <summary>The whole % a size may take with 값 직접 조정.</summary>
    public static (int Min, int Max) Range(GameSize kind) => kind switch
    {
        GameSize.Hud => ((int)FitAdjust.MinHud, (int)FitAdjust.MaxHud),
        GameSize.Buff => (FitAdjust.MinBuffSize, FitAdjust.MaxBuffSize),
        GameSize.Boss => (FitAdjust.MinBoss, FitAdjust.MaxBoss),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>One − (<paramref name="direction"/> -1) or + (1): 1% when <paramref name="fine"/>, else
    /// the next preset on that side of <paramref name="value"/>; it stays put at the end.</summary>
    public static int Step(GameSize kind, int value, int direction, bool fine)
    {
        if (fine)
        {
            var (min, max) = Range(kind);
            return Math.Clamp(value + direction, min, max);
        }
        var presets = Presets(kind);
        return direction > 0 ? presets.Where(p => p > value).DefaultIfEmpty(value).Min() : presets.Where(p => p < value).DefaultIfEmpty(value).Max();
    }

    /// <summary>The preset nearest <paramref name="value"/>, the smaller on a tie.</summary>
    public static int Snap(GameSize kind, int value) => Presets(kind).OrderBy(p => Math.Abs(p - value)).ThenBy(p => p).First();

    /// <summary>What a combo box lists: the presets, and the current value when it is none of them (set by 위치 조정 or 값 직접 조정).</summary>
    public static List<int> Offered(GameSize kind, int value) => [.. Presets(kind).Append(value).Distinct().Order()];
}
