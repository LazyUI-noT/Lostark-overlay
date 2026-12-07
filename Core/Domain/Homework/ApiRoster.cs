namespace GaugeOverlay.Core.Domain;

/// <summary>The 원정대 from the Lost Ark API meets the 숙제 list (lostark-api.plan.md): the API's names are exact.</summary>
public static class ApiRoster
{
    /// <summary>The name a lookup starts from (user, 2026-11-08): the 대표 캐릭터 typed in 설정 → 로아 API, exact and on the 원정대's
    /// server, so a misread screen name can't pick the roster; without one, the character read off the 게임 메뉴.</summary>
    public static string? Root(string? main, string? current) => main?.Trim() is { Length: > 0 } m ? m : current;

    /// <summary>Characters listed from a grid card's small name (<see cref="HomeworkCharacter.FromCard"/>, often misread) that the API
    /// doesn't list, each renamed to the nearest API name no character has yet (<see cref="CharacterName.Nearest"/>); one API name
    /// takes at most one. Confirmed names are never renamed.</summary>
    public static IReadOnlyList<(string From, string To)> Renames(IReadOnlyList<HomeworkCharacter> characters, IReadOnlyList<string> apiNames)
    {
        var free = apiNames.Where(n => characters.All(c => c.Name != n)).ToList();
        var renames = new List<(string, string)>();
        foreach (var c in characters.Where(c => c.FromCard && !apiNames.Contains(c.Name)))
        {
            if (CharacterName.Nearest(c.Name, free) is not { } to) continue;
            renames.Add((c.Name, to));
            free.Remove(to);
        }
        return renames;
    }

    /// <summary>The API wins over what the screen read (lostark-api.plan.md): the class when it is a real one here, the name counts as
    /// confirmed, the 직업각인 from its armory, and the item level (whole part) when it differs. Everything but the level is set on
    /// <paramref name="c"/>; the level is returned for the caller's own change (it redoes the picks), null when there is none to set.
    /// <paramref name="className"/> null: not a class here ("전사(남)", not awakened); <paramref name="subclassKey"/> null or empty: none known.</summary>
    public static (bool Changed, int? NewLevel) Merge(HomeworkCharacter c, string? className, double itemLevel, string? subclassKey)
    {
        bool changed = false;
        if (className is not null && c.ClassName != className) (c.ClassName, changed) = (className, true);
        if (c.FromCard) (c.FromCard, changed) = (false, true);
        int level = (int)Math.Floor(itemLevel);
        int? newLevel = level > 0 && level != c.ItemLevel ? level : null;
        if (newLevel is not null) changed = true;
        if (subclassKey is { Length: > 0 } key && c.Subclass != key) (c.Subclass, changed) = (key, true);
        return (changed, newLevel);
    }
}
