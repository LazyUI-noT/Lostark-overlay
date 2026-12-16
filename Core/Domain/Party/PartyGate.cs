using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>The raid gate a party member is fighting (user, 2026-12-16): canonical <see cref="RaidGate.Id"/>, difficulty,
/// and the boss's max HP. Sent on <c>State</c> and <c>Meter</c> so members in different gates are detected without ever
/// mixing raw dungeon titles into <see cref="Gate"/>. Any missing field is treated as compatible (zero false warnings).</summary>
public sealed record PartyGate(string? Gate, string? Difficulty, long? BossMax)
{
    public static readonly PartyGate Unknown = new(null, null, null);

    public bool IsUnknown => string.IsNullOrWhiteSpace(Gate) && string.IsNullOrWhiteSpace(Difficulty) && BossMax is null or <= 0;

    /// <summary>Builds a member's gate identity from HP-table match, boss-name recognition, dungeon difficulty, and boss max HP.</summary>
    public static PartyGate Resolve(RaidGate? byHp, string? byHpLevel, RaidGate? recognized, string? dungeonDifficulty, long? bossMax)
    {
        string? gate = Clean(byHp?.Id) ?? Clean(recognized?.Id);
        string? diff = Clean(byHpLevel) ?? Clean(dungeonDifficulty);
        long? max = bossMax is > 0 ? bossMax : null;
        return gate is null && diff is null && max is null ? Unknown : new(gate, diff, max);
    }

    /// <summary>True unless both sides know a field and disagree (gate id, difficulty, or boss max HP outside
    /// <see cref="BossDamage.Near"/> 0.001% OCR jitter).</summary>
    public static bool Compatible(PartyGate? a, PartyGate? b)
    {
        if (a is null || b is null || a.IsUnknown || b.IsUnknown) return true;
        if (!string.IsNullOrWhiteSpace(a.Gate) && !string.IsNullOrWhiteSpace(b.Gate)
            && !string.Equals(a.Gate, b.Gate, StringComparison.Ordinal)) return false;
        if (!string.IsNullOrWhiteSpace(a.Difficulty) && !string.IsNullOrWhiteSpace(b.Difficulty)
            && !string.Equals(a.Difficulty, b.Difficulty, StringComparison.Ordinal)) return false;
        if (a.BossMax is > 0 and var am && b.BossMax is > 0 and var bm && !BossDamage.Near(am, bm)) return false;
        return true;
    }

    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
