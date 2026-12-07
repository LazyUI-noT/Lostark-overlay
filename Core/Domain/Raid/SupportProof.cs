using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>A fight part's 서포터 확인 (support-proof.plan.md): the column that proved it (공격 증가 유효율, 피해 증가 유효율 or
/// 조력 피해량), its value (% for a 유효율, my share of the boss's damage 0 → 1 for 조력 피해량), the fight second of the read that
/// proved it, and the install's signature (ProofSigner; null until signed). Null in older records: not proven.</summary>
public sealed record RecordProof(string Column, double Value, double At, string? Sig = null);

/// <summary>서포터 확인 for one fight part ("100% confirmation", support-proof.plan.md, "Proven (A) when"): 3 agreeing reads of one
/// column at least <see cref="Apart"/> apart, each over its bar, after <see cref="After"/> s on the 전분 timer, with the timer moving
/// between them and, for 조력 피해량, it and the boss's damage rising (a still picture never passes). A read not countable (another
/// window over the 전분, 테스트 모드) or a column unread counts for nothing; a read under the bar, or a still one, starts that column
/// over. Once proven, the part stays proven until <see cref="Reset"/> (a new part, 테스트 모드 or the followed window changing).
/// The thresholds stay in code, not data (guard 11). Not thread-safe: one caller.</summary>
public sealed class SupportProof
{
    /// <summary>공격 / 피해 증가 유효율's bar, in %.</summary>
    public const double PercentBar = 40;
    /// <summary>조력 피해량's bar, as a share of the boss's damage: 4인 and 8인 raids.</summary>
    public const double ShareBar4 = 0.20, ShareBar8 = 0.08;
    public const int Reads = 3;
    public const int After = 30;   // seconds on the 전분 timer
    public static readonly TimeSpan Apart = TimeSpan.FromSeconds(10);

    public const string AttackUp = "공격 증가 유효율", DamageUp = "피해 증가 유효율", Assist = "조력 피해량";

    sealed record Agreed(int Count, TimeSpan At, int Timer, long Assist, long Boss);

    readonly Dictionary<string, Agreed> _chains = [];

    public RecordProof? Proven { get; private set; }

    public void Reset() { _chains.Clear(); Proven = null; }

    /// <summary>The players the 조력 bar takes: a 4-man gate 4, a known larger one 8, an unknown gate 4 (the stricter bar).</summary>
    public static int Players(bool smallParty, bool gateKnown) => smallParty || !gateKnown ? 4 : 8;

    /// <summary>One 전분 read (<paramref name="cells"/>, null: unread) at <paramref name="now"/> with the boss's damage so far, the
    /// raid's players (4 or 8: the 조력 bar) and the fight second; <paramref name="countable"/> false (covered, 테스트 모드): ignored.
    /// Returns the proof once proven.</summary>
    public RecordProof? Step(SupportCells? cells, long bossTaken, int players, TimeSpan now, double fightSecond, bool countable)
    {
        if (Proven is not null || !countable || cells is not { } c || c.Timer < After) return Proven;
        Column(AttackUp, c.AttackUp is { } a ? (a >= PercentBar, a) : null, c.Timer, 0, 0, now, fightSecond);
        Column(DamageUp, c.DamageUp is { } d ? (d >= PercentBar, d) : null, c.Timer, 0, 0, now, fightSecond);
        if (Proven is null && c.Assist is { } assist)
        {
            double share = bossTaken > 0 ? (double)assist / bossTaken : 0;
            Column(Assist, (share >= (players > 4 ? ShareBar8 : ShareBar4), share), c.Timer, assist, bossTaken, now, fightSecond);
        }
        return Proven;
    }

    void Column(string name, (bool Over, double Value)? read, int timer, long assist, long boss, TimeSpan now, double fightSecond)
    {
        if (Proven is not null || read is not var (over, value)) return;   // unread: counts for nothing either way
        if (!over) { _chains.Remove(name); return; }
        if (!_chains.TryGetValue(name, out var last)) { _chains[name] = new(1, now, timer, assist, boss); return; }
        if (now - last.At < Apart) return;   // too soon: neither counted nor against
        bool moving = timer > last.Timer && (name != Assist || assist > last.Assist && boss > last.Boss);
        var next = moving ? new Agreed(last.Count + 1, now, timer, assist, boss) : new Agreed(1, now, timer, assist, boss);
        _chains[name] = next;
        if (next.Count >= Reads) Proven = new(name, value, fightSecond);
    }
}
