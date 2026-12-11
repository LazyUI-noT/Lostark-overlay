using System.Text.Json;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>A raid gate the 레이드 table lists (Profiles/raids.json): the boss names read above its HP bar for 자동 인식, the
/// default bar counts its 줄 수 창 glows at (high to low) and the debuff window's raid for it. <paramref name="Hidden"/>: its HP shows
/// ??? (종막 2-3, 하드); it follows gate <paramref name="After"/> in the same fight and its HP removed is estimated from my
/// own damage (<see cref="Domain.HiddenHp"/>).</summary>
public sealed record RaidGate(string Id, string Raid, string Gate, IReadOnlyList<string> Bosses, IReadOnlyList<int> Alerts, Raid DebuffRaid,
    IReadOnlyDictionary<string, long>? HpByDifficulty = null, string? After = null, bool Hidden = false,
    string? Tab = null, IReadOnlyList<GateShield>? ShieldList = null,
    int Players = 8, int? Lines = null,
    IReadOnlyDictionary<string, int>? LevelByDifficulty = null, IReadOnlyDictionary<string, int?>? BuffCapByDifficulty = null,
    IReadOnlyList<GatePhase>? PhaseList = null)
{
    /// <summary>The gate's lines for 구간 비교 (raids.json "phases"; <see cref="GateLines"/>); empty for a gate without any (3막 3관문, 구원의 종탑 2관문).
    /// With lines, <see cref="Alerts"/> are the numbered lines whose flash is on.</summary>
    public IReadOnlyList<GatePhase> Phases => PhaseList ?? [];

    /// <summary>Each difficulty's entry item level ("하드" → 1730); 싱글 and 매칭 use 노말's (<see cref="BuffLock.CapFor"/>).</summary>
    public IReadOnlyDictionary<string, int> Levels => LevelByDifficulty ?? new Dictionary<string, int>();

    /// <summary>A difficulty's buff-lock cap in %, over the level bands ("나이트메어" → 90); null: no lock in that fight.</summary>
    public IReadOnlyDictionary<string, int?> BuffCaps => BuffCapByDifficulty ?? new Dictionary<string, int?>();

    /// <summary>4-man (세르카, 구원의 종탑; user 2026-11-04): the boss HP lost is the party's damage (MeterView BuffParty).</summary>
    public bool SmallParty => Players <= 4;

    /// <summary>A 그림자 레이드: the gate where 대난투 (the gimmick without a boss bar) happens.</summary>
    public bool IsShadow => Tab == "그림자 레이드";

    /// <summary>The gate's shield gimmicks: at a bar count, a shield worth some bars (종막 2-2: at 305, +10; a share of the HP, so
    /// the same bars at every difficulty).</summary>
    public IReadOnlyList<GateShield> Shields => ShieldList ?? [];

    /// <summary>The 설정 → 레이드 tab it is listed under (카제로스 레이드, 그림자 레이드, 어비스 던전); its <see cref="Raid"/> is the
    /// group within the tab.</summary>
    public string TabName => string.IsNullOrWhiteSpace(Tab) ? "기타" : Tab;

    /// <summary>The boss's max HP per difficulty ("노말" → 1,950,577,229,952): exact, so it names the gate and difficulty.</summary>
    public IReadOnlyDictionary<string, long> Hp => HpByDifficulty ?? new Dictionary<string, long>();
}

/// <summary>A shield gimmick: at bar count <paramref name="At"/> the boss gains a shield worth <paramref name="Lines"/> bars. It shows
/// after the HP in brackets ("(+n)", BossDigits.ReadHpWithShield) and counts as HP, so breaking it is damage.</summary>
/// <param name="AnyBar">The shield comes at no fixed bar count (구원의 종탑 1관문: 91 bars in the clip, 94 live on 2026-12-10, none
/// by 87 in a fight that wiped): its white bar stands in wherever it shows, once a fight (user, 2026-12-10). <paramref name="At"/>
/// stays where it was measured.</param>
public sealed record GateShield(int At, int Lines, bool AnyBar = false);

/// <summary>Loads Profiles/raids.json. Data, not code, so a later release can add gates and counts without a code change.</summary>
public static class RaidData
{
    public const string FileName = "raids.json";

    /// <summary>The gates in file order; none when the file is missing or broken (the 레이드 features then list nothing).</summary>
    public static IReadOnlyList<RaidGate> Load(string profilesDir)
    {
        try
        {
            var file = Read(profilesDir);
            return [.. (file?.Gates ?? []).Where(g => !string.IsNullOrWhiteSpace(g.Id)).Select(g => new RaidGate(
                g.Id!, g.Raid ?? "", g.Gate ?? "", g.Bosses ?? [], [.. DefaultAlerts(g)],
                Enum.TryParse<Raid>(g.DebuffRaid, out var r) ? r : Domain.Raid.없음, g.Hp, g.After, g.Hidden, g.Tab,
                g.Shields?.Where(x => x.At > 0 && x.Lines > 0).Select(x => new GateShield(x.At, x.Lines, x.AnyBar)).ToList(), g.Players is > 0 ? g.Players.Value : 8, g.Lines is > 0 ? g.Lines : null,
                g.Levels, g.BuffCap, g.Phases?.Where(p => p.Tier is >= 1 and <= 4 && (p.Line is > 0 || !string.IsNullOrWhiteSpace(p.Place)))
                    .Select(p => new GatePhase(p.Line is > 0 ? p.Line : null, GateLines.KindOf(p.Kind), p.Tier, p.Terrain && p.Tier == 2, p.Flash ?? true, p.Place)).ToList()))];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The buff lock's level bands (raids.json "buffCaps"); <see cref="BuffCapRules.Default"/> when the file or the entry is missing.</summary>
    public static BuffCapRules LoadBuffCaps(string profilesDir)
    {
        try
        {
            var caps = Read(profilesDir)?.BuffCaps;
            return caps is null ? BuffCapRules.Default : new(caps.Default is > 0 and <= 100 ? caps.Default.Value : BuffCapRules.Default.Fallback,
                [.. (caps.Bands ?? []).Where(b => b.Cap is > 0 and <= 100).OrderBy(b => b.UpTo).Select(b => new BuffBand(b.UpTo, b.Cap))],
                caps.Unknown is > 0 and <= 100 ? caps.Unknown.Value : BuffCapRules.UnknownCap);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return BuffCapRules.Default; }
    }

    /// <summary>The counts a gate's window glows at by default: its numbered lines with flash on when it has lines, else its "alerts".</summary>
    static IEnumerable<int> DefaultAlerts(GateDto g) =>
        (g.Phases is { Count: > 0 } ? g.Phases.Where(p => p.Line is > 0 && p.Flash != false && p.Tier is >= 1 and <= 4).Select(p => p.Line!.Value) : g.Alerts ?? []).Distinct().OrderDescending();

    static FileDto? Read(string profilesDir)
    {
        var path = Path.Combine(profilesDir, FileName);
        return File.Exists(path) ? JsonSerializer.Deserialize<FileDto>(File.ReadAllText(path), Json) : null;
    }

    /// <summary>A fingerprint of the shipped raids.json (16 hex digits of its SHA-256), "" when there is no file. A new or changed
    /// gate changes it, which lights 레이드 once (<see cref="RailNews"/>).</summary>
    public static string Fingerprint(string profilesDir)
    {
        try
        {
            var path = Path.Combine(profilesDir, FileName);
            return File.Exists(path) ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))[..16] : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"[raids] fingerprint {profilesDir}: {e.Message}");
            return "";
        }
    }

    public static RaidGate? Find(IReadOnlyList<RaidGate> gates, string? id) => gates.FirstOrDefault(g => g.Id == id);

    /// <summary>The gate and difficulty whose boss max HP is <paramref name="max"/>, or null. The game writes the max in groups of
    /// three digits ("1,197,954,508,761"), so a misread digit or two spoils a group or two, not the number (user, 2026-12-05): a max
    /// with as many groups as a known one, at most <see cref="MaxGroupsOff"/> of them different and at least two the same, names
    /// the closest gate when no other is as close (구원의 종탑 3단계, 2026-11-25 to 12-05: …571 for …574 and …764 for …761 left
    /// five fights without a 관). An exact match first; two gates as close: none.</summary>
    public static (RaidGate Gate, string Difficulty)? ByHp(IReadOnlyList<RaidGate> gates, long? max)
    {
        if (max is not { } m) return null;
        var all = gates.SelectMany(g => g.Hp.Select(h => (Gate: g, Difficulty: h.Key, Hp: h.Value))).ToList();
        if (all.FirstOrDefault(h => h.Hp == m) is { Gate: { } exact } e) return (exact, e.Difficulty);
        int most = Math.Min(MaxGroupsOff, Groups(m) - 2);
        var near = all.Select(h => (h.Gate, h.Difficulty, Off: GroupsOff(h.Hp, m) ?? int.MaxValue)).Where(h => h.Off <= most)
            .OrderBy(h => h.Off).ToList();
        return near.Count > 0 && (near.Count == 1 || near[1].Off > near[0].Off) ? (near[0].Gate, near[0].Difficulty) : null;
    }

    /// <summary>How many of the max's three-digit groups a misread may spoil and still name its gate.</summary>
    public const int MaxGroupsOff = 2;

    /// <summary>The number of three-digit groups the game shows for <paramref name="hp"/> ("1,197,954,508,761": 5).</summary>
    public static int Groups(long hp) => hp <= 0 ? 1 : (hp.ToString(System.Globalization.CultureInfo.InvariantCulture).Length + 2) / 3;

    /// <summary>How many three-digit groups differ between <paramref name="a"/> and <paramref name="b"/>; null when they have a
    /// different number of groups.</summary>
    public static int? GroupsOff(long a, long b)
    {
        if (a < 0 || b < 0 || Groups(a) != Groups(b)) return null;
        int off = 0;
        for (; a > 0 || b > 0; a /= 1000, b /= 1000) if (a % 1000 != b % 1000) off++;
        return off;
    }

    /// <summary>The HP in one line of a bar of <paramref name="max"/>: the gate by that exact HP, else by the fight's <paramref name="label"/>
    /// (a patch changes the HP, not the lines); null when the gate's lines aren't known.</summary>
    public static double? HpPerLine(IReadOnlyList<RaidGate> gates, string? label, long max) =>
        (ByHp(gates, max)?.Gate ?? gates.FirstOrDefault(g => Label(g) == label))?.Lines is { } lines ? (double)max / lines : null;

    /// <summary>"3막 · 3관문"; the raid alone while its gate has no name.</summary>
    public static string Label(RaidGate g) => string.IsNullOrWhiteSpace(g.Gate) ? g.Raid : $"{g.Raid} · {g.Gate}";

    /// <summary>A fight's name (a gate's label, or the dungeon panel's title, OCR and all) is of <paramref name="gate"/>'s raid: most of
    /// the raid name's letters are in it ("4막: 파멸의 성채" → 파멸의 성채).</summary>
    public static bool IsRaidNamed(RaidGate gate, string name) =>
        Domain.DungeonPanel.Shared(gate.Raid[(gate.Raid.IndexOf(':') + 1)..], name) >= RaidNameShare;

    const double RaidNameShare = 0.6;

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    sealed record FileDto(List<GateDto>? Gates, BuffCapsDto? BuffCaps);
    sealed record BuffCapsDto(int? Default, List<BandDto>? Bands, int? Unknown);
    sealed record BandDto(int UpTo, int Cap);
    sealed record GateDto(string? Id, string? Raid, string? Gate, List<string>? Bosses, List<int>? Alerts, string? DebuffRaid, Dictionary<string, long>? Hp,
        string? After, bool Hidden, string? Tab, List<ShieldDto>? Shields, int? Players, int? Lines,
        Dictionary<string, int>? Levels, Dictionary<string, int?>? BuffCap, List<PhaseDto>? Phases = null);
    sealed record PhaseDto(int? Line, string? Kind, int Tier, bool Terrain = false, bool? Flash = null, string? Place = null);
    sealed record ShieldDto(int At, int Lines, bool AnyBar = false);
}
