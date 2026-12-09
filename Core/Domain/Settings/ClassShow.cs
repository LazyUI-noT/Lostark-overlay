namespace GaugeOverlay.Core.Domain;

/// <summary>What one <see cref="ClassSettings"/> entry shows, kept per profile (<see cref="OverlayProfile.Shown"/>; user,
/// 2026-11-24, every 직업각인 setting is per profile): your boxes' groups, hidden slots, 아덴 게이지 on / off and 배치
/// (including the 아덴스킬 group and 아덴1 / 아덴2), and the party members' boxes as a whole (<see cref="Members"/>: what they
/// show, where, colours, size). Stored and applied at a profile switch like <see cref="MineLook"/>. The colours and effects of
/// your boxes are <see cref="MineLook"/>'s. Nothing here is sent to the party: the <see cref="Look"/> is read from the live values.</summary>
public sealed class ClassShow
{
    public Dictionary<SlotGroup, bool> Groups { get; set; } = Enum.GetValues<SlotGroup>().ToDictionary(g => g, _ => true);
    public HashSet<SlotId> HiddenSlots { get; set; } = [];
    public bool Gauge { get; set; } = true;
    public Dictionary<Part, Cell>? Layout { get; set; }
    public MemberProfile Members { get; set; } = new();

    public static ClassShow Of(ClassSettings c) => new()
    {
        Groups = new(c.Mine.Groups), HiddenSlots = [.. c.Mine.HiddenSlots], Gauge = c.Mine.Gauge,
        Layout = c.Mine.Layout is { } l ? new(l) : null, Members = ClassProfiles.Clone(c.Members),
    };

    /// <summary>Puts these values on <paramref name="c"/> as copies (this stays as stored).</summary>
    public void To(ClassSettings c)
    {
        var (m, f) = (c.Mine, this);
        (m.Groups, m.HiddenSlots, m.Gauge, m.Layout) = (new(f.Groups), [.. f.HiddenSlots], f.Gauge, f.Layout is { } l ? new(l) : null);
        var (from, to) = (ClassProfiles.Clone(Members), c.Members);
        (to.Groups, to.HiddenSlots, to.Gauge, to.Layout) = (from.Groups, from.HiddenSlots, from.Gauge, from.Layout);
        (to.Color, to.Colors, to.SlotColors, to.SkillsUnified) = (from.Color, from.Colors, from.SlotColors, from.SkillsUnified);
        (to.AutoDim, to.DimColors, to.SlotDimColors) = (from.AutoDim, from.DimColors, from.SlotDimColors);
        (to.Width, to.Height, to.UseMineColor, to.UseMineDisplay, to.UseMineSize) = (from.Width, from.Height, from.UseMineColor, from.UseMineDisplay, from.UseMineSize);
    }

    /// <summary>What every entry of <paramref name="classes"/> shows now, one per entry key (a null entry left out).</summary>
    public static Dictionary<string, ClassShow> Snapshot(IReadOnlyDictionary<string, ClassSettings> classes) =>
        classes.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => Of(c.Value));

    /// <summary>An older file kept the 아덴스킬 group and 아덴1 / 아덴2 per profile (<see cref="AdenShow"/>) and the rest once for all:
    /// today's values (<paramref name="classes"/>) with each entry's 아덴 part from <paramref name="aden"/>. Null: today's as they are.</summary>
    [SettingsMigration("0.29", "pre-0.29 shared class looks into each profile's shown set", Pivot = "0.31")]
    public static Dictionary<string, ClassShow> FromOlder(IReadOnlyDictionary<string, ClassSettings> classes, IReadOnlyDictionary<string, AdenShow>? aden)
    {
        var shown = Snapshot(classes);
        if (aden is null) return shown;
        foreach (var (key, show) in shown)
        {
            var a = aden.GetValueOrDefault(key, AdenShow.Default);
            show.Groups[SlotGroup.아덴스킬] = a.Group;
            foreach (var (slot, hidden) in new[] { (SlotId.아덴1, a.Hide1), (SlotId.아덴2, a.Hide2) })
                if (hidden) show.HiddenSlots.Add(slot); else show.HiddenSlots.Remove(slot);
        }
        return shown;
    }

    /// <summary>Puts <paramref name="shown"/> on the entries of <paramref name="classes"/>. An entry the profile has none for starts
    /// from the profile's 기본, else the defaults.</summary>
    public static void Apply(IReadOnlyDictionary<string, ClassSettings> classes, IReadOnlyDictionary<string, ClassShow> shown)
    {
        var template = shown.GetValueOrDefault(ClassProfiles.Template);
        foreach (var (key, c) in classes)
            if (c is not null) (shown.GetValueOrDefault(key) ?? template ?? new ClassShow()).To(c);
    }

    /// <summary>A hand-edited file: no null show, no null list, dictionary or members inside one.</summary>
    internal static Dictionary<string, ClassShow> Repaired(IReadOnlyDictionary<string, ClassShow> shown)
    {
        var result = new Dictionary<string, ClassShow>();
        foreach (var (key, show) in shown.Where(s => s.Value is not null))
        {
            show.Groups ??= [];
            show.HiddenSlots ??= [];
            show.Members ??= new();
            var m = show.Members;
            (m.Groups, m.HiddenSlots, m.Colors, m.SlotColors) = (m.Groups ?? [], m.HiddenSlots ?? [], m.Colors ?? [], m.SlotColors ?? []);
            (m.DimColors, m.SlotDimColors) = (m.DimColors ?? [], m.SlotDimColors ?? []);
            result[key] = show;
        }
        return result;
    }
}
