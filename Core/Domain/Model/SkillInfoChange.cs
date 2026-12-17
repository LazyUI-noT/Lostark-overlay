using System.Globalization;
using System.Text.Json;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>One skill as last seen: what the user changes (tripods, rune, gems) and the numbers that follow.
/// <paramref name="Gem"/> is the 작 gem (cooldown %), <paramref name="Damage"/> the 겁 gem (damage %, 0 in a history saved before 2026-12-06);
/// <paramref name="GemLevel"/> and <paramref name="DamageLevel"/> are their gem levels (0 when unknown or in a history saved before 2026-12-09).</summary>
public sealed record SkillSnap(string Name, int?[] Tripods, string? Rune, double Gem, double? Cooldown, int? Mana, int? Stagger,
    double Damage = 0, int GemLevel = 0, int DamageLevel = 0);

/// <summary>A character's build as one armory answer gave it (skill-info.plan.md, user 2026-11-24: show what changed).
/// <paramref name="Cores"/>: the 아크 그리드 cores, null in a history saved before they were read (2026-12-06);
/// <paramref name="Stats"/>: 치명/특화/신속, null in a history saved before they were read (2026-12-17).</summary>
public sealed record SkillInfoSnapshot(DateTime At, double? CombatPower, double Swift, SkillSnap[] Skills, ArkCore[]? Cores = null, CombatStats? Stats = null);

/// <summary>The last two different builds of a character: <paramref name="Previous"/> is null until a change was seen.</summary>
public sealed record SkillInfoHistory(SkillInfoSnapshot Current, SkillInfoSnapshot? Previous);

/// <summary>How a listed value moved: <paramref name="Sign"/> as in <see cref="SkillInfoChangeLine"/>, <paramref name="Text"/> the arrow
/// and the amount ("▼0.81"; "" unmoved).</summary>
public sealed record SkillInfoMove(int Sign, string Text)
{
    public static readonly SkillInfoMove None = new(0, "");
}

/// <summary>Structured skill gem change for drawing the gem's shape icon inline (circle 작, reverse triangle 겁, square 성휘).</summary>
public sealed record SkillInfoGem(string Skill, SkillGemKind Kind, string LevelText, string? PctText);

/// <summary>A change line: <paramref name="Sign"/> +1 better (red, the game's colour for a gain), −1 worse (blue), 0 neither;
/// <paramref name="Tripod"/> a tripod change, drawn gold without a sign (user, 2026-11-24); <paramref name="Up"/> which way a
/// number moved (▲ ▼), null for a line without one; <paramref name="Parts"/> the line in pieces with their own colours (an 아크
/// 그리드 core line), null for a line in one colour; <paramref name="Gem"/> a skill gem line with its shape icon (user, 2026-12-09).</summary>
public sealed record SkillInfoChangeLine(string Text, int Sign, bool Tripod = false, bool? Up = null,
    IReadOnlyList<SkillInfoPart>? Parts = null, SkillInfoGem? Gem = null);

/// <summary>A piece of a change line: <paramref name="Sign"/> +1 red (rose), −1 blue (fell), 0 plain; <paramref name="Off"/>
/// grey, an effect the character's role doesn't use (user, 2026-12-06).</summary>
public sealed record SkillInfoPart(string Text, int Sign, bool Off = false);

/// <summary>What changed between two armory answers of a character, and which way each listed value moved. Pure.
/// Better: 전투력, 신속 or a gem up; a cooldown or mana cost down; 무력화 up.</summary>
public static class SkillInfoChange
{
    /// <summary>At most this many lines; the rest fold into "외 N개".</summary>
    public const int MaxLines = 8;

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static SkillInfoSnapshot Snap(ApiBuild build, IEnumerable<SkillInfo> infos, DateTime at) =>
        new(at, build.CombatPower, build.SwiftCooldown, [.. infos.Select(i => new SkillSnap(i.Name, [.. i.Tripods],
            build.Skills.FirstOrDefault(s => s.Name == i.Name)?.Rune?.Name, build.GemCooldown.GetValueOrDefault(i.Name), i.Cooldown, i.Mana, i.Stagger,
            build.GemDamage?.GetValueOrDefault(i.Name) ?? 0,
            build.GemCooldownLevel?.GetValueOrDefault(i.Name) ?? 0,
            build.GemDamageLevel?.GetValueOrDefault(i.Name) ?? 0))], build.Cores is { } cores ? [.. cores] : null, build.Stats);

    /// <summary>The history after a new answer: unchanged builds keep the old pair (the change stays shown); a different one
    /// pushes the current one back.</summary>
    public static SkillInfoHistory Advance(SkillInfoHistory? history, SkillInfoSnapshot now) =>
        history is null ? new(now, null)
        : Same(history.Current, now) ? history with { Current = FillKnown(history.Current, now) }   // an older history takes in cores and gem levels
        : new(now, history.Current);

    static SkillInfoSnapshot FillKnown(SkillInfoSnapshot cur, SkillInfoSnapshot now) =>
        cur with
        {
            At = now.At,
            Cores = cur.Cores ?? now.Cores,
            Stats = cur.Stats ?? now.Stats,
            Skills = [.. cur.Skills.Zip(now.Skills, (a, b) => a with
            {
                GemLevel = a.GemLevel > 0 ? a.GemLevel : b.GemLevel,
                DamageLevel = a.DamageLevel > 0 ? a.DamageLevel : b.DamageLevel,
            })],
        };

    /// <summary>True when a single combat stat (치명, 특화, or 신속) dropped by exactly 160 (a transient missing pet buff right
    /// after a loading screen) and combat power fell (when both are known). A pet stat swap (−160 / +160) returns false.</summary>
    public static bool MissingPet(SkillInfoSnapshot? before, SkillInfoSnapshot now)
    {
        if (before?.Stats is not { } b || now.Stats is not { } n) return false;
        if (before.CombatPower is { } p0 && now.CombatPower is { } p1 && p1 >= p0) return false;
        int dc = n.Crit - b.Crit, ds = n.Spec - b.Spec, dw = n.Swift - b.Swift;
        return (dc == -160 && ds == 0 && dw == 0)
            || (dc == 0 && ds == -160 && dw == 0)
            || (dc == 0 && ds == 0 && dw == -160);
    }

    /// <summary>A build different from the one seen before came in (캐릭 정보 오버레이's 변경점이 있을 때만): the previous build of
    /// <paramref name="now"/> isn't the one <paramref name="seen"/> had. <see cref="Advance"/> keeps it while answers stay the same.</summary>
    public static bool Found(SkillInfoHistory? seen, SkillInfoHistory? now) =>
        now?.Previous is { } p && (seen?.Previous is not { } q || q.At != p.At);

    public static bool Same(SkillInfoSnapshot a, SkillInfoSnapshot b) =>
        a.CombatPower == b.CombatPower && Near(a.Swift, b.Swift) && a.Skills.Length == b.Skills.Length
        && a.Skills.Zip(b.Skills).All(p => SameSkill(p.First, p.Second));
    // Cores alone are no new build: their lines need 전투력 to move (user, 2026-12-06), so the kept cores are what the next
    // 전투력 change is compared with.

    static bool SameSkill(SkillSnap a, SkillSnap b) =>
        Key(a) == Key(b)
        && !GemChanged(a.Gem, a.GemLevel, b.Gem, b.GemLevel)
        && !GemChanged(a.Damage, a.DamageLevel, b.Damage, b.DamageLevel);

    static bool GemChanged(double p0, int lv0, double p1, int lv1) =>
        !Near(p0, p1) || (lv0 > 0 && lv1 > 0 && lv0 != lv1);

    static string Key(SkillSnap s) => string.Join('|', s.Name, string.Join('-', s.Tripods.Select(SkillInfoText.Tripod)), s.Rune,
        F(s.Gem), s.Cooldown is { } c ? F(c) : "", s.Mana, s.Stagger, F(s.Damage));

    /// <summary>The change lines from <paramref name="before"/> to <paramref name="now"/>: 전투력, 신속, then per skill a gem,
    /// tripods (gold, no sign), rune, a skill taken up or dropped. A rune line takes the sign of what it did to the skill's
    /// numbers (mixed: 0). The 아크 그리드 core lines come after 신속, only when 전투력 moved; <paramref name="role"/> greys the
    /// effects the other role uses (ArkGridChange).</summary>
    public static IReadOnlyList<SkillInfoChangeLine> Lines(SkillInfoSnapshot before, SkillInfoSnapshot now, Role role = Role.딜러)
    {
        var lines = new List<SkillInfoChangeLine>();
        if (before.CombatPower is { } p0 && now.CombatPower is { } p1 && !Near(p0, p1))
            lines.Add(new($"전투력 {p0.ToString("N2", CultureInfo.InvariantCulture)} → {p1.ToString("N2", CultureInfo.InvariantCulture)}", Math.Sign(p1 - p0), Up: p1 > p0));
        if (!Near(before.Swift, now.Swift))
            lines.Add(new($"신속 재사용 감소 {F(before.Swift)}% → {F(now.Swift)}%", Math.Sign(now.Swift - before.Swift), Up: now.Swift > before.Swift));
        if (before is { CombatPower: { } c0, Cores: { } k0 } && now is { CombatPower: { } c1, Cores: { } k1 } && !Near(c0, c1))
            lines.AddRange(ArkGridChange.Lines(k0, k1, Math.Sign(c1 - c0), role));
        var old = before.Skills.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var s in now.Skills)
        {
            if (!old.TryGetValue(s.Name, out var o)) { lines.Add(new($"{s.Name}: 신규", 0)); continue; }
            if (GemChanged(o.Gem, o.GemLevel, s.Gem, s.GemLevel))
                lines.Add(GemLine(s.Name, SkillGemKind.Jak, o.GemLevel, s.GemLevel, o.Gem, s.Gem));
            if (GemChanged(o.Damage, o.DamageLevel, s.Damage, s.DamageLevel))
                lines.Add(GemLine(s.Name, SkillGemKind.Geop, o.DamageLevel, s.DamageLevel, o.Damage, s.Damage));
            int effect = Effect(o, s);
            string t0 = Tripods(o), t1 = Tripods(s);
            if (t0 != t1) lines.Add(new($"{s.Name} 트라이포드 {t0} → {t1}", 0, Tripod: true));
            if (o.Rune != s.Rune) lines.Add(new($"{s.Name} 룬 {o.Rune ?? "없음"} → {s.Rune ?? "없음"}", effect));
        }
        var names = now.Skills.Select(s => s.Name).ToHashSet();
        lines.AddRange(before.Skills.Where(s => !names.Contains(s.Name)).Select(s => new SkillInfoChangeLine($"{s.Name}: 뺌", 0)));
        if (lines.Count <= MaxLines) return lines;
        return [.. lines.Take(MaxLines - 1), new($"외 {lines.Count - (MaxLines - 1)}개", 0)];
    }

    /// <summary>How a skill's values moved since <paramref name="before"/> (null: not known then).</summary>
    public static (SkillInfoMove Cooldown, SkillInfoMove Stagger, SkillInfoMove Mana) Moves(SkillSnap? before, SkillInfo now) => (
        Move(before?.Cooldown, now.Cooldown, lowerIsBetter: true),
        Move(before?.Stagger, now.Stagger, lowerIsBetter: false),
        Move(before?.Mana, now.Mana, lowerIsBetter: true));

    static SkillInfoMove Move(double? before, double? now, bool lowerIsBetter) =>
        Better(before, now, lowerIsBetter) is var sign && sign == 0 ? SkillInfoMove.None
        : new(sign, (now > before ? "▲" : "▼") + F(Math.Abs(now!.Value - before!.Value)));

    /// <summary>The tiers whose picked tripod changed since <paramref name="before"/> (a gold ring in the list).</summary>
    public static bool[] TripodsChanged(SkillSnap? before, SkillInfo now) =>
        [.. Enumerable.Range(0, 3).Select(t => before is not null && t < before.Tripods.Length && t < now.Tripods.Count && before.Tripods[t] != now.Tripods[t])];

    public static string ToJson(Dictionary<string, SkillInfoHistory> book) => JsonSerializer.Serialize(book);

    /// <summary>The saved histories; empty when the file is missing or damaged.</summary>
    public static Dictionary<string, SkillInfoHistory> FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var book = JsonSerializer.Deserialize<Dictionary<string, SkillInfoHistory?>>(json, Json) ?? [];
            return book.Where(kv => Whole(kv.Value?.Current) && (kv.Value!.Previous is null || Whole(kv.Value.Previous))).ToDictionary(kv => kv.Key, kv => kv.Value!);
        }
        catch (JsonException) { return []; }
    }

    static bool Whole(SkillInfoSnapshot? s) => s?.Skills is { } skills && skills.All(x => x is { Name: not null, Tripods.Length: 3 })
        && (s.Cores is null || s.Cores.All(c => c is { Name: not null, Gems: { } gems } && gems.All(g => g is { Kind: not null, Effects: { } e } && e.All(x => x is { Name: not null }))));

    static int Effect(SkillSnap o, SkillSnap s)
    {
        int[] signs = [Better(o.Cooldown, s.Cooldown, true), Better(o.Stagger, s.Stagger, false), Better(o.Mana, s.Mana, true)];
        var moved = signs.Where(x => x != 0).Distinct().ToList();
        return moved.Count == 1 ? moved[0] : 0;
    }

    static int Better(double? before, double? now, bool lowerIsBetter) =>
        before is { } b && now is { } n && !Near(b, n) ? (n < b == lowerIsBetter ? 1 : -1) : 0;

    /// <summary>A skill gem change line: icon + 작/겁/성휘 + level transition + (쿨/딜 %) after (user, 2026-12-09).
    /// When gem level is unknown (0 on a non-zero gem, e.g. older history), omits the level and keeps the percentage.</summary>
    public static SkillInfoChangeLine GemLine(string skill, SkillGemKind kind, int lv0, int lv1, double p0, double p1)
    {
        int sign = !Near(p0, p1) ? Math.Sign(p1 - p0) : Math.Sign(lv1 - lv0);
        string kindWord = GemWord(kind);
        string levelText = GemLevelText(lv0, lv1, p0, p1);
        string? pctText = GemPctText(kind, p0, p1);
        var parts = new List<string>(4) { skill, kindWord };
        if (levelText.Length > 0) parts.Add(levelText);
        if (pctText is not null) parts.Add(pctText);
        return new(string.Join(' ', parts), sign, Up: sign > 0 ? true : sign < 0 ? false : null,
            Gem: new(skill, kind, levelText, pctText));
    }

    public static string GemWord(SkillGemKind kind) => kind switch
    {
        SkillGemKind.Jak => "작",
        SkillGemKind.Geop => "겁",
        SkillGemKind.Seonghwi => "성휘",
        _ => "보석",
    };

    static string GemLevelText(int lv0, int lv1, double p0, double p1)
    {
        if (lv0 > 0 && lv1 > 0) return lv0 == lv1 ? lv1.ToString(CultureInfo.InvariantCulture) : $"{lv0} → {lv1}";
        if (lv0 == 0 && lv1 > 0 && p0 <= 0) return $"없음 → {lv1}";
        if (lv0 > 0 && lv1 == 0 && p1 <= 0) return $"{lv0} → 없음";
        return "";
    }

    static string? GemPctText(SkillGemKind kind, double p0, double p1)
    {
        if (p0 <= 0 && p1 <= 0) return null;
        string tag = kind == SkillGemKind.Jak ? "쿨" : "딜";
        if (p0 <= 0) return $"({tag} {F(p1)}%)";
        if (p1 <= 0) return $"({tag} {F(p0)}% → 없음)";
        if (Near(p0, p1)) return $"({tag} {F(p1)}%)";
        return $"({tag} {F(p0)}% → {F(p1)}%)";
    }

    static string Tripods(SkillSnap s) => string.Join('-', s.Tripods.Select(SkillInfoText.Tripod));

    static bool Near(double a, double b) => Math.Abs(a - b) < 0.005;

    static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
