namespace GaugeOverlay.Core.Domain;

/// <summary>표시 방식: the bar (6 s, then 24 s, blinking full while ready), or the game's icons (Judgment.Icon).</summary>
public enum JudgmentDisplay { Bar, ReadyIcon }

/// <summary>설정 → 기타 → 단심 (user, 2026-10-13): on per "클래스 · 직업각인" (off by default; nothing is read for it then),
/// how it is read, and its own window (<see cref="IWindowPlace"/>: NaN = next to the overlay until first placed).</summary>
public sealed class JudgmentSettings : IWindowPlace
{
    /// <summary>The characters (<see cref="Settings.CharacterKey"/>) it is on for; read through <see cref="On"/>.</summary>
    public HashSet<string> Characters { get; set; } = [];
    /// <summary>단심 창 표시 안 함 (user, 2026-12-02): the characters whose window is hidden while 단심 is still read; read through
    /// <see cref="Shown"/>. Empty in an older file.</summary>
    public HashSet<string> Hidden { get; set; } = [];

    public bool Shown(string? key) => key is null || Hidden?.Contains(key) != true;

    public void SetShown(string key, bool shown)
    {
        Hidden ??= [];
        if (shown) Hidden.Remove(key);
        else Hidden.Add(key);
    }
    public JudgmentDisplay Display { get; set; } = JudgmentDisplay.ReadyIcon;
    /// <summary>세로: the bar stands upright and drains downward, as the buff bars' 세로.</summary>
    public bool Side { get; set; }
    /// <summary>비었을 때 숨기기: the bar disappears while 심판 is ready (nothing to count).</summary>
    public bool HideWhenEmpty { get; set; }
    /// <summary>The bar's 심판 part, and its cooldown part unless <see cref="OneColor"/> (then a dim <see cref="Color"/>).</summary>
    public string Color { get; set; } = "#3FA9F5";
    public string CooldownColor { get; set; } = "#8A93A3";
    public bool OneColor { get; set; }
    /// <summary>시간 표시: seconds left on the bar (심판's, then to ready).</summary>
    public bool ShowLabel { get; set; } = true;
    /// <summary>불투명도, 0.2–1.</summary>
    public double Opacity { get; set; } = 1;
    /// <summary>자동 (user, 2026-11-18): the 단심 창 only in a raid, and 단심 read only there, as the buff bars'
    /// <see cref="BuffSettings.RaidOnly"/>.</summary>
    public bool RaidOnly { get; set; } = true;

    public bool OutOfRaid(bool inDungeon) => RaidOnly && !inDungeon;

    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    public double Width { get; set; } = 0.65;
    public double Height { get; set; } = 0.91;

    public const double MinOpacity = 0.1;

    /// <summary>A separate copy (프로필 keeps one each).</summary>
    public JudgmentSettings Copy()
    {
        var copy = (JudgmentSettings)MemberwiseClone();
        copy.Characters = [.. Characters];
        copy.Hidden = [.. Hidden ?? []];
        return copy;
    }

    /// <summary>Hand edits back into range (SettingsStore.Normalize).</summary>
    public void Clamp()
    {
        Characters ??= [];
        Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, MinOpacity, 1) : 1;
    }

    public bool On(string? characterKey) => characterKey is not null && Characters.Contains(characterKey);

    public void Set(string characterKey, bool on)
    {
        if (on) Characters.Add(characterKey); else Characters.Remove(characterKey);
    }
}
