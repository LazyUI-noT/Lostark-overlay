using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>The character being played became <paramref name="Name"/> (null: 캐릭터 불명). <paramref name="BackfillFrom"/>: the
/// 불명 fights since then were this character's (it was being played all along, just not known yet).</summary>
public sealed record CharacterChange(string? Name, DateTime? BackfillFrom);

/// <summary>Who is being played (homework.plan.md). 캐릭터 불명 at start (first login, the app started mid-game) until the game
/// menu names the character. A switch from the 다른 캐릭터 접속 grid is the picked card's name with "잠시만 기다려주세요.", then a
/// loading screen within <see cref="SwitchWait"/>. Pure: each step returns the next watch and what changed.</summary>
public sealed record CharacterWatch(string? Current, DateTime UnknownSince, string? Pending, TimeSpan PendingAt)
{
    public static readonly TimeSpan SwitchWait = TimeSpan.FromSeconds(60);

    public static CharacterWatch Start(DateTime wall) => new(null, wall, null, TimeSpan.MinValue);

    /// <summary>A menu read: the name under the portrait is who is played; a picked card with the waiting text is a switch
    /// about to happen.</summary>
    /// <remarks><paramref name="onlyKnown"/> (no API key, settings-access.plan.md B): a name not in <paramref name="known"/> after
    /// snapping is someone else, so 캐릭터 불명 whose fights are never backfilled (<see cref="StrangerSince"/>).</remarks>
    public (CharacterWatch Watch, CharacterChange? Change) Menu(MenuRead read, IReadOnlyList<string> known, TimeSpan t, bool onlyKnown = false)
    {
        var watch = this;
        CharacterChange? change = null;
        if (read.Current is { } seen && CharacterName.Snap(seen, known) is var name)
        {
            if (onlyKnown && !known.Contains(name)) return (Stranger(), Current is null ? null : new CharacterChange(null, null));
            if (name != Current)
            {
                change = new CharacterChange(name, Current is null && UnknownSince != StrangerSince ? UnknownSince : null);
                watch = watch with { Current = name };
            }
        }
        if (read.Waiting && read.Picked is { } picked && CharacterName.Snap(picked, known) is var next && next != watch.Current)
            watch = watch with { Pending = onlyKnown && !known.Contains(next) ? StrangerName : next, PendingAt = t };
        return (watch, change);
    }

    /// <summary>The <see cref="UnknownSince"/> while someone not known is played: nothing since then is backfilled, and the class
    /// guess (<see cref="Playing"/>) waits for the menu.</summary>
    public static readonly DateTime StrangerSince = DateTime.MaxValue;
    const string StrangerName = "";   // a pending switch to a card not known

    CharacterWatch Stranger() => new(null, StrangerSince, null, TimeSpan.MinValue);

    /// <summary>The user said who is played (name-ask.plan.md): a certain read, as a menu read of <paramref name="name"/> would be;
    /// the unknown fights since <see cref="UnknownSince"/> are its. While someone not known was played (the unread name made a stranger,
    /// review 2026-12-08) those since <paramref name="strangerSince"/> are, the first unread read of the name asked about; none without it.</summary>
    public (CharacterWatch Watch, CharacterChange? Change) Told(string name, DateTime? strangerSince = null) =>
        name == Current ? (this, null)
            : (this with { Current = name }, new CharacterChange(name, Current is not null ? null : UnknownSince != StrangerSince ? UnknownSince : strangerSince));

    /// <summary>A loading screen ended: the switch waiting for it happens; any other pick is dropped.</summary>
    public (CharacterWatch Watch, CharacterChange? Change) Loaded(TimeSpan t, DateTime wall)
    {
        if (Pending == StrangerName && t - PendingAt <= SwitchWait) return (Stranger(), Current is null ? null : new CharacterChange(null, null));
        if (Pending is { } name && t - PendingAt <= SwitchWait)
            return (new CharacterWatch(name, wall, null, TimeSpan.MinValue), new CharacterChange(name, null));
        return (this with { Pending = null }, null);
    }

    /// <summary>The app's class and 직업각인 now. Away from the current character's class: 캐릭터 불명 (a switch the menu didn't
    /// show). While 불명: the one character on the list with this class and 직업각인, when no other could be it.</summary>
    public (CharacterWatch Watch, CharacterChange? Change) Playing(string? className, string? subclass, IReadOnlyList<HomeworkCharacter> roster, DateTime wall)
    {
        if (Current is { } current)
        {
            bool away = className is not null && roster.FirstOrDefault(c => c.Name == current)?.ClassName is { } known && known != className;
            // A switch picked in the grid stays waiting: the new class is often read before the loading screen ends.
            return away ? (new CharacterWatch(null, wall, Pending, PendingAt), new CharacterChange(null, null)) : (this, null);
        }
        if (className is null || subclass is null || UnknownSince == StrangerSince) return (this, null);
        if (roster.Any(c => c.ClassName is null)) return (this, null);   // one not learned yet could be it
        var sameClass = roster.Where(c => c.ClassName == className).ToList();
        if (sameClass.Any(c => c.Subclass is null)) return (this, null);   // likewise
        var match = sameClass.Where(c => c.Subclass == subclass).ToList();
        if (match.Count != 1) return (this, null);
        return (this with { Current = match[0].Name }, new CharacterChange(match[0].Name, UnknownSince));
    }
}

/// <summary>What a name read switches to. <paramref name="Guessed"/>: this name has no 직업각인 remembered, so it is not known to
/// be its own (never learned for it).</summary>
public sealed record NameTarget(ClassInfo Class, string Subclass, bool Guessed);

/// <summary>A character read by name switches the app to the 직업각인 remembered for it (user, 2026-11-12): the skill bar's class
/// check often stays unsure after a switch (greyed bar in town), which left the class, and 설정's 편집 중, on the last one.
/// With only its class known, it takes a 직업각인 of that class as a guess (user, 2026-12-01). Pure.</summary>
public static class NameSwitch
{
    /// <summary>What to switch to for <paramref name="read"/>, or null: its class isn't known, or
    /// <paramref name="activeCharacter"/> ("클래스 · 직업각인", null = 기본) is it already. The 직업각인 is the one remembered for
    /// the name; else, as a guess, the class's last played (<paramref name="history"/>) or its first. A guess never replaces
    /// the 직업각인 of a class already active.</summary>
    public static NameTarget? Target(HomeworkCharacter? read, string? activeCharacter, IReadOnlyList<ClassInfo> classes,
        IReadOnlyDictionary<string, string> history)
    {
        if (read is null || classes.FirstOrDefault(c => c.Name == read.ClassName) is not { Subclasses.Count: > 0 } cls) return null;
        if (read.Subclass is { } sub && cls.Subclasses.ContainsKey(sub))
            return Settings.CharacterKey(cls.Name, sub) == activeCharacter ? null : new NameTarget(cls, sub, false);
        if (activeCharacter?.StartsWith(Settings.CharacterKey(cls.Name, ""), StringComparison.Ordinal) == true) return null;
        return new NameTarget(cls, cls.Remembered(history) ?? cls.Subclasses.Keys.First(), true);
    }
}
