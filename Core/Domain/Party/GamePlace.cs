namespace GaugeOverlay.Core.Domain;

/// <summary>What one member sends about its own place in the game party (party-order-meter.plan.md): read from its own
/// panel, never guessed for others. A member whose place is not read (its class unknown, no panel read yet, the tick off) sends <see cref="Unread"/> and keeps join order. (Members on 0.26 cannot join: major.minor must match, repos.md.)</summary>
/// <param name="Party">1 or 2 in 8-man content, null in 4-man content.</param>
/// <param name="Slot">The slot number the game shows for me, 1–4.</param>
/// <param name="ClassId">My class (<c>ClassInfo.Id</c>, 1–255 on the wire); 0 when not read.</param>
/// <param name="Read">False: nothing read, the other fields mean nothing.</param>
public sealed record GamePlace(int? Party, int Slot, int ClassId, bool Read)
{
    public static readonly GamePlace Unread = new(null, 1, 0, false);

    public int? Party { get; } = Party is null or 1 or 2 ? Party
        : throw new ArgumentOutOfRangeException(nameof(Party), Party, "party is 1, 2 or none");

    public int Slot { get; } = Slot is >= 1 and <= 4 ? Slot
        : throw new ArgumentOutOfRangeException(nameof(Slot), Slot, "slot is 1–4");

    public int ClassId { get; } = ClassId is >= 0 and <= byte.MaxValue ? ClassId
        : throw new ArgumentOutOfRangeException(nameof(ClassId), ClassId, "class is 0–255");

    /// <summary>My place from my own panel read. Unread when there is no read or my class is 알 수 없음:
    /// a member is placed only when its class matches the icon at its slot. <paramref name="myClassId"/>, my own class from my
    /// character, stands in where the panel shows no icon (layout B); one that disagrees with the icon gives Unread.</summary>
    public static GamePlace From(PartyPanel? panel, int? myClassId = null)
    {
        if (panel is null || myClassId is <= 0) return Unread;
        if (panel.Me.ClassId is { } shown && myClassId is { } own && shown != own) return Unread;
        return (panel.Me.ClassId ?? myClassId) is { } cls ? new GamePlace(panel.MyParty, panel.MySlot, cls, true) : Unread;
    }
}
