using System.Globalization;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A fight's 전투력 and item level (lostark-api.plan.md phase 5): set when it is saved, shown on the timeline's top bar.
/// Pure.</summary>
public static class RecordPower
{
    /// <summary>The fight with its 전투력 and item level: from <paramref name="atStart"/>, the lookup made when this fight started
    /// (user, 2026-12-06: one call at the start, the 전투력 doesn't change during a fight), when it is this character's, of the
    /// 직업각인 played, and made no earlier than a minute before the fight, its 전투력 never under the book's best for that
    /// 직업각인 (user, 2026-12-07: a lookup can return a lower preset such as a 카던 setting, 5500 → 2400); else the character's best for the 직업각인
    /// (<see cref="CombatPowerBook.Of"/>) and the item level the last lookup gave (<paramref name="levels"/>: character → level);
    /// null where nothing was looked up.</summary>
    public static FightRecord Stamp(FightRecord fight, Dictionary<string, Dictionary<string, double>> book, IReadOnlyDictionary<string, double> levels,
        (DateTime At, ApiProfile Profile)? atStart = null)
    {
        if (fight.Character is not { } who) return fight;
        if (atStart is var (at, p) && p.Name == who && p.CombatPower is > 0 && at >= fight.StartedAt - StartSlack
            && CombatPowerBook.KeyOf(p.Subclass) == CombatPowerBook.KeyOf(fight.MySubclass))
            return fight with { CombatPower = Math.Max(p.CombatPower.Value, CombatPowerBook.Of(book, who, fight.MySubclass) ?? 0), ItemLevel = p.ItemLevel };
        return fight with { CombatPower = CombatPowerBook.Of(book, who, fight.MySubclass), ItemLevel = levels.TryGetValue(who, out var level) ? level : null };
    }

    /// <summary>How long before a fight's start its lookup may have been made (the start is the 전분 timer's, read a little late).</summary>
    public static readonly TimeSpan StartSlack = TimeSpan.FromMinutes(1);

    /// <summary>A fight as 편집 left it: its 전투력, item level and 코어 dropped once the character or the 직업각인 is another (they
    /// belonged to the one played; the colour would follow the new 직업각인's role).</summary>
    public static FightRecord Edited(FightRecord before, FightRecord after) =>
        after.Character == before.Character && CombatPowerBook.KeyOf(after.MySubclass) == CombatPowerBook.KeyOf(before.MySubclass)
            ? after : after with { CombatPower = null, ItemLevel = null, Core = null };

    /// <summary>"1791.66 · 전투력 5,004" (either part alone when only it was saved); null for a record with neither.</summary>
    public static string? Label(FightRecord r)
    {
        string[] parts = [.. new[]
        {
            r.ItemLevel?.ToString("0.00", CultureInfo.InvariantCulture),
            r.CombatPower is { } power ? $"전투력 {MenuPower.Text(power)}" : null,
        }.OfType<string>()];
        return parts.Length == 0 ? null : string.Join(" · ", parts);
    }
}
