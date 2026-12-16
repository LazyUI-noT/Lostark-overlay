using System.Text.RegularExpressions;
namespace GaugeOverlay.Core.Domain;

/// <summary>A group of 설정's rail: its name, the 기능 Map's colour for it ("": neutral), and its areas in order.</summary>
public sealed record RailGroup(string Name, string Color, IReadOnlyList<string> Areas);

/// <summary>The 기능 Map's groups, in one place so the rail and the map can't drift apart.</summary>
public static partial class FeatureMap
{
    const string Game = "#868E96", Skill = "#4C6EF5", Buff = "#2F9E44", Record = "#E8590C", Raid = "#AE3EC9", Homework = "#0C8599", Party = "#D6336C";

    /// <summary>The colours the map's boxes use; each group's colour is one of them.</summary>
    public static IReadOnlyList<string> Colours { get; } = [Game, Skill, Buff, Record, Raid, Homework, Party];

    /// <summary>설정's rail, top to bottom (settings-reorg.plan.md): 즐겨찾기 and 기능 Map alone, then the groups.</summary>
    public static IReadOnlyList<RailGroup> Rail { get; } =
    [
        new("", "", ["즐겨찾기"]),
        new("", "", ["기능 맵"]),
        new("전투기록", Record, ["타임라인", "원정대"]),   // right under 기능 맵 (user, 2026-12-07); one page from then to 2026-12-15 (roster-timeline.plan.md)
        new("게임 설정", Game, ["인게임 설정", "화면 인식 설정"]),   // 화면·인식's two sections are tabs (rail-split.plan.md, user 2026-11-17)
        new("전투 오버레이", Skill, ["직업 인식", "전투 캔버스", "스킬창", "아덴 게이지", "버프 줄", "단심", "암수", "서포터 보조"]),   // 전투 캔버스 is the canvas of these windows (preview-images.plan.md 1, user 2026-11-20)
        new("레이드", Raid, ["레이드", "DPS 미터기"]),   // DPS 미터기 beside 레이드 (user, 2026-11-10)
        new("정보 오버레이", Homework, ["정보 캔버스", "캐릭 정보 오버레이", "앱 설정 오버레이", "알림 오버레이", "내구도"]),   // user, 2026-12-06: was 비전투 오버레이; 정보 캔버스 is the canvas of its windows, as 전투 캔버스 is of the fight's. 캐릭 정보 오버레이 (was 비전투 오버레이, then 세팅 오버레이), 앱 설정 오버레이 (was 세팅 정보, then 앱 세팅)
        new("파티", Party, ["파티 공유"]),
        new("앱", "", ["키·단축키", "시스템 성능", "로아 API", "경고", "테마·업데이트"]),   // 시스템 성능: user, 2026-11-11
    ];

    /// <summary>Rail areas drawn indented: the windows a canvas page (전투 캔버스, 정보 캔버스) above them shows.</summary>
    public static IReadOnlySet<string> RailIndented { get; } = new HashSet<string> { "스킬창", "아덴 게이지", "버프 줄", "단심", "암수", "서포터 보조", "내구도", "캐릭 정보 오버레이", "앱 설정 오버레이", "알림 오버레이" };

    /// <summary>A rail tab's second line, smaller and dimmer under its name.</summary>
    public static IReadOnlyDictionary<string, string> RailSubtitles { get; } = new Dictionary<string, string>
    {
        ["레이드"] = "(HP 간소화, 줄수, 대난투 체력)",
    };

    /// <summary>Setting ids (<see cref="SettingEntry.Id"/>: area/section/label) saved under an area's old name (0.30 renames; the
    /// 0.25 ones expired at 0.30, decisions/process.md "Code audit").</summary>
    static readonly (string Old, string New)[] RenamedPrefixes =
    [
        ("비전투 오버레이/비전투 오버레이/", "캐릭 정보 오버레이/캐릭 정보 오버레이/"),   // renamed 2026-12-06 (user)
        ("세팅 오버레이/세팅 오버레이/", "캐릭 정보 오버레이/캐릭 정보 오버레이/"), ("앱 세팅/앱 세팅/", "앱 설정 오버레이/앱 설정 오버레이/"),   // and again the same day
        ("내 오버레이/", "전투 캔버스/"),   // renamed 2026-12-06 (user)
        ("서포터/서포터 창/", "서포터 보조/체력 창/"), ("서포터/", "서포터 보조/"),   // renamed 2026-12-08 (canvas-quick-menu.plan.md 5)
    ];

    /// <summary>Rows that moved whole. Exact ids: a prefix would also catch the section's other rows.</summary>
    // Renames newer than 0.24 only (older ones expired, decisions.md "Code audit"); the last row: auto-fit.plan.md.
    static readonly Dictionary<string, string> MovedIds = new()
    {
        ["화면·인식/감지/감지"] = "화면·인식/읽는 자리/읽는 자리",
        ["타임라인/타임라인/실시간 비교"] = "타임라인/타임라인/고른 기록이 없으면 최신과 비교",   // the row's 실시간 비교 is the pick now (user, 2026-12-08)
        ["타임라인/타임라인/고른 기록이 없으면 최신과 비교"] = "타임라인/타임라인/비교",   // the switch became one of three choices (user, 2026-12-15)
        ["원정대/원정대/아이템 레벨이 바뀌면 레이드 자동으로 다시 고르기 (모든 캐릭터)"] = "원정대/원정대/레이드 자동 적용 (모든 캐릭터)",   // renamed on the merged page (user, 2026-12-07)
        ["화면·인식/읽는 자리/읽는 자리"] = "화면 인식 설정/화면 인식 설정/화면 인식 설정",
        ["키·단축키/앱 단축키/스킬창 다시 맞추기 (직업 확인 포함)"] = "키·단축키/앱 단축키/자동 맞추기 (직업 확인 포함)",
        // 끄기 / 표시 안 함 / 켜기 became 미터기 읽기 and 미터기 창 표시 (2026-12-02); a ★ goes to the reading switch it mostly was
        ["DPS 미터기/미터기 읽기/미터기"] = "DPS 미터기/미터기 읽기/미터기 읽기",
        ["비전투 오버레이/비전투 오버레이/비전투 오버레이 표시"] = "캐릭 정보 오버레이/캐릭 정보 오버레이/캐릭 정보 오버레이 표시",
        // 자동 표시 and 보이는 시간 (user, 2026-12-06)
        ["캐릭 정보 오버레이/캐릭 정보 오버레이/캐릭 정보 오버레이 표시"] = "캐릭 정보 오버레이/캐릭 정보 오버레이/캐릭 정보 오버레이 자동 표시",
        ["캐릭 정보 오버레이/캐릭 정보 오버레이/로딩 후 시간"] = "캐릭 정보 오버레이/캐릭 정보 오버레이/보이는 시간",
        ["키·단축키/앱 단축키/세팅 정보 보기"] = "키·단축키/앱 단축키/앱 설정 오버레이 보기",
        ["키·단축키/앱 단축키/앱 세팅 보기"] = "키·단축키/앱 단축키/앱 설정 오버레이 보기",
        ["세팅 오버레이/세팅 오버레이/세팅 오버레이 표시"] = "캐릭 정보 오버레이/캐릭 정보 오버레이/캐릭 정보 오버레이 표시",
        ["앱 세팅/앱 세팅/앱 세팅 자동 표시"] = "앱 설정 오버레이/앱 설정 오버레이/앱 설정 오버레이 자동 표시",
        // 시스템 성능 names (user, 2026-12-06)
        ["시스템 성능/시스템 성능/초당 그리기 횟수"] = "시스템 성능/시스템 성능/오버레이 FPS",
        ["시스템 성능/시스템 성능/초당 읽기 횟수"] = "시스템 성능/시스템 성능/인식 속도 상한",
        ["시스템 성능/시스템 성능/서포터 체력 읽기"] = "시스템 성능/시스템 성능/파티창 체력 인식",
        ["시스템 성능/시스템 성능/보스 체력 읽기 주기"] = "시스템 성능/시스템 성능/보스 체력 인식",
        ["DPS 미터기/미터기 읽기/보스 체력 읽기 주기"] = "DPS 미터기/미터기 읽기/보스 체력 인식",
        ["서포터/서포터 창/서포터 창"] = "서포터 보조/체력 창/체력 창",   // canvas-quick-menu.plan.md 5
        ["레이드/관문별 창/빛날 줄 수"] = "레이드/관문별 창/줄 · 알림",   // the chips became the line bar (2026-12-13)
        ["레이드/관문별 창/빛날 HP %"] = "레이드/관문별 창/HP % · 알림",
        ["아덴 게이지/아덴 게이지/켜기"] = "아덴 게이지/아덴 게이지/전투자원 창 켜기",   // 설정 검색 finds it by the window's name (2026-12-13)
        // phase-lines.plan.md: one look for all lines; which lines split is the line bar in 레이드 (user, 2026-12-14)
        ["타임라인/타임라인/T1 색"] = "타임라인/타임라인/선 색", ["타임라인/타임라인/T2 색"] = "타임라인/타임라인/선 색", ["타임라인/타임라인/T3 색"] = "타임라인/타임라인/선 색",
        ["타임라인/타임라인/T1 선 모양"] = "타임라인/타임라인/선 모양", ["타임라인/타임라인/T2 선 모양"] = "타임라인/타임라인/선 모양", ["타임라인/타임라인/T3 선 모양"] = "타임라인/타임라인/선 모양",
        ["타임라인/타임라인/T1 두께"] = "타임라인/타임라인/선 두께", ["타임라인/타임라인/T2 두께"] = "타임라인/타임라인/선 두께", ["타임라인/타임라인/T3 두께"] = "타임라인/타임라인/선 두께",
        ["타임라인/타임라인/T1 표시"] = "타임라인/타임라인/선 색", ["타임라인/타임라인/T2 표시"] = "타임라인/타임라인/선 색", ["타임라인/타임라인/T3 표시"] = "타임라인/타임라인/선 색",
        ["타임라인/타임라인/T1 구간 계산"] = "레이드/관문별 창/줄 · 알림", ["타임라인/타임라인/T2 구간 계산"] = "레이드/관문별 창/줄 · 알림", ["타임라인/타임라인/T3 구간 계산"] = "레이드/관문별 창/줄 · 알림", ["타임라인/타임라인/T4 구간 계산"] = "레이드/관문별 창/줄 · 알림",
        ["타임라인/타임라인/관문"] = "레이드/관문별 창/줄 · 알림",
        ["타임라인/타임라인/줄 · 알림"] = "레이드/관문별 창/줄 · 알림",
        ["타임라인/타임라인/HP % · 알림"] = "레이드/관문별 창/HP % · 알림",
    };

    /// <summary>The id under today's names (favourites and the rail's seen rows saved before the renames); other ids unchanged.
    /// Runs until nothing changes, so an id renamed twice (the detect page's rows, two steps) lands on today's.</summary>
    [SettingsMigration("0.29", "setting ids renamed since 0.29 (rows up to 0.31 frozen; later rows are added as renames happen)", Pivot = "0.31")]
    public static string MigrateSettingId(string id)
    {
        for (int step = 0; step < MaxRenames; step++)
        {
            var next = MigrateOnce(id);
            if (next == id) return id;
            id = next;
        }
        return id;
    }

    /// <summary>The one page 타임라인 and 원정대 were from 2026-12-07 to 2026-12-15 (user): its rows go back to the two pages.</summary>
    internal const string MergedPage = "원정대 · 타임라인";
    const string MergedPrefix = MergedPage + "/" + MergedPage + "/";
    static readonly HashSet<string> RosterRows = ["레이드 자동 적용 (모든 캐릭터)", "게임 순서 따르기", "다른 캐릭터 접속 창에 숙제 표시"];

    static readonly Regex LineRow = new(@"^타임라인/타임라인/(\d+줄|지역 .+) (단계|알림)$", RegexOptions.None, TimeSpan.FromSeconds(1));

    const int MaxRenames = 8;   // a guard against a cycle in the tables; today's longest chain is 3

    static string MigrateOnce(string id)
    {
        if (MovedIds.TryGetValue(id, out var moved)) return moved;
        if (LineRow.Match(id) is { Success: true }) return "레이드/관문별 창/줄 · 알림";   // one row per line until the line bar (2026-12-13), since 2026-12-14 only in 레이드
        if (id.StartsWith(MergedPrefix, StringComparison.Ordinal))
        {
            string row = id[MergedPrefix.Length..], page = RosterRows.Contains(row) ? "원정대" : "타임라인";
            return $"{page}/{page}/{row}";
        }
        foreach (var (old, renamed) in RenamedPrefixes)
            if (id.StartsWith(old, StringComparison.Ordinal)) return renamed + id[old.Length..];
        return id;
    }
}
