namespace GaugeOverlay.Core.Domain;

/// <summary>One party member as the placement sees it, listed in join order (me included).</summary>
/// <param name="HostParty">The party the host gave it (<c>PartySession</c>: join order, or the host's own move).</param>
/// <param name="Place">What it sent about its own place in the game; <see cref="GamePlace.Unread"/> when its panel is not read.</param>
/// <param name="HostPinned">The host moved it by hand this session: the host's party wins over a read slot.</param>
public sealed record PlacementMember(ulong Id, int HostParty, GamePlace Place, bool HostPinned);

/// <summary>Where a member ends up. <paramref name="ByGame"/>: placed by the game's party and slot
/// (<paramref name="Slot"/> is that slot); otherwise the host's party and join order (<paramref name="Slot"/> is null).</summary>
public sealed record PlacedMember(ulong Id, int Party, int? Slot, bool ByGame);

/// <summary>What the placement needs to trust a claim where my panel shows no class (layout B): which classes are supports, and
/// whether a class is a support (null: the class is not known, so a claim of it is not trusted), and my party's support class as the buff icons in my bar named it (<see cref="SupportBuffLock"/>), null until locked.</summary>
public sealed record PlaceHints(Func<int, bool?> IsSupport, int? SupportClass);

/// <summary>Party and order from the game's party panel (party-order-meter.plan.md, step 3). Pure. Nobody is placed by
/// guessing: a member goes to the party and slot it sent only when the class it sent is the class icon my own panel shows
/// there, and only when no other member claims the same place; everyone else keeps the host's party and join order.</summary>
public static class GamePlacement
{
    /// <summary>The members in party 1 then party 2; inside a party the game-placed by slot, then the rest in join order.
    /// <paramref name="members"/> are in join order. With <paramref name="follow"/> off (the 게임 순서 따르기 tick) or no panel, every member keeps its <see cref="PlacementMember.HostParty"/> and join order. <paramref name="myId"/>
    /// (me, read from my own panel) keeps my place: another member sending my place is left in join order and doesn't
    /// take it from me.</summary>
    public static IReadOnlyList<PlacedMember> Place(IReadOnlyList<PlacementMember> members, PartyPanel? panel, bool follow, ulong? myId = null, PlaceHints? hints = null)
    {
        if (members.Select(m => m.Id).Distinct().Count() != members.Count)
            throw new ArgumentException("a member id appears twice", nameof(members));
        var placed = follow && panel is not null ? Verified(members, panel, myId, hints) : [];
        return [.. members
            .Select((m, join) => (join, slot: placed.TryGetValue(m.Id, out var p) ? p : (GamePlace?)null, m))
            .Select(x => (x.join, x.slot, result: x.slot is { } p
                // 4-man content has one party and the game shows no number (Party null): they are all the 1파티.
                ? new PlacedMember(x.m.Id, p.Party ?? 1, p.Slot, true)
                : new PlacedMember(x.m.Id, x.m.HostParty, null, false)))
            .OrderBy(x => x.result.Party)
            .ThenBy(x => !x.result.ByGame)
            .ThenBy(x => x.result.Slot ?? 0)
            .ThenBy(x => x.join)
            .Select(x => x.result)];
    }

    /// <summary>The claims that hold, by member id: the class sent is the icon at that party and slot on my panel, the host
    /// didn't move the member, and no other member sent the same place (which of two is wrong can't be told: neither moves).
    /// A claim sent just before my panel changed can briefly fail to match, or match another member of the same class, until
    /// that member's next State; the placement then follows the next read.</summary>
    static Dictionary<ulong, GamePlace> Verified(IReadOnlyList<PlacementMember> members, PartyPanel panel, ulong? myId, PlaceHints? hints)
    {
        var me = members.FirstOrDefault(m => m.Id == myId);
        // My place is on my own panel whether or not the host pinned me, so nobody takes it.
        var mine = me is { Place.Read: true } ? (me.Place.Party, me.Place.Slot) : ((int?, int)?)null;
        // My own claim is read from my panel, so it stands; the others' claims count against each other, not against me.
        var contested = members.Where(m => m.Place.Read && !m.HostPinned && m.Id != myId).GroupBy(m => (m.Place.Party, m.Place.Slot))
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return members
            .Where(m => m.Place.Read && !m.HostPinned && !contested.Contains((m.Place.Party, m.Place.Slot))
                && (m.Id == myId || mine != (m.Place.Party, m.Place.Slot))
                && m.Place.ClassId != 0 && Confirmed(panel, m, myId, hints))
            .ToDictionary(m => m.Id, m => m.Place);
    }

    /// <summary>The icon at its slot is the class it sent. Where the panel shows no class (compact layout B, nothing locked
    /// yet) the slot must exist and the claim stands when no one else made it (checked by the caller) and, for a support, my
    /// party's buff icons named that class; me, my own panel's word, needs no check.</summary>
    static bool Confirmed(PartyPanel panel, PlacementMember m, ulong? myId, PlaceHints? hints)
    {
        var place = m.Place;
        if (IconClass(panel, place) is { } icon) return icon == place.ClassId;
        if (panel.Layout != PanelLayout.Bar || !SlotShown(panel, place)) return false;
        if (m.Id == myId) return true;
        if (hints is null) return true;
        if (hints.IsSupport(place.ClassId) is not { } support) return false;
        if (!support) return true;
        return place.Party == panel.MyParty && hints.SupportClass == place.ClassId;
    }

    static bool SlotShown(PartyPanel panel, GamePlace place)
    {
        IReadOnlyList<PartySlot> side = place.Party == panel.MyParty ? panel.Mine
            : place.Party is null || panel.MyParty is null ? [] : panel.Other;
        return side.Any(s => s.Number == place.Slot);
    }

    /// <summary>The class icon my panel shows at <paramref name="place"/>, or null: no such slot, an unknown class, or a party
    /// the content doesn't have (a party number in 4-man content, none in a raid).</summary>
    static int? IconClass(PartyPanel panel, GamePlace place)
    {
        IReadOnlyList<PartySlot> side = place.Party == panel.MyParty ? panel.Mine
            : place.Party is null || panel.MyParty is null ? [] : panel.Other;
        return side.FirstOrDefault(s => s.Number == place.Slot)?.ClassId;
    }
}
