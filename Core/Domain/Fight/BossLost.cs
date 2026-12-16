namespace GaugeOverlay.Core.Domain;

/// <summary>The boss HP lost in a fight as it goes, and the part lost while each buff was on: the live 파티 적용률's two totals.
/// A sudden fall of the boss's HP (over 20 % of the bar between two reads, <see cref="BossHpGraph.IsFall"/>) waits before it counts
/// (user, 2026-12-14): back up within <see cref="BossHpGraph.DipSeconds"/> it was a misread and goes; still low, or the bar gone
/// (a kill), it was dealt and counts with the buffs of its own seconds, however strong the dealer. The saved fights' figures
/// follow the same rule (<see cref="BossHpGraph.Believed"/>). Figures are in the caller's unit.</summary>
public sealed class BossLost(int buffs)
{
    readonly double[] _under = new double[buffs], _heldUnder = new double[buffs];
    long _total, _last, _held;
    (long Hp, long Max)? _bar;   // the bar's last read
    (long Hp, long Max, long Taken, TimeSpan At)? _before;   // the read a waiting fall fell from, the damage taken there, and when it fell

    public long Total => _total;
    public IReadOnlyList<double> Under => _under;

    /// <summary>A new fight, counted from <paramref name="taken"/> on.</summary>
    public void Start(long taken)
    {
        (_total, _last, _bar) = (0, taken, null);
        Array.Clear(_under);
        Drop();
    }

    /// <summary>This second: the boss's damage <paramref name="taken"/> so far, its <paramref name="bar"/> (its own HP, without a
    /// shield; null: not known, nothing waits), each buff's part of the second, and whether a second counts at all (LeftOut).</summary>
    public void Step(long taken, (long Hp, long Max)? bar, IReadOnlyList<double> on, TimeSpan now, bool counts)
    {
        long lost = taken - _last;
        var was = _bar;
        (_last, _bar) = (taken, bar);
        if (_before is { } b)
        {
            if (bar is not { } read || read.Max != b.Max || now - b.At > TimeSpan.FromSeconds(BossHpGraph.DipSeconds)) Settle();
            else if (BossHpGraph.IsFall(b.Hp, read.Hp, b.Max))
            {
                if (counts && lost > 0) Hold(lost, on);
                return;
            }
            else if (BossHpGraph.IsFall(read.Hp, b.Hp, b.Max)) Settle();   // far above where it fell from: a heal, the fall was real
            else
            {
                long held = _held;
                Drop();
                // Dealt behind the misread. A count by segments (BossDamage.Taken) keeps the false fall for good: then more than the fall is left, and none of it counts.
                lost = taken - b.Taken;
                if (lost >= held) lost = 0;
            }
        }
        else if (counts && lost > 0 && bar is { } low && was is { } w && w.Max == low.Max && BossHpGraph.IsFall(w.Hp, low.Hp, w.Max))
        {
            _before = (w.Hp, w.Max, taken - lost, now);
            Hold(lost, on);
            return;
        }
        if (!counts || lost <= 0) return;
        _total += lost;
        for (int i = 0; i < _under.Length; i++) _under[i] += lost * on[i];
    }

    /// <summary>The bar is gone: a fall still waiting was the kill, so it counts.</summary>
    public void Settle()
    {
        _total += _held;
        for (int i = 0; i < _under.Length; i++) _under[i] += _heldUnder[i];
        Drop();
    }

    void Hold(long lost, IReadOnlyList<double> on)
    {
        _held += lost;
        for (int i = 0; i < _heldUnder.Length; i++) _heldUnder[i] += lost * on[i];
    }

    void Drop()
    {
        (_held, _before) = (0, null);
        Array.Clear(_heldUnder);
    }
}
