namespace GaugeOverlay.Core.Domain;

/// <summary>UI display language (<see cref="Settings.Language"/>). Default is Korean; switching updates labels live while
/// keeping internal keys (tab IDs, scope IDs, CLI flags) stable.</summary>
public enum UiLanguage
{
    Ko,
    En,
}

/// <summary>Lightweight KO → EN display string lookup. Internal keys stay Korean so CLI flags, saved favorites, and tests
/// never break; UI labels pass through <see cref="T(string)"/> for display.</summary>
public static class Strings
{
    public static UiLanguage Current { get; set; } = UiLanguage.Ko;
    public static bool IsEn => Current == UiLanguage.En;

    /// <summary>Returns the English translation when <see cref="Current"/> is <see cref="UiLanguage.En"/> and a mapping exists;
    /// otherwise returns <paramref name="ko"/> unchanged.</summary>
    public static string T(string ko) =>
        Current == UiLanguage.En && En.TryGetValue(ko, out var en) ? en : ko;

    /// <summary>Inline bilingual selector for formatted or dynamic strings.</summary>
    public static string T(string ko, string en) => Current == UiLanguage.En ? en : ko;

    static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        // Top bar & window
        ["프로필"] = "Profile",
        ["테스트"] = "Test",
        ["방송·캡처에서 숨김"] = "Hide from capture",
        ["편집할 직업각인"] = "Editing engraving",
        ["직업 검색"] = "Search class",
        ["지금 캐릭터"] = "Current",
        ["끄기"] = "Off",
        ["켜기"] = "On",
        ["자동"] = "Auto",
        ["오버레이 항상 표시 중: 자동으로 둔 오버레이를 던전 밖에서도 표시합니다."] =
            "Always Show Overlays is active: Auto-mode overlays are shown outside dungeons.",
        ["테스트 모드 끄기"] = "Exit Test Mode",
        ["테스트 모드 끄기: 전에 쓰던 프로필로 돌아갑니다."] = "Exit Test Mode: return to your previous profile.",
        ["테스트 모드를 켜면 자동으로 이 프로필이 됩니다. 옵션과 위치가 따로 저장되고, 끄면 전에 쓰던 프로필로 돌아갑니다."] =
            "Test Mode automatically switches to this profile. Options and positions are saved separately, and exiting restores your previous profile.",
        ["언어"] = "Language",
        ["한국어"] = "한국어",
        ["English"] = "English",

        // Rail group headings
        ["전투기록"] = "Records",
        ["게임 설정"] = "Game",
        ["전투 오버레이"] = "Combat Overlay",
        ["레이드"] = "Raid",
        ["정보 오버레이"] = "Info Overlay",
        ["파티"] = "Party",
        ["앱"] = "App",

        // Rail areas
        ["즐겨찾기"] = "Favorites",
        ["기능 맵"] = "Feature Map",
        ["타임라인"] = "Timeline", ["원정대"] = "Roster",
        ["인게임 설정"] = "In-Game Settings",
        ["화면 인식 설정"] = "Screen Detection",
        ["직업 인식"] = "Class Detection",
        ["전투 캔버스"] = "Combat Canvas",
        ["스킬창"] = "Skill Bar",
        ["아덴 게이지"] = "Identity Gauge",
        ["버프 줄"] = "Buff Bars",
        ["단심"] = "C&J",
        ["암수"] = "Dark Grenade",
        ["서포터 보조"] = "Support Assist",
        ["DPS 미터기"] = "DPS Meter",
        ["정보 캔버스"] = "Info Canvas",
        ["캐릭 정보 오버레이"] = "Char Info Overlay",
        ["앱 설정 오버레이"] = "App Status Overlay",
        ["알림 오버레이"] = "Notice Overlay",
        ["파티 공유"] = "Party Sharing",
        ["키·단축키"] = "Keys & Hotkeys",
        ["로아 API"] = "Lost Ark API",
        ["시스템 성능"] = "Performance",
        ["경고"] = "Warnings",
        ["테마·업데이트"] = "Theme & Updates",

        // Rail subtitles & section tabs
        ["(HP 간소화, 줄수, 대난투 체력)"] = "(HP format, bars, brawl HP)",
        ["창 구성"] = "Layout",
        ["내 스킬"] = "My Skills",
        ["칸 모양"] = "Slot Style",
        ["막대"] = "Bar",
        ["버프 막대"] = "Buff Bars",
        ["디버프 창"] = "Debuff Window",
        ["체력 창"] = "Party HP",
        ["막대·상자 모양"] = "Bar & Box Style",
        ["미터기 읽기"] = "Meter Capture",
        ["미터기 창"] = "Meter Window",
        ["연결"] = "Connection",
        ["파티원 모양"] = "Member Style",
        ["순서"] = "Order",
        ["보내기·받기"] = "Send & Receive",
        ["보스 인식"] = "Boss Detection",
        ["관문별 창"] = "Per-Gate Windows",
        ["게임 키"] = "Game Keys",
        ["앱 단축키"] = "App Hotkeys",

        // Area lead descriptions
        ["★를 단 설정을 한곳에서 바꿉니다. 설정 행을 오른쪽 클릭하거나, 검색 결과의 ☆로 답니다."] =
            "Edit all starred (★) settings in one place. Right-click any setting row or click ☆ in search results to pin it.",
        ["오버레이 창을 한눈에 보고 켜고 끕니다. 언제 보일지도 여기서 정합니다."] =
            "View and toggle every screen reader and overlay window at a glance.",
        ["지금 플레이하는 캐릭터와 코어 빌드입니다."] =
            "Your active character detection and Ark Grid core build settings.",
        ["스킬 칸을 켜고 끄고, 스킬마다 보이기와 색을 정합니다. 칸 모양은 모든 칸의 쿨 표시입니다."] =
            "Toggle skill slots, customize per-skill colors, and choose cooldown animation styles.",
        ["아덴 게이지를 읽는 직업각인의 막대입니다. 따로로 하면 자기 창에 그려집니다."] =
            "Identity Gauge bar for supported engravings. Detach to move it independently.",
        ["단죄·심판 룬의 심판 시간입니다."] =
            "Conviction & Judgment rune timer (read from your buff row icon).",
        ["내 버프 줄에서 찾아 남은 시간을 막대로 보여 줍니다."] =
            "Displays remaining durations for buffs detected on your buff row.",
        ["보스에 걸린 암흑수류탄의 남은 시간입니다."] =
            "Tracks remaining Dark Grenade and Splendid Dark Grenade timers on the boss.",
        ["내 파티의 다른 세 명 체력을 막대나 상자로 보여 줍니다."] =
            "Displays HP and shields of your other three party members.",
        ["전투력과 변경점, 스킬 정보 값을 한 창에 보여 줍니다."] =
            "Shows Combat Power, recent build changes, and skill details in one overlay.",
        ["게임 위에 지금 캐릭터, 게임 설정 값, 기능마다 읽고 있는지를 보여 줍니다."] =
            "Shows your current character, game settings, and active readers on screen.",
        ["앱 알림을 게임 화면 위에 짧게 띄웁니다. 보일 시간과 보여 줄 알림을 고릅니다."] =
            "Briefly shows app notices over the game. Configure duration and topics.",
        ["보스가 받은 피해 중 각자의 몫(딜지분, 찬조)을 보여 줍니다."] =
            "Shows live DPS, damage share, and support contribution from the Combat Analyzer.",
        ["연결, 파티원 칸의 모양과 순서, 보내고 받을 것을 정합니다."] =
            "Configure P2P party connection, teammate layout, order, and sync options.",
        ["보스를 인식하고, 줄 수 창과 디버프 창을 관문마다 켭니다."] =
            "Configure boss recognition, HP bar counter, and per-gate debuff windows.",
        ["원정대 캐릭터의 이번 주 숙제와 저장된 전투를 봅니다. 전투를 열어 시간 순으로 보고, 둘을 골라 비교합니다."] =
            "View roster weekly homework and saved combat timelines. Open or compare fights.",
        ["게임 화면에 스킬창을 맞추고, 게임 설정 값과 오버레이를 띄울 모니터를 정합니다."] =
            "Auto-fit your skill bar, match in-game UI scales, and choose the display monitor.",
        ["기능마다 게임 화면의 어디를 읽는지 보고, 어긋난 칸을 맞춥니다."] =
            "Inspect screen capture regions per feature and fine-tune misaligned boxes.",
        ["게임에서 쓰는 스킬 키와 이 앱의 단축키입니다."] =
            "Configure in-game skill keybinds and GaugeOverlay global hotkeys.",
        ["로스트아크 오픈 API 키를 넣으면 캐릭터 정보를 서버에서 직접 받아 옵니다."] =
            "Enter your Lost Ark Open API key to fetch roster and character build data.",
        ["화면을 읽고 오버레이를 그리는 횟수입니다. 프레임이 떨어지면 낮춰 보세요."] =
            "Adjust screen capture and overlay redraw rates. Lower if FPS drops.",
        ["되돌리기 어려운 작업 전에 묻는 경고를 켜고 끕니다."] =
            "Toggle confirmation prompts before destructive actions.",
        ["화면 테마, 애니메이션, 업데이트, 전체 초기화입니다."] =
            "Configure theme, animations, updates, and full reset.",

        // Search, favorites, app settings, update button
        ["설정 검색 Ctrl+F"] = "Search settings Ctrl+F",
        ["★ 즐겨찾기에 추가"] = "★ Add to Favorites",
        ["즐겨찾기에서 빼기"] = "Remove from Favorites",
        ["테마"] = "Theme",
        ["애니메이션"] = "Animations",
        ["업데이트"] = "Updates",
        ["업데이트 확인"] = "Check for updates",
        ["업데이트 받는 중…"] = "Downloading update…",
        ["최신 버전입니다"] = "Up to date",
        ["확인하지 못했습니다"] = "Check failed",
        ["전체 초기화"] = "Reset all settings",
        ["기본값으로"] = "Reset defaults",
        ["로스트아크"] = "Lost Ark",
        ["딥 틸"] = "Deep Teal",
        ["그래파이트"] = "Graphite",
        ["아크라시아 밤"] = "Arkesia Night",
        ["밝게"] = "Light",
        ["어둡게"] = "Dark",
        ["Windows 설정 따름"] = "Follow Windows",
        ["바꾼 설정은 바로 저장되고 오버레이에도 바로 보입니다. 파티원에게 보내려면 파티 공유 → 보내기·받기에서 따로 보내세요."] =
            "Changes save and apply to the overlay immediately. To share with your party, use Party Sharing → Send & Receive.",

        // Feature map & resource check
        ["리소스 검사"] = "Resource Check",
        ["전체"] = "Total",
        ["부분별"] = "Per-part",
        ["화면 캡처 (모든 읽기가 같이 씀)"] = "Screen Capture (shared)",
        ["스킬창 읽기"] = "Skill Bar Read",
        ["스킬 쿨다운"] = "Skill Cooldown",
        ["스킬창 표시"] = "Skill Bar Render",
        ["버프"] = "Buffs",
        ["렌더링 · 런타임"] = "Render & Runtime",
        ["그 밖"] = "Other",
        ["화면 인식 설정"] = "Screen Detection",
        ["보스 체력"] = "Boss HP",
        ["콘텐츠 인식"] = "Content Detection",
        ["켜짐"] = "On",
        ["꺼짐"] = "Off",

        // Common settings pages & quick menus
        ["업데이트 채널"] = "Update channel",
        ["안정"] = "Stable",
        ["베타"] = "Beta",
        ["시작할 때 자동 업데이트"] = "Auto-update on launch",
        ["합쳐서 / 따로"] = "Combined / Separate",
        ["합쳐서"] = "Combined",
        ["따로"] = "Separate",
        ["빈 칸 줄이기"] = "Collapse empty slots",
        ["색"] = "Color",
        ["기본"] = "Default",
        ["개인 설정"] = "Custom",
        ["일반스킬 색 동일"] = "Unified normal skill color",
        ["설정에서 더 보기 →"] = "More in Settings →",
        ["칸 개별 이동"] = "Move slots individually",
        ["크기 연동"] = "Link sizes",
        ["크기 조절"] = "Resize",
        ["자석"] = "Snap",
        ["프로필 모두 적용"] = "Apply to all profiles",
        ["되돌리기"] = "Undo",
        ["다시 실행"] = "Redo",
        ["복사"] = "Copy",
        ["배경판"] = "Background plate",
        ["배경판 불투명도"] = "Plate opacity",
        ["배치"] = "Placement",
        ["칸 맞춤"] = "Snap to grid",
        ["자유 배치"] = "Free placement",
        ["칸 배치"] = "Slot order",
        ["키 표시"] = "Show keys",
        ["나"] = "Me",
        ["파티원"] = "Party",
        ["꺼진 창"] = "Hidden windows",
        ["1:1 크기"] = "1:1 Scale",
        ["시뮬레이션"] = "Simulate",
        ["초기화"] = "Reset",

        // Tray menu
        ["설정"] = "Settings",
        ["설정 열기"] = "Open Settings",
        ["오버레이 표시"] = "Show Overlay",
        ["오버레이 보이기"] = "Show Overlay",
        ["오버레이 숨기기"] = "Hide Overlay",
        ["편집 모드"] = "Edit Mode",
        ["편집 모드 끝내기"] = "Exit Edit Mode",
        ["자동 맞추기"] = "Auto-Fit",
        ["자동 맞추기 (직업 확인 포함)"] = "Auto-Fit (with class check)",
        ["동영상 (테스트 모드)"] = "Video (Test Mode)",
        ["맨 앞 창 따라가기"] = "Follow foreground window",
        ["오버레이 항상 표시"] = "Always Show Overlays",
        ["표시할 창"] = "Visible Windows",
        ["스킬 칸"] = "Skill Slots",
        ["단심 창"] = "C&J Window",
        ["암수 창"] = "Dark Grenade Window",
        ["줄 수 창"] = "HP Bar Counter",
        ["파티원 창"] = "Party Members",
        ["줄 수 읽기 (모든 레이드)"] = "Read HP bars (all raids)",
        ["자동 인식"] = "Auto-detect",
        ["튜토리얼 시작하기"] = "Start Tutorial",
        ["앱 설정 오버레이 자동 표시"] = "Auto-show App Status Overlay",
        ["앱 설정 오버레이 보기"] = "Show App Status Overlay",
        ["직업각인 다시 읽기"] = "Re-detect Engraving",
        ["아이콘 다시 읽기"] = "Re-read Icons",
        ["스킬 정보"] = "Skill Info",
        ["호스트 시작"] = "Start Host",
        ["참가…"] = "Join…",
        ["참가 코드 복사"] = "Copy Join Code",
        ["나가기"] = "Leave",
        ["전투"] = "Combat",
        ["비전투"] = "Non-Combat",
        ["인식"] = "Detection",
        ["진단"] = "Diagnostics",
        ["끝내기"] = "Exit",
        ["종료"] = "Exit",
    };
}
