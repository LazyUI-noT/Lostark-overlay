using System.Collections.Frozen;

namespace GaugeOverlay.Core.Domain;

/// <summary>Where one member stands in the game party, for the meter: <paramref name="Party"/> 1 or 2 (4-man content: 1),
/// <paramref name="Slot"/> the game's slot number 1–4, or null when it was not read (0.26, class mismatch): such a member
/// goes after the placed ones of its party.</summary>
public sealed record MeterPlace(int Party, int? Slot)
{
    public int Party { get; } = Party is 1 or 2 ? Party
        : throw new ArgumentOutOfRangeException(nameof(Party), Party, "party is 1 or 2");
}

/// <summary>The meter's order with 게임 순서 따르기 on (party-order-meter.plan.md): my party first, each party in slot order,
/// every row's party the one it sent. Built by the caller from the party placement; the meter only reads it.</summary>
public sealed record MeterOrder(IReadOnlyDictionary<ulong, MeterPlace> Places)
{
    /// <summary>A copy, so the caller's dictionary can't change the order later.</summary>
    public IReadOnlyDictionary<ulong, MeterPlace> Places { get; } = Places.ToFrozenDictionary();

    /// <summary>The order of a placement (<see cref="GamePlacement.Place"/>): the members the game placed carry their party and
    /// slot, the others (join order) their host party and no slot.</summary>
    public static MeterOrder From(IEnumerable<PlacedMember> placed) =>
        new(placed.ToDictionary(p => p.Id, p => new MeterPlace(p.Party, p.Slot)));

    const int Unplaced = int.MaxValue;

    public int? SlotOf(ulong id) => Places.GetValueOrDefault(id)?.Slot;

    /// <summary>The rows reordered (stable: unplaced rows keep their incoming order) and given their placed party.</summary>
    public IReadOnlyList<MeterRow> Arrange(IReadOnlyList<MeterRow> rows, ulong me)
    {
        int mine = Places.GetValueOrDefault(me)?.Party ?? rows.FirstOrDefault(r => r.Id == me)?.Party ?? 1;
        return [.. rows
            .Select(r => Places.TryGetValue(r.Id, out var p) ? r with { Party = p.Party } : r)
            .OrderBy(r => r.Party == mine ? 0 : 1)
            .ThenBy(r => r.Party)
            .ThenBy(r => SlotOf(r.Id) ?? Unplaced)];
    }
}
