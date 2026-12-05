namespace GaugeOverlay.Core.Domain;

/// <summary>The skill boxes' 색과 효과 of one <see cref="ClassSettings"/> entry (yours, <see cref="ClassSettings.Mine"/>), kept per
/// profile (<see cref="OverlayProfile.Appearance"/>; user, 2026-11-24): the colours (the 복사 page's 색), the effects
/// (<see cref="MineProfile.CopyEffects"/>) and 쿨 진행 표시 / 남은 쿨. What a class shows (groups, hidden slots, layout, 아덴
/// gauge) and the party members' boxes are per profile too (<see cref="ClassShow"/>). Nothing here is sent to the party as such: the
/// <see cref="Look"/> a member sends is read from the live values.</summary>
public sealed class MineLook
{
    public ColorSource Color { get; set; }
    public Dictionary<SlotGroup, string> Colors { get; set; } = [];
    public Dictionary<SlotId, string> SlotColors { get; set; } = [];
    public bool? SkillsUnified { get; set; }
    public bool AutoDim { get; set; } = true;
    public Dictionary<SlotGroup, string> DimColors { get; set; } = [];
    public Dictionary<SlotId, string> SlotDimColors { get; set; } = [];
    public HashSet<SlotGroup> NoShine { get; set; } = [];
    public HashSet<SlotGroup> Pulse { get; set; } = [];
    public Dictionary<SlotGroup, ReadyGlowStyle> PulseStyle { get; set; } = [];
    public Dictionary<SlotGroup, string> PulseColor { get; set; } = [];
    public bool CustomGlow { get; set; }
    public Dictionary<SlotId, string> SlotPulseColors { get; set; } = [];
    public HashSet<SlotGroup> ReadyCount { get; set; } = [];
    public Dictionary<SlotId, bool> SlotReadyCount { get; set; } = [];
    public HashSet<SlotGroup> HeldCount { get; set; } = [];
    public Dictionary<SlotId, bool> SlotHeldCount { get; set; } = [];
    public HashSet<SlotGroup> Icons { get; set; } = [];
    public Dictionary<SlotId, bool> SlotShine { get; set; } = [];
    public Dictionary<SlotId, bool> SlotPulse { get; set; } = [];
    public HashSet<SlotGroup> EndFlash { get; set; } = [];
    public Dictionary<SlotId, bool> SlotEndFlash { get; set; } = [];
    public HashSet<SlotGroup> HideOnCooldown { get; set; } = [];
    public Dictionary<SlotId, bool> SlotHideOnCooldown { get; set; } = [];
    public HashSet<SlotId> KeyLetters { get; set; } = [];
    public CooldownStyle CooldownStyle { get; set; } = CooldownStyle.Sweep;
    public FillFrom FillFrom { get; set; } = FillFrom.Bottom;
    public bool ShowTimer { get; set; } = true;

    /// <summary>A copy of <paramref name="m"/>'s values (later edits leave it).</summary>
    public static MineLook Of(MineProfile m) => new()
    {
        Color = m.Color, Colors = new(m.Colors), SlotColors = new(m.SlotColors), SkillsUnified = m.SkillsUnified,
        AutoDim = m.AutoDim, DimColors = new(m.DimColors), SlotDimColors = new(m.SlotDimColors),
        NoShine = [.. m.NoShine], Pulse = [.. m.Pulse], PulseStyle = new(m.PulseStyle), PulseColor = new(m.PulseColor),
        CustomGlow = m.CustomGlow, SlotPulseColors = new(m.SlotPulseColors),
        ReadyCount = [.. m.ReadyCount], SlotReadyCount = new(m.SlotReadyCount), HeldCount = [.. m.HeldCount], SlotHeldCount = new(m.SlotHeldCount),
        Icons = [.. m.Icons], SlotShine = new(m.SlotShine), SlotPulse = new(m.SlotPulse), EndFlash = [.. m.EndFlash], SlotEndFlash = new(m.SlotEndFlash),
        HideOnCooldown = [.. m.HideOnCooldown], SlotHideOnCooldown = new(m.SlotHideOnCooldown), KeyLetters = [.. m.KeyLetters],
        CooldownStyle = m.CooldownStyle, FillFrom = m.FillFrom, ShowTimer = m.ShowTimer,
    };

    /// <summary>Puts these values on <paramref name="m"/> as copies (this stays as stored).</summary>
    public void To(MineProfile m)
    {
        var c = Of(this);
        (m.Color, m.Colors, m.SlotColors, m.SkillsUnified) = (c.Color, c.Colors, c.SlotColors, c.SkillsUnified);
        (m.AutoDim, m.DimColors, m.SlotDimColors) = (c.AutoDim, c.DimColors, c.SlotDimColors);
        (m.NoShine, m.Pulse, m.PulseStyle, m.PulseColor, m.CustomGlow, m.SlotPulseColors) = (c.NoShine, c.Pulse, c.PulseStyle, c.PulseColor, c.CustomGlow, c.SlotPulseColors);
        (m.ReadyCount, m.SlotReadyCount, m.HeldCount, m.SlotHeldCount) = (c.ReadyCount, c.SlotReadyCount, c.HeldCount, c.SlotHeldCount);
        (m.Icons, m.SlotShine, m.SlotPulse, m.EndFlash, m.SlotEndFlash) = (c.Icons, c.SlotShine, c.SlotPulse, c.EndFlash, c.SlotEndFlash);
        (m.HideOnCooldown, m.SlotHideOnCooldown, m.KeyLetters) = (c.HideOnCooldown, c.SlotHideOnCooldown, c.KeyLetters);
        (m.CooldownStyle, m.FillFrom, m.ShowTimer) = (c.CooldownStyle, c.FillFrom, c.ShowTimer);
    }

    private static MineLook Of(MineLook l) => new()
    {
        Color = l.Color, Colors = new(l.Colors), SlotColors = new(l.SlotColors), SkillsUnified = l.SkillsUnified,
        AutoDim = l.AutoDim, DimColors = new(l.DimColors), SlotDimColors = new(l.SlotDimColors),
        NoShine = [.. l.NoShine], Pulse = [.. l.Pulse], PulseStyle = new(l.PulseStyle), PulseColor = new(l.PulseColor),
        CustomGlow = l.CustomGlow, SlotPulseColors = new(l.SlotPulseColors),
        ReadyCount = [.. l.ReadyCount], SlotReadyCount = new(l.SlotReadyCount), HeldCount = [.. l.HeldCount], SlotHeldCount = new(l.SlotHeldCount),
        Icons = [.. l.Icons], SlotShine = new(l.SlotShine), SlotPulse = new(l.SlotPulse), EndFlash = [.. l.EndFlash], SlotEndFlash = new(l.SlotEndFlash),
        HideOnCooldown = [.. l.HideOnCooldown], SlotHideOnCooldown = new(l.SlotHideOnCooldown), KeyLetters = [.. l.KeyLetters],
        CooldownStyle = l.CooldownStyle, FillFrom = l.FillFrom, ShowTimer = l.ShowTimer,
    };

    /// <summary>What every entry of <paramref name="classes"/> shows now, one look per entry key (a null entry left out).</summary>
    public static Dictionary<string, MineLook> Snapshot(IReadOnlyDictionary<string, ClassSettings> classes) =>
        classes.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => Of(c.Value.Mine));

    /// <summary>Puts <paramref name="looks"/> on the entries of <paramref name="classes"/>. An entry the profile has no look for
    /// (made 개별 in another profile since) starts from the profile's 기본 look, else the defaults.</summary>
    public static void Apply(IReadOnlyDictionary<string, ClassSettings> classes, IReadOnlyDictionary<string, MineLook> looks)
    {
        var template = looks.GetValueOrDefault(ClassProfiles.Template);
        foreach (var (key, c) in classes)
            if (c is not null) (looks.GetValueOrDefault(key) ?? template ?? new MineLook()).To(c.Mine);
    }

    /// <summary>A hand-edited file: <paramref name="looks"/> without a null look, and a null list or dictionary inside one empty.</summary>
    internal static Dictionary<string, MineLook> Repaired(IReadOnlyDictionary<string, MineLook> looks)   // a hand-edited file can hold a null: checked below, though the type says none
    {
        var result = new Dictionary<string, MineLook>();
        foreach (var (key, look) in looks.Where(l => l.Value is not null))
        {
            foreach (var p in typeof(MineLook).GetProperties().Where(p => p.PropertyType.IsClass && p.GetValue(look) is null))
                p.SetValue(look, Activator.CreateInstance(p.PropertyType));
            result[key] = look;
        }
        return result;
    }
}
