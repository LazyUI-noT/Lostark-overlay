using System.Globalization;
using System.Text;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>The 아크 그리드 lines of 바뀐 점 (skill-info.plan.md, phase "아크 그리드 gem changes"; user, 2026-12-06): one line per
/// core whose name, points or gems changed, `질서의 해 17p → 19p · 3번 의4질3공5낙3 → 의4질5공5보4`. The core's name takes
/// 전투력's sign; in each after part a number that rose is red, one that fell blue; an effect the role doesn't use is grey. Pure.</summary>
public static class ArkGridChange
{
    /// <summary>The effects each role uses (user, 2026-12-06): 딜러 공 추 보, 서포터 낙 아피 아공. Any other is never grey.</summary>
    static readonly HashSet<string> Dealer = ["공격력", "추가 피해", "보스 피해"];
    static readonly HashSet<string> Support = ["낙인력", "아군 피해 강화", "아군 공격 강화"];

    /// <summary>Short names (Claude's pick, unconfirmed): an effect not listed keeps its full name.</summary>
    static readonly Dictionary<string, string> Short = new()
    {
        ["공격력"] = "공", ["추가 피해"] = "추", ["보스 피해"] = "보", ["낙인력"] = "낙", ["아군 피해 강화"] = "아피", ["아군 공격 강화"] = "아공",
    };

    /// <summary>One text per build of cores, for telling two builds apart; gem order within a core doesn't count.</summary>
    public static string Key(IEnumerable<ArkCore> cores) =>
        string.Join('/', cores.OrderBy(c => c.Index).Select(c => $"{c.Index}:{c.Name}:{c.Point}:" + string.Join(',', c.Gems.Select(GemKey).Order(StringComparer.Ordinal))));

    /// <summary>The core lines from &lt;paramref name="before"/&gt; to &lt;paramref name="now"/&gt;, &lt;paramref name="sign"/&gt; being 전투력's.</summary>
    public static IEnumerable<SkillInfoChangeLine> Lines(IReadOnlyList<ArkCore> before, IReadOnlyList<ArkCore> now, int sign, Role role)
    {
        var old = before.GroupBy(c => c.Index).ToDictionary(g => g.Key, g => g.First());
        foreach (var core in now.OrderBy(c => c.Index))
            if (Line(old.GetValueOrDefault(core.Index), core, sign, role) is { } line) yield return line;
    }

    static SkillInfoChangeLine? Line(ArkCore? o, ArkCore n, int sign, Role role)
    {
        var parts = new List<SkillInfoPart>();
        string name = Head(n.Name);
        bool renamed = o is not null && o.Name != n.Name;
        parts.Add(new(renamed ? $"{name} : {Tail(o!.Name)} → {Tail(n.Name)}" : name, sign));
        bool moved = o is not null && o.Point != n.Point;
        if (moved) { parts.Add(new($" {o!.Point}p → ", 0)); parts.Add(new($"{n.Point}p", Math.Sign(n.Point - o.Point))); }
        bool gems = false;
        foreach (var (slot, was, isNow) in Changed(o?.Gems ?? [], n.Gems))
        {
            gems = true;
            parts.Add(new($" · {slot + 1}번 {(was is null ? "없음" : Plain(was))} → ", 0));
            parts.AddRange(isNow is null ? [new SkillInfoPart("없음", 0)] : After(was, isNow, role));
        }
        if (!renamed && !moved && !gems) return null;
        var merged = Merge(parts);
        return new(string.Concat(merged.Select(p => p.Text)), sign, Parts: merged);
    }

    /// <summary>Gems that differ, shown at the new gem's slot: a gem found unchanged anywhere in the core (moved between slots) is
    /// not a change.</summary>
    static IEnumerable<(int Slot, ArkGem? Was, ArkGem? Now)> Changed(ArkGem[] before, ArkGem[] now)
    {
        var left = before.ToList();
        var right = new List<ArkGem>();
        foreach (var g in now)
        {
            int i = left.FindIndex(x => GemKey(x) == GemKey(g));
            if (i >= 0) left.RemoveAt(i); else right.Add(g);
        }
        // The rest pair up: same slot first, then in slot order (the game may reorder slots when one gem is replaced); only
        // extras are 없음.
        var pairs = new List<(int, ArkGem?, ArkGem?)>();
        foreach (var n in right.ToList())
            if (left.FirstOrDefault(o => o.Index == n.Index) is { } o) { pairs.Add((n.Index, o, n)); left.Remove(o); right.Remove(n); }
        var was = left.OrderBy(g => g.Index).ToList();
        var isNow = right.OrderBy(g => g.Index).ToList();
        for (int i = 0; i < Math.Max(was.Count, isNow.Count); i++)
        {
            ArkGem? o = i < was.Count ? was[i] : null, n = i < isNow.Count ? isNow[i] : null;
            pairs.Add(((n ?? o)!.Index, o, n));
        }
        return pairs.OrderBy(p => p.Item1);
    }

    /// <summary>The after gem: 의 효율, 질/혼 points, then the effects in the before gem's order and new ones last.</summary>
    static IEnumerable<SkillInfoPart> After(ArkGem? o, ArkGem n, Role role)
    {
        yield return new("의" + Num(n.Efficiency), o is null ? 0 : Math.Sign(n.Efficiency - o.Efficiency));   // the letter takes its number's colour (user, 2026-12-06)
        yield return new(Kind(n) + Num(n.Points), o is null || o.Kind != n.Kind ? 0 : Math.Sign(n.Points - o.Points));
        var order = (o?.Effects ?? []).Select(e => e.Name).Where(x => n.Effects.Any(e => e.Name == x))
            .Concat(n.Effects.Select(e => e.Name).Where(x => o is null || o.Effects.All(e => e.Name != x)));
        foreach (var effect in order)
        {
            var e = n.Effects.First(x => x.Name == effect);
            if (OtherRole(effect, role)) { yield return new(Name(effect) + Num(e.Level), 0, Off: true); continue; }
            yield return new(Name(effect) + Num(e.Level), o?.Effects.FirstOrDefault(x => x.Name == effect) is { } was ? Math.Sign(e.Level - was.Level) : 0);
        }
    }

    static bool OtherRole(string effect, Role role) => role == Role.서포터 ? Dealer.Contains(effect) : Support.Contains(effect);

    /// <summary>Neighbours with the same colour joined, so the window draws fewer pieces.</summary>
    static List<SkillInfoPart> Merge(List<SkillInfoPart> parts)
    {
        var list = new List<SkillInfoPart>();
        foreach (var p in parts)
            if (list.Count > 0 && list[^1].Sign == p.Sign && list[^1].Off == p.Off) list[^1] = list[^1] with { Text = list[^1].Text + p.Text };
            else list.Add(p);
        return list;
    }

    static string Plain(ArkGem g)
    {
        var s = new StringBuilder($"의{Num(g.Efficiency)}{Kind(g)}{Num(g.Points)}");
        foreach (var e in g.Effects) s.Append(Name(e.Name)).Append(Num(e.Level));
        return s.ToString();
    }

    static string GemKey(ArkGem g) =>
        $"{g.Kind}{g.Efficiency}-{g.Points}-" + string.Join(',', g.Effects.Select(e => $"{e.Name}{e.Level}").Order(StringComparer.Ordinal));

    static string Kind(ArkGem g) => g.Kind.Length > 0 ? g.Kind[..1] : "";

    static string Name(string effect) => Short.GetValueOrDefault(effect, effect);

    /// <summary>"질서의 해 코어 : 전술 제어" → "질서의 해".</summary>
    static string Head(string core) => (core.Split(" : ")[0] is var h && h.EndsWith(" 코어", StringComparison.Ordinal) ? h[..^3] : core.Split(" : ")[0]).Trim();

    /// <summary>"질서의 해 코어 : 전술 제어" → "전술 제어".</summary>
    static string Tail(string core) => core.Split(" : ") is { Length: > 1 } p ? p[1].Trim() : core;

    static string Num(int v) => v.ToString(CultureInfo.InvariantCulture);
}
