using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A line's kind (user, 2026-12-11), about the map: A 맵 변화, B 컷신, C 기믹 only, 없음 nothing happens there.</summary>
public enum LineKind { 없음, A, B, C }

/// <summary>One shipped line of a gate (raids.json "phases"). <paramref name="Line"/>: the bar count it is crossed at, null for a
/// place-only line (종막 2-1 → 명멸의 땅, HP not related). <paramref name="Tier"/>: the default 단계, 1 form change, 2 pattern
/// upgrade (<paramref name="Terrain"/>: the arena changes instead), 3 no change, 4 event; T0 (a fresh bar) is never a line.
/// <paramref name="Flash"/>: the 줄 수 창 glows at it by default. <paramref name="Place"/>: an A line's target place
/// (4막 1관 240 → 욕망의 시험장).</summary>
public sealed record GatePhase(int? Line, LineKind Kind, int Tier, bool Terrain = false, bool Flash = true, string? Place = null)
{
    /// <summary>The key a tier override is saved under: "240", or "place:명멸의 땅" for a place-only line.</summary>
    public string Key => Line is { } l ? l.ToString(System.Globalization.CultureInfo.InvariantCulture) : "place:" + Place;
}

/// <summary>A gate's line as the user sees it: the shipped facts with the saved tier and flash applied.</summary>
public sealed record GateLine(string Key, int? Line, LineKind Kind, int Tier, int ShippedTier, bool Terrain, bool Flash, string? Place)
{
    public bool TierEdited => Tier != ShippedTier;
}

/// <summary>A gate's lines for 구간 비교 (phase-timeline.plan.md, job 1): the tier of each line (shipped, or the user's own in
/// <see cref="GateSettings.Tiers"/>) and whether the 줄 수 창 glows at it (<see cref="RaidSettings.AlertsOf"/>, the same storage
/// as the alert list in 설정 → 레이드).</summary>
public static class GateLines
{
    public const int MinTier = 1, MaxTier = 4;

    public static LineKind KindOf(string? kind) => kind?.Trim().ToUpperInvariant() switch { "A" => LineKind.A, "B" => LineKind.B, "C" => LineKind.C, _ => LineKind.없음 };

    /// <summary>The gate's lines in file order, empty for a gate without any.</summary>
    public static IReadOnlyList<GateLine> Of(RaidGate gate, RaidSettings raids)
    {
        var alerts = raids.AlertsOf(gate);
        var own = raids.Gates.TryGetValue(gate.Id, out var g) ? g.Tiers : null;
        return [.. gate.Phases.Select(p =>
        {
            int tier = own is not null && own.TryGetValue(p.Key, out var t) ? Math.Clamp(t, MinTier, MaxTier) : p.Tier;
            return new GateLine(p.Key, p.Line, p.Kind, tier, p.Tier, p.Terrain && tier == 2, p.Line is { } l && alerts.Contains(l), p.Place);
        })];
    }

    /// <summary>Sets a line's tier; the shipped tier removes the override (and the dictionary when it is empty). An unknown key does nothing.</summary>
    public static void SetTier(RaidSettings raids, RaidGate gate, string key, int tier)
    {
        if (gate.Phases.FirstOrDefault(p => p.Key == key) is not { } phase) return;
        tier = Math.Clamp(tier, MinTier, MaxTier);
        var g = raids.Gate(gate.Id);
        if (tier == phase.Tier)
        {
            g.Tiers?.Remove(key);
            if (g.Tiers is { Count: 0 }) g.Tiers = null;
        }
        else (g.Tiers ??= [])[key] = tier;
    }

    /// <summary>Turns the 줄 수 창's flash at a numbered line on or off, in the gate's alert list. The list goes back to the shipped
    /// defaults (null) when it equals them again, so a later release's lines still arrive. A place-only or unknown line does nothing.</summary>
    public static void ToggleFlash(RaidSettings raids, RaidGate gate, int line)
    {
        if (!gate.Phases.Any(p => p.Line == line)) return;
        var list = raids.AlertsOf(gate).ToList();
        if (!list.Remove(line)) list.Add(line);
        list = [.. list.Distinct().OrderDescending()];
        raids.Gate(gate.Id).Alerts = list.SequenceEqual(gate.Alerts) ? null : list;
    }
}
