namespace GaugeOverlay.Core.Domain;

/// <summary>Where a setting is stored, as 설정 shows it (settings-redesign.plan.md): in the profile, in the profile's 직업각인, or
/// shared by every profile and 직업각인; or per character (직업 인식's 직업각인 and 코어 빌드: facts about the character).</summary>
public enum Scope { Profile, Class, Global, Character }

/// <summary>The scope mark of each 설정 section (on its header) and of the rows whose scope differs from their header's (a small
/// mark after the label). One table, so a page's marks are data: add a row to <see cref="Headers"/> or
/// <see cref="RowExceptions"/> and the page shows it. Names are the section's and the row's label as the page shows them
/// (a single-section area repeats its own name as the section).</summary>
public static class ScopeMarks
{
    public const string Skills = "스킬창", Gauge = "아덴 게이지", Judgment = "단심", Buffs = "버프 줄", Amsu = "암수", Durability = "내구도", Meter = "DPS 미터기",
        Raid = "레이드", Support = "서포터 보조", Party = "파티 공유", PartyMembers = "파티원 모양", Character = "직업 인식", NonCombat = "캐릭 정보 오버레이", AppCard = "앱 설정 오버레이", Notices = "알림 오버레이", Records = "원정대 · 타임라인";

    /// <summary>A checkbox's label is keyed with this in front, so a checkbox and a row sharing a label (기타) get their own marks.</summary>
    const string CheckPrefix = "[v] ";

    /// <summary>Header scope by (area, section). 합쳐서 / 따로 is <c>Settings.Apart</c>, one per profile (ApartHelp: every
    /// 직업각인 of the profile shares it); 내 스킬 and 칸 모양 hold the boxes' looks, per 직업각인 of each profile.</summary>
    static readonly Dictionary<(string Area, string Section), Scope> Headers = new()
    {
        [(Skills, "창 구성")] = Scope.Profile,
        [(Skills, "내 스킬")] = Scope.Class,
        [(Skills, "칸 모양")] = Scope.Class,
        [(Gauge, Gauge)] = Scope.Class,
        [(Gauge, "막대")] = Scope.Class,
        // 단심 and 암수 are 직업각인 looks (Target.Judgment / Amsu); 버프 막대, 디버프 숨김 and 줄 수 창 are one per profile
        // (ProfileEntry.TakeProfileWide); the meter's, the raid's, the support window's and the party's settings are on the live
        // Settings. 파티원 모양's boxes are kept per profile and per class (ClassShow.Members; a class's 직업각인 share them).
        [(Judgment, Judgment)] = Scope.Class,
        [(Buffs, "버프 막대")] = Scope.Profile,
        [(Buffs, "디버프 창")] = Scope.Profile,
        [(Amsu, Amsu)] = Scope.Class,
        [(Durability, Durability)] = Scope.Profile,
        [(NonCombat, NonCombat)] = Scope.Global,   // app → user, but one for all (user, 2026-12-06: 정보 캔버스 is global): ScopeList.UserExceptions
        [(AppCard, AppCard)] = Scope.Global,
        [(Notices, Notices)] = Scope.Global,   // 알림 오버레이 (notice-overlay.plan.md, user 2026-12-07): one for all   // 앱 설정 오버레이 자동 표시 is Settings.StatusCard, one for all (was tray-only)
        [(Meter, "미터기 읽기")] = Scope.Global,
        [(Meter, "미터기 창")] = Scope.Class,
        [(Raid, "보스 인식")] = Scope.Global,
        [(Raid, "관문별 창")] = Scope.Global,
        [(Support, "체력 창")] = Scope.Global,
        [(Support, "막대·상자 모양")] = Scope.Global,
        [(Party, PartyMembers)] = Scope.Class,
        [(Party, "연결")] = Scope.Global,
        [(Party, "순서")] = Scope.Global,
        [(Party, "보내기·받기")] = Scope.Global,
        // 직업각인 and 코어 빌드 are kept per character (Settings.Characters, Cores); 인식 방식 below is one for all.
        [(Character, Character)] = Scope.Character,
    };

    /// <summary>Rows that differ from their section's header, by (area, section): label → own scope.</summary>
    public static IReadOnlyDictionary<(string Area, string Section), IReadOnlyDictionary<string, Scope>> RowExceptions { get; } =
        new Dictionary<(string, string), IReadOnlyDictionary<string, Scope>>
        {
            // 빈 칸 줄이기 is in the 직업각인's look (OverlayProfile), though 합쳐서 / 따로 above it is the profile's.
            [(Skills, "창 구성")] = new Dictionary<string, Scope> { [CheckPrefix + "빈 칸 줄이기"] = Scope.Class },
            // 스킬창 읽기 (Overlay.SkillRead) is one for all (scope-list.plan.md 2a); 쿨 숫자 크기 is the 직업각인's box look (2f).
            [(Skills, "칸 모양")] = new Dictionary<string, Scope> { [CheckPrefix + "스킬창 읽기"] = Scope.Global, ["스킬창 인식"] = Scope.Global },
            // 게이지 읽기 is Gauge.ReadMode, one value for everything.
            [(Gauge, Gauge)] = new Dictionary<string, Scope> { ["게이지 읽기"] = Scope.Global },
            // 읽을 칸 수 (Buffs.Count) and 자동 (Buffs.RaidOnly) are on the live settings; the debuff boxes' sizes are per 직업각인 (DebuffBoxes).
            // "…에서 숨기기" hides a bar for 편집 중's 직업각인 (OverlayProfile.HiddenBuffs).
            [(Buffs, "버프 막대")] = new Dictionary<string, Scope> { ["모든 버프"] = Scope.Global, ["버프 읽을 칸 수"] = Scope.Global, ["버프 인식"] = Scope.Global, [CheckPrefix + Any + "에서 숨기기"] = Scope.Class },
            [(Buffs, "디버프 창")] = new Dictionary<string, Scope>
            {
                ["디버프 창"] = Scope.Global,
                ["내 색 너비"] = Scope.Class, ["내 색 높이"] = Scope.Class, ["교체 너비"] = Scope.Class, ["교체 높이"] = Scope.Class,
                ["번개 너비"] = Scope.Class, ["번개 높이"] = Scope.Class,
            },
            // 미터기 창: the look is per 직업각인 (표시 방식, DPS 그래프, colours, 배경, 불투명도); what it counts is MeterSettings.
            [(Meter, "미터기 창")] = new Dictionary<string, Scope>
            {
                ["범위"] = Scope.Global, ["수치"] = Scope.Global, ["그래프 범위"] = Scope.Global, [CheckPrefix + "서포터 · 찬조"] = Scope.Global,
                [CheckPrefix + "기타"] = Scope.Global, [CheckPrefix + "% 로 비교"] = Scope.Global,
                // 글자 크기 is MeterSettings.Fonts, one set for every character (user, 2026-11-28).
                ["헤더"] = Scope.Global, ["행"] = Scope.Global, ["그래프"] = Scope.Global, ["버프 적용률"] = Scope.Global, ["전투 대기"] = Scope.Global,
            },
            // 보스 체력 간소화 and 대난투 체력 표시 show the boss HP read: one per profile (OverlayProfile.Shows, scope-list.plan.md 2e).
            [(Raid, "보스 인식")] = new Dictionary<string, Scope>
            {
                [CheckPrefix + "보스 체력 간소화"] = Scope.Profile, [CheckPrefix + "대난투 체력 표시 (모든 대난투 레이드)"] = Scope.Profile,
            },
            // 버프 적용률 표시 is the meter's column, one per profile (OverlayProfile.Shows); 계산 stays one for all.
            // 스킬 사용 횟수 (스킬, 표시 이름, 그래프 범위 따라 세기) is per 직업각인 in each profile (OverlayProfile.MeterSkills, user 2026-12-02).
            [(Meter, "미터기 읽기")] = new Dictionary<string, Scope>
            {
                ["버프 적용률 표시"] = Scope.Profile, ["스킬"] = Scope.Class, ["표시 이름"] = Scope.Class, [CheckPrefix + "그래프 범위 따라 세기"] = Scope.Class,
            },
            // 오버레이 표시's 자동일 때, one per profile (OverlayProfile.Shows).
            [("기능 맵", "기능 맵")] = new Dictionary<string, Scope> { ["자동일 때"] = Scope.Profile },
            // 인식 방식 (Settings.ClassDetect) is one for all.
            [(Character, Character)] = new Dictionary<string, Scope> { ["인식 방식"] = Scope.Global },
            // 표시 is per 직업각인 inside each profile (OverlayProfile.SupportModes); the window's place, size, look and thresholds are one for all.
            [(Support, "체력 창")] = new Dictionary<string, Scope> { ["표시"] = Scope.Class },
            // 암수 is a 직업각인 look, its 읽기 빈도 and 암흑수류탄 읽기 one for all (user, 2026-12-02; ProfileEntry.ApplyTo keeps the live ones).
            [(Amsu, Amsu)] = new Dictionary<string, Scope> { [CheckPrefix + "암흑수류탄 읽기"] = Scope.Global, ["읽기 빈도"] = Scope.Global, ["폭탄 찾기"] = Scope.Global },
            [(Durability, Durability)] = new Dictionary<string, Scope> { ["내구도 인식"] = Scope.Global },
            // 구간 비교 (Settings.Phases, one per profile): its switch and T1–T3's look. A gate line's 단계 and 알림 are the page's one for all.
            [(Records, Records)] = new Dictionary<string, Scope>
            {
                [CheckPrefix + "구간 비교"] = Scope.Profile,
                ["T1 색"] = Scope.Profile, ["T1 선 모양"] = Scope.Profile, ["T1 두께"] = Scope.Profile, [CheckPrefix + "T1 표시"] = Scope.Profile, [CheckPrefix + "T1 구간 계산"] = Scope.Profile,
                ["T2 색"] = Scope.Profile, ["T2 선 모양"] = Scope.Profile, ["T2 두께"] = Scope.Profile, [CheckPrefix + "T2 표시"] = Scope.Profile, [CheckPrefix + "T2 구간 계산"] = Scope.Profile,
                ["T3 색"] = Scope.Profile, ["T3 선 모양"] = Scope.Profile, ["T3 두께"] = Scope.Profile, [CheckPrefix + "T3 표시"] = Scope.Profile, [CheckPrefix + "T3 구간 계산"] = Scope.Profile,
            },
        };

    /// <summary>The scope of the section's header; null: the section carries no mark yet.</summary>
    public static Scope? Of(string area, string section) => Headers.TryGetValue((area, section), out var s) ? s : null;

    /// <summary>The row's own scope when it differs from its header's; null: it takes the header's.</summary>
    public static Scope? Row(string area, string section, string row, bool isCheck = false)
    {
        if (!RowExceptions.TryGetValue((area, section), out var rows)) return null;
        string prefix = isCheck ? CheckPrefix : "", label = row.Trim();
        if (rows.TryGetValue(prefix + label, out var s)) return s;
        // A label with a name in it ("워로드 · 고독한기사에서 숨기기") is keyed by its ending after Any.
        foreach (var (key, scope) in rows)
            if (key.StartsWith(prefix + Any, StringComparison.Ordinal) && label.EndsWith(key[(prefix.Length + Any.Length)..], StringComparison.Ordinal))
                return scope;
        return null;
    }

    /// <summary>In a row key, stands for the 직업각인 or character name at the start of the label.</summary>
    public const string Any = "*";

    /// <summary>Every section with a header mark.</summary>
    public static IEnumerable<(string Area, string Section)> MarkedSections => Headers.Keys;

    /// <summary>The scope of a window on the 복사 page (복사할 창): 버프 막대, 디버프 창's 숨김 and 줄 수 창 are one per profile
    /// (<see cref="WindowCopy.ProfileWide"/>); every other one is per 직업각인 in the profile.</summary>
    public static Scope Window(CopyWindow window) => WindowCopy.ProfileWide(window) ? Scope.Profile : Scope.Class;

    /// <summary>A mark on the 복사 page: it is not about the picked profile, so the tip names no profile.</summary>
    public static string CopyTip(Scope scope) => scope switch
    {
        Scope.Profile => "프로필마다 따로 저장되는 설정입니다.",
        Scope.Class => "프로필 안에서 직업각인마다 따로 저장되는 설정입니다.",
        Scope.Character => "캐릭터마다 따로 저장되는 설정입니다.",
        _ => "모든 프로필과 직업각인이 같이 쓰는 설정입니다.",
    };

    /// <summary>The mark's tooltip and screen-reader name. <paramref name="activeProfile"/> is 0-based; <paramref name="classKey"/>
    /// is 편집 중's entry key (null or blank: 기본).</summary>
    public static string Tip(Scope scope, int activeProfile, string? classKey) => scope switch
    {
        Scope.Profile => $"프로필 {activeProfile + 1}에 저장됩니다. 프로필마다 따로입니다.",
        Scope.Class => $"{ProfileBadge.Text(activeProfile, classKey)}에 저장됩니다. 프로필과 직업각인마다 따로입니다.",
        Scope.Character => "지금 고른 캐릭터에 저장됩니다. 캐릭터마다 따로입니다.",
        _ => "모든 프로필과 직업각인이 같이 씁니다.",
    };

    /// <summary>The letter in the 직업각인 mark: the 직업각인's first letter ("포" for "블래스터 · 포격 모드"), 기 for 기본.</summary>
    public static string Initial(string? classKey)
    {
        string name = ProfileBadge.SubclassName(classKey).Trim();
        return name.Length == 0 ? "기" : System.Globalization.StringInfo.GetNextTextElement(name);
    }
}
