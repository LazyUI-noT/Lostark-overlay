namespace GaugeOverlay.Core.Domain;

/// <summary>The right panel's header at the menu's opening, which names the one played until a card is clicked (user 2026-12-08,
/// <see cref="Homework.HeaderPlayed"/>). The first two listed reads of an opening must agree: two that differ mean a card was
/// clicked before the header was sure, and nothing is taken from this opening. Once sure it holds, whatever is clicked after.
/// A read that names no listed character (a misread, none) changes nothing. A new opening starts from <see cref="None"/>.</summary>
public sealed record OpeningPick(string? Name, bool Sure, bool Dropped)
{
    public static readonly OpeningPick None = new(null, false, false);

    /// <summary>The header's name, when sure.</summary>
    public string? Played => Sure ? Name : null;

    public OpeningPick Read(string? pick, bool listed)
    {
        if (Sure || Dropped || pick is null || !listed) return this;
        if (Name is null) return this with { Name = pick };
        return pick == Name ? this with { Sure = true } : this with { Dropped = true };
    }
}
