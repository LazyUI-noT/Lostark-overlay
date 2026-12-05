using System.Text.Json;
using System.Text.Json.Serialization;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>기본: the built-in colours (for party members, the role colour on 일반스킬 first). 개인 설정: the
/// colours set in the profile. 파티원 설정 받기 (members only): the colours the member sent. A group without a colour
/// falls back to 기본.</summary>
public enum ColorSource { Default, Personal, Received }

/// <summary>What the engine reads (<see cref="ClassProfiles.Reads"/>). <paramref name="BuffSize"/>: the game's 버프 크기,
/// or null to leave the buff row unread. <paramref name="Gauge"/>: the 아덴 게이지 is shown or sent.</summary>
/// <param name="VoteOnly">스킬창 읽기 off: the slots are read every 250 ms for the HUD vote only (is the skill bar on screen),
/// which the gauge, buffs, debuffs, 단심 and loading screens wait on; nothing of them is tracked, drawn or sent.</param>
public sealed record ReadPlan(IReadOnlySet<SlotId> Skip, bool Label, int? BuffSize, bool Gauge, bool VoteOnly = false);

/// <summary>What <see cref="ClassProfiles.Copy"/> copies of the boxes (복사 picks windows: <see cref="WindowCopy.Parts"/>). <see cref="All"/> is 내 설정 복사's (나 → 파티원), which has no cooldown view to copy:
/// party members' boxes draw with your 나's (<see cref="ClassProfiles.Member"/>).</summary>
[Flags]
public enum CopyParts
{
    Color = 1, Size = 2, Layout = 4, Display = 8, Effects = 16, All = Color | Size | Layout | Display | Effects | Aden,
    /// <summary>쿨 진행 표시 (style and direction together) and 남은 쿨 (초): 나 → 나 only.</summary>
    Progress = 32, Timer = 64,
    /// <summary>아덴: 아덴스킬, its two slots' 숨길 칸 and the 아덴 게이지, apart from <see cref="Display"/> (user, 2026-11-12), so
    /// a 표시 copied from a class with no 아덴 doesn't turn it off everywhere. 복사's 아덴 게이지 (<see cref="CopyWindow.아덴게이지"/>).</summary>
    Aden = 128,
}

/// <summary>One class's boxes for you (<see cref="ClassSettings.Mine"/>) or for a party member
/// (<see cref="MemberProfile"/>): what is shown, where and in what colours.</summary>
public class ClassProfile
{
    public Dictionary<SlotGroup, bool> Groups { get; set; } = Enum.GetValues<SlotGroup>().ToDictionary(g => g, _ => true);
    /// <summary>Slots hidden one by one (e.g. empty slots).</summary>
    public HashSet<SlotId> HiddenSlots { get; set; } = [];
    public bool Gauge { get; set; } = true;
    /// <summary>편집 모드의 칸 배치: each part's spot and size (DIP at size 1.0), or null for the fixed grid, which closes
    /// up when a group is off.</summary>
    public Dictionary<Part, Cell>? Layout { get; set; }
    public ColorSource Color { get; set; } = ColorSource.Default;
    /// <summary>#RRGGBB per group, used while <see cref="Color"/> is <see cref="ColorSource.Personal"/>.</summary>
    public Dictionary<SlotGroup, string> Colors { get; set; } = [];
    /// <summary>#RRGGBB for one skill (the eight 일반스킬), over its group's in <see cref="ColorSource.Personal"/>. Yours
    /// only: never sent to the party.</summary>
    public Dictionary<SlotId, string> SlotColors { get; set; } = [];
    /// <summary>일반스킬 모두 같은 색, as set; unset, read through <see cref="SkillsOneColor"/>.</summary>
    public bool? SkillsUnified { get; set; }
    /// <summary>Every 일반스킬 in the group colour, <see cref="SlotColors"/> set aside: as set, else on unless some skill
    /// already has its own colour (settings from before the switch).</summary>
    [JsonIgnore] public bool SkillsOneColor => SkillsUnified ?? SlotColors.Count == 0;
    /// <summary>쿨타임 색 자동: a cooling box is its colour dimmed; off, <see cref="DimColors"/> and
    /// <see cref="SlotDimColors"/> where set (in <see cref="ColorSource.Personal"/>).</summary>
    public bool AutoDim { get; set; } = true;
    public Dictionary<SlotGroup, string> DimColors { get; set; } = [];
    public Dictionary<SlotId, string> SlotDimColors { get; set; } = [];
}

/// <summary>A party member's boxes while they play the class: their size too, and 내 설정 적용, which uses your
/// profile of the class for a part while leaving this one's as it is.</summary>
public sealed class MemberProfile : ClassProfile
{
    public double Width { get; set; } = 1.0;
    public double Height { get; set; } = 1.0;
    public bool UseMineColor { get; set; }
    public bool UseMineDisplay { get; set; }
    public bool UseMineSize { get; set; }
}

/// <summary>Your boxes' effects while you play the class (party members' boxes have none): 준비되면 반짝임, 준비된 동안
/// 계속 빛남 (with its style and colour), 쿨 돌기 직전 깜빡임, 아이콘으로 표시 and 키 표시. An 일반스킬 follows its group's
/// switch until set on its own.</summary>
public sealed class MineProfile : ClassProfile
{
    /// <summary>Groups whose boxes don't flash on becoming ready.</summary>
    public HashSet<SlotGroup> NoShine { get; set; } = [];
    public bool Shines(SlotGroup g) => !NoShine.Contains(g);
    /// <summary>쿨 돈 동안 계속 빛남: groups whose ready boxes glow for as long as they stay ready.</summary>
    public HashSet<SlotGroup> Pulse { get; set; } = [];
    public bool Pulses(SlotGroup g) => Pulse.Contains(g);
    /// <summary>How each group's ready box shows 계속 빛남, and in what colour (#RRGGBB); a group not in them: 일반스킬
    /// breathe, the others sweep a diagonal band, all white.</summary>
    public Dictionary<SlotGroup, ReadyGlowStyle> PulseStyle { get; set; } = [];
    public Dictionary<SlotGroup, string> PulseColor { get; set; } = [];
    public ReadyGlowStyle PulseStyleOf(SlotGroup g) =>
        PulseStyle.TryGetValue(g, out var s) ? s : g == SlotGroup.일반스킬 ? ReadyGlowStyle.Breathe : ReadyGlowStyle.Diagonal;
    public string PulseColorOf(SlotGroup g) => PulseColor.GetValueOrDefault(g) ?? "#FFFFFF";
    /// <summary>빛 색 직접 고르기: off, every glow is white and <see cref="PulseColor"/> and <see cref="SlotPulseColors"/> wait.</summary>
    public bool CustomGlow { get; set; }
    /// <summary>An 일반스킬's own glow colour, used while the 일반스킬 have their own colours (see Appearance.GlowOf).</summary>
    public Dictionary<SlotId, string> SlotPulseColors { get; set; } = [];
    /// <summary>쿨 돈 뒤 지난 시간: groups whose ready boxes count the seconds since ready (off by default).</summary>
    public HashSet<SlotGroup> ReadyCount { get; set; } = [];
    public Dictionary<SlotId, bool> SlotReadyCount { get; set; } = [];
    public bool Counts(SlotId slot, SlotGroup g) => SlotReadyCount.TryGetValue(slot, out var on) ? on : ReadyCount.Contains(g);
    /// <summary>사용 후 3초 유지: groups whose count stays for 3 s after the skill is used (off by default; needs the count).</summary>
    public HashSet<SlotGroup> HeldCount { get; set; } = [];
    public Dictionary<SlotId, bool> SlotHeldCount { get; set; } = [];
    public bool Holds(SlotId slot, SlotGroup g) => SlotHeldCount.TryGetValue(slot, out var on) ? on : HeldCount.Contains(g);
    /// <summary>아이콘으로 표시: groups whose boxes show the skill's own icon, copied from the skill bar.</summary>
    public HashSet<SlotGroup> Icons { get; set; } = [];
    public bool ShowsIcon(SlotGroup g) => Icons.Contains(g);
    public Dictionary<SlotId, bool> SlotShine { get; set; } = [];
    public Dictionary<SlotId, bool> SlotPulse { get; set; } = [];
    public bool Shines(SlotId slot, SlotGroup g) => SlotShine.TryGetValue(slot, out var on) ? on : Shines(g);
    public bool Pulses(SlotId slot, SlotGroup g) => SlotPulse.TryGetValue(slot, out var on) ? on : Pulses(g);
    /// <summary>쿨 돌기 직전 깜빡임: a band sweeps the box in the last 0.8 s of its cooldown (off by default).</summary>
    public HashSet<SlotGroup> EndFlash { get; set; } = [];
    public Dictionary<SlotId, bool> SlotEndFlash { get; set; } = [];
    public bool EndFlashes(SlotGroup g) => EndFlash.Contains(g);
    public bool EndFlashes(SlotId slot, SlotGroup g) => SlotEndFlash.TryGetValue(slot, out var on) ? on : EndFlashes(g);
    /// <summary>쿨타임 중 숨기기: groups whose boxes are gone while their skill cools (off by default).</summary>
    public HashSet<SlotGroup> HideOnCooldown { get; set; } = [];
    public Dictionary<SlotId, bool> SlotHideOnCooldown { get; set; } = [];
    public bool Hides(SlotId slot, SlotGroup g) => SlotHideOnCooldown.TryGetValue(slot, out var on) ? on : HideOnCooldown.Contains(g);
    /// <summary>키 표시: boxes that show their key (from the 키 tab) in the top-left corner.</summary>
    public HashSet<SlotId> KeyLetters { get; set; } = [];

    /// <summary>쿨 진행 표시 (<see cref="CooldownStyle"/> + <see cref="FillFrom"/>) and 남은 쿨 (초) (<see cref="Cooldown"/>);
    /// global in older files (<c>OverlaySettings</c>), moved once by the 0.21 migration, since removed.</summary>
    public CooldownStyle CooldownStyle { get; set; } = CooldownStyle.Sweep;
    public FillFrom FillFrom { get; set; } = FillFrom.Bottom;
    public bool ShowTimer { get; set; } = true;
    [JsonIgnore] public CooldownView Cooldown => new(CooldownStyle, FillFrom, ShowTimer);

    internal void CopyCooldown(MineProfile from, CopyParts parts)
    {
        if (parts.HasFlag(CopyParts.Progress)) (CooldownStyle, FillFrom) = (from.CooldownStyle, from.FillFrom);
        if (parts.HasFlag(CopyParts.Timer)) ShowTimer = from.ShowTimer;
    }

    internal void CopyEffects(MineProfile from)
    {
        (NoShine, Pulse, PulseStyle, PulseColor, Icons) = ([.. from.NoShine], [.. from.Pulse], new(from.PulseStyle), new(from.PulseColor), [.. from.Icons]);
        (SlotShine, SlotPulse, EndFlash, SlotEndFlash, KeyLetters) = (new(from.SlotShine), new(from.SlotPulse), [.. from.EndFlash], new(from.SlotEndFlash), [.. from.KeyLetters]);
        (CustomGlow, SlotPulseColors, ReadyCount, SlotReadyCount) = (from.CustomGlow, new(from.SlotPulseColors), [.. from.ReadyCount], new(from.SlotReadyCount));
        (HeldCount, SlotHeldCount) = ([.. from.HeldCount], new(from.SlotHeldCount));
        (HideOnCooldown, SlotHideOnCooldown) = ([.. from.HideOnCooldown], new(from.SlotHideOnCooldown));
    }
}

/// <summary>What a member sends of their own boxes, once per session and on 업데이트: their colours, box size and free
/// layout (null = the fixed grid), and in 칸 맞춤 their 빈 칸 줄이기 and arrangements (<see cref="SlotArrangement"/>,
/// <see cref="BarArrangement"/>, <see cref="Domain.DockOrder"/> text; null = the default order).</summary>
public sealed record Look(IReadOnlyDictionary<SlotGroup, string> Colors, double Width = 1, double Height = 1,
    IReadOnlyDictionary<Part, Cell>? Layout = null, bool CloseGaps = true, string? SlotOrder = null, string? BarOrder = null,
    string? DockOrder = null);

/// <summary>How one player's boxes are drawn, decided once per layout: what is shown, where, in what colours and at
/// what box size.</summary>
public sealed record Appearance(IReadOnlyDictionary<SlotGroup, bool> Groups, IReadOnlySet<SlotId> Hidden, bool Gauge,
    IReadOnlyDictionary<Part, Cell>? Layout, IReadOnlyDictionary<SlotGroup, string> Colors, double Width, double Height,
    IReadOnlyDictionary<SlotId, string>? SlotColors = null, IReadOnlyDictionary<SlotGroup, string>? DimColors = null,
    IReadOnlyDictionary<SlotId, string>? SlotDimColors = null, MineProfile? Effects = null, CooldownView? CooldownOf = null,
    bool CloseGaps = true, string? SlotOrder = null, string? BarOrder = null, string? DockOrder = null)
{
    /// <summary>How the boxes show a cooldown: the class's (yours, or your 나 of a party member's class).</summary>
    public CooldownView Cooldown => CooldownOf ?? Default;
    static readonly CooldownView Default = new();

    /// <summary>A slot's colour: its own (<see cref="SlotColors"/>), else its group's.</summary>
    public string ColorOf(SlotId slot, SlotGroup g) => SlotColors?.GetValueOrDefault(slot) ?? Colors[g];

    /// <summary>A slot's cooldown colour, or null to dim <see cref="ColorOf"/>: a slot with its own colour takes its own
    /// cooldown colour, any other its group's.</summary>
    public string? DimOf(SlotId slot, SlotGroup g) =>
        SlotColors?.ContainsKey(slot) == true ? SlotDimColors?.GetValueOrDefault(slot) : DimColors?.GetValueOrDefault(g);

    /// <summary>A slot's ready glow: white unless 빛 색 직접 고르기 is on, then its own while the 일반스킬 have their own
    /// colours (<see cref="SlotColors"/>), else its group's.</summary>
    public string GlowOf(SlotId slot, SlotGroup g) =>
        Effects is not { CustomGlow: true } fx ? "#FFFFFF"
        : (SlotColors is not null ? fx.SlotPulseColors.GetValueOrDefault(slot) : null) ?? fx.PulseColorOf(g);
}

/// <summary>The one place a player's boxes are decided, per class and in this order: what to show, where (the class's
/// layout or the fixed grid), what colour, and for a party member what size (a received size or layout only while
/// receiving it is on, fitted inside the size you set). Called when a layout is built, not per frame.</summary>
public static class ClassProfiles
{
    /// <summary>The key of the settings a class without its own starts from (and that an unknown class uses).</summary>
    public const string Template = "";
    /// <summary>The Width/Height settings' range, and how far a received size or layout may be shrunk to fit.</summary>
    public const double MinScale = 0.3, MaxScale = 2.0, MinFitScale = 0.1;

    /// <summary>Hues from overlay link.png, red and blue lifted to L* ≈ 65 so every group's ready box is about as bright
    /// (brightness is the state signal).</summary>
    public static readonly IReadOnlyDictionary<SlotGroup, string> BuiltIn = new Dictionary<SlotGroup, string>
    {
        [SlotGroup.각성기] = "#A4D82B",
        [SlotGroup.초각스] = "#C3C3C3",
        [SlotGroup.일반스킬] = "#FF6B70",
        [SlotGroup.아덴스킬] = "#8098FF",
    };

    /// <summary>The active character's class, or null.</summary>
    public static string? ActiveClass(Settings s) =>
        s.ActiveCharacter is { } k && s.Characters.TryGetValue(k, out var c) && c.Class.Length > 0 ? c.Class : null;

    /// <summary>Between a class and its 직업각인 in a 직업각인's key, "워로드 · 전투태세" (the character's key too).</summary>
    internal const string SubclassSeparator = " · ";

    /// <summary>The key of the settings your boxes use: the active character's 직업각인 ("클래스 · 직업각인") when it is
    /// 개별, else its class; null with no class.</summary>
    public static string? ActiveKey(Settings s) =>
        s.ActiveCharacter is { } k && IsOwn(s, k) && ActiveClass(s) is not null && k.Contains(SubclassSeparator) ? k : ActiveClass(s);

    /// <summary>The 클래스 · 직업각인 whose places and looks the active profile shows (<see cref="Settings.SyncClass"/>): the
    /// active character's key when its class and 직업각인 are known, 개별 or not; else null (the profile's shared ones).</summary>
    public static string? LookKey(Settings s) =>
        s.ActiveCharacter is { } k && s.Characters.TryGetValue(k, out var c) && c.Class.Length > 0 && c.Subclass.Length > 0
            ? Settings.CharacterKey(c.Class, c.Subclass) : null;

    /// <summary>The key of the <see cref="ClassSettings"/> entry whose boxes <paramref name="classKey"/> draws: its own when 개별, else
    /// its class's, else 기본.</summary>
    public static string ShownKey(Settings s, string classKey) =>
        IsOwn(s, classKey) ? classKey : Parent(classKey) is { } parent and not Template ? ShownKey(s, parent) : Template;

    /// <summary>What <paramref name="key"/> follows while not 개별: a 직업각인 its class, a class 기본; null for 기본.</summary>
    public static string? Parent(string? key) => key switch
    {
        null or Template => null,
        _ when key.IndexOf(SubclassSeparator, StringComparison.Ordinal) is var i and > 0 => key[..i],
        _ => Template,
    };

    /// <summary>What <paramref name="className"/> (a class, or a 직업각인's key) draws with (not stored: for reading): its
    /// own boxes when 개별, else what it follows (<see cref="Parent"/>). A 직업각인 has your boxes only; party members'
    /// are its class's.</summary>
    public static ClassSettings Of(Settings s, string? className)
    {
        var t = s.Classes.GetValueOrDefault(Template);
        if (className is null or Template) return t ?? new ClassSettings();
        if (Parent(className) is { } parent and not Template)
            return IsOwn(s, className) ? new ClassSettings { Own = true, Mine = s.Classes[className].Mine, Members = Of(s, parent).Members } : Of(s, parent);
        if (!s.Classes.TryGetValue(className, out var c) || c is null) return t ?? new ClassSettings();
        return c.Own ? c : new ClassSettings { Mine = t?.Mine ?? new(), Members = t?.Members ?? new() };
    }

    /// <summary>개별 설정 is on for <paramref name="className"/> (never for 기본 itself).</summary>
    public static bool IsOwn(Settings s, string? className) =>
        className is not (null or Template) && s.Classes.TryGetValue(className, out var c) && c is { Own: true };

    /// <summary>The class's stored entry, added bare (following 기본) the first time.</summary>
    public static ClassSettings Entry(Settings s, string? className)
    {
        className ??= Template;
        if (!s.Classes.TryGetValue(className, out var c) || c is null) s.Classes[className] = c = new ClassSettings();
        return c;
    }

    /// <summary>개별 설정 on or off. On for the first time copies what it followed (a class 기본, a 직업각인 its class);
    /// off keeps its settings for the next time it is turned on.</summary>
    public static void SetOwn(Settings s, string? className, bool on)
    {
        if (className is null or Template) return;
        var from = Of(s, Parent(className));
        var c = Entry(s, className);
        if (on && !c.Own && IsBare(c))
            (c.Mine, c.Members) = (Clone(from.Mine), Clone(from.Members));
        c.Own = on;
    }

    /// <summary>The settings of <paramref name="className"/> to change, which makes it 개별 (copying 기본 the first time);
    /// null or <see cref="Template"/> = 기본 itself.</summary>
    public static ClassSettings Edit(Settings s, string? className)
    {
        SetOwn(s, className, true);
        return Entry(s, className);
    }

    /// <summary>What a change seen on screen (편집 모드) goes into: the class's own settings when 개별, else 기본's, which
    /// the class shows.</summary>
    public static ClassSettings EditShown(Settings s, string? className) =>
        IsOwn(s, className) ? s.Classes[className!] : Parent(className) is { } parent and not Template ? EditShown(s, parent) : Entry(s, Template);

    /// <summary>The boxes a drag on screen (레이아웃 편집기의 칸 옮기기) changes: yours, or a party member's of
    /// <paramref name="className"/> when <paramref name="member"/>, in <see cref="EditShown"/>'s settings.</summary>
    public static ClassProfile BoxesShown(Settings s, string? className, bool member) =>
        member ? EditShown(s, className).Members : EditShown(s, className).Mine;

    /// <summary>Nothing kept from an earlier 개별: turning it on copies what it followed (<see cref="SetOwn"/>).</summary>
    internal static bool IsBare(ClassSettings c) => Same(c.Mine, new MineProfile()) && Same(c.Members, new MemberProfile());

    static bool Same<T>(T a, T b) where T : ClassProfile =>
        JsonSerializer.SerializeToUtf8Bytes(a).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(b));

    /// <summary>Your boxes, for the active character's class.</summary>
    public static Appearance Mine(Settings s) => Mine(s, ActiveKey(s));

    /// <summary>배치 = 자유 배치 for your boxes as <paramref name="key"/> draws them: as set, else (set before the switch) when
    /// the class has saved cells.</summary>
    public static bool IsFree(Settings s, string? key) => s.Overlay.FreePlacement ?? Of(s, key).Mine.Layout is not null;

    /// <inheritdoc cref="IsFree(Settings, string?)"/>
    public static bool IsFree(Settings s) => IsFree(s, ActiveKey(s));

    /// <summary>The 따로 buff window's free cells to draw: under the same 배치 as 내 스킬창, else null (the stack).</summary>
    public static IReadOnlyDictionary<Part, Cell>? BuffCells(Settings s) => IsFree(s) ? s.Buffs.Layout : null;

    /// <summary>Your boxes as <paramref name="key"/> (<see cref="ActiveKey"/> or another entry of the 편집 중 list) draws them;
    /// null or <see cref="Template"/> = 기본.</summary>
    public static Appearance Mine(Settings s, string? key)
    {
        bool classless = key is null or Template;
        var c = Of(s, key);
        // No class known yet: 기본 without the 아덴 slots and the gauge, which only a class gives a meaning.
        IReadOnlySet<SlotId> hidden = classless ? new HashSet<SlotId>(c.Mine.HiddenSlots) { SlotId.아덴1, SlotId.아덴2 } : c.Mine.HiddenSlots;
        bool personal = c.Mine.Color == ColorSource.Personal;
        var cells = IsFree(s, key) ? c.Mine.Layout : null;   // 칸 맞춤 keeps the free cells, unused
        return new(c.Mine.Groups, hidden, c.Mine.Gauge && !classless, cells, MineColors(c.Mine), s.Overlay.Width, s.Overlay.Height,
            personal && !c.Mine.SkillsOneColor ? c.Mine.SlotColors : null,
            personal && !c.Mine.AutoDim ? c.Mine.DimColors : null, personal && !c.Mine.AutoDim ? c.Mine.SlotDimColors : null, c.Mine, c.Mine.Cooldown,
            s.Overlay.CloseGaps, s.Overlay.SlotOrder, s.Overlay.BarOrder, s.Overlay.DockOrder);
    }

    /// <summary>What the engine reads: with 스킬창 읽기 on, a slot is skipped when it is neither shown (its group on, the slot
    /// not hidden), sent to the party nor recorded for the timeline (사용 기록), the 초각기 표시 label likewise with its 각성기
    /// group; off, no slot. The meter's 스킬 사용 횟수 slot is read however its window stands. The gauge is read while shown or sent, and the buff row only while an indicator is on.</summary>
    // ponytail: a hidden window recorded for the timeline is read in full; the light read (ready slots, one read after a
    // cast) comes when its CPU shows in [perf].
    public static ReadPlan Reads(Settings s, IReadOnlyCollection<SlotId> adenSlots)
    {
        var mine = Mine(s);
        var sent = SentGroups(s);
        bool recorded = s.Overlay.SkillRead && s.Meter.On && s.Meter.Record;
        bool Kept(SlotGroup g) => s.Overlay.SkillRead && (mine.Groups.GetValueOrDefault(g, true) || sent.Contains(g) || recorded);
        SlotId? counted = s.Overlay.SkillRead && s.Meter.On ? WindowsOf(s, ActiveKey(s)).MeterSkill : null;
        bool Skipped(SlotId id, SlotGroup g) => id != counted && (!Kept(g) || !sent.Contains(g) && !recorded && mine.Hidden.Contains(id));
        bool classless = ActiveClass(s) is null;   // 기본 with no class: no 아덴 slots or gauge, not even for the party
        var skip = SlotInfo.All.Where(id => Skipped(id, SlotInfo.GroupOf(id, adenSlots)) || classless && id is SlotId.아덴1 or SlotId.아덴2);
        bool buffs = Enum.GetValues<BuffKind>().Any(k => s.Buffs.Of(k).Visible);
        return new(skip.ToHashSet(), Kept(SlotGroup.각성기), buffs ? s.Buffs.Size : null, !classless && (mine.Gauge || s.Party.SendGauge),
            VoteOnly: !s.Overlay.SkillRead);
    }

    /// <summary>A buff bar drawn for <paramref name="key"/> (null: the character played): its 표시 on for everyone and not hidden
    /// for that character.</summary>
    public static bool BuffShown(Settings s, BuffKind kind, string? key = null) =>
        s.Buffs.Of(kind).Visible && !WindowsOf(s, key ?? ActiveKey(s)).Buffs.Contains(kind);

    /// <summary>스킬 사용 횟수 counts over the graph's range for <paramref name="key"/>: its own pick, else today's one for all.</summary>
    public static bool SkillFollowsRange(Settings s, string? key) => WindowsOf(s, key).SkillFollowsRange ?? s.Meter.SkillFollowsRange;

    /// <summary>The DPS 미터기 window shown: 켜기 for everyone and not hidden for the character played.</summary>
    public static bool MeterShown(Settings s) => s.Meter.On && s.Meter.Show;

    /// <summary><paramref name="key"/>'s hidden windows (null: 기본, no class known), apart from its boxes: hiding one doesn't
    /// make a character stop following 기본.</summary>
    public static CharacterWindows WindowsOf(Settings s, string? key) => s.CharacterWindows.GetValueOrDefault(key ?? Template) ?? new();

    /// <summary>The entry to change, added the first time.</summary>
    public static CharacterWindows EditWindows(Settings s, string? key) =>
        s.CharacterWindows.TryGetValue(key ?? Template, out var w) ? w : s.CharacterWindows[key ?? Template] = new();

    /// <summary>The skill groups sent to the party: none while 스킬창 읽기 is off, as nothing is read.</summary>
    public static IReadOnlySet<SlotGroup> SentGroups(Settings s) => s.Overlay.SkillRead ? s.Party.SendGroups() : new HashSet<SlotGroup>();

    /// <summary>The 직업각인 whose 나 settings a member of <paramref name="shipped"/> takes with 내 설정 적용 (each 직업각인 has
    /// its own, so the class's own 나 is no longer edited): the active character's when it plays that class, else the one last
    /// played of it (<see cref="Settings.SubclassHistory"/>) when shipped, else the class's first. Null (use the class entry):
    /// no class info, or a class with no 직업각인.</summary>
    public static string? MemberMineKey(Settings s, ClassInfo? shipped)
    {
        if (shipped is null) return null;
        if (ActiveClass(s) == shipped.Name && ActiveKey(s) is { } active && active != shipped.Name) return active;
        var sub = shipped.Remembered(s.SubclassHistory) ?? shipped.Subclasses.Keys.FirstOrDefault();
        return sub is null ? null : Settings.CharacterKey(shipped.Name, sub);
    }

    /// <summary>A party member's boxes: class <paramref name="className"/> (null = unknown) in role <paramref name="role"/>,
    /// having sent <paramref name="look"/> (null = nothing yet). <paramref name="shipped"/>: the class's info, which says whose
    /// 나 settings 내 설정 적용 uses (<see cref="MemberMineKey"/>).</summary>
    public static Appearance Member(Settings s, string? className, Role role, Look? look, ClassInfo? shipped = null)
    {
        var c = Of(s, className);
        var m = c.Members;
        var mine = MemberMineKey(s, shipped) is { } key ? Of(s, key).Mine : c.Mine;   // 내 설정 적용
        ClassProfile display = m.UseMineDisplay ? mine : m;
        var colors = m.UseMineColor ? MineColors(mine) : ColorsBy(g => m.Color switch
        {
            ColorSource.Received => look?.Colors.GetValueOrDefault(g),
            ColorSource.Personal => m.Colors.GetValueOrDefault(g),
            _ => null,
        } ?? (g == SlotGroup.일반스킬 ? s.Party.RoleColor.GetValueOrDefault(role) : null) ?? BuiltIn[g]);
        var (w, h) = m.UseMineSize ? (s.Overlay.Width, s.Overlay.Height) : (m.Width, m.Height);
        var layout = (IReadOnlyDictionary<Part, Cell>?)m.Layout;
        bool size = s.Party.ReceiveSize && look is not null, cells = s.Party.ReceiveLayout && look?.Layout is { } sent
            && !FreeLayout.Spread(sent);   // skills placed apart: drawn compact, as the class's own party layout
        if (size || cells) (layout, w, h) = Fit(layout, w, h, look!, size, cells, s.Gauge.Thickness);
        // 칸 맞춤: their arrangement and 빈 칸 줄이기 come with their layout (파티원 배치 받기), else yours and the default order.
        var (closeGaps, slotOrder, barOrder, dockOrder) = s.Party.ReceiveLayout && look is not null
            ? (look.CloseGaps, look.SlotOrder, look.BarOrder, look.DockOrder) : (s.Overlay.CloseGaps, null, null, null);
        return new(display.Groups, display.HiddenSlots, display.Gauge, layout, colors, w, h, CooldownOf: mine.Cooldown,
            CloseGaps: closeGaps, SlotOrder: slotOrder, BarOrder: barOrder, DockOrder: dockOrder);
    }

    /// <summary>A received size and/or layout, scaled as one so it fills the area your layout takes at your size
    /// (<paramref name="w"/>, <paramref name="h"/>) and never goes past it: the renderer scales cells by the box size,
    /// so only the size changes.</summary>
    static (IReadOnlyDictionary<Part, Cell>?, double, double) Fit(IReadOnlyDictionary<Part, Cell>? mine, double w, double h,
        Look look, bool size, bool cells, double gaugeThickness)
    {
        (w, h) = (Math.Max(w, MinScale), Math.Max(h, MinScale));
        var local = mine ?? FreeLayout.Default(gaugeThickness);
        var theirs = cells ? look.Layout! : local;
        var (sw, sh) = size ? (look.Width, look.Height) : (w, h);
        var (lw, lh) = Extent(local);
        var (tw, th) = Extent(theirs);
        double k = Math.Min(lw * w / (tw * sw), lh * h / (th * sh));
        return (cells ? look.Layout : mine, Math.Clamp(sw * k, MinFitScale, MaxScale), Math.Clamp(sh * k, MinFitScale, MaxScale));
    }

    static (double W, double H) Extent(IReadOnlyDictionary<Part, Cell> cells) =>
        (Math.Max(1, cells.Values.Max(c => c.Right) - cells.Values.Min(c => c.X)),
         Math.Max(1, cells.Values.Max(c => c.Bottom) - cells.Values.Min(c => c.Y)));

    /// <summary>복사 → 대상: copies <paramref name="parts"/> of <paramref name="from"/> into each target once. Your size
    /// is your window's; only a member profile has a size to copy into. 파티원 설정 받기 becomes 기본 in your profile.</summary>
    public static void Copy(Settings s, ClassProfile from, IEnumerable<ClassProfile> targets, CopyParts parts)
    {
        foreach (var to in targets.Where(t => t != from))
        {
            if (parts.HasFlag(CopyParts.Color))
            {
                to.Color = from.Color == ColorSource.Received && to is not MemberProfile ? ColorSource.Default : from.Color;
                (to.Colors, to.SlotColors, to.SkillsUnified) = (new(from.Colors), new(from.SlotColors), from.SkillsUnified);
                (to.AutoDim, to.DimColors, to.SlotDimColors) = (from.AutoDim, new(from.DimColors), new(from.SlotDimColors));
            }
            if (parts.HasFlag(CopyParts.Layout)) to.Layout = from.Layout is null ? null : new(from.Layout);
            if ((from, to) is (MineProfile fx, MineProfile tx))
            {
                if (parts.HasFlag(CopyParts.Effects)) tx.CopyEffects(fx);
                tx.CopyCooldown(fx, parts);
            }
            if (to is MemberProfile tm)   // 내 설정 적용, part by part (off from a 나), else the copied values stay hidden behind it
            {
                var fm = from as MemberProfile;
                if (parts.HasFlag(CopyParts.Color)) tm.UseMineColor = fm?.UseMineColor ?? false;
                if (parts.HasFlag(CopyParts.Display)) tm.UseMineDisplay = fm?.UseMineDisplay ?? false;
                if (parts.HasFlag(CopyParts.Size)) tm.UseMineSize = fm?.UseMineSize ?? false;
            }
            if (parts.HasFlag(CopyParts.Display)) CopyShown(from, to, aden: false);
            if (parts.HasFlag(CopyParts.Aden))
            {
                CopyShown(from, to, aden: true);
                to.Gauge = from.Gauge;
            }
            if (parts.HasFlag(CopyParts.Size) && to is MemberProfile m)
                (m.Width, m.Height) = from is MemberProfile f ? (f.Width, f.Height) : (s.Overlay.Width, s.Overlay.Height);
        }
    }

    /// <summary>The 아덴 slots, which <see cref="CopyParts.Aden"/> covers and <see cref="CopyParts.Display"/> doesn't.</summary>
    public static readonly IReadOnlySet<SlotId> AdenSlots = new HashSet<SlotId> { SlotId.아덴1, SlotId.아덴2 };

    /// <summary>The groups and 숨길 칸 of one side (<paramref name="aden"/>: 아덴스킬 and its slots; else all the others).</summary>
    static void CopyShown(ClassProfile from, ClassProfile to, bool aden)
    {
        foreach (var g in Enum.GetValues<SlotGroup>().Where(g => g == SlotGroup.아덴스킬 == aden))
            to.Groups[g] = from.Groups.GetValueOrDefault(g, true);
        to.HiddenSlots.RemoveWhere(id => AdenSlots.Contains(id) == aden);
        to.HiddenSlots.UnionWith(from.HiddenSlots.Where(id => AdenSlots.Contains(id) == aden));
    }

    static IReadOnlyDictionary<SlotGroup, string> MineColors(MineProfile mine) => ColorsBy(g =>
        (mine.Color == ColorSource.Personal ? mine.Colors.GetValueOrDefault(g) : null) ?? BuiltIn[g]);

    static Dictionary<SlotGroup, string> ColorsBy(Func<SlotGroup, string> colour) =>
        Enum.GetValues<SlotGroup>().ToDictionary(g => g, colour);

    internal static T Clone<T>(T profile) where T : ClassProfile => JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(profile))!;
}
