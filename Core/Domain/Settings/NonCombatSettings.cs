namespace GaugeOverlay.Core.Domain;

/// <summary>캐릭 정보 오버레이 (was 비전투 오버레이; noncombat-overlay.plan.md, user 2026-12-06): one panel with the character's
/// 전투력, its 변경점 and its skills' 스킬 정보 numbers, shown outside dungeons N s after a loading screen, and wherever the user
/// opens it (tray 스킬 정보 or its hotkey; the old centred popup is gone). One for all (정보 캔버스 is global). Skills are picked
/// by kind only (user, 2026-12-06: the bar's keys can't be matched to the API's skills reliably, so the per-skill picker drawn as
/// the bar was removed; older files' "Skills" and "Known" are ignored). Defaults: off, every kind, every field, 5 s.</summary>
public sealed class NonCombatSettings : IWindowPlace
{
    public bool On { get; set; } = true;

    /// <summary>표시할 스킬 by kind: 일반 스킬, 초각성 스킬, 각성기 (off: that kind isn't listed).</summary>
    public bool Normal { get; set; } = true;
    public bool Hyper { get; set; } = true;
    public bool Awakening { get; set; } = true;

    /// <summary>변경점이 있을 때만 (user, 2026-12-06): a loading screen alone doesn't show the panel; an answer whose build differs
    /// from the saved one does, for the same N s.</summary>
    public bool OnlyChanged { get; set; }

    public bool Tripods { get; set; } = true;
    public bool Cooldown { get; set; } = true;
    public bool Stagger { get; set; } = true;

    /// <summary>소모: mana, and 기력 / 충격 / 배터리 where the API names them.</summary>
    public bool Cost { get; set; } = true;

    /// <summary>보이는 시간 (was 로딩 후 시간; user, 2026-12-06): after a loading screen or a found change, and when opened by hand.
    /// The saved name stays for older files.</summary>
    public const int MinSeconds = 1, MaxSeconds = 60;
    int _seconds = 5;
    public int AfterLoadingSeconds { get => _seconds; set => _seconds = Math.Clamp(value, MinSeconds, MaxSeconds); }

    /// <summary>The panel's spot (NaN: the default spot until placed) and its text size (<see cref="Width"/>, a scale; Height unused).</summary>
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    public double Width { get; set; } = 1.0;
    public double Height { get; set; } = 1.0;

    public const double MinScale = 0.5, MaxScale = 2;

    /// <summary>불투명도 (user, 2026-12-17): one for all, like the panel; 1 in an older file.</summary>
    public double Opacity { get; set; } = 1.0;

    /// <summary>A kind of skill is listed: SkillType 0 일반, 1 초각성 스킬, 100 각성기; others (초각성기, 아덴) never.</summary>
    public bool Shows(int skillType) => skillType switch
    {
        0 => Normal,
        Data.ApiSkill.HyperSkill => Hyper,
        Data.ApiSkill.Awakening => Awakening,
        _ => false,
    };

    /// <summary>A separate copy (older files' 프로필 entries).</summary>
    public NonCombatSettings Copy() => (NonCombatSettings)MemberwiseClone();

    /// <summary>Hand edits back into range (SettingsStore.Normalize).</summary>
    public void Clamp()
    {
        Width = double.IsFinite(Width) ? Math.Clamp(Width, MinScale, MaxScale) : 1;
        Height = double.IsFinite(Height) ? Math.Clamp(Height, MinScale, MaxScale) : 1;
        AfterLoadingSeconds = AfterLoadingSeconds;   // the setter clamps
        Opacity = Settings.ClampOpacity(Opacity);
    }
}
