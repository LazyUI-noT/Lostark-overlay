namespace GaugeOverlay.Core.Domain;

/// <summary>Whether to ask the user who is played (name-ask.plan.md, user 2026-12-08): the portrait's name, drawn
/// (<see cref="PortraitNames.HasName"/>), named no listed character on <see cref="MissesToAsk"/> reads in a row of the same ink.
/// A named read or a character change ends it (<see cref="Drop"/>); the Later button (<see cref="Dismiss"/>) keeps that ink from
/// asking again this session. Pure.</summary>
public sealed record NameAsk(byte[]? Ink, int Misses, bool Asking, IReadOnlyList<byte[]> Dismissed)
{
    /// <summary>Three reads: one scrap read twice is how a name normally counts (NameVote), so the third says it never will.</summary>
    public const int MissesToAsk = 3;
    /// <summary>At most this many characters offered: three rows of the page.</summary>
    public const int MaxChoices = 9;

    public static readonly NameAsk None = new(null, 0, false, []);

    /// <summary>A read of the open menu. <paramref name="named"/>: its portrait named a listed character (or the one played is known
    /// otherwise). <paramref name="roster"/>: there is a listed character to choose from.</summary>
    public NameAsk Read(byte[]? ink, bool named, bool roster)
    {
        if (named) return Drop();
        if (!roster || ink is null || !PortraitNames.HasName(ink) || Dismissed.Any(d => PortraitNames.Same(d, ink))) return this;
        if (Ink is { } was && PortraitNames.Same(was, ink)) return Asking ? this : this with { Misses = Misses + 1, Asking = Misses + 1 >= MissesToAsk };
        return this with { Ink = ink, Misses = 1, Asking = MissesToAsk <= 1 };
    }

    /// <summary>Answered, or the character changed: nothing asked.</summary>
    public NameAsk Drop() => this with { Ink = null, Misses = 0, Asking = false };

    /// <summary>Later: not asked again for this ink this session.</summary>
    public NameAsk Dismiss() => Ink is { } ink ? new(null, 0, false, [.. Dismissed, ink]) : this;

    /// <summary>Pick again: ask now about <paramref name="ink"/> (the name remembered for it was wrong).</summary>
    public NameAsk Again(byte[] ink) => new(ink, MissesToAsk, true, [.. Dismissed.Where(d => !PortraitNames.Same(d, ink))]);

    /// <summary>Whom to offer: listed characters (not one kept from a grid misread), the class played first, then the nearest item
    /// level to the portrait's, then the list's order; at most <see cref="MaxChoices"/>.</summary>
    public static IReadOnlyList<HomeworkCharacter> Choices(IReadOnlyList<HomeworkCharacter> roster, string? className, int? level) =>
        [.. roster.Where(c => !c.FromCard)
            .Select((c, i) => (C: c, I: i))
            .OrderBy(x => className is not null && x.C.ClassName == className ? 0 : 1)
            .ThenBy(x => level is { } l && x.C.ItemLevel is { } own ? Math.Abs(own - l) : int.MaxValue)
            .ThenBy(x => x.I)
            .Take(MaxChoices)
            .Select(x => x.C)];
}
