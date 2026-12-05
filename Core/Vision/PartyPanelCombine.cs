using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Turns the panels read off one frame into a <see cref="PartyPanel"/> (party-panel.plan.md). Anything that
/// doesn't add up gives no panel at all: a slot is never placed on a guess.</summary>
public static class PartyPanelCombine
{
    /// <param name="mine">My panel (<see cref="PanelRead.Mine"/>), or null when it wasn't found.</param>
    /// <param name="other">The other party's panel in 8-man content, or null.</param>
    /// <param name="eightMan">Whether the content is for 8 (a raid), from the dungeon name: needed only when my panel is
    /// layout C (no header) and no other panel shows. Null = not known: then no read rather than a 4-man guess.</param>
    /// <param name="classIds">Class name (Profiles/emblems) → <c>ClassInfo.Id</c>; a class missing here reads as unknown.</param>
    /// <param name="last">The panel last placed this stay (<see cref="PartyLock.Last"/>), or null: its numbering settles a read whose
    /// digits fit more than one, while it still fits every digit read and the slot count (C_80.mp4 at HUD 80: both end digits often
    /// unread, [?, 1, 2, ?] is 4 1 2 3 or 3 1 2 4).</param>
    /// <param name="otherSeen">When the other panel was last read itself (not carried), or null: a carried copy goes no further
    /// than <see cref="OtherKeepFor"/> past it.</param>
    public static PartyPanel? Combine(PanelRead? mine, PanelRead? other, bool? eightMan,
        IReadOnlyDictionary<string, int> classIds, TimeSpan at, PartyPanel? last = null, TimeSpan? otherSeen = null)
    {
        if (mine is not { Mine: true } || other is { Mine: true } || mine.Slots.Count == 0) return null;
        var fresh = last is { Stale: false } && at >= last.At && at - last.At <= KeepFor ? last : null;
        // My layout C column alone in 8-man content (the other panel failed its check this read, cut-0-18m.mp4 908–913 s): it has no
        // header, so its party and the other panel's slots come from the last panel placed, fresh, as its numbering does.
        // Up to OtherKeepFor after the other panel was last read itself (review: each carried copy is the next read's last, so
        // the last panel's age alone would carry it on for good).
        bool carried = other is null && !mine.PartyKnown && eightMan == true && fresh?.MyParty is not null
            && otherSeen is { } seen && at >= seen && at - seen <= OtherKeepFor;
        int? party = fresh?.MyParty;
        if (!carried && !Party(mine, other, eightMan, out party)) return null;
        // Only the same party's last panel, fresh: not stale (a hidden HUD, loading) and placed within KeepFor (review: a party
        // switch or a roster change between reads must not carry the old numbers over).
        var keep = fresh?.MyParty == party ? fresh : null;
        var mySlots = Slots(mine.Slots, meFirst: true, classIds, keep?.Mine);
        var otherSlots = carried ? fresh!.Other : other is null ? [] : Slots(other.Slots, meFirst: false, classIds, keep?.Other);
        if (mySlots is null || otherSlots is null) return null;
        return new PartyPanel(party, mySlots, otherSlots, mine.Layout, at, false);
    }

    /// <summary>How long the last panel's numbering may settle an unclear read: three panel reads.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromSeconds(3);

    /// <summary>How long the other panel's slots are carried beside my column while its own check fails (908–913 s on
    /// cut-0-18m.mp4: 5 s).</summary>
    public static readonly TimeSpan OtherKeepFor = TimeSpan.FromSeconds(10);

    // My party number: from my header (green numbered 1, purple 2, the 4-man title none), checked against the other
    // panel's; layout C has no header and takes the number the other panel's header doesn't have.
    static bool Party(PanelRead mine, PanelRead? other, bool? eightMan, out int? party)
    {
        party = null;
        if (other is not null && (!other.PartyKnown || other.Party is null)) return false;
        if (mine.PartyKnown)
        {
            party = mine.Party;
            if (party is null) return other is null && eightMan != true;
            return eightMan != false && (other is null || other.Party != party);
        }
        if (other is not null) { party = 3 - other.Party; return true; }
        return eightMan == false;
    }

    // The game lists me first, then the rest of my party in ascending order; the other panel lists 1–4 in order. A crown
    // in place of a digit (B, the other panel) or a digit too dim to read is filled in only when exactly one numbering
    // fits those rules; four slots hold 1–4 once each. A smaller party is numbered 1–n with no gaps (user, 2026-11-23): that
    // fills a crown in a party of 2 ([2, ?] → 1). A read with every digit is taken as it is ([1, 2, 4]: a bar not found).
    static List<PartySlot>? Slots(IReadOnlyList<PanelSlotRead> reads, bool meFirst, IReadOnlyDictionary<string, int> classIds,
        IReadOnlyList<PartySlot>? last)
    {
        var shown = reads;
        reads = OneLeader(reads);
        int?[] read = [.. reads.Select(r => r.Number)];
        int? Id(PanelSlotRead r) => r.Class is { } c && classIds.TryGetValue(c, out var id) ? id : null;
        int[]? lastNumbers = last is { Count: > 0 } l && l.Count == read.Length && l.Select(s => s.Number).ToArray() is var k && Fits(k, meFirst) ? k : null;
        var (one, many) = Stage(read, meFirst);
        bool same = last is not null && lastNumbers is not null && Same(reads, Id, last);
        var numbers = one
            ?? (many && same ? Kept(read, lastNumbers) : null)
            ?? OneMisread(read, meFirst, lastNumbers, same);
        if (numbers is null) return null;
        // A crown hidden by scenery of its own colour stays on its slot while the order does: given out as none, it would refuse
        // the next unclear reads, which show it again (review).
        bool sameOrder = lastNumbers is not null && numbers.SequenceEqual(lastNumbers);
        PartyLeader Leader(int i) => reads[i].Leader == PartyLeader.None && sameOrder && last![i].Leader is var was && was != PartyLeader.None
            && shown.Any(r => r.Leader == was) && !reads.Any(r => r.Leader == was) ? was : reads[i].Leader;
        return [.. reads.Select((r, i) => new PartySlot(numbers[i], Leader(i), r.Support ?? false, Id(r), r.Hp, r.Away, r.Fill, r.Bar, r.Dead))];
    }

    // A party has one leader: a crown colour on several slots is scenery in gold or purple, so it says nothing (1440p native.mp4,
    // 218 s: three gold crowns beside the real purple one; 506 s: two).
    static IReadOnlyList<PanelSlotRead> OneLeader(IReadOnlyList<PanelSlotRead> reads) =>
        [.. reads.Select(r => r.Leader != PartyLeader.None && reads.Count(o => o.Leader == r.Leader) > 1 ? r with { Leader = PartyLeader.None } : r)];

    // Every crown and class this read shows agrees with the last panel's slot (review: a renumbered or changed party seen only
    // through unclear reads must not keep the old numbers). An unread crown or class says nothing.
    static bool Same(IReadOnlyList<PanelSlotRead> reads, Func<PanelSlotRead, int?> id, IReadOnlyList<PartySlot> last)
    {
        // Every party has a leader: a last panel without a crown didn't read one, so it says nothing either (review).
        bool crowned = last.Any(s => s.Leader != PartyLeader.None);
        for (int i = 0; i < reads.Count; i++)
        {
            if (crowned && reads[i].Leader != PartyLeader.None && reads[i].Leader != last[i].Leader) return false;
            if (id(reads[i]) is { } c && last[i].ClassId is { } was && c != was) return false;
        }
        return true;
    }

    // The last numbering, for a read whose digits fit several, when every digit read agrees with it.
    static int[]? Kept(int?[] read, int[]? kept) =>
        kept is null || read.Length == 0 || read.Where((n, i) => n is { } d && d != kept[i]).Any() ? null : kept;

    internal static int[]? Number(int?[] read, bool meFirst) => Stage(read, meFirst).One ?? OneMisread(read, meFirst, null, false);

    // No gaps first (a party of n is numbered 1–n), then any: the one numbering that fits, or whether several do.
    static (int[]? One, bool Many) Stage(int?[] read, bool meFirst)
    {
        var (one, fits) = Search(read, meFirst, noGaps: true);
        if (fits == 1) return (one, false);
        if (fits > 1) return (null, true);
        (one, fits) = Search(read, meFirst, noGaps: false);
        return fits == 1 ? (one, false) : (null, fits > 1);
    }

    // One digit misread (C_110.mp4: the last member's small 3 read as 1, [4, 1, 2, 1], on about every other read, so the
    // panel was refused that often and the class lock seldom got its reads in a row): the read is taken when dropping one
    // digit leaves exactly one numbering, every such drop gives that same one, and no drop leaves several (review: then another
    // digit may be the misread one). Against the last panel's numbering it may differ in one slot only: two would be two misreads.
    static int[]? OneMisread(int?[] read, bool meFirst, int[]? lastNumbers, bool lastSame)
    {
        if (read.Any(n => n is < 1 or > 4)) return null;   // a digit no slot has: not a party panel, not a misread
        int[]? only = null;
        for (int i = 0; i < read.Length; i++)
        {
            if (read[i] is null) continue;
            var less = (int?[])read.Clone();
            less[i] = null;
            var (n, many) = Stage(less, meFirst);
            // A drop that leaves several: the last numbering settles it when it fits the rest and this read's crowns and
            // classes agree with it (C_110.mp4: [?, 1, 2, 1], my 4 unread and the last 3 read as 1).
            if (many) n = lastSame && Kept(less, lastNumbers) is { } k && Fits(k, meFirst) ? k : null;
            if (many && n is null) return null;
            if (n is null) continue;
            if (only is not null && !only.SequenceEqual(n)) return null;
            only = n;
        }
        if (only is not null && lastNumbers is not null && only.Where((n, i) => n != lastNumbers[i]).Count() > 1) return null;
        return only;
    }

    static (int[]? One, int Fits) Search(int?[] read, bool meFirst, bool noGaps)
    {
        int[]? found = null;
        int fits = 0;
        var cur = new int[read.Length];
        void Try(int i)
        {
            if (fits > 1) return;
            if (i == read.Length)
            {
                if (Fits(cur, meFirst) && (!noGaps || cur.Max() == cur.Length)) { fits++; found = (int[])cur.Clone(); }
                return;
            }
            foreach (int n in read[i] is { } known ? [known] : (int[])[1, 2, 3, 4])
            {
                cur[i] = n;
                Try(i + 1);
            }
        }
        if (read.Length is 0 or > 4) return (null, 0);
        Try(0);
        return (fits == 1 ? found : null, fits);
    }

    static bool Fits(int[] n, bool meFirst)
    {
        if (n.Distinct().Count() != n.Length) return false;
        if (n.Any(v => v is < 1 or > 4)) return false;
        for (int i = meFirst ? 2 : 1; i < n.Length; i++) if (n[i] <= n[i - 1]) return false;
        return true;
    }
}
