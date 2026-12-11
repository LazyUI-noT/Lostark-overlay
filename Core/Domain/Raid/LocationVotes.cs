namespace GaugeOverlay.Core.Domain;

/// <summary>The place settled over several label reads: what is shown, and the different name waiting for a second read to agree.</summary>
public sealed record PlaceVotes(PlaceRead? Shown, PlaceRead? Candidate, int Count)
{
    public static readonly PlaceVotes None = new(null, null, 0);

    /// <summary>Reads that must agree before the name changes: one misread never switches it (like <see cref="DungeonPanel.Next"/>).</summary>
    public const int Need = 2;

    /// <summary>The same place: a known one by name, an unknown one by a read close to the other (OCR varies a letter or two).</summary>
    public static bool Same(PlaceRead a, PlaceRead b) =>
        a.Place is not null || b.Place is not null
            ? a.Place is not null && b.Place is not null && a.Place.Name == b.Place.Name
            : LocationBook.Edits(LocationBook.Letters(a.Text), LocationBook.Letters(b.Text)) * 4 <= Math.Max(LocationBook.Letters(a.Text).Length, LocationBook.Letters(b.Text).Length);

    /// <summary>After one label read (null: nothing readable, which votes for nothing).</summary>
    public static PlaceVotes Next(PlaceVotes s, PlaceRead? read)
    {
        if (read is null) return s;
        if (s.Shown is { } shown && Same(read, shown)) return s with { Candidate = null, Count = 0 };   // the shown name read again
        int n = s.Candidate is { } c && Same(read, c) ? s.Count + 1 : 1;
        return n >= Need ? new(read, null, 0) : s with { Candidate = read, Count = n };
    }
}
