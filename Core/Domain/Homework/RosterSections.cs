namespace GaugeOverlay.Core.Domain;

/// <summary>Fights saved under no listed character (캐릭터 불명, 테스트, a deleted one): a dashed chip on 타임라인, no card on 원정대.</summary>
public sealed record RosterOrphan(string Name, int Fights);

/// <summary>The characters as 원정대's cards and 타임라인's chips list them: 🔒 고정 in pin order, 캐릭터 in the 원정대 order, then the orphans.</summary>
public sealed record RosterSplit(IReadOnlyList<HomeworkCharacter> Pinned, IReadOnlyList<HomeworkCharacter> Rest, IReadOnlyList<RosterOrphan> Orphans);

/// <summary>원정대's two sections and the order of 타임라인's chips (user, 2026-12-07, roster-timeline.plan.md). Pure.</summary>
public static class RosterSections
{
    /// <summary>The sections from the 숙제 list in its shown order, the pins (<see cref="Settings.RecordPins"/>; past
    /// <see cref="RecordBar.MaxPins"/> cut) and each name's saved fight count. A hidden character, pinned or not, shows only with
    /// <paramref name="showHidden"/>; a pin naming no listed character is no card (its fights are an orphan). Orphans by name.</summary>
    public static RosterSplit Of(IReadOnlyList<HomeworkCharacter> characters, IReadOnlyList<string> pins, bool showHidden,
        IReadOnlyDictionary<string, int> fights)
    {
        var shown = characters.Where(c => showHidden || !c.Hidden).ToList();
        var pinned = pins.Distinct().Take(RecordBar.MaxPins)
            .Select(p => shown.FirstOrDefault(c => c.Name == p)).OfType<HomeworkCharacter>().ToList();
        var rest = shown.Where(c => !pinned.Contains(c)).ToList();
        var listed = characters.Select(c => c.Name).ToHashSet();
        var orphans = fights.Where(f => f.Value > 0 && !listed.Contains(f.Key))
            .OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => new RosterOrphan(f.Key, f.Value)).ToList();
        return new(pinned, rest, orphans);
    }
}
