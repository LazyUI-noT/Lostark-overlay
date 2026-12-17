using System.Text.Json;
using System.Text.Json.Serialization;

namespace GaugeOverlay.Core.Domain;

/// <summary>A window's spot (Left/Top in DIP, NaN = the default spot) and box scale.</summary>
public sealed class WindowPlace : IWindowPlace
{
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    public double Width { get; set; } = 1.0;
    public double Height { get; set; } = 1.0;

    internal static WindowPlace Of(IWindowPlace p) => new() { Left = p.Left, Top = p.Top, Width = p.Width, Height = p.Height, At = p.At };
    internal void To(IWindowPlace p) => (p.Left, p.Top, p.Width, p.Height, p.At) = (Left, Top, Width, Height, At);
}

/// <summary>One buff bar's 두께 and 길이 (<see cref="BuffIndicator"/>).</summary>
public sealed class BarSize
{
    public double Thickness { get; set; } = 1;
    public double Length { get; set; } = 1;
}

/// <summary>A look 모든 프로필에 적용 copies into every profile (<see cref="Settings.ApplyLookToAll"/>): window spots and sizes are
/// never copied. What each covers, as the 설정 page says it: <see cref="WindowCopy.Covers"/>; the properties:
/// <see cref="ProfileEntry.Looks"/>.</summary>
public enum LookGroup { 판, 스킬칸, 게이지, 버프막대, 미터기, 암수, 단심, 디버프, 줄수창 }

/// <summary>프로필 1–5 (user, 2026-11-13: everything on screen, not only spots): the screenshot it was set up on
/// (<see cref="Shot"/>), every window's spot and size, and every look (<see cref="ProfileEntry"/>), so a different in-game
/// situation (another HUD spot, a bright or dark map) is one switch away. Not in it: reads, the class's skill choices and box
/// style, per-character on/off, party and data. A new profile holds the defaults.</summary>
public sealed class OverlayProfile : ProfileEntry
{
    public const int Count = 5;

    /// <summary>0.22's spot and size per 직업각인: here a mirror of each <see cref="Classes"/> entry's window, so 0.22 opening
    /// a 0.23 file keeps them (read by <see cref="Migrate"/> only).</summary>
    /// <remarks>ponytail: kept for the downgrade; drop once 0.22 is out of use.</remarks>
    public Dictionary<string, WindowPlace> SubclassPlaces { get; set; } = [];

    public bool PartyTogether { get; set; }
    public double BoundPartyLeft { get; set; } = double.NaN;
    public double BoundPartyTop { get; set; } = double.NaN;
    public WindowAnchor? BoundPartyAt { get; set; }
    public string PartyPlateColor { get; set; } = OverlaySettings.DefaultPlate;
    /// <summary>Each party slot window's spot (only Left/Top are used).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public List<WindowPlace> PartySlots { get; set; } = [];

    /// <summary>Which of the 5 shared image slots (0–4) this profile shows (<see cref="Settings.SlotAreas"/> holds each one's
    /// area). Two profiles may show the same one. Nothing here travels to party members.</summary>
    public int ShotSlot { get; set; }

    /// <summary>Read only to upgrade a file from before the slots (<see cref="Data.SettingsStore"/> moves it to
    /// <see cref="Settings.SlotAreas"/> and nulls it, so it is not written again).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PixelRect? Shot { get; set; }

    /// <summary>Each 클래스 · 직업각인's own places and looks in this profile (<see cref="Settings.CharacterKey"/>); a class not
    /// here draws the shared ones (this profile's own, which 0.22 reads). Null in a 0.22 file (<see cref="Migrate"/>).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, ProfileEntry>? Classes { get; set; }

    /// <summary>클래스 전용: this profile's 아덴 게이지 bars per <see cref="Data.GaugeBar.Key"/>. The active profile's live in
    /// <see cref="Settings.GaugeBars"/> (stored here at a profile switch). Null in a 0.22 file (<see cref="Migrate"/>).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, GaugeBarSettings>? GaugeBars { get; set; }

    /// <summary>Read only to upgrade an older file, which kept the 아덴스킬 group and 아덴1 / 아덴2 per profile here: <see cref="Migrate"/>
    /// moves them into <see cref="Shown"/> and nulls it, so it is not written again.</summary>
    /// <remarks>ponytail: drop once no file from before 0.29 is left.</remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, AdenShow>? Aden { get; set; }

    /// <summary>What each <see cref="Settings.Classes"/> key shows in this profile (<see cref="ClassShow"/>: groups, hidden slots,
    /// 아덴 게이지, 배치, the party members' boxes), stored at a profile switch (user, 2026-11-24). Null in an older file: today's
    /// go into every profile (<see cref="Migrate"/>).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, ClassShow>? Shown { get; set; }

    /// <summary>서포터 창 표시 per "클래스 · 직업각인" in this profile (<see cref="SupportHpSettings.Modes"/> while it is the active
    /// one). Null in an older file: today's go into every profile.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, SupportHpMode>? SupportModes { get; set; }

    /// <summary>The buff bars hidden per <see cref="Settings.CharacterWindows"/> key in this profile (user, 2026-12-02,
    /// meter-profile.plan.md); the active profile's are live in <see cref="CharacterWindows.Buffs"/>, stored here at a profile
    /// switch. Null in an older file: today's go into every profile. A hidden bar is still read.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, HashSet<BuffKind>>? HiddenBuffs { get; set; }

    /// <summary>스킬 사용 횟수 per <see cref="Settings.CharacterWindows"/> key in this profile (user, 2026-12-02); the active profile's
    /// are live in <see cref="CharacterWindows"/>. The timeline's skill stays one for all. Null in an older file: today's.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, MeterSkillPick>? MeterSkills { get; set; }

    /// <summary>The skill boxes' 색과 효과 per <see cref="Settings.Classes"/> key (<see cref="MineLook"/>), stored here at a profile
    /// switch (user, 2026-11-24: per profile, not per 직업각인 across all profiles). Null in an older file: today's go into every
    /// profile (<see cref="Migrate"/>).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Dictionary<string, MineLook>? Appearance { get; set; }

    /// <summary>The 표시 options kept per profile (<see cref="ProfileShows"/>); null in an older file: today's.</summary>
    public ProfileShows? Shows { get; set; }

    /// <summary>프로필 모두 적용 (<see cref="ProfileSync"/>); null: off (an older file too).</summary>
    public ProfileSync? Sync { get; set; }

    /// <summary><paramref name="key"/>'s entry, the shared one where it has none (or <paramref name="key"/> is null).</summary>
    public ProfileEntry EntryOf(string? key) => key is not null && Classes?.TryGetValue(key, out var e) == true ? e : this;

    /// <summary>Takes the places and looks now in <paramref name="s"/> as <paramref name="key"/>'s (null = the shared ones);
    /// the screenshot is kept. A class whose values are the shared ones keeps no entry, so it follows later shared changes.</summary>
    public void Keep(string? key, Settings s)
    {
        KeepParty(s);
        if (key is null) { CaptureFrom(s); ShareProfileWide(); return; }
        var entry = new ProfileEntry();
        entry.CaptureFrom(s);
        TakeProfileWide(entry);
        ShareProfileWide();
        Classes ??= [];
        if (SameAsShared(entry))
        {
            Classes.Remove(key);
            SubclassPlaces.Remove(key);
        }
        else (Classes[key], SubclassPlaces[key]) = (entry, WindowPlace.Of(entry.Overlay));
    }

    /// <summary><see cref="Keep"/> from 설정's copy (<see cref="Settings.EditTarget"/>): the party windows and 버프 막대 are
    /// taken from <paramref name="live"/>, never the copy's older ones.</summary>
    internal void KeepEdit(string? key, Settings edited, Settings live)
    {
        var buffs = new ProfileEntry();
        buffs.CaptureFrom(live);
        Keep(key, edited);
        KeepParty(live);
        TakeProfileWide(buffs);
        ShareProfileWide();
    }

    bool SameAsShared(ProfileEntry entry) =>
        JsonSerializer.SerializeToUtf8Bytes(entry, Compact).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes<ProfileEntry>(this, Compact));

    /// <summary>The file's options without indenting: <see cref="Keep"/> compares on every class change.</summary>
    static readonly JsonSerializerOptions Compact = new(Data.SettingsStore.Json) { WriteIndented = false };

    void KeepParty(Settings s)
    {
        (PartyTogether, BoundPartyLeft, BoundPartyTop, BoundPartyAt, PartyPlateColor) = (s.Party.Together, s.Party.Left, s.Party.Top, s.Party.At, s.Party.PlateColor);
        PartySlots = [.. s.Party.ShowOthersBySlot.Select(d => new WindowPlace { Left = d.Left, Top = d.Top, At = d.At })];
        Shows = ProfileShows.Of(s);   // with the party windows: KeepEdit takes them from the live settings, never 설정's copy
    }


    /// <summary>After a load: the 게이지 bars, the 아덴 part, 서포터 표시 and the looks filled from an older file's shared values,
    /// hand-edited null entries dropped, every entry filled. Idempotent. (A 0.22 file's subclass spots were converted here until
    /// 0.29: expired, status/decisions/process.md "Code audit".)</summary>
    internal void Repair(Settings s, bool active = false)
    {
        s.Meter.SettleRows(s.Buffs.Of(BuffKind.낙인).Visible);   // before Shows is filled from it
        Classes ??= [];
        GaugeBars ??= CloneBars(s.GaugeBars);
        Shown = ClassShow.Repaired(Shown ?? ClassShow.FromOlder(s.Classes, active ? null : Aden));   // the active profile's stored 아덴 part may be older than the live one
        Aden = null;
        SupportModes = new(SupportModes ?? s.SupportHp.Modes ?? []);
        // The active profile's are the live ones (an older version may have changed them); a hand-edited null is dropped.
        HiddenBuffs = active || HiddenBuffs is null ? s.HiddenBuffsNow() : HiddenBuffs.Where(h => h.Value is { Count: > 0 }).ToDictionary(h => h.Key, h => h.Value);
        MeterSkills = active || MeterSkills is null ? s.MeterSkillsNow() : MeterSkills.Where(m => m.Value is not null).ToDictionary(m => m.Key, m => m.Value);
        Appearance = MineLook.Repaired(Appearance ?? MineLook.Snapshot(s.Classes)!);
        // An older file (before 2e): every profile takes today's one-for-all values; the active one's are the live ones.
        Shows = active || Shows is null ? ProfileShows.Of(s) : Shows with
        {
            ShadowHpOff = Shows.ShadowHpOff ?? [],
            Phases = (Shows.Phases ?? new()).Normalize(),
            MeterBuffRows = Shows.MeterBuffRows ?? [.. s.Meter.BuffRows!],
            BossHpOpacity = Settings.ClampOpacity(Shows.BossHpOpacity ?? s.Raids.BossHpOpacity),
            ShadowHpOpacity = Settings.ClampOpacity(Shows.ShadowHpOpacity ?? s.Raids.ShadowHpOpacity),
        };   // an older file: today's, a hand edit repaired
        foreach (var (key, e) in Classes.ToList())
            if (e is null) Classes.Remove(key); else e.Fill(s);
        ShareProfileWide();   // a file from before 버프 막대 / 줄 수 창 / 디버프 숨김 were one per profile: the shared one's (the live, played class's wins at the next keep)
    }

    /// <summary>버프 막대, the 줄 수 창 and 디버프 숨김 are one per profile (<see cref="ProfileEntry.TakeProfileWide"/>): every class
    /// entry holds the shared entry's, so whatever reads an entry (apply, 복사, the split migration) sees the profile's.</summary>
    internal void ShareProfileWide()
    {
        foreach (var e in Classes?.Values ?? Enumerable.Empty<ProfileEntry>()) e.TakeProfileWide(this);
    }

    internal static ProfileEntry CloneEntry(ProfileEntry e) => Clone(e);

    /// <summary>Sets <paramref name="key"/>'s entry and the 0.22 mirror of its window spot.</summary>
    internal void PutEntry(string key, ProfileEntry entry)
    {
        Classes ??= [];
        (Classes[key], SubclassPlaces[key]) = (entry, WindowPlace.Of(entry.Overlay));
    }

    internal static ProfileEntry Clone(ProfileEntry e) =>
        JsonSerializer.Deserialize<ProfileEntry>(JsonSerializer.SerializeToUtf8Bytes(e, Data.SettingsStore.Json), Data.SettingsStore.Json)!;

    internal static Dictionary<string, GaugeBarSettings> CloneBars(Dictionary<string, GaugeBarSettings> bars) =>
        JsonSerializer.Deserialize<Dictionary<string, GaugeBarSettings>>(JsonSerializer.SerializeToUtf8Bytes(bars, Data.SettingsStore.Json), Data.SettingsStore.Json)!;

    /// <summary>The shared entry and every class's (what a look applied to all reaches).</summary>
    internal IEnumerable<ProfileEntry> Entries() => Classes is null ? [this] : [this, .. Classes.Values];

    /// <summary>Puts <paramref name="key"/>'s places and looks and the party windows into <paramref name="s"/>.</summary>
    public void Apply(string? key, Settings s)
    {
        EntryOf(key).ApplyTo(s);
        (s.Party.Together, s.Party.Left, s.Party.Top, s.Party.At, s.Party.PlateColor) = (PartyTogether, BoundPartyLeft, BoundPartyTop, BoundPartyAt, PartyPlateColor);
        Shows?.To(s);
        for (int i = 0; i < s.Party.ShowOthersBySlot.Count; i++)
        {
            var at = i < PartySlots.Count ? PartySlots[i] : new WindowPlace();
            (s.Party.ShowOthersBySlot[i].Left, s.Party.ShowOthersBySlot[i].Top, s.Party.ShowOthersBySlot[i].At) = (at.Left, at.Top, at.At);
        }
    }
}

/// <summary>The skill boxes' look kept per 배치: 칸 투명도, the gold edge, the 각성기 changed colour and the ready count's
/// colour, and 스킬 칸 표시 (<see cref="OverlaySettings.SkillRead"/>). The boxes' colours, glow and cooldown style are <see cref="MineLook"/>'s.</summary>
public sealed record BoxLooks(double BoxOpacity, string GoldColor, double GoldThickness, string AwakeningChangedColor, string ReadyCountColor,
    bool CloseGaps = true, string? SlotOrder = null, string? BarOrder = null, string? DockOrder = null, bool? FreePlacement = null, bool? SkillRead = null,
    double? TimerFont = null)
{
    public static BoxLooks Of(OverlaySettings o) =>
        new(o.BoxOpacity, o.GoldColor, o.GoldThickness, o.AwakeningChangedColor, o.ReadyCountColor, o.CloseGaps, o.SlotOrder, o.BarOrder, o.DockOrder,
            o.FreePlacement, o.SkillRead, o.TimerFont);

    public void To(OverlaySettings o)
    {
        (o.BoxOpacity, o.GoldColor, o.GoldThickness, o.AwakeningChangedColor, o.ReadyCountColor, o.CloseGaps) = (BoxOpacity, GoldColor, GoldThickness, AwakeningChangedColor, ReadyCountColor, CloseGaps);
        (o.SlotOrder, o.BarOrder, o.DockOrder, o.FreePlacement) = (SlotOrder, BarOrder, DockOrder, FreePlacement);
        if (TimerFont is { } font && double.IsFinite(font)) o.TimerFont = font;   // 쿨 숫자 크기, per 직업각인 since 2f; null in an older file
        // SkillRead is never put on: 스킬창 읽기 is one for all since 2026-12-02 (scope-list.plan.md 2a). Of still writes it, so an older
        // version opening the file reads the live value.
    }
}

/// <summary>The gauge's look kept per 배치: fill and empty colours, 투명도. Splits, section colours and glow are the
/// class's (<see cref="Settings.GaugeBars"/>); <see cref="GaugeStyle.ReadMode"/> is a read setting.</summary>
public sealed record GaugeLooks(string Fill, string Empty, double Opacity)
{
    public static GaugeLooks Of(GaugeStyle g) => new(g.Fill, g.Empty, g.Opacity);

    public void To(GaugeStyle g) => (g.Fill, g.Empty, g.Opacity) = (Fill, Empty, Opacity);
}

/// <summary>The buff bars' look kept per 배치: 줄어듦, 비었을 때 숨기기, and each bar's colour, 시간 표시 and 깜빡임. Their
/// 표시 (on / 자동 / off) isn't in it: that stays per character. <paramref name="Opacity"/>: the five bars' one 불투명도
/// (<see cref="BuffSettings.Opacity"/>, user 2026-12-17); 1 in an older file.</summary>
public sealed record BuffLooks(bool Drain, bool HideWhenEmpty, Dictionary<BuffKind, BuffBarLook> Bars, double Opacity = 1.0)
{
    public static BuffLooks Of(BuffSettings b) => new(b.Drain, b.HideWhenEmpty,
        b.Indicators.ToDictionary(i => i.Key, i => new BuffBarLook(i.Value.Color, i.Value.ShowLabel, i.Value.EndFlash)), b.Opacity);

    public void To(BuffSettings b)
    {
        (b.Drain, b.HideWhenEmpty, b.Opacity) = (Drain, HideWhenEmpty, Opacity);
        var defaults = new BuffSettings();
        foreach (var kind in Enum.GetValues<BuffKind>())
        {
            if (!Bars.ContainsKey(kind) && !b.Indicators.ContainsKey(kind)) continue;   // stays default
            var look = Bars.GetValueOrDefault(kind) ?? BuffBarLook.Of(defaults.Of(kind));
            var bar = b.Edit(kind);
            (bar.Color, bar.ShowLabel, bar.EndFlash) = (look.Color, look.ShowLabel, look.EndFlash);
        }
    }
}

public sealed record BuffBarLook(string Color, bool ShowLabel, bool? EndFlash)
{
    public static BuffBarLook Of(BuffIndicator i) => new(i.Color, i.ShowLabel, i.EndFlash);
}

/// <summary>The meter window's look kept per 배치: 표시 방식, the graph, row colours, background, 투명도.</summary>
/// <remarks><paramref name="Show"/>: 켜기 or 표시 안 함 (<see cref="MeterSettings.Show"/>) per 직업각인 in the profile (user, 2026-12-02,
/// meter-profile.plan.md); 끄기 stays one for all. Null in an older file: today's (<see cref="ProfileEntry.Fill"/>).</remarks>
public sealed record MeterLooks(MeterLook Look, bool Graph, string? My, string? Dealer, string? Support, string? Other, string Background, double Opacity, bool? Show = null)
{
    public static MeterLooks Of(MeterSettings m) => new(m.Look, m.Graph, m.MyColor, m.DealerColor, m.SupportColor, m.OtherColor, m.Background, m.Opacity, m.Show);

    public void To(MeterSettings m)
    {
        (m.Look, m.Graph, m.MyColor, m.DealerColor, m.SupportColor, m.OtherColor, m.Background, m.Opacity) = (Look, Graph, My, Dealer, Support, Other, Background, Opacity);
        if (Show is { } show) m.Show = show;
    }
}

/// <summary>스킬 사용 횟수 for one 직업각인 in a profile (<see cref="OverlayProfile.MeterSkills"/>): the skill, its name and
/// 그래프 범위 따라 세기 (null: today's one for all).</summary>
public sealed record MeterSkillPick(SlotId? Skill, string? Name, bool? FollowsRange);

/// <summary>The 줄 수 창's look kept per profile: 배경 색, 불투명도.</summary>
public sealed record RaidLooks(string Background, double Opacity)
{
    public static RaidLooks Of(RaidSettings r) => new(r.Background, r.Opacity);

    public void To(RaidSettings r) => (r.Background, r.Opacity) = (Background, Opacity);
}

/// <summary>The 줄 수 창's 켜기, 빛날 때만 표시 and glow rules, one per profile (user, 2026-11-14; was per profile · class). The live
/// values stay in <see cref="RaidSettings"/>, which the reads, the tray and the 기능 맵 use.</summary>
/// <remarks>The defaults are <see cref="RaidSettings"/>'s: a field missing from the file (a hand edit, "RaidShow": {}) reads as
/// today's default, never as false (the count read off).</remarks>
public sealed record RaidShow(bool CountEnabled = true, bool OnlyWhenGlowing = false, bool Glow = true, GlowUntil GlowUntil = GlowUntil.Seconds,
    int GlowSeconds = 20, int GlowBars = 5)
{
    public static RaidShow Of(RaidSettings r) => new(r.CountEnabled, r.OnlyWhenGlowing, r.Glow, r.GlowUntil, r.GlowSeconds, r.GlowBars);

    public void To(RaidSettings r) =>
        (r.CountEnabled, r.OnlyWhenGlowing, r.Glow, r.GlowUntil, r.GlowSeconds, r.GlowBars) = (CountEnabled, OnlyWhenGlowing, Glow, GlowUntil, GlowSeconds, GlowBars);

    /// <summary>Hand-edited numbers back into the sliders' range.</summary>
    internal RaidShow Clamped() =>
        this with { GlowSeconds = Math.Clamp(GlowSeconds, 1, RaidSettings.MaxGlowSeconds), GlowBars = Math.Clamp(GlowBars, 1, RaidSettings.MaxGlowBars) };
}

/// <summary>표시 options one per profile (scope-list.plan.md 2e): 보스 체력 간소화, 대난투 체력 표시, 버프 적용률 표시 and its rows, and 오버레이
/// 표시's 자동일 때. They were one for all; an older file gives every profile today's (<see cref="OverlayProfile.Repair"/>). The live fields
/// stay where they were, so an older version reads the active profile's. <paramref name="BossHpOpacity"/> and
/// <paramref name="ShadowHpOpacity"/>: 보스 체력 간소화's and 대난투 체력's 불투명도 (user, 2026-12-17); null in an older file: today's.</summary>
public sealed record ProfileShows(bool BossHpEasy, bool? ShadowHp, List<string>? ShadowHpOff, bool MeterBuffBars, OverlayAuto? AutoWhen, bool HideWithoutHud,
    PhaseLook? Phases = null, List<BuffKind>? MeterBuffRows = null, double? BossHpOpacity = null, double? ShadowHpOpacity = null)
{
    public static ProfileShows Of(Settings s) =>
        new(s.Raids.BossHpEasy, s.Raids.ShadowHp, [.. s.Raids.ShadowHpOff ?? []], s.Meter.BuffBars, s.Overlay.AutoWhen, s.Overlay.HideWithoutHud, s.Phases.Clone(),
            [.. BuffLock.MeterKinds(locked: false).Where(s.Meter.RowTicked)], s.Raids.BossHpOpacity, s.Raids.ShadowHpOpacity);   // never null: a kept profile holds its own

    public void To(Settings s)
    {
        (s.Raids.BossHpEasy, s.Raids.ShadowHp, s.Raids.ShadowHpOff) = (BossHpEasy, ShadowHp, [.. ShadowHpOff ?? []]);
        if (BossHpOpacity is { } boss) s.Raids.BossHpOpacity = boss;
        if (ShadowHpOpacity is { } shadow) s.Raids.ShadowHpOpacity = shadow;
        s.Meter.BuffBars = MeterBuffBars;
        if (MeterBuffRows is { } rows) s.Meter.BuffRows = [.. rows];
        (s.Overlay.AutoWhen, s.Overlay.HideWithoutHud) = (AutoWhen, HideWithoutHud);
        s.Phases = Phases?.Clone() ?? new();   // an older profile: the defaults
        // 전투 중일 때 needs the meter to tell a fight (Settings.ChooseOverlayAuto): a profile picked with it turns the meter on as 표시 안 함.
        if (s.Overlay.Auto() == OverlayAuto.던전 && !s.Meter.On) s.Meter.SetMode(ThreeWay.표시안함);
    }
}
