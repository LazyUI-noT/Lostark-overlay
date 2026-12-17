using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GaugeOverlay.Core.Data;

/// <summary>A non-mana cost a skill's tooltip names: "기력 10 소모" → (기력, 10). 충격 and 배터리 the same way.</summary>
public sealed record ApiCost(string Resource, int Amount);

/// <summary>A tripod of a skill: tier 0–2 (1티어 … 3티어), slot 1–3, its name and text with the tags stripped.</summary>
public sealed record ApiTripod(int Tier, int Slot, string Name, bool Picked, string Text);

/// <summary>A skill's rune: name (집중, 비전 …), grade (전설 …) and its effect's text.</summary>
public sealed record ApiRune(string Name, string Grade, string Text);

/// <summary>A skill as the armory lists it (skill-info.plan.md). <paramref name="SkillType"/>: 0 일반, <see cref="HyperSkill"/>,
/// <see cref="Awakening"/> or <see cref="HyperAwakening"/> (the tooltips name 각성기 and 초각성기). <paramref name="Cooldown"/> is the tooltip's seconds, tripods already counted;
/// <paramref name="Mana"/> the tooltip's cost before tripods; <paramref name="Grade"/> the 무력화 grade (하 … 최상).</summary>
public sealed record ApiSkill(string Name, string Icon, int Level, int SkillType, double? Cooldown, int? Mana, string? Grade,
    IReadOnlyList<ApiTripod> Tripods, ApiRune? Rune, IReadOnlyList<ApiCost>? Costs = null)
{
    /// <summary>초각성 스킬 (풀배럴 캐넌, 아리아).</summary>
    public const int HyperSkill = 1;

    /// <summary>각성기 (심판의 창).</summary>
    public const int Awakening = 100;

    /// <summary>초각성기 (정의 실현).</summary>
    public const int HyperAwakening = 101;

    /// <summary>A skill put to use: points in it, a rune or a picked tripod (the eight on the bar in every sample).</summary>
    public bool Used => Level > 1 || Rune is not null || Tripods.Any(t => t.Picked);
}

/// <summary>An ark passive node or a 각인: its name and its whole text with the tags stripped.</summary>
public sealed record ApiNode(string Name, string Text);

/// <summary>One effect of an 아크 그리드 젬: its name as the game writes it ("공격력", "보스 피해") and its level.</summary>
public sealed record ArkEffect(string Name, int Level);

/// <summary>An 아크 그리드 젬 in a core: its slot (0-based), kind ("질서" or "혼돈"), 의지력 효율, points and effects in the
/// tooltip's order (skill-info.plan.md, phase "아크 그리드 gem changes").</summary>
public sealed record ArkGem(int Index, string Kind, int Efficiency, int Points, ArkEffect[] Effects);

/// <summary>An 아크 그리드 core: its slot (0–5), full name ("질서의 해 코어 : 전술 제어"), the points its gems give, and the gems.</summary>
public sealed record ArkCore(int Index, string Name, int Point, ArkGem[] Gems);

/// <summary>Skill gem shape/tier kind: <see cref="Jak"/> (작, cooldown, circle), <see cref="Geop"/> (겁, damage, reverse triangle),
/// and <see cref="Seonghwi"/> (성휘 1–2 above Lv. 10, square — reserved for a noted future game update).</summary>
public enum SkillGemKind { Jak, Geop, Seonghwi }

/// <summary>Primary combat stats from <c>ArmoryProfile.Stats</c>: 치명, 특화, 신속.</summary>
public sealed record CombatStats(int Crit, int Spec, int Swift);

/// <summary>What the 스킬 정보 view needs from one armory answer: the skills, the cooldown gems by skill name (percent), 신속's
/// cooldown percent, the ark passive nodes and the 각인, the 전투력 (null when the server gave none) and the 직업각인 (the ark
/// passive's title, "빛의 기사") and the 아크 그리드 cores (empty without the arkgrid filter).</summary>
public sealed record ApiBuild(string ClassName, IReadOnlyList<ApiSkill> Skills, IReadOnlyDictionary<string, double> GemCooldown,
    double SwiftCooldown, IReadOnlyList<ApiNode> Nodes, IReadOnlyList<ApiNode> Engravings, double? CombatPower = null, string? Subclass = null, IReadOnlyList<ArkCore>? Cores = null,
    IReadOnlyDictionary<string, double>? GemDamage = null,
    IReadOnlyDictionary<string, int>? GemCooldownLevel = null, IReadOnlyDictionary<string, int>? GemDamageLevel = null,
    CombatStats? Stats = null);

/// <summary>Reading the skill part of an armory answer (filters combat-skills, gems, profiles, engravings, arkpassive). The
/// tooltips are JSON in a string with HTML inside: only their text is read, by the Korean phrases the game writes.</summary>
public static partial class ApiBuildParse
{
    [GeneratedRegex("<[^>]+>")] private static partial Regex Tag();
    [GeneratedRegex(@"재사용 대기시간 (?:(\d+)분)? ?(?:(\d+(?:\.\d+)?)초)?")] private static partial Regex Cooldown();
    [GeneratedRegex(@"마나 (\d+) 소모")] private static partial Regex Mana();
    /// <summary>The other costs (브레이커's 기력 and 충격, armory-breaker.json; 배터리 by the same words, no sample yet).</summary>
    [GeneratedRegex(@"(기력|충격|배터리) (\d+) 소모")] private static partial Regex OtherCost();
    [GeneratedRegex("무력화 : (최상|중상|상|중|하)")] private static partial Regex Grade();
    [GeneratedRegex(@"재사용 대기시간 (\d+(?:\.\d+)?)% 감소")] private static partial Regex GemCd();
    [GeneratedRegex(@"^피해 (\d+(?:\.\d+)?)% 증가")] private static partial Regex GemDmg();
    [GeneratedRegex(@"스킬 재사용 대기시간이 (\d+(?:\.\d+)?)% 감소")] private static partial Regex SwiftCd();
    [GeneratedRegex(@"""NameTagBox"",""value"":""([^""]+)""")] private static partial Regex NameTag();
    [GeneratedRegex(@"의지력 효율 (\d+)")] private static partial Regex GemEfficiency();
    [GeneratedRegex(@"(질서|혼돈) 포인트 : (\d+)")] private static partial Regex GemPoints();
    [GeneratedRegex(@"\[([^\]]+)\] Lv\.(\d+)")] private static partial Regex GemEffect();

    /// <summary>The build; null when the answer has no skills (unknown character, malformed answer).</summary>
    public static ApiBuild? Parse(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ArmorySkills", out var list) || list.ValueKind != JsonValueKind.Array)
                return null;
            bool hasProfile = root.TryGetProperty("ArmoryProfile", out var p) && p.ValueKind == JsonValueKind.Object;
            var cls = hasProfile ? Str(p, "CharacterClassName") ?? "" : "";
            double? power = hasProfile ? Number(p, "CombatPower") : null;
            string? subclass = root.TryGetProperty("ArkPassive", out var ark) && ark.ValueKind == JsonValueKind.Object && Str(ark, "Title") is { Length: > 0 } t ? t : null;
            var (cdPct, cdLv) = Gems(root, GemCd());
            var (dmgPct, dmgLv) = Gems(root, GemDmg());
            return new ApiBuild(cls, [.. list.EnumerateArray().Select(Skill).OfType<ApiSkill>()], cdPct, Swift(root), Nodes(root), Engravings(root),
                power is > 0 ? power : null, subclass, Cores(root), dmgPct, cdLv, dmgLv, hasProfile ? Stats(p) : null);
        }
    }

    /// <summary>A tooltip or description as plain text.</summary>
    public static string Plain(string? html) => html is null ? "" : Tag().Replace(html, "");

    static ApiSkill? Skill(JsonElement s)
    {
        if (s.ValueKind != JsonValueKind.Object || Str(s, "Name") is not { Length: > 0 } name) return null;
        var tip = Str(s, "Tooltip") ?? "";
        var text = Plain(tip);
        var tripods = s.TryGetProperty("Tripods", out var t) && t.ValueKind == JsonValueKind.Array
            ? [.. t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object && Str(x, "Name") is { Length: > 0 })
                .Select(x => new ApiTripod(Int(x, "Tier"), Int(x, "Slot"), Str(x, "Name")!, x.TryGetProperty("IsSelected", out var b) && b.ValueKind == JsonValueKind.True, Plain(Str(x, "Tooltip"))))]
            : new List<ApiTripod>();
        ApiRune? rune = s.TryGetProperty("Rune", out var r) && r.ValueKind == JsonValueKind.Object && Str(r, "Name") is { Length: > 0 } rn
            ? new ApiRune(rn, Str(r, "Grade") ?? "", Plain(Str(r, "Tooltip"))) : null;
        return new ApiSkill(name, Str(s, "Icon") ?? "", Int(s, "Level"), Int(s, "SkillType"), Seconds(text), Mana().Match(text) is { Success: true } m && int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var mana) ? mana : null,
            Grade().Match(tip) is { Success: true } g ? g.Groups[1].Value : null, tripods, rune, Costs(text));
    }

    /// <summary>The tooltip's 기력 / 충격 / 배터리 costs, the first of each, in the tooltip's order; null when none.</summary>
    static List<ApiCost>? Costs(string text)
    {
        var list = OtherCost().Matches(text).GroupBy(m => m.Groups[1].Value)
            .Select(g => new ApiCost(g.Key, int.Parse(g.First().Groups[2].Value, CultureInfo.InvariantCulture))).ToList();
        return list.Count > 0 ? list : null;
    }

    /// <summary>The first "재사용 대기시간 1분 12초" / "16초" / "5분" in the text, as seconds.</summary>
    static double? Seconds(string text)
    {
        foreach (Match m in Cooldown().Matches(text))
        {
            if (!m.Groups[1].Success && !m.Groups[2].Success) continue;   // "재사용 대기시간 16.00% 감소" (a gem line) has neither
            double min = m.Groups[1].Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var mm) ? mm : 0;
            double sec = m.Groups[2].Success && double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
            return min * 60 + sec;
        }
        return null;
    }

    /// <summary>Per skill, the highest percent (and its gem's level from <c>ArmoryGem.Gems</c> via <c>GemSlot</c>) a gem line
    /// matching <paramref name="pattern"/> gives: 작 (재사용 대기시간 % 감소) or 겁 (피해 % 증가).</summary>
    static (Dictionary<string, double> Pct, Dictionary<string, int> Level) Gems(JsonElement root, Regex pattern)
    {
        var pcts = new Dictionary<string, double>();
        var levels = new Dictionary<string, int>();
        if (!root.TryGetProperty("ArmoryGem", out var g) || g.ValueKind != JsonValueKind.Object || !g.TryGetProperty("Effects", out var e)
            || e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("Skills", out var skills) || skills.ValueKind != JsonValueKind.Array)
            return (pcts, levels);
        var slotLevels = new Dictionary<int, int>();
        if (g.TryGetProperty("Gems", out var equipped) && equipped.ValueKind == JsonValueKind.Array)
            foreach (var gem in equipped.EnumerateArray())
                if (gem.ValueKind == JsonValueKind.Object && gem.TryGetProperty("Slot", out var sl) && sl.ValueKind == JsonValueKind.Number && sl.TryGetInt32(out var slot))
                {
                    int lv = Int(gem, "Level");
                    if (lv > 0) slotLevels[slot] = lv;
                }
        foreach (var s in skills.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Object || Str(s, "Name") is not { Length: > 0 } name || !s.TryGetProperty("Description", out var d) || d.ValueKind != JsonValueKind.Array) continue;
            int lv = s.TryGetProperty("GemSlot", out var gs) && gs.ValueKind == JsonValueKind.Number && gs.TryGetInt32(out var slot)
                ? slotLevels.GetValueOrDefault(slot) : 0;
            foreach (var line in d.EnumerateArray())
                if (line.ValueKind == JsonValueKind.String && pattern.Match(Plain(line.GetString())) is { Success: true } m
                    && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
                {
                    bool had = pcts.TryGetValue(name, out var prev);
                    if (!had || pct > prev || (pct == prev && lv > levels.GetValueOrDefault(name)))
                    {
                        pcts[name] = pct;
                        if (lv > 0) levels[name] = lv;
                    }
                }
        }
        return (pcts, levels);
    }

    /// <summary>The 아크 그리드 cores by slot; a gem whose tooltip doesn't name its 효율 and points is left out.</summary>
    static List<ArkCore> Cores(JsonElement root)
    {
        if (!root.TryGetProperty("ArkGrid", out var g) || g.ValueKind != JsonValueKind.Object || !g.TryGetProperty("Slots", out var slots) || slots.ValueKind != JsonValueKind.Array)
            return [];
        return [.. slots.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.Object && Str(s, "Name") is { Length: > 0 })
            .Select(s => new ArkCore(Int(s, "Index"), Str(s, "Name")!, Int(s, "Point"),
                s.TryGetProperty("Gems", out var gems) && gems.ValueKind == JsonValueKind.Array ? [.. gems.EnumerateArray().Select(Gem).OfType<ArkGem>()] : []))];
    }

    static ArkGem? Gem(JsonElement g)
    {
        if (g.ValueKind != JsonValueKind.Object) return null;
        var text = Plain(Str(g, "Tooltip"));
        if (GemEfficiency().Match(text) is not { Success: true } e || GemPoints().Match(text) is not { Success: true } p) return null;
        return new ArkGem(Int(g, "Index"), p.Groups[1].Value, int.Parse(e.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(p.Groups[2].Value, CultureInfo.InvariantCulture),
            [.. GemEffect().Matches(text).Select(m => new ArkEffect(m.Groups[1].Value, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))]);
    }

    static CombatStats? Stats(JsonElement profile)
    {
        if (!profile.TryGetProperty("Stats", out var stats) || stats.ValueKind != JsonValueKind.Array)
            return null;
        int crit = 0, spec = 0, swift = 0;
        bool any = false;
        foreach (var s in stats.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Object || IntValue(s, "Value") is not { } val) continue;
            switch (Str(s, "Type"))
            {
                case "치명": crit = val; any = true; break;
                case "특화": spec = val; any = true; break;
                case "신속": swift = val; any = true; break;
            }
        }
        return any ? new CombatStats(crit, spec, swift) : null;
    }

    static int? IntValue(JsonElement o, string name) =>
        !o.TryGetProperty(name, out var v) ? null
        : v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i
        : v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString()?.Replace(",", "", StringComparison.Ordinal), NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) ? t
        : null;

    static double Swift(JsonElement root)
    {
        if (!root.TryGetProperty("ArmoryProfile", out var p) || p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("Stats", out var stats) || stats.ValueKind != JsonValueKind.Array)
            return 0;
        foreach (var s in stats.EnumerateArray())
            if (s.ValueKind == JsonValueKind.Object && Str(s, "Type") == "신속" && s.TryGetProperty("Tooltip", out var tips) && tips.ValueKind == JsonValueKind.Array)
                foreach (var tip in tips.EnumerateArray())
                    if (tip.ValueKind == JsonValueKind.String && SwiftCd().Match(Plain(tip.GetString())) is { Success: true } m
                        && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
                        return pct;
        return 0;
    }

    static List<ApiNode> Nodes(JsonElement root) =>
        root.TryGetProperty("ArkPassive", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("Effects", out var list) && list.ValueKind == JsonValueKind.Array
            ? [.. list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)
                .Select(x => (Tip: Str(x, "ToolTip") ?? "", x))
                .Select(t => new ApiNode(NameTag().Match(t.Tip) is { Success: true } m ? m.Groups[1].Value : Str(t.x, "Name") ?? "", Plain(t.Tip)))]
            : [];

    static List<ApiNode> Engravings(JsonElement root) =>
        root.TryGetProperty("ArmoryEngraving", out var e) && e.ValueKind == JsonValueKind.Object
        && e.TryGetProperty("ArkPassiveEffects", out var list) && list.ValueKind == JsonValueKind.Array
            ? [.. list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object && Str(x, "Name") is { Length: > 0 })
                .Select(x => new ApiNode(Str(x, "Name")!, Plain(Str(x, "Description"))))]
            : [];

    static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>A number the API writes as text with thousands commas ("1,755.00") or as a number; null when neither.</summary>
    static double? Number(JsonElement o, string name) =>
        !o.TryGetProperty(name, out var v) ? null
        : v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d
        : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString()?.Replace(",", "", StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t
        : null;

    static int Int(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
}
