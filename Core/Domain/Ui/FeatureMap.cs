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
        new("게임 설정", Game, ["인게임 설정", "화면 인식 설정"]),   // 화면·인식's two sections are tabs (rail-split.plan.md, user 2026-11-17)
        new("전투 오버레이", Skill, ["직업 인식", "내 오버레이", "스킬창", "아덴 게이지", "버프 줄", "단심", "암수", "서포터"]),   // 내 오버레이 is the canvas of these five windows (preview-images.plan.md 1, user 2026-11-20)
        new("레이드", Raid, ["레이드", "DPS 미터기"]),   // DPS 미터기 beside 레이드 (user, 2026-11-10)
        new("전투기록", Record, ["타임라인", "원정대"]),
        new("파티", Party, ["파티 공유"]),
        new("앱", "", ["키·단축키", "시스템 성능", "로아 API", "경고", "테마·업데이트"]),   // 시스템 성능: user, 2026-11-11
    ];

    /// <summary>Rail areas drawn indented: the windows 내 오버레이 shows on its canvas.</summary>
    public static IReadOnlySet<string> RailIndented { get; } = new HashSet<string> { "스킬창", "아덴 게이지", "버프 줄", "단심", "암수", "서포터" };

    /// <summary>A rail tab's second line, smaller and dimmer under its name.</summary>
    public static IReadOnlyDictionary<string, string> RailSubtitles { get; } = new Dictionary<string, string>
    {
        ["레이드"] = "(HP 간소화, 줄수, 대난투 체력)",
    };

    /// <summary>Setting ids (<see cref="SettingEntry.Id"/>: area/section/label) saved under an area's old name (0.25 renames; older ones expired).</summary>
    static readonly (string Old, string New)[] RenamedPrefixes =
    [
        ("화면·인식/감지/", "화면·인식/읽는 자리/"),   // 2026-11-16: the 감지 page is 읽는 자리 (word list)
        // reading-place.plan.md A: the fit section is 인게임 설정, and 표시할 화면's rows moved into it.
        ("화면·인식/스킬창 맞추기/", "화면·인식/인게임 설정/"), ("표시할 화면/표시할 화면/", "화면·인식/인게임 설정/"),
        // rail-split.plan.md: 레이드 숙제 is 원정대, and 화면·인식's sections are tabs of their own. The catch-alls last.
        ("레이드 숙제/레이드 숙제/", "원정대/원정대/"), ("레이드 숙제/", "원정대/"),
        ("화면·인식/인게임 설정/", "인게임 설정/인게임 설정/"), ("화면·인식/읽는 자리/", "화면 인식 설정/화면 인식 설정/"), ("화면·인식/", "인게임 설정/"),
    ];

    /// <summary>Rows that moved whole. Exact ids: a prefix would also catch the section's other rows.</summary>
    // Renames newer than 0.24 only (older ones expired, decisions.md "Code audit"); the last row: auto-fit.plan.md.
    static readonly Dictionary<string, string> MovedIds = new()
    {
        ["화면·인식/감지/감지"] = "화면·인식/읽는 자리/읽는 자리",
        ["화면·인식/읽는 자리/읽는 자리"] = "화면 인식 설정/화면 인식 설정/화면 인식 설정",
        ["키·단축키/앱 단축키/스킬창 다시 맞추기 (직업 확인 포함)"] = "키·단축키/앱 단축키/자동 맞추기 (직업 확인 포함)",
        // 끄기 / 표시 안 함 / 켜기 became 미터기 읽기 and 미터기 창 표시 (2026-12-02); a ★ goes to the reading switch it mostly was
        ["DPS 미터기/미터기 읽기/미터기"] = "DPS 미터기/미터기 읽기/미터기 읽기",
    };

    /// <summary>The id under today's names (favourites and the rail's seen rows saved before the renames); other ids unchanged.
    /// Runs until nothing changes, so an id renamed twice (the detect page's rows, two steps) lands on today's.</summary>
    [SettingsMigration("0.25", "setting ids renamed since 0.25 (oldest remaining row)")]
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

    static readonly HashSet<string> RailAreas = [.. Rail.SelectMany(g => g.Areas)];

    /// <summary>The <see cref="Settings.RailSeen"/> key a seen row belongs under: its id's area when that is a rail tab, else the
    /// old key under today's name (rail-split.plan.md: 화면·인식's rows split between 인게임 설정 and 화면 인식 설정).</summary>
    public static string SeenKey(string key, string id) =>
        id.Split('/')[0] is var head && id.Contains('/') && RailAreas.Contains(head) ? head
        : key switch { "화면·인식" => "인게임 설정", "레이드 숙제" => "원정대", _ => key };

    const int MaxRenames = 8;   // a guard against a cycle in the tables; today's longest chain is 2

    static string MigrateOnce(string id)
    {
        if (MovedIds.TryGetValue(id, out var moved)) return moved;
        foreach (var (old, renamed) in RenamedPrefixes)
            if (id.StartsWith(old, StringComparison.Ordinal)) return renamed + id[old.Length..];
        return id;
    }
}
