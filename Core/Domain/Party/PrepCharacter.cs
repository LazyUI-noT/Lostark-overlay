using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>Who the meter's prep line names (prep-character.plan.md): a name read off the screen is certain; else the 숙제
/// characters of the class played, narrowed by the read raid's entry level, give a guess when exactly one is left.</summary>
/// <param name="Guess">Shown dimmed: a guess ("이름?"), or <see cref="PrepCharacter.CheckNeeded"/>.</param>
public sealed record PrepWho(string Text, bool Guess);

/// <summary>Pure. Display only: records and 숙제 keep their own logic.</summary>
public static class PrepCharacter
{
    public const string CheckNeeded = "캐릭터 확인 필요";

    /// <summary>The lowest entry level of the raid and difficulty the dungeon panel read (gates whose raid shares at least half
    /// the title's letters; 싱글 and 매칭 as 노말); null while either is unread, for a guardian raid, or when raids.json has none.</summary>
    public static int? EntryLevel(IReadOnlyList<RaidGate> gates, DungeonInfo? dungeon)
    {
        if (dungeon is not { Kind: DungeonKind.Raid, Title: { } title, Difficulty: { } read }) return null;
        string difficulty = read is "싱글" or "매칭" ? "노말" : read;   // they use 노말's (RaidGate.Levels)
        var levels = gates.Where(g => DungeonPanel.Shared(title, g.Raid) >= 0.5 && g.Levels.ContainsKey(difficulty)).Select(g => g.Levels[difficulty]).ToList();
        return levels.Count == 0 ? null : levels.Min();
    }

    /// <param name="named">A name read off the screen this session (ESC menu, party window slot 1), snapped to a 숙제 name.</param>
    /// <param name="className">The class played (the active class, else the party window's slot-1 icon); null: unknown.</param>
    /// <param name="subclass">Its 직업각인, when known.</param>
    /// <param name="entry">The read raid's entry level (<see cref="EntryLevel"/>); null: not read yet, the class alone narrows.</param>
    /// <param name="done">Names that cleared the read raid this week (<see cref="Done"/>): when they leave exactly one of several,
    /// that one is the guess (user, 2026-12-09: two 워로드 at the entry level, one already done).</param>
    public static PrepWho Of(string? named, string? className, string? subclass, IReadOnlyList<HomeworkCharacter> characters, int? entry,
        IReadOnlySet<string>? done = null)
    {
        var known = characters.Where(c => !string.IsNullOrWhiteSpace(c.Name)).ToList();
        if (named is { Length: > 0 } name)
        {
            var c = known.FirstOrDefault(x => x.Name == name);
            return new(Join(className ?? c?.ClassName, className is null ? c?.Subclass : subclass, name), false);
        }
        var left = known.Where(c => className is null || c.ClassName == className)
            .Where(c => subclass is null || string.IsNullOrWhiteSpace(c.Subclass) || c.Subclass == subclass)
            .Where(c => entry is null || c.ItemLevel is not { } level || level >= entry)   // a level not known can't rule it out
            .ToList();
        if (left.Count > 1 && done is { Count: > 0 } && left.Where(c => !done.Contains(c.Name)).ToList() is [var free]) left = [free];
        if (left is [var only]) return new(Join(className ?? only.ClassName, className is null ? only.Subclass : subclass, only.Name + "?"), true);
        return className is null ? new(CheckNeeded, true) : new(RecordCharacter.Label(className, subclass), false);
    }

    /// <summary>The 숙제 names with a clear of the raid the dungeon panel read, this week (any difficulty: a raid's weekly entry is
    /// shared by them; 확인필요 ones left out, a guess isn't built on a guess). Empty while no raid title is read or 숙제 knows none.</summary>
    public static IReadOnlySet<string> Done(IReadOnlyList<HomeworkClear> clears, IReadOnlyList<HomeworkRaid> raids, IReadOnlyList<RaidGate> gates,
        DungeonInfo? dungeon, DateTime weekStart)
    {
        if (dungeon is not { Kind: DungeonKind.Raid, Title: { } title }) return Empty;
        var ids = gates.Where(g => DungeonPanel.Shared(title, g.Raid) >= 0.5).Select(g => g.Id).ToHashSet();
        var raidIds = raids.Where(r => r.Gates.Any(ids.Contains)).Select(r => r.Id).ToHashSet();
        if (raidIds.Count == 0) return Empty;
        return clears.Where(c => !c.Unsure && c.At >= weekStart && raidIds.Contains(c.Raid)).Select(c => c.Character).ToHashSet();
    }

    static readonly IReadOnlySet<string> Empty = new HashSet<string>();

    static string Join(string? className, string? subclass, string name) =>
        string.IsNullOrWhiteSpace(className) ? name : $"{RecordCharacter.Label(className, subclass)} · {name}";
}
