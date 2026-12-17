using System.Text.Json.Serialization;

namespace GaugeOverlay.Core.Domain;

/// <summary>The settings file's schema: every saved property of the root, in file order (System.Text.Json writes them in
/// declaration order, and <see cref="Palette"/> must follow "Theme"). The slices are their own classes (OverlaySettings,
/// PartySettings, …); the root's logic lives in the Settings.*.cs partials. Adding a setting = a property with a default, here or in its slice;
/// loading fills missing properties with defaults.</summary>
public sealed partial class Settings : IJsonOnDeserializing
{
    /// <summary>The file's format. 4: every beta release up to 0.30. 5: brought to the 0.31 shape, the pivot (settings-pivot.plan.md):
    /// an older file goes through the frozen steps (<see cref="SettingsMigrationAttribute.Pivot"/>) first, later steps after.</summary>
    public const int CurrentVersion = 5;
    public int Version { get; set; } = CurrentVersion;

    /// <summary>The format the loaded file said (0: none), before the load stamps <see cref="CurrentVersion"/>. Not saved.</summary>
    [JsonIgnore]
    public int FileVersion { get; set; } = CurrentVersion;

    /// <summary>False until the first-start flow is completed.</summary>
    public bool FirstRunDone { get; set; }

    /// <summary>Key per slot, as the user binds it in the game (e.g. "Shift", "C").</summary>
    public Dictionary<SlotId, string> Keys { get; set; } = SlotInfo.All.ToDictionary(s => s, SlotInfo.DefaultKey);

    public OverlaySettings Overlay { get; set; } = new();
    /// <summary>표시 화면 and 창 밖에서도 읽기: for the install, not per profile.</summary>
    public ScreenSettings Screens { get; set; } = new();
    public GaugeStyle Gauge { get; set; } = new();
    /// <summary>기력·충격 창 (브레이커's ring).</summary>
    public RingSettings Ring { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public PartySettings Party { get; set; } = new();
    public BuffSettings Buffs { get; set; } = new();
    /// <summary>A 자동 (raid only) on for a shown buff bar, the gauge, the skill boxes, the 전투자원 창 or this character's
    /// 단심: the engine must watch where the player is, even with the overlay's meter off.</summary>
    [JsonIgnore]
    public bool AnyInRaidOnly => Buffs.AnyInRaidOnly || Gauge.RaidOnly || Overlay.SkillsRaidOnly || Ring is { On: true, RaidOnly: true }
        || JudgmentInRaidOnly;
    /// <summary>단심 on for the active character and on 자동.</summary>
    [JsonIgnore] public bool JudgmentInRaidOnly => Judgment.RaidOnly && Judgment.On(ActiveCharacter);
    /// <summary>합쳐서 / 따로: false = skill boxes, gauge and buff bars in one window, true = each in its own. The one value
    /// <c>Buffs.Detached</c> (per profile and class in <see cref="ProfileEntry.BuffsDetached"/>), read by all three panels.</summary>
    [JsonIgnore] public bool Apart { get => Buffs.Detached; set => Buffs.Detached = value; }
    public DebuffSettings Debuffs { get; set; } = new();
    public JudgmentSettings Judgment { get; set; } = new();
    /// <summary>설정 → 암흑수류탄: the 암수 창 (amsu.design.md).</summary>
    public AmsuSettings Amsu { get; set; } = new();
    /// <summary>설정 → 내구도: weapon durability warning overlay over the character.</summary>
    public DurabilitySettings Durability { get; set; } = new();
    /// <summary>비전투 오버레이 (noncombat-overlay.plan.md); off in an older file.</summary>
    public NonCombatSettings NonCombat { get; set; } = new();
    /// <summary>알림 오버레이 (notice-overlay.plan.md); off in an older file. One for all.</summary>
    public NoticeOverlaySettings Notices { get; set; } = new();
    /// <summary>인식 속도 상한 (ReadSteps; was 초당 읽기 횟수): the read loop's steps a second, 10–30, and every read's cap.</summary>
    public int ReadsPerSecond { get; set; } = ReadSteps.Default;
    /// <summary>초당 그리기 횟수 (DrawSteps): the overlays' redraws a second while something moves, 10–60.</summary>
    public int DrawsPerSecond { get; set; } = DrawSteps.Default;

    /// <summary>스킬창 / 버프 / 디버프 인식 (FeatureRates, user 2026-12-06): each read's own most a second under ReadsPerSecond.</summary>
    public int SkillReadsPerSecond { get; set; } = FeatureRates.SkillDefault;
    public int BuffReadsPerSecond { get; set; } = FeatureRates.BuffDefault;
    public int DebuffReadsPerSecond { get; set; } = FeatureRates.DebuffDefault;
    public UpdateSettings Updates { get; set; } = new();
    /// <summary>설정 → 레이드: the 줄 수 창, boss recognition and each gate's switches (project B).</summary>
    public RaidSettings Raids { get; set; } = new();
    /// <summary>구간 비교: the switch and the tier lines' look (phase-timeline.plan.md). One per profile (<see cref="ProfileShows"/>); an older file has none: the defaults.</summary>
    [System.Text.Json.Serialization.JsonObjectCreationHandling(System.Text.Json.Serialization.JsonObjectCreationHandling.Replace)]
    public PhaseLook Phases { get => _phases; set => _phases = (value ?? new()).Normalize(); }
    PhaseLook _phases = new();
    /// <summary>설정 → DPS 미터기 (project C).</summary>
    public MeterSettings Meter { get; set; } = new();
    /// <summary>설정 → 서포터: the 서포터 window (support-hp.plan.md).</summary>
    public SupportHpSettings SupportHp { get; set; } = new();
    /// <summary>전투 기록: how many automatic records to keep (1–50, RecordStore clamps); 보관 ones don't count.</summary>
    public int RecordKeep { get; set; } = 50;
    /// <summary>Kept so an older version doesn't migrate again (the 0.15 keep count move).</summary>
    public bool RecordKeepMigrated { get; set; } = true;
    /// <summary>Kept so an older version doesn't migrate again (the 0.23 split layout move).</summary>
    public bool SplitMigrated { get; set; } = true;
    /// <summary>Kept so an older version doesn't migrate again (the 0.20 keep of fights past the count; expired 2026-11-29).</summary>
    public bool RecordOverflowKept { get; set; } = true;
    /// <summary>Kept so an older version still reads the file (its 레이드순; the raid filter replaced it, user 2026-12-07). Unused.</summary>
    public bool RecordSortByRaid { get; set; }
    /// <summary>The raid order the user set under the old 레이드순 (숙제 raid ids), kept for the raid filter's chip order (RecordFilter.Raids);
    /// raids not in it follow, highest entry level first. 레이드순 itself went with the raid filter (user, 2026-12-07).</summary>
    public List<string> RecordRaidOrder { get; set; } = [];

    /// <summary>타임라인: the characters pinned to the front of the chip line (at most <see cref="RecordBar.MaxPins"/>, in pin order;
    /// user, 2026-12-07). One for all (the 설정 window's own page).</summary>
    public List<string> RecordPins { get; set; } = [];
    /// <summary>원정대: the 🔒 고정 and 캐릭터 sections folded to one line of name chips (false: open). One for all, fold state,
    /// not a 설정 row (roster-timeline.plan.md).</summary>
    public bool RosterPinsFolded { get; set; }
    public bool RosterRestFolded { get; set; }
    /// <summary>휴지통 비우기 (user, 2026-11-10): the day and hour (0–23, PC clock) the bin empties every week.</summary>
    public DayOfWeek BinEmptyDay { get; set; } = BinSchedule.DefaultDay;
    public int BinEmptyHour { get; set; } = BinSchedule.DefaultHour;
    /// <summary>The last emptying run, or when the day or hour was changed (<see cref="BinSchedule.Due"/>).</summary>
    public DateTime BinEmptiedAt { get; set; }
    /// <summary>설정 → 경고: the warnings the user turned off (다시 보지 않기, or the page's switch).</summary>
    public HashSet<WarningKind> MutedWarnings { get; set; } = [];
    /// <summary>Was 설정 → 경고 → Windows 알림 (the kinds of tray notice turned off); no longer read since the app has no Windows 알림
    /// (user, 2026-12-07). Kept so a file opened by an older version still has it.</summary>
    public HashSet<NoticeKind> MutedNotices { get; set; } = [];
    /// <summary>전투 기록: how long the 전분 timer may stay stopped (a wipe) or hidden (a cutscene) before the fight ends.</summary>
    public int RecordPauseSeconds { get; set; } = 120;
    public const int MinRecordPause = 10, MaxRecordPause = 600;
    /// <summary>전투 기록's 글자 크기: the timeline's text, in % (user, 2026-11-03).</summary>
    public int RecordFontPercent { get; set; } = 100;
    public const int MinRecordFont = 100, MaxRecordFont = 200;
    /// <summary>전투 기록's names by boss max HP (<see cref="Domain.BossBook"/>): learned from the dungeon panel, editable by hand.</summary>
    public Dictionary<long, BossBookEntry> BossBook { get; set; } = [];
    /// <summary>설정 → 숙제: the characters known, their picks and renamed tags (the clears are in homework.json).</summary>
    public HomeworkSettings Homework { get; set; } = new();
    /// <summary>The difficulty capsules' colours (RaidBadge), one palette for every page that shows them; local display only.</summary>
    public RaidCapsuleColors RaidCapsules { get; set; } = new();
    /// <summary>설정's colour theme (the window only; the overlay's colours are its own). New installs start on 로스트아크;
    /// a file without one was saved while 딥 틸 was the default (<see cref="OnDeserializing"/>).</summary>
    [JsonIgnore] public UiTheme Theme { get; set; } = UiTheme.LostArk;

    /// <summary>"Theme" in the file: one of the four themes 0.11.x knows, so going back to it keeps the settings (it can't
    /// read a name it doesn't know). A newer theme saves 딥 틸 here and itself in <see cref="Palette"/>.</summary>
    [JsonPropertyName("Theme")]
    public UiTheme SavedTheme { get => Theme > UiTheme.Dark ? UiTheme.DeepTeal : Theme; set => Theme = value; }

    /// <summary>A theme newer than 0.11.x (로스트아크, 그래파이트, 아크라시아 밤), read after "Theme"; null for the four it knows.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UiTheme? Palette { get => Theme > UiTheme.Dark ? Theme : null; set { if (value is { } v) Theme = v; } }

    /// <summary>일반 → 애니메이션: 설정's own motion (<see cref="Motion.Runs"/>); default on, local display only (older
    /// versions ignore it).</summary>
    public bool Animations { get; set; } = true;

    /// <summary>UI display language (<see cref="UiLanguage.Ko"/> or <see cref="UiLanguage.En"/>), toggled from the top bar's KO | EN switch.</summary>
    public UiLanguage Language { get; set; } = UiLanguage.Ko;

    /// <summary>읽는 자리 → 자리 맞추기 → 스킬창과 함께 움직임 (<see cref="Vision.FitAdjust.BuffFollowsBar"/>); default on, local only.</summary>
    public bool BuffFollowsBar { get; set; } = true;

    /// <summary>Tray → 표시's memory for this session (fields: never saved): what turning a part off hid, which turning it
    /// on brings back (<see cref="TrayToggles"/>).</summary>
    internal (string? Key, SlotGroup[] Groups)? TrayHiddenGroups;

    /// <summary>Before a file's values are read: what a missing value means in a saved file, where it differs from a new install's.</summary>
    void IJsonOnDeserializing.OnDeserializing() =>
        (Theme, HomeworkWithoutKey, ShownMigrated, DemColorMoved, SlotsMigrated, PicturesMigrated, ReadsShared, Version) = (UiTheme.DeepTeal, true, false, false, false, false, false, 0);

    /// <summary>The global 쿨 진행 표시 & co. (<see cref="OverlaySettings.CooldownStyle"/>) have moved into 기본 and every 개별
    /// class (the 0.21 migration, since removed); false in an older file.</summary>
    public bool CooldownLooksMoved { get; set; } = true;

    /// <summary>스킬창 읽기, 암흑수류탄 읽기 and 줄 수 읽기 became one for all once (scope-list.plan.md 2a, 2b, 2d): on where any
    /// profile (or its 직업각인) had them on (false in an older file).</summary>
    public bool ReadsShared { get; set; } = true;

    /// <summary>A saved 보스 감지 개수 of 14 (the old "모두") became 17 once, so it still means all (false in an older file).</summary>
    public bool ShownMigrated { get; set; } = true;

    /// <summary>Each profile's own <see cref="OverlayProfile.Shot"/> became image slot N once (false in an older file).</summary>
    public bool SlotsMigrated { get; set; } = true;

    /// <summary>Each profile's own picture (<see cref="Data.ProfilePictures"/>) was copied out of the shared image slots once
    /// (false in an older file).</summary>
    public bool PicturesMigrated { get; set; } = true;

    /// <summary>The screen area (physical pixels) each profile's own picture covers (<c>profile-N.png</c>), so it maps onto window
    /// spots; null = no picture, or one not of the game's screen (a backdrop only). A file, not a setting: kept out of undo.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public PixelRect?[] PictureAreas { get; set; } = new PixelRect?[OverlayProfile.Count];

    /// <summary>The profiles set back to 기본 화면 (Data.ProfilePictures.Clear): none shows the old slot picture again, also while
    /// the slots' copy (PicturesMigrated) hasn't run. A file's state, kept out of undo like PictureAreas.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public bool[] PicturesCleared { get; set; } = new bool[OverlayProfile.Count];

    /// <summary>The area of the picture the active profile shows (null: none, or a backdrop).</summary>
    [JsonIgnore]
    public PixelRect? PictureArea => ActiveProfile >= 0 && ActiveProfile < PictureAreas.Length ? PictureAreas[ActiveProfile] : null;

    /// <summary>The screen area (physical pixels) each of the 5 image slots' picture covers, so it maps onto window spots;
    /// null = empty, or a picture not of the game's screen (a backdrop only). A file, not a setting: kept out of undo.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public PixelRect?[] SlotAreas { get; set; } = new PixelRect?[OverlayProfile.Count];

    /// <summary>The area of the picture the active profile shows (null: none, or a backdrop).</summary>
    [JsonIgnore]
    public PixelRect? ShotArea => Profiles[ActiveProfile].ShotSlot is var n && n >= 0 && n < SlotAreas.Length ? SlotAreas[n] : null;

    /// <summary>뎀증 on the old default colour has turned lavender once (<see cref="BuffSettings.MoveDemColor"/>; false in an older file).</summary>
    public bool DemColorMoved { get; set; } = true;

    /// <summary>숙제 without an API key: kept by installs from before the key gate (a file without this value), not by new ones
    /// (settings-access.plan.md B, user 2026-11-11).</summary>
    public bool HomeworkWithoutKey { get; set; }

    /// <summary>Whether 숙제 runs (tab, in-game tags, clears kept): with a saved key, or on an install from before the gate.</summary>
    public bool HomeworkOn(bool hasKey) => hasKey || HomeworkWithoutKey;
    /// <summary>The 아덴 게이지 bar per "클래스/직업각인" (GaugeBar.Key): only the ones changed in the 게이지 tab; the
    /// rest use the classes.json default.</summary>
    public Dictionary<string, GaugeBarSettings> GaugeBars { get; set; } = [];

    /// <summary>Per-character choices, keyed by the character's display label.</summary>
    public Dictionary<string, CharacterSettings> Characters { get; set; } = [];
    public string? ActiveCharacter { get; set; }

    /// <summary>The character whose 직업각인 a name read only guessed (<see cref="NameSwitch"/>), until a pick or a read tells it.
    /// Saved, so a restart doesn't make the guess a known one.</summary>
    public string? GuessedCharacter { get; set; }

    /// <summary>The active 직업각인, or null when it is only guessed: 숙제 must not learn a guess for the character, nor know a
    /// character by it.</summary>
    [JsonIgnore] public string? KnownSubclass => ActiveCharacter is { } k && k != GuessedCharacter ? Characters.GetValueOrDefault(k)?.Subclass : null;

    /// <summary>코어 빌드 per "클래스 · 직업각인" (<see cref="CharacterKey"/>): kept when the character changes, one for all three
    /// 프로필 and apart from the active character. Read through <see cref="CoreOf"/>, set through <see cref="SetCore"/>.</summary>
    public Dictionary<string, CoreChoice> Cores { get; set; } = [];

    /// <summary>The best 전투력 per character × 직업각인 from the Lost Ark API (<see cref="CombatPowerBook"/>): character → 직업각인
    /// without spaces ("" = none) → value. No key or secret here: the API key lives in Windows Credential Manager only.</summary>
    public Dictionary<string, Dictionary<string, double>> CombatPower { get; set; } = [];

    /// <summary>설정 → 로아 API's 대표 캐릭터: the exact name the 원정대 lookup starts from (<see cref="ApiRoster.Root"/>); null = the
    /// character read off the 게임 메뉴.</summary>
    public string? ApiMainCharacter { get; set; }

    /// <summary>The buff lock's unlock key as entered (<see cref="Domain.BuffKey"/>), checked again at every start; null: locked.
    /// The key itself, never an "unlocked" flag (buff-lock.design.md).</summary>
    public string? BuffUnlockKey { get; set; }

    /// <summary>설정 → 로아 API: each character's best 전투력 on the 게임 메뉴 (<see cref="MenuPower"/>). Apart from
    /// <see cref="HomeworkSettings.ShowOnGrid"/>: hiding the 숙제 tags keeps these.</summary>
    public bool ApiShowCombatPower { get; set; } = true;

    /// <summary>The fights pressed for 선택 비교 (<see cref="Domain.MeterCompare"/>): "character|gate|difficulty" → the record's
    /// file name. Kept in every <see cref="CompareMode"/>, used by 선택 only.</summary>
    public Dictionary<string, string> MeterCompare { get; set; } = [];

    /// <summary>타임라인 → 비교 (user, 2026-12-15), one for all: which fight the DPS 미터기 compares with and the timeline rings.
    /// Set with <see cref="SetCompare"/>, so the older fields below follow it.</summary>
    public CompareMode CompareMode { get; set; }

    /// <summary>Written for older versions only (their 고른 기록이 없으면 최신과 비교 switch); this one never reads it.</summary>
    public bool MeterCompareOn { get; set; } = true;

    /// <summary>Written for older versions only (their timeline's 자동 비교 box); this one never reads it.</summary>
    public AutoCompare TimelineAuto { get; set; } = AutoCompare.최근클리어;

    public void SetCompare(CompareMode mode)
    {
        CompareMode = mode;
        MeterCompareOn = mode != CompareMode.선택;
        TimelineAuto = mode switch { CompareMode.최근 => AutoCompare.최근클리어, CompareMode.최고DPS => AutoCompare.최고DPS, _ => AutoCompare.끄기 };
    }

    /// <summary>Per character · raid · difficulty (<see cref="Domain.MeterCompare.Key"/>), the highest-DPS clear the user knows of
    /// (<see cref="BestRecord"/>; user, 2026-12-15). Null: never recorded (the first reading tells nothing).</summary>
    public Dictionary<string, SeenBest>? SeenBests { get; set; }

    /// <summary>표시 안 함 per "클래스 · 직업각인" ("" = 기본) for the windows shown per character (user, 2026-11-05): buff bars and
    /// the DPS 미터기. Read through <see cref="ClassProfiles.WindowsOf"/>.</summary>
    public Dictionary<string, CharacterWindows> CharacterWindows { get; set; } = [];

    /// <summary>Slots learned as stack skills per "클래스 · 직업각인" (<see cref="CharacterKey"/>): a count seen at 스킬창 맞추기 or
    /// beside timers in play. Never forgotten; a stack can come from the skill, a tripod or a core (user, 2026-10-13).
    /// Slot names, not SlotId: a name that isn't one (a hand edit) is skipped, where an enum would fail the whole file.</summary>
    public Dictionary<string, List<string>> StackSkills { get; set; } = [];

    /// <summary>★ classes: a class name stars all its 직업각인, a "클래스 · 직업각인" entry stars that one. Listed first in the pickers.</summary>
    public List<string> FavoriteClasses { get; set; } = [];

    /// <summary>★ settings (<see cref="SettingEntry.Id"/>), shown on 즐겨찾기 in the order starred.</summary>
    public List<string> FavoriteSettings { get; set; } = [];

    /// <summary>The 직업각인 last played per class (picked by hand or read off the bar): a class detected with one takes it
    /// and its 직업각인 isn't read again until asked (직업각인 다시 읽기).</summary>
    public Dictionary<string, string> SubclassHistory { get; set; } = [];

    /// <summary>Old (to 0.17): merged into <see cref="ClassDetect"/>. No longer read; still written, so every key 0.22 reads stays.</summary>
    public bool AutoSubclass { get; set; }

    /// <summary>클래스 인식 끄기 / 수동 / 자동 (class-detect.plan.md).</summary>
    public ClassDetectMode ClassDetect { get; set; } = ClassDetectMode.수동;

    /// <summary>설정 → 캐릭터's supported 직업각인 and features the user has seen (Core.Data.ClassSupport keys): anything shipped
    /// later shows NEW until the tab is opened. Null: never recorded (set at start-up, so a first run marks nothing).</summary>
    public List<string>? SeenSupport { get; set; }

    /// <summary>The rail's orbs (<see cref="RailNews"/>): per tab, the keys seen when it was last opened. Null: never recorded
    /// (set when 설정 is built, so a first run lights nothing).</summary>
    public Dictionary<string, List<string>>? RailSeen { get; set; }

    /// <summary>설정 pages' 미리보기 배경화면: null = the picked image slot's game screen (else the sample screen), "#RRGGBB" =
    /// one colour. A picture file path from before the slots loads as null (user, 2026-11-20).</summary>
    public string? PreviewBack { get; set; }

    /// <summary>전투 캔버스's inspector width in DIP, set by the splitter left of it (user, 2026-12-06); clamped when shown.</summary>
    public double InspectorWidth { get; set; } = 400;

    /// <summary>전투 캔버스's tools folded: the checks, the help line and the 인게임 설정 row hidden (user, 2026-12-06).</summary>
    public bool CanvasToolsFolded { get; set; }

    /// <summary>Skill-bar fit per viewport size, keyed "W×H" (Geometry.ViewportKey).</summary>
    public Dictionary<string, Fit> Fits { get; set; } = [];

    /// <summary>자동 맞춤 (auto-fit.plan.md): a game screen size with no fit is fitted unasked, once the skill bar shows outside a dungeon
    /// (<see cref="AutoFitPlan"/>). On by default (user, 2026-11-24); missing in older files, it loads on.</summary>
    public bool AutoFit { get; set; } = true;

    /// <summary>The readers that worked once per game area (Geometry.ViewportKey): 기능 맵 keeps them lit (<see cref="MapMemory"/>).</summary>
    public Dictionary<string, HashSet<string>> SeenReads { get; set; } = [];

    /// <summary>The reads 세팅 정보 keeps green per game area (<see cref="CardMemory"/>).</summary>
    public Dictionary<string, CardSeen> CardSeen { get; set; } = [];

    /// <summary>세팅 정보 (was 상태 카드) shown on its own over the game after a fit and on a game size that doesn't match (tray; <see cref="Domain.StatusCard"/>).</summary>
    public bool StatusCard { get; set; } = true;

    /// <summary>앱 설정 오버레이's top left as a share of the game view (0–1), set on 정보 캔버스 (user, 2026-12-06); NaN: on the 전분's
    /// spot (<see cref="SettingsCard.Place"/>). One for all.</summary>
    public double CardLeft { get; set; } = double.NaN;
    public double CardTop { get; set; } = double.NaN;

    /// <summary>앱 설정 오버레이's size on top of the game's own scale (user, 2026-12-06), <see cref="CardMinScale"/>–<see cref="CardMaxScale"/>.</summary>
    public double CardScale { get; set; } = 1;
    public const double CardMinScale = 0.6, CardMaxScale = 2;
    /// <summary>앱 설정 오버레이 불투명도 (user, 2026-12-17): one for all, like its place and size.</summary>
    public double CardOpacity { get; set; } = 1.0;

    /// <summary>The lowest 불투명도 any overlay window takes (user, 2026-12-17: every window 10%–100%).</summary>
    public const double MinOpacity = 0.1;

    /// <summary>A loaded 불투명도 back into range (SettingsStore.Normalize): missing, zero, negative or not a number reads as 1
    /// (never invisible); below <see cref="MinOpacity"/> takes it; above 1 takes 1.</summary>
    public static double ClampOpacity(double v) => !double.IsFinite(v) || v <= 0 ? 1 : Math.Clamp(v, MinOpacity, 1);

    /// <summary>앱 설정 오버레이's 보이는 시간 (user, 2026-12-06): how long it stays after a fit, a size ✗ or switched, and when asked
    /// (tray, hotkey, 지금 보기). A loading card stays the whole loading screen. One for all.</summary>
    public int CardSeconds { get => _cardSeconds; set => _cardSeconds = Math.Clamp(value, CardMinSeconds, CardMaxSeconds); }
    int _cardSeconds = 5;
    public const int CardMinSeconds = 1, CardMaxSeconds = 60;

    /// <summary>When the card shows on its own (user, 2026-12-06; <see cref="Domain.StatusCard.Wants"/>): during a loading screen, after a
    /// fit, when a game size is ✗ or was switched, and not at all, those first two, while every read is ✓ (<see cref="SettingsCard.AllSeen"/>).
    /// One for all.</summary>
    public bool CardOnLoading { get; set; } = true;
    public bool CardOnFit { get; set; } = true;
    public bool CardOnWrong { get; set; } = true;
    public bool CardQuietWhenFine { get; set; } = true;

    /// <summary>시작하기's steps kept as done: a guardian fight seen, a step skipped (<see cref="SetupGuide"/>).</summary>
    public HashSet<string> GuideDone { get; set; } = [];

    /// <summary>Game sizes the 적용 popup was told no ("Buff:110", <see cref="SizeOffer.Key"/>): never offered or switched to again
    /// (<see cref="ApplyOffer"/>).</summary>
    public HashSet<string> SizeRefused { get; set; } = [];

    /// <summary>크기 직접 입력: the game's HUD size (%) that 스킬창 맞추기 uses instead of reading it off the HP bar; null reads it.
    /// One of <see cref="HudSizes"/>.</summary>
    public double? ManualHud { get; set; }

    /// <summary>직접 입력 (on while <see cref="ManualHud"/> is set): the game's 해상도 and forced 21:9, which then give the game area
    /// instead of the black bars (Geometry.ManualViewport).</summary>
    public ManualScreen? ManualScreen { get; set; }

    /// <summary>What the last automatic 스킬창 맞추기 found: the game window's size and whether it had 21:9 bars. 직접 입력 starts from it.</summary>
    public ManualScreen? DetectedScreen { get; set; }

    /// <summary>수동 조정: fits moved and scaled by hand in the debug window and applied (적용), per game-area size (ViewportKey).
    /// Used only while <see cref="UseAdjusts"/>; kept when another mode is picked.</summary>
    public Dictionary<string, Fit> Adjusts { get; set; } = [];
    public bool UseAdjusts { get; set; }

    /// <summary>값 직접 조정 (user, 2026-11-05): the % sizes (HUD, 버프, 타겟 UI 버프 (보스)) take any whole value by − +, not only the
    /// game's presets. Off in normal play; 테스트 모드 always has it on (a video may show any size). <see cref="SetFineSizes"/>.</summary>
    public bool FineSizes { get; set; }

    /// <summary>Per class (ClassInfo.Name, or <see cref="ClassProfiles.Template"/> for a class without its own): colours
    /// learned from its icons at a fit, and what to show, where and in what colours, for you and for party members. See
    /// <see cref="ClassProfiles"/> for the order they apply in.</summary>
    public Dictionary<string, ClassSettings> Classes { get; set; } = [];

    /// <summary>프로필 1–5: each keeps a screenshot, every window's spot and size and every look (<see cref="OverlayProfile"/>).
    /// The active one's values live in the settings above (so nothing else reads profiles); <see cref="SwitchProfile"/> swaps
    /// them. Replaced on load, not added to.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public List<OverlayProfile> Profiles { get; set; } = [.. Enumerable.Range(0, OverlayProfile.Count).Select(i => new OverlayProfile { ShotSlot = i, Classes = [], GaugeBars = [], Shown = [] })];
    public int ActiveProfile { get; set; }
    /// <summary>Old (0.20–0.22) 모든 위치 프로필에 적용 marks: were read once into every profile (the 0.23 migration, removed at 0.29); now dropped at load and
    /// written empty, so an older version sees every look per profile too. Replaced on load, not added to.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public HashSet<LookGroup>? SharedLooks { get; set; } = [];

    /// <summary>The 클래스 · 직업각인 whose places and looks the live settings hold now (<see cref="SyncClass"/>); null = the
    /// profile's shared ones. The JSON name is 0.22's, which kept only the window's spot per 직업각인 under it.</summary>
    public string? PlaceKey { get; set; }
}
