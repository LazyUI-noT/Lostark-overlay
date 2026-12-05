namespace GaugeOverlay.Core.Domain;

/// <summary>The crown on a slot: gold = 4-man party leader, purple = 8-man raid leader (party-panel.plan.md).</summary>
public enum PartyLeader : byte { None, Gold, Purple }

/// <summary>The party panel's layout. My panel: A icon + bar + buffs, B bar only (no icon), C vertical icon column,
/// D as A horizontal. <see cref="Narrow"/> is the other panel's narrow form (number and icon inside the bar).
/// <see cref="IconRow"/> is C laid sideways: the icons with their thin HP bars in a row, the buttons above
/// (party box.mp4 122 s). New members go last: the values are stored.</summary>
public enum PanelLayout : byte { Unknown, IconBarBuffs, Bar, Column, Row, Narrow, IconRow }

/// <summary>One slot of a party panel as the game shows it.</summary>
/// <param name="Number">The slot number the game draws, 1–4 (not the slot's position in the list).</param>
/// <param name="ClassId">The class number (<c>ClassInfo.Id</c>), or null for 알 수 없음. Never a guess.</param>
/// <param name="Hp">Current HP share 0–1, or null when not read.</param>
/// <param name="Away">The dark red bar: the member is in another channel or zone.</param>
/// <param name="Fill">All the bar's parts (HP, shield, empty, lock), null when not read or on a teal bar.</param>
/// <param name="Bar">Where the bar's two HP rows lie in the game area, for the fast HP read (support-hp.plan.md, part 5).</param>
/// <param name="Dead">The dead emblem in place of the class icon (<c>DeadCheck</c>); its bar is not read.</param>
public sealed record PartySlot(int Number, PartyLeader Leader, bool Support, int? ClassId, double? Hp, bool Away,
    GaugeOverlay.Core.Vision.BarFill? Fill = null, GaugeOverlay.Core.Vision.HpBar? Bar = null, bool Dead = false)
{
    public int Number { get; } = Number is >= 1 and <= 4 ? Number
        : throw new ArgumentOutOfRangeException(nameof(Number), Number, "slot number is 1–4");

    public int? ClassId { get; } = ClassId is null or > 0 ? ClassId
        : throw new ArgumentOutOfRangeException(nameof(ClassId), ClassId, "unknown class is null, not 0");

    public double? Hp { get; } = Hp is null || Hp is >= 0 and <= 1 ? Hp
        : throw new ArgumentOutOfRangeException(nameof(Hp), Hp, "HP is 0–1");
}

/// <summary>The in-game party panel read (party-panel.plan.md). The game always lists me first in my panel; the other
/// panel (8-man content only) lists its slots in order 1–4.</summary>
/// <param name="MyParty">1 or 2 in 8-man content, null in 4-man content (one party, no <paramref name="Other"/>).</param>
/// <param name="Mine">My panel, me first. 1–4 slots, each number once.</param>
/// <param name="Other">The other party's panel, 0–4 slots, each number once.</param>
/// <param name="At">When it was read (<see cref="Clock"/>).</param>
/// <param name="Stale">The last read kept while the panel can't be seen (HUD hidden, loading, cutscene).</param>
public sealed record PartyPanel(int? MyParty, IReadOnlyList<PartySlot> Mine, IReadOnlyList<PartySlot> Other,
    PanelLayout Layout, TimeSpan At, bool Stale)
{
    public int? MyParty { get; } = MyParty is null or 1 or 2 ? MyParty
        : throw new ArgumentOutOfRangeException(nameof(MyParty), MyParty, "party is 1, 2 or none");

    public IReadOnlyList<PartySlot> Mine { get; } = Side(Mine, nameof(Mine), mustHaveMe: true);

    public IReadOnlyList<PartySlot> Other { get; } = MyParty is null && Other.Count > 0
        ? throw new ArgumentException("4-man content has no other panel", nameof(Other))
        : Side(Other, nameof(Other), mustHaveMe: false);

    /// <summary>Whether two reads say the same (party, layout, stale, every slot), whatever time they were read at: an
    /// unchanged read need not be published again.</summary>
    public static bool SameRead(PartyPanel? a, PartyPanel? b) =>
        ReferenceEquals(a, b) || a is not null && b is not null && a.MyParty == b.MyParty && a.Layout == b.Layout && a.Stale == b.Stale
            && a.Mine.SequenceEqual(b.Mine) && a.Other.SequenceEqual(b.Other);

    /// <summary>My own slot: the first in my panel.</summary>
    public PartySlot Me => Mine[0];

    /// <summary>My slot number as the game shows it (can be 4 while I am listed first).</summary>
    public int MySlot => Me.Number;

    static IReadOnlyList<PartySlot> Side(IReadOnlyList<PartySlot> slots, string name, bool mustHaveMe)
    {
        if (mustHaveMe && slots.Count == 0) throw new ArgumentException("my panel always holds me", name);
        if (slots.Count > 4) throw new ArgumentException("a panel holds at most 4 slots", name);
        if (slots.Select(s => s.Number).Distinct().Count() != slots.Count)
            throw new ArgumentException("a slot number shows once per panel", name);
        return slots;
    }
}
