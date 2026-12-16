namespace GaugeOverlay.Core.Domain;

/// <summary>"Share or N/A" for 낙인 (user, 2026-12-15): a fight 낙인 wasn't read through (읽지 않음, the read switched mid-fight,
/// boss debuff icons too small) has no 낙인 figure; the stretches that were read are still drawn.</summary>
public static class BrandRecord
{
    /// <summary>Written where the figure would be, and why, on hover.</summary>
    public const string NotRead = "N/A", Why = "읽지 않은 전투";

    /// <summary>Whether <paramref name="r"/> has a 낙인 figure. An older record doesn't say: it has one when it holds 낙인
    /// events.</summary>
    public static bool Known(FightRecord r) =>
        r.BrandRead ?? r.Events.Any(e => e.Kind is RecordEventKind.버프시작 or RecordEventKind.버프끝 && e.What == (int)BuffKind.낙인);

    public static bool Shown(FightRecord r, BuffKind kind) => kind != BuffKind.낙인 || Known(r);

    /// <summary><see cref="FightRecord.BrandRead"/> of parts joined as one fight: false when any part has no figure; null while
    /// they are all older records, which keep going by their events.</summary>
    public static bool? Joined(IReadOnlyList<FightRecord> parts) =>
        !parts.All(Known) ? false : parts.Any(p => p.BrandRead == true) ? true : null;
}
