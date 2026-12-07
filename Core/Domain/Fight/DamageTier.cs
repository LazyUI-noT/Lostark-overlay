namespace GaugeOverlay.Core.Domain;

/// <summary>A fight's title by my share of the boss's damage (user, 2026-12-06). A dealer: 투사 20%, 강투 30%, 잔혈 40% and over;
/// a support, by its 조력 share: 조력자 15%, 숭고한 조력자 20%, 찬란한 조력자 25% and over. Those are a 4인 raid's; an 8인 raid's
/// are half. Under the first, none (the plain %).</summary>
public enum DamageTier { 없음, 투사, 강투, 잔혈, 조력자, 숭고한조력자, 찬란한조력자 }

/// <summary>Which <see cref="DamageTier"/> a share earns, and its tag. Pure.</summary>
public static class DamageTiers
{
    /// <summary>The tier of <paramref name="share"/> (0–1) in a raid of <paramref name="players"/>, for a support when
    /// <paramref name="support"/>. The share is rounded to the 0.1% the list shows, so a "20.0%" is 투사 even when it was 19.96%.</summary>
    public static DamageTier Of(double? share, int players, bool support = false)
    {
        if (share is not { } s) return DamageTier.없음;
        double percent = Math.Round(s * 100, 1) * (players > 4 ? 2 : 1);
        if (support)
            return percent >= 25 ? DamageTier.찬란한조력자 : percent >= 20 ? DamageTier.숭고한조력자 : percent >= 15 ? DamageTier.조력자 : DamageTier.없음;
        return percent >= 40 ? DamageTier.잔혈 : percent >= 30 ? DamageTier.강투 : percent >= 20 ? DamageTier.투사 : DamageTier.없음;
    }

    /// <summary>The tag's text: 투사 · 강투 · 잔혈, or 조 · 숭조 · 찬조 for a support (user, 2026-12-06).</summary>
    public static string Short(DamageTier tier) => tier switch
    {
        DamageTier.조력자 => "조",
        DamageTier.숭고한조력자 => "숭조",
        DamageTier.찬란한조력자 => "찬조",
        _ => tier.ToString(),
    };

    /// <summary>The tier's full name: "숭고한 조력자".</summary>
    public static string Name(DamageTier tier) => tier switch
    {
        DamageTier.숭고한조력자 => "숭고한 조력자",
        DamageTier.찬란한조력자 => "찬란한 조력자",
        _ => tier.ToString(),
    };

    /// <summary>The colour step, 0–2 (white, orange, red with a crown), the same for a dealer's and a support's titles.</summary>
    public static int Rank(DamageTier tier) => tier switch
    {
        DamageTier.투사 or DamageTier.조력자 => 0,
        DamageTier.강투 or DamageTier.숭고한조력자 => 1,
        DamageTier.잔혈 or DamageTier.찬란한조력자 => 2,
        _ => -1,
    };

    /// <summary>How many play the fight's raid: the gate's <c>players</c> in raids.json when known, else 8 when the record holds a
    /// second party or more than 4 players, else 4.</summary>
    public static int PlayersOf(FightRecord r, int? gatePlayers) =>
        gatePlayers ?? (r.Members.Any(m => m.Party == 2) || r.Members.Count > 4 ? 8 : 4);
}
