using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>Where a party slot's 직업각인 came from: the party panel's class read, the 각성기 lock in my buff row, or a
/// pick by hand in 전투 기록 (party-mates.plan.md). New members go last: the values are saved.</summary>
public enum MateSource : byte { 파티창, 각성기, 직접 }

/// <summary>One of my party's others in a saved fight: the class (<c>ClassInfo.Id</c>) and its 직업각인, null when only the
/// class is known (a dealer read off the party panel: 직업각인 미확인).</summary>
public sealed record RecordMate(int ClassId, string? Subclass, MateSource Source);

/// <summary>A fight's 파티 자리 (user, 2026-11-22; party-mates.plan.md): my party's other 3, dealer · dealer · support. A
/// dealer slot takes any class's dealer 직업각인, the support slot only a support's. The panel decides the support, the 각성기
/// lock only fills in when the panel shows none (user, 2026-12-06, decision audit C1); a hand pick is never replaced by a read.</summary>
public static class PartyMates
{
    public const int Count = 3;

    /// <summary>The support's slot (the last).</summary>
    public const int SupportSlot = Count - 1;

    /// <summary>A record's slots, always <see cref="Count"/> (older records have none: all empty).</summary>
    public static IReadOnlyList<RecordMate?> Of(IReadOnlyList<RecordMate?>? saved) =>
        [.. Enumerable.Range(0, Count).Select(i => saved is not null && i < saved.Count ? saved[i] : null)];

    /// <summary>The slots as read now: my panel's others (me first, skipped) with a class read, the dealers in panel order
    /// (two at most, class only) and the support last; <paramref name="lockedSupport"/> (the 각성기 lock's class) is taken only
    /// when the panel shows no support (panel first, as for 게임 순서). A support's 직업각인 is its class's support one.</summary>
    public static IReadOnlyList<RecordMate?> Read(PartyPanel? panel, int? lockedSupport, IReadOnlyList<ClassInfo> classes)
    {
        var others = panel?.Mine.Skip(1).Where(s => s.ClassId is not null).ToList() ?? [];
        var dealers = others.Where(s => !s.Support).Take(SupportSlot).Select(s => (RecordMate?)new RecordMate(s.ClassId!.Value, null, MateSource.파티창));
        RecordMate? support = others.FirstOrDefault(s => s.Support) is { ClassId: { } seen } ? Support(seen, MateSource.파티창, classes)
            : lockedSupport is { } locked ? Support(locked, MateSource.각성기, classes) : null;
        return [.. dealers.Concat(Enumerable.Repeat<RecordMate?>(null, Count)).Take(SupportSlot), support];
    }

    static RecordMate Support(int classId, MateSource source, IReadOnlyList<ClassInfo> classes) =>
        new(classId, classes.FirstOrDefault(c => c.Id == classId) is { } c ? c.Subclasses.Keys.FirstOrDefault(s => c.RoleOf(s) == Role.서포터) : null, source);

    /// <summary>The saved slots updated with a new read: a hand pick stays, an empty read keeps what was there, and a panel read
    /// stays over a later 각성기 lock read (panel first, audit C1: the lock reads on while the panel is hidden).</summary>
    public static IReadOnlyList<RecordMate?> Merge(IReadOnlyList<RecordMate?>? saved, IReadOnlyList<RecordMate?> read)
    {
        var was = Of(saved);
        var now = Of(read);
        return [.. was.Zip(now, (w, n) => w is { Source: MateSource.직접 } || (w is { Source: MateSource.파티창 } && n is { Source: MateSource.각성기 }) ? w : n ?? w)];
    }

    /// <summary>The slots with slot <paramref name="index"/> set to <paramref name="mate"/> (null empties it).</summary>
    public static IReadOnlyList<RecordMate?> Pick(IReadOnlyList<RecordMate?>? saved, int index, RecordMate? mate) =>
        [.. Of(saved).Select((m, i) => i == index ? mate : m)];

    /// <summary>What slot <paramref name="index"/> may hold, as (class, 직업각인) in classes.json order: support 직업각인 in
    /// the support slot, dealer ones elsewhere.</summary>
    public static IReadOnlyList<(int ClassId, string Subclass)> Choices(IReadOnlyList<ClassInfo> classes, int index) =>
        [.. classes.SelectMany(c => c.Subclasses.Keys.Where(s => (c.RoleOf(s) == Role.서포터) == (index == SupportSlot)).Select(s => (c.Id, s)))];

    /// <summary>A support 직업각인 (its green +): the 직업각인's role, else the class's; false for a class alone or unknown.</summary>
    public static bool IsSupport(IReadOnlyList<ClassInfo> classes, int classId, string? subclass) =>
        subclass is not null && classes.FirstOrDefault(c => c.Id == classId) is { } c && c.Subclasses.ContainsKey(subclass) && c.RoleOf(subclass) == Role.서포터;

    /// <summary>Whether the support slot holds anyone (else the row says 서포터: 확인 안 됨).</summary>
    public static bool SupportFound(IReadOnlyList<RecordMate?>? mates) => Of(mates)[SupportSlot] is not null;
}
