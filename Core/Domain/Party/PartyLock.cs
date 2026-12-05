namespace GaugeOverlay.Core.Domain;

/// <summary>Holds the classes read off the party panel for one dungeon stay (party-panel.plan.md step 5). A slot's class
/// shows once <see cref="Votes"/> reads in a row agree, and stays through frames that can't show it (layout B has no
/// icons, an unsure match, a member away). A different class read <see cref="Votes"/> times in a row replaces it (a member
/// swap); while that is pending the slot is unknown, never the old or the new class on a guess. A pending class nothing
/// confirms within <see cref="CandidateLife"/> is dropped (one stray read can't blank a slot for good). A slot that leaves
/// the panel, my party changing, or the other panel appearing or going (4- vs 8-man) drops the locks it concerns.
/// <see cref="Reset"/> when the stay ends. Slots are keyed by panel (mine / the other) and slot number.
/// Not thread-safe: one reader thread calls <see cref="Apply"/>, <see cref="NeedsClasses"/> and <see cref="Stale"/>.</summary>
/// <summary>Whether to match the class icon of the slot at <paramref name="index"/> of a panel of <paramref name="count"/>
/// slots, mine or the other party's (<see cref="PartyLock.ClassesFor"/>).</summary>
public delegate bool ClassAsk(bool mine, int index, int count);

public sealed class PartyLock
{
    public const int Votes = 3;

    /// <summary>How often the icons are read again once every class is locked: a member swapped in a slot keeps its number.</summary>
    public static readonly TimeSpan Recheck = TimeSpan.FromSeconds(4);

    /// <summary>How many asked icon reads in a row a slot may give no class before it is asked less often (party-class-cost.plan.md
    /// step 3): then every 2 s, 4 s, then 8 s (<see cref="MaxBackoff"/>) until a class reads. A recheck asks it too. Only a slot
    /// that has never read a class: one that reads now and then (a lead near the bar) needs its chances, not fewer of them
    /// (1440p native.mp4: the other party's slot 1 locked at 131 s without the back-off, never with it).</summary>
    public const int BackoffAfter = 5;

    public static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(8);

    /// <summary>How long a class that isn't the locked one stands as a candidate without being read again.</summary>
    public static readonly TimeSpan CandidateLife = TimeSpan.FromSeconds(2);

    /// <summary>How many reads in a row a slot (or the other panel) must be missing before its locks go: one frame the
    /// panel can't be read (a flicker, the cursor over it) doesn't wipe them.</summary>
    public const int AbsentReads = 3;

    sealed class Slot
    {
        public int? Locked, Candidate;
        public bool LockedSupport, WasAway, WasAbsent, Verify, EverRead;
        public int Count, SupportVotes, Absent, Misses;
        public TimeSpan CandidateAt, NextAsk;
    }

    readonly Dictionary<(bool Mine, int Number), Slot> _slots = [];
    TimeSpan? _lastClassRead;
    bool _otherStable;
    int _otherFlips;

    /// <summary>The last panel <see cref="Apply"/> returned, or null since the last <see cref="Reset"/>.</summary>
    public PartyPanel? Last { get; private set; }

    /// <summary>Whether the next read should match the icons (PartyPanelReader.Find <c>classes: true</c>) at
    /// <paramref name="at"/>: while a slot has no locked class or a different one pending, after a member came back from
    /// away, and every <see cref="Recheck"/> otherwise, so a swapped member is found.</summary>
    public bool NeedsClasses(TimeSpan at) => AllDue(at) || _slots.Values.Any(s => Asked(s, at));

    /// <summary>Which icons the next read at <paramref name="at"/> should match, by panel (mine), the slot's place in it and its
    /// number of slots: every one at the start and each <see cref="Recheck"/>, else only a slot with no sure class or one the
    /// lock doesn't know yet (party-class-cost.plan.md: the icon match is most of a read's cost, and one slot that never reads
    /// must not keep the others matched).</summary>
    public ClassAsk? ClassesFor(TimeSpan at)
    {
        if (AllDue(at) || Last is not { } last) return static (_, _, _) => true;
        bool[] mine = Asks(true, last.Mine, at), other = Asks(false, last.Other, at);
        // A panel with another number of slots than last read (a member came or went, the other panel appeared) asks every icon.
        return (panel, index, count) => (panel ? mine : other) is var a && (a.Length != count || a[index]);
    }

    // By place, as the last panel lists them: the placed number is the lock's key, and a misread digit is placed right (review).
    bool[] Asks(bool mine, IReadOnlyList<PartySlot> slots, TimeSpan at) =>
        [.. slots.Select(s => !_slots.TryGetValue((mine, s.Number), out var slot) || Asked(slot, at))];

    // Counted from the last read that asked every icon and got one: a read of only the unsure slots doesn't put the recheck off.
    bool AllDue(TimeSpan at) =>
        Last is null || _lastClassRead is not { } read || at < read || at - read >= Recheck;   // at < read: the clock went back

    static bool Unsure(Slot s) => s.Locked is null || s.Candidate != s.Locked || s.Verify;

    // Unsure and not backed off (a clock that went back, or a back-off longer than the longest, asks too).
    static bool Asked(Slot s, TimeSpan at) => Unsure(s) && (at >= s.NextAsk || s.NextAsk - at > MaxBackoff);

    static TimeSpan Backoff(int misses) => TimeSpan.FromSeconds(Math.Min(MaxBackoff.TotalSeconds, 2 << Math.Min(misses - BackoffAfter, 2)));

    /// <summary>The panel as read, with each slot's class (and, in layout B, support) taken from the lock.</summary>
    public PartyPanel Apply(PartyPanel read)
    {
        if (Last is { } last && read.MyParty != last.MyParty && read.MyParty is not null && last.MyParty is not null) _slots.Clear();
        OtherPanel(read.Other.Count > 0, Last is null);
        Prune(true, read.Mine);
        Prune(false, read.Other);
        bool icons = read.Layout != PanelLayout.Bar, all = AllDue(read.At);
        var mine = read.Mine.Select(s => Vote(true, s, icons, all, read.At)).ToList();
        var other = read.Other.Select(s => Vote(false, s, true, all, read.At)).ToList();
        if (all && read.Mine.Concat(read.Other).Any(s => s.ClassId is not null)) _lastClassRead = read.At;
        return Last = new PartyPanel(read.MyParty, mine, other, read.Layout, read.At, read.Stale);
    }

    /// <summary>The last panel kept while the game shows none (hidden HUD, loading, a cutscene), marked stale; null when
    /// nothing was read this stay.</summary>
    public PartyPanel? Stale() =>
        Last is { } p ? Last = new PartyPanel(p.MyParty, p.Mine, p.Other, p.Layout, p.At, true) : null;

    public void Reset()
    {
        _slots.Clear();
        Last = null;
        _lastClassRead = null;
        _otherFlips = 0;
    }

    // The other panel appearing or going (4- vs 8-man) clears the locks once it has held for AbsentReads reads.
    void OtherPanel(bool present, bool first)
    {
        if (first) (_otherStable, _otherFlips) = (present, 0);
        else if (present == _otherStable) _otherFlips = 0;
        else if (++_otherFlips >= AbsentReads)
        {
            (_otherStable, _otherFlips) = (present, 0);
            _slots.Clear();
        }
    }

    void Prune(bool mine, IReadOnlyList<PartySlot> present)
    {
        foreach (var (key, slot) in _slots.Where(k => k.Key.Mine == mine).ToList())
        {
            if (present.Any(s => s.Number == key.Number)) { slot.WasAbsent |= slot.Absent > 0; slot.Absent = 0; }   // back: maybe someone else
            else if (++slot.Absent >= AbsentReads) _slots.Remove(key);
        }
    }

    PartySlot Vote(bool mine, PartySlot read, bool icons, bool all, TimeSpan at)
    {
        if (!_slots.TryGetValue((mine, read.Number), out var slot)) _slots[(mine, read.Number)] = slot = new Slot();
        // Was its icon matched for this read: every one at the start and at a recheck, else the unsure ones not backed off.
        bool asked = icons && !read.Away && (all || Asked(slot, at)), wasUnsure = Unsure(slot);
        if ((slot.WasAway && !read.Away || slot.WasAbsent) && slot.Locked is not null) slot.Verify = true;   // back: maybe someone else
        slot.WasAway = read.Away;
        slot.WasAbsent = false;
        if (slot.Candidate != slot.Locked && (at - slot.CandidateAt > CandidateLife || at < slot.CandidateAt))   // or the clock went back
            (slot.Candidate, slot.Count, slot.SupportVotes) =
                (slot.Locked, slot.Locked is null ? 0 : Votes, slot.LockedSupport ? Votes : 0);
        if (read.ClassId is { } c)
        {
            slot.Verify = false;
            if (c == slot.Candidate) slot.Count++;
            else (slot.Candidate, slot.Count, slot.SupportVotes) = (c, 1, 0);
            slot.CandidateAt = at;
            if (read.Support) slot.SupportVotes++;
            if (slot.Count >= Votes) (slot.Locked, slot.LockedSupport) = (c, slot.SupportVotes * 2 > slot.Count);
        }
        // Nothing read and nothing pending: a miss. A slot that keeps missing is asked less often.
        if (read.ClassId is not null) (slot.Misses, slot.NextAsk, slot.EverRead) = (0, default, true);
        else if (asked && wasUnsure && !slot.EverRead && slot.Candidate == slot.Locked && ++slot.Misses >= BackoffAfter) slot.NextAsk = at + Backoff(slot.Misses);
        bool pending = slot.Candidate is { } cand && cand != slot.Locked;
        int? cls = pending ? null : slot.Locked;
        // The dead emblem hides the plus as B hides the icon: the support comes from the lock.
        bool support = icons && !read.Dead ? read.Support : !pending && slot.Locked is not null && slot.LockedSupport;
        return new PartySlot(read.Number, read.Leader, support, cls, read.Hp, read.Away, read.Fill, read.Bar, read.Dead);
    }
}
