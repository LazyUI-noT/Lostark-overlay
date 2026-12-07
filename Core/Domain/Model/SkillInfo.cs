using System.Globalization;
using System.Text.RegularExpressions;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>One skill in the 스킬 정보 view (skill-info.plan.md): the picked tripod's slot (1–3) per tier (null: none), the real
/// cooldown in seconds, the real mana cost, whether 마나 용광로 adds its share on top (+마용), the 무력화 grade and number, and the
/// tooltip's 기력 / 충격 / 배터리 costs as written (tripods not counted: no sample shows them change it).</summary>
public sealed record SkillInfo(string Name, string Icon, int SkillType, IReadOnlyList<int?> Tripods, double? Cooldown, int? Mana,
    bool ManaFurnace, string? Grade, int? Stagger, IReadOnlyList<ApiCost>? Costs = null);

/// <summary>The numbers the game's tooltip doesn't show, worked out from an armory answer. Pure.
/// <list type="bullet">
/// <item>Cooldown: the tooltip's seconds (tripods counted) × (1 − gem, 일반 only) × (1 − 신속, every kind) × each 각인 or ark passive
/// node that lowers this kind's cooldown (각성 for 각성기, 잠재력 해방's "초각성 스킬" for 초각성 스킬) × each full-stack cut that doesn't
/// leave this kind out (마나의 흐름, 선각자). Multiplied (버스트 캐넌 30 × 0.76 × 0.831 = 18.95 s, the user measured ~18).</item>
/// <item>Mana: the tooltip's cost (before tripods) × each picked tripod, rune, node or 각인 "마나 소모량이 X% 감소/증가",
/// rounded up (521 × 0.33 × 0.60 → 104, measured by the user). 마나 용광로's share of max mana is not added: <see cref="SkillInfo.ManaFurnace"/>.</item>
/// <item>무력화: the table's number for the picked tripods × (1 + 비전 rune) × (1 + 급소 타격 각인).</item>
/// </list></summary>
public static partial class SkillInfoCalc
{
    [GeneratedRegex(@"마나 소모(?:량)?(?:이|가)? (\d+(?:\.\d+)?)% (감소|증가)")] private static partial Regex ManaPct();
    [GeneratedRegex(@"재사용 대기 ?시간이 (\d+(?:\.\d+)?)% 감소")] private static partial Regex CdPct();
    /// <summary>A stacking effect's full-stack cooldown cut: "최대 중첩 도달 시 … 재사용 대기시간이 추가로 10% 감소" (마나의 흐름),
    /// "중첩이 최대에 도달하면 … 기상기 및 각성기를 제외한 스킬의 재사용 대기시간이 5% 감소" (선각자).</summary>
    [GeneratedRegex(@"최대(?: 중첩)?(?:에)? 도달(?:[^.]|(?<=\d)\.(?=\d))*?재사용 대기 ?시간이 (?:추가로 )?(\d+(?:\.\d+)?)% 감소")] private static partial Regex StackCdPct();
    /// <summary>The cut leaves 각성기 out; "초각성기" alone doesn't.</summary>
    [GeneratedRegex(@"(?<!초)각성기[^.]*?제외")] private static partial Regex NotAwakening();
    [GeneratedRegex(@"초각성(?!기)[^.]*?제외")] private static partial Regex NotHyperSkill();
    [GeneratedRegex(@"초각성기[^.]*?제외")] private static partial Regex NotHyperAwakening();
    [GeneratedRegex(@"무력화[^.%]*?(\d+(?:\.\d+)?)%")] private static partial Regex StaggerPct();

    const string Furnace = "마나 용광로";

    /// <summary>Every used skill (<see cref="ApiSkill.Used"/>) and every 초각성 스킬 and 각성기, in the API's order.
    /// 초각성기 are left out: each shares its 각성기's cooldown (user, 2026-11-25).</summary>
    public static IReadOnlyList<SkillInfo> Of(ApiBuild build, StaggerTable table) =>
        [.. build.Skills.Where(s => s.SkillType != ApiSkill.HyperAwakening && (s.Used || s.SkillType != 0)).Select(s => Of(build, s, table))];

    public static SkillInfo Of(ApiBuild build, ApiSkill skill, StaggerTable table)
    {
        var picked = skill.Tripods.Where(t => t.Picked).ToList();
        int?[] tiers = [.. Enumerable.Range(0, 3).Select(tier => picked.FirstOrDefault(t => t.Tier == tier)?.Slot is int s and > 0 ? s : (int?)null)];
        return new SkillInfo(skill.Name, skill.Icon, skill.SkillType, tiers, Cooldown(build, skill), Mana(build, skill, picked),
            skill.Mana is not null && build.Nodes.Any(n => n.Name == Furnace), skill.Grade, Stagger(build, skill, picked, table), skill.Costs);
    }

    static double? Cooldown(ApiBuild build, ApiSkill skill)
    {
        if (skill.Cooldown is not { } cd) return null;
        double f = 1 - build.SwiftCooldown / 100;
        if (skill.SkillType == 0)
            f *= 1 - build.GemCooldown.GetValueOrDefault(skill.Name) / 100;
        else if (skill.SkillType == ApiSkill.Awakening)
        {
            foreach (var e in build.Engravings.Where(e => e.Name == "각성"))
                if (CdPct().Match(e.Text) is { Success: true } m) f *= 1 - Pct(m);
        }
        else if (skill.SkillType == ApiSkill.HyperSkill)
        {
            foreach (var n in build.Nodes.Where(n => n.Text.Contains("초각성 스킬의 재사용", StringComparison.Ordinal)))
                if (CdPct().Match(n.Text) is { Success: true } m) f *= 1 - Pct(m);
        }
        f *= StackFactor(build, skill.SkillType);
        return Math.Round(cd * f, 2);
    }

    /// <summary>Each 각인 or ark passive node that cuts cooldowns at full stack, counted at full stack (user, 2026-11-24), for the
    /// skill kinds its text doesn't leave out ("각성기를 제외", "초각성 스킬을 제외"). Effects that need a choice or a chance
    /// (접무's 8중첩 소모, 완벽한 화음's refund, 충전된 분노's cut of the remaining time) don't count.</summary>
    static double StackFactor(ApiBuild build, int skillType)
    {
        double f = 1;
        foreach (var text in build.Engravings.Concat(build.Nodes).Select(n => n.Text).Distinct())   // one effect listed twice counts once
            foreach (Match m in StackCdPct().Matches(text))
            {
                bool leftOut = skillType switch
                {
                    ApiSkill.HyperSkill => NotHyperSkill().IsMatch(m.Value),
                    ApiSkill.Awakening => NotAwakening().IsMatch(m.Value),
                    ApiSkill.HyperAwakening => NotHyperAwakening().IsMatch(m.Value),
                    _ => false,
                };
                if (leftOut) continue;
                f *= 1 - Pct(m);
            }
        return f;
    }

    /// <summary><see cref="SkillInfo.SkillType"/> of a 아덴 skill: only its cooldown is known.</summary>
    public const int AdenType = -1;

    /// <summary>Below this a 아덴 skill's cooldown isn't shown (user, 2026-11-24: "under 2 sec, no need").</summary>
    public const double AdenMinCooldown = 2;

    /// <summary>The 아덴 skills' rows for the class and the 직업각인 the ark passive names: the table's seconds × (1 − gem
    /// naming it) × (1 − 신속) (user, 2026-11-24: 신속 and gems count), only from <see cref="AdenMinCooldown"/>.</summary>
    public static IReadOnlyList<SkillInfoRow> Aden(ApiBuild build, AdenCooldownTable table) =>
        [.. table.Of(build.ClassName, e => build.Subclass is { } sub && SkillInfoPlace.Key(sub) == SkillInfoPlace.Key(e))
            .Select(r => (r, Cd: Math.Round(r.Seconds * (1 - Gem(build, r.Skill) / 100) * (1 - build.SwiftCooldown / 100), 2)))
            .Where(x => x.Cd >= AdenMinCooldown)
            .OrderBy(x => x.r.Slot)
            .Select(x => new SkillInfoRow(x.r.Slot, new SkillInfo(x.r.Skill, "", AdenType, [null, null, null], x.Cd, null, false, null, null)))];

    /// <summary>The cooldown gem's % for a skill of the user's list, whose spacing may differ from the API's.</summary>
    static double Gem(ApiBuild build, string skill) =>
        build.GemCooldown.FirstOrDefault(g => SkillInfoPlace.Key(g.Key) == SkillInfoPlace.Key(skill)).Value;

    /// <summary>Every skill the view knows: <see cref="Of(ApiBuild, StaggerTable)"/> and the 아덴 skills.</summary>
    public static IReadOnlyList<SkillInfo> All(ApiBuild build, StaggerTable table, AdenCooldownTable aden) =>
        [.. Of(build, table), .. Aden(build, aden).Select(r => r.Info)];

    static int? Mana(ApiBuild build, ApiSkill skill, List<ApiTripod> picked)
    {
        if (skill.Mana is not { } mana) return null;
        double f = 1;
        foreach (var t in picked) f *= ManaFactor(t.Text);
        if (skill.Rune is { } r) f *= ManaFactor(r.Text);
        foreach (var n in build.Nodes.Concat(build.Engravings))
        {
            // A node for 초각성 skills only ("즉각적인 주문") counts only for them.
            bool hyperOnly = n.Text.Contains("초각성 스킬", StringComparison.Ordinal);
            if (hyperOnly && skill.SkillType != ApiSkill.HyperSkill) continue;
            f *= ManaFactor(n.Text);
        }
        return (int)Math.Ceiling(mana * f - 1e-6);
    }

    static double ManaFactor(string text)
    {
        double f = 1;
        foreach (Match m in ManaPct().Matches(text))
            f *= m.Groups[2].Value == "감소" ? 1 - Pct(m) : 1 + Pct(m);
        return f;
    }

    static int? Stagger(ApiBuild build, ApiSkill skill, List<ApiTripod> picked, StaggerTable table)
    {
        if (table.Value(build.ClassName, skill.Name, picked.Select(t => t.Name)) is not { } v) return null;
        double f = 1;
        if (skill.Rune is { Name: "비전" } r && StaggerPct().Match(r.Text) is { Success: true } rm) f *= 1 + Pct(rm);
        foreach (var e in build.Engravings.Where(e => e.Name == "급소 타격"))
            if (StaggerPct().Match(e.Text) is { Success: true } m) f *= 1 + Pct(m);
        return (int)Math.Round(v * f, MidpointRounding.AwayFromZero);
    }

    /// <summary>A matched percent as a fraction; 0 (no change) if it can't be read.</summary>
    static double Pct(Match m) => double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / 100 : 0;
}

/// <summary>A row of the 스킬 정보 view: the skill and the slot it sits on (null: not seen on the bar).</summary>
public sealed record SkillInfoRow(SlotId? Slot, SkillInfo Info);

/// <summary>Which API skill sits on which slot of the bar (skill-info.plan.md). The API gives no slots, so the skill-icon map
/// (<see cref="FightSkills"/>, library names) places them; names compare without spaces. Pure.</summary>
public static class SkillInfoPlace
{
    /// <summary>The list's order: the bar's slots, then the skills not seen on it, as they came.</summary>
    public static IReadOnlyList<SkillInfoRow> Ordered(IEnumerable<SkillInfoRow> rows) => [.. rows.OrderBy(r => r.Slot is { } s ? (int)s : int.MaxValue)];

    /// <summary>The skills on the bar in slot order, then the used 일반 skills not seen on it. With a map, a 초각성 스킬 or 각성기
    /// not on the bar is the other one of a pair (the API lists both) and is left out.</summary>
    public static IReadOnlyList<SkillInfoRow> Rows(IReadOnlyList<SkillInfo> infos, IReadOnlyDictionary<SlotId, string> onBar)
    {
        var rows = new List<SkillInfoRow>();
        var placed = new HashSet<SkillInfo>();
        foreach (var slot in SlotInfo.All)
            if (onBar.GetValueOrDefault(slot) is { } name && infos.FirstOrDefault(i => !placed.Contains(i) && Key(i.Name) == Key(name)) is { } info)
            {
                rows.Add(new(slot, info));
                placed.Add(info);
            }
        rows.AddRange(infos.Where(i => !placed.Contains(i) && (i.SkillType == 0 || placed.Count == 0)).Select(i => new SkillInfoRow(null, i)));
        return rows;
    }

    /// <summary>The bar's names with a 초각성기 (shown while its gauge is full) as the 각성기 it stands in for: the one the API
    /// lists just before it (so in every saved answer).</summary>
    public static IReadOnlyDictionary<SlotId, string> OnBar(ApiBuild build, IReadOnlyDictionary<SlotId, string> onBar)
    {
        var standsIn = build.Skills.Zip(build.Skills.Skip(1))
            .Where(p => p.First.SkillType == ApiSkill.Awakening && p.Second.SkillType == ApiSkill.HyperAwakening)
            .GroupBy(p => Key(p.Second.Name)).ToDictionary(g => g.Key, g => g.First().First.Name);
        return onBar.ToDictionary(p => p.Key, p => standsIn.GetValueOrDefault(Key(p.Value), p.Value));
    }

    internal static string Key(string name) => string.Concat(name.Where(c => !char.IsWhiteSpace(c)));
}

/// <summary>The view's texts (the user's mock, 2026-11-24: "CD:17.14s", "무: 상-173"). Pure.</summary>
public static class SkillInfoText
{
    /// <summary>"17.14s" under 100 s, "300s" from there; "--" unknown.</summary>
    public static string Cooldown(double? s) => s switch
    {
        null => "--",
        < 100 => s.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "s",
        _ => Math.Round(s.Value).ToString(System.Globalization.CultureInfo.InvariantCulture) + "s",
    };

    /// <summary>"상-173"; "상--" when the table has no number; "--" without a grade.</summary>
    public static string Stagger(string? grade, int? value) => (grade ?? "") + (value is { } v ? (grade is null ? "" : "-") + v : "--");

    /// <summary>"91", "91+마용" with 마나 용광로; "--" for a skill without mana.</summary>
    public static string Mana(int? mana, bool furnace) => mana is { } m ? m + (furnace ? "+마용" : "") : "--";

    /// <summary>A tier's picked tripod slot ("1"–"3"), "-" none.</summary>
    public static string Tripod(int? slot) => slot?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-";
}
