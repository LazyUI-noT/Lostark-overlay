using System.Globalization;
using System.Text.Json;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>One skill as last seen: what the user changes (tripods, rune, gems) and the numbers that follow.
/// <paramref name="Gem"/> is the 작 gem (cooldown %), <paramref name="Damage"/> the 겁 gem (damage %, 0 in a history saved before 2026-12-06).</summary>
public sealed record SkillSnap(string Name, int?[] Tripods, string? Rune, double Gem, double? Cooldown, int? Mana, int? Stagger, double Damage = 0);

/// <summary>A character's build as one armory answer gave it (skill-info.plan.md, user 2026-11-24: show what changed).
/// <paramref name="Cores"/>: the 아크 그리드 cores, null in a history saved before they were read (2026-12-06).</summary>
public sealed record SkillInfoSnapshot(DateTime At, double? CombatPower, double Swift, SkillSnap[] Skills, ArkCore[]? Cores = null);

/// <summary>The last two different builds of a character: <paramref name="Previous"/> is null until a change was seen.</summary>
public sealed record SkillInfoHistory(SkillInfoSnapshot Current, SkillInfoSnapshot? Previous);

/// <summary>How a listed value moved: <paramref name="Sign"/> as in <see cref="SkillInfoChangeLine"/>, <paramref name="Text"/> the arrow
/// and the amount ("▼0.81"; "" unmoved).</summary>
public sealed record SkillInfoMove(int Sign, string Text)
{
    public static readonly SkillInfoMove None = new(0, "");
}

/// <summary>A change line: <paramref name="Sign"/> +1 better (red, the game's colour for a gain), −1 worse (blue), 0 neither;
/// <paramref name="Tripod"/> a tripod change, drawn gold without a sign (user, 2026-11-24); <paramref name="Up"/> which way a
/// number moved (▲ ▼), null for a line without one; <paramref name="Parts"/> the line in pieces with their own colours (an 아크
/// 그리드 core line), null for a line in one colour.</summary>
public sealed record SkillInfoChangeLine(string Text, int Sign, bool Tripod = false, bool? Up = null, IReadOnlyList<SkillInfoPart>? Parts = null);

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
            build.Skills.FirstOrDefault(s => s.Name == i.Name)?.Rune?.Name, build.GemCooldown.GetValueOrDefault(i.Name), i.Cooldown, i.Mana, i.Stagger, build.GemDamage?.GetValueOrDefault(i.Name) ?? 0))], build.Cores is { } cores ? [.. cores] : null);

    /// <summary>The history after a new answer: unchanged builds keep the old pair (the change stays shown); a different one
    /// pushes the current one back.</summary>
    public static SkillInfoHistory Advance(SkillInfoHistory? history, SkillInfoSnapshot now) =>
        history is null ? new(now, null)
        : Same(history.Current, now) ? history with { Current = history.Current with { At = now.At, Cores = history.Current.Cores ?? now.Cores } }   // an older history takes them in
        : new(now, history.Current);

    /// <summary>A build different from the one seen before came in (캐릭 정보 오버레이's 변경점이 있을 때만): the previous build of
    /// <paramref name="now"/> isn't the one <paramref name="seen"/> had. <see cref="Advance"/> keeps it while answers stay the same.</summary>
    public static bool Found(SkillInfoHistory? seen, SkillInfoHistory? now) =>
        now?.Previous is { } p && (seen?.Previous is not { } q || q.At != p.At);

    public static bool Same(SkillInfoSnapshot a, SkillInfoSnapshot b) =>
        a.CombatPower == b.CombatPower && Near(a.Swift, b.Swift) && a.Skills.Length == b.Skills.Length
        && a.Skills.Zip(b.Skills).All(p => Key(p.First) == Key(p.Second));
    // Cores alone are no new build: their lines need 전투력 to move (user, 2026-12-06), so the kept cores are what the next
    // 전투력 change is compared with.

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
            if (!Near(o.Gem, s.Gem))
                lines.Add(new($"{s.Name} 작 {Pct(o.Gem)} → {Pct(s.Gem)}", Math.Sign(s.Gem - o.Gem), Up: s.Gem > o.Gem));   // 작: cooldown, 겁: damage (user, 2026-12-06)
            if (!Near(o.Damage, s.Damage))
                lines.Add(new($"{s.Name} 겁 {Pct(o.Damage)} → {Pct(s.Damage)}", Math.Sign(s.Damage - o.Damage), Up: s.Damage > o.Damage));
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

    static string Tripods(SkillSnap s) => string.Join('-', s.Tripods.Select(SkillInfoText.Tripod));

    static string Pct(double gem) => gem > 0 ? F(gem) + "%" : "없음";

    static bool Near(double a, double b) => Math.Abs(a - b) < 0.005;

    static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
