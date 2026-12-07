using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A row of the 캐릭 정보 오버레이 panel: the skill and each chosen field (null: not chosen) with how it moved since the
/// last different build (the ▲▼ of 스킬 정보; user, 2026-12-06). No key: the bar's keys were dropped (user, 2026-12-06).</summary>
public sealed record NonCombatRow(string Name, IReadOnlyList<int?>? Tripods, bool[] TripodsChanged,
    string? Cooldown, SkillInfoMove CooldownMove, string? Stagger, SkillInfoMove StaggerMove, string? Cost, SkillInfoMove CostMove);

/// <summary>The panel's top, what the 스킬 정보 popup showed (user, 2026-12-06: one window): the character with its class, its
/// 전투력 (coloured by <paramref name="Role"/>) and the 변경점 lines since the last different build (<paramref name="Since"/>: when
/// that build was last seen, null when there is none to compare).</summary>
public sealed record NonCombatHead(string Title, double? Power, Role Role, IReadOnlyList<SkillInfoChangeLine> Changes, DateTime? Since)
{
    public bool SameAs(NonCombatHead other) =>
        Title == other.Title && Power == other.Power && Role == other.Role && Since == other.Since && Changes.Count == other.Changes.Count
        && Changes.Zip(other.Changes).All(p => p.First with { Parts = null } == p.Second with { Parts = null }
            && (p.First.Parts ?? []).SequenceEqual(p.Second.Parts ?? []) && (p.First.Parts is null) == (p.Second.Parts is null));
}

/// <summary>What the 캐릭 정보 오버레이 panel draws: its head (null: the character isn't known or has no answer yet), its rows,
/// and a one-line note (no key, loading, API down, unknown character; the 스킬 정보 texts). Built by App about once a second; the
/// window redraws on a new one (by reference).</summary>
public sealed record NonCombatView(IReadOnlyList<NonCombatRow> Rows, string? Note, NonCombatHead? Head = null)
{
    /// <summary>The same picture: App keeps the old view then, so the window doesn't redraw each second (DrawnCheck compares by
    /// reference). The rows' arrays are compared by content, which the record's own Equals doesn't.</summary>
    public static bool Same(NonCombatView? a, NonCombatView? b) => a is null || b is null ? a is null && b is null
        : a.Note == b.Note && a.Rows.Count == b.Rows.Count && a.Rows.Zip(b.Rows).All(p => SameRow(p.First, p.Second))
          && (a.Head is null ? b.Head is null : b.Head is not null && a.Head.SameAs(b.Head));

    static readonly bool[] Unset = [];

    static bool SameRow(NonCombatRow a, NonCombatRow b) =>
        a with { Tripods = null, TripodsChanged = Unset } == b with { Tripods = null, TripodsChanged = Unset }
        && (a.Tripods ?? []).SequenceEqual(b.Tripods ?? []) && (a.Tripods is null) == (b.Tripods is null)
        && a.TripodsChanged.SequenceEqual(b.TripodsChanged);
}

/// <summary>The 캐릭 정보 오버레이 rows from the 스킬 정보 numbers (noncombat-overlay.plan.md). Pure.</summary>
public static class NonCombatCard
{
    /// <summary>The skills of the kinds turned on, 일반 스킬 first, then 초각성 스킬, then 각성기, each kind in the API's order.
    /// <paramref name="before"/> is the last different build's skills.</summary>
    public static IReadOnlyList<NonCombatRow> Rows(IEnumerable<SkillInfo> infos, NonCombatSettings set, IReadOnlyDictionary<string, SkillSnap>? before) =>
        [.. infos.Where(i => set.Shows(i.SkillType)).OrderBy(i => i.SkillType).Select(i => Row(i, set, before?.GetValueOrDefault(i.Name)))];

    /// <summary>The skills that have points: a 일반 skill left at level 1 was taken off (user, 2026-12-06); 각성기 and 초각성
    /// skills have no points to put in and always stay. A skill the answer doesn't name stays.</summary>
    public static IReadOnlyList<SkillInfo> Learned(IEnumerable<SkillInfo> infos, ApiBuild build) =>
        [.. infos.Where(i => i.SkillType != 0 || build.Skills.FirstOrDefault(s => s.Name == i.Name) is not { Level: <= 1 })];

    static NonCombatRow Row(SkillInfo i, NonCombatSettings set, SkillSnap? was)
    {
        var (cd, stagger, mana) = SkillInfoChange.Moves(was, i);
        return new(i.Name,
            set.Tripods ? i.Tripods : null, set.Tripods ? SkillInfoChange.TripodsChanged(was, i) : [false, false, false],
            set.Cooldown ? SkillInfoText.Cooldown(i.Cooldown) : null, set.Cooldown ? cd : SkillInfoMove.None,
            set.Stagger ? SkillInfoText.Stagger(i.Grade, i.Stagger) : null, set.Stagger ? stagger : SkillInfoMove.None,
            set.Cost ? Cost(i) : null, set.Cost ? mana : SkillInfoMove.None);
    }

    /// <summary>"91", "91+마용", "기력 10", "91 · 충격 20"; "--" without any cost.</summary>
    public static string Cost(SkillInfo i)
    {
        var parts = new List<string>();
        if (i.Mana is not null) parts.Add(SkillInfoText.Mana(i.Mana, i.ManaFurnace));
        if (i.Costs is { } costs) parts.AddRange(costs.Select(c => $"{c.Resource} {c.Amount}"));
        return parts.Count > 0 ? string.Join(" · ", parts) : "--";
    }
}
