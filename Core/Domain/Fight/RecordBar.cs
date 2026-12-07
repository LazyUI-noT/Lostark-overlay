namespace GaugeOverlay.Core.Domain;

/// <summary>The 타임라인 page's character chips (user, 2026-12-07, timeline-list.plan.md): up to <see cref="AllShown"/> characters all
/// show; past that one line of <see cref="Shown"/>, pinned first (in pin order, at most <see cref="MaxPins"/>), then the order
/// <see cref="RecordCharacter.Chips"/> gives (the one played, then the newest), and the rest in 다른 캐릭터. A picked character from
/// that list joins the line at its end. Pure.</summary>
public static class RecordBar
{
    public const int AllShown = 10, Shown = 7, MaxPins = 6;

    /// <summary>The chips on the line and the ones in 다른 캐릭터, each in order; <paramref name="chips"/> in
    /// <see cref="RecordCharacter.Chips"/> order.</summary>
    public static (IReadOnlyList<RecordChip> Bar, IReadOnlyList<RecordChip> More) Split(
        IReadOnlyList<RecordChip> chips, IReadOnlyList<string> pins, string? picked)
    {
        var pinned = pins.Distinct().Select(p => chips.FirstOrDefault(c => c.Character == p)).OfType<RecordChip>().Take(MaxPins).ToList();
        var ordered = pinned.Concat(chips.Where(c => !pinned.Contains(c))).ToList();
        if (ordered.Count <= AllShown) return (ordered, []);
        var bar = ordered.Take(Shown).ToList();
        var more = ordered.Skip(Shown).ToList();
        if (more.FirstOrDefault(c => c.Character == picked) is { } extra)
        {
            bar.Add(extra);
            more.Remove(extra);
        }
        return (bar, more.OrderBy(c => c.Character == RecordCharacter.Unknown).ThenByDescending(c => c.Latest).ToList());
    }

    /// <summary>고정 / 고정 풀기: the pins with <paramref name="name"/> added at the end or taken out; a 7th is refused
    /// (<paramref name="ok"/> false, the pins as they were).</summary>
    public static List<string> Toggle(IReadOnlyList<string> pins, string name, out bool ok)
    {
        ok = true;
        if (pins.Contains(name)) return [.. pins.Where(p => p != name)];
        if (pins.Count >= MaxPins) { ok = false; return [.. pins]; }
        return [.. pins, name];
    }
}
