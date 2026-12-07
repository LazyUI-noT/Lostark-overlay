using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>Each support class's unique 각성기 buff icons (user, 2026-11-22): the icons only that class gives out. A support's
/// party buffs reach its own party only, so an icon in MY buff bar names MY party's support (<see cref="SupportBuffLock"/>).</summary>
public static class SupportBuffIcons
{
    /// <summary>Class id (<c>ClassInfo.Id</c>) → buff icon ids, as <see cref="Vision.AwakeningReader.IconId"/> names them
    /// (fed by the app's Engine.Support.cs).</summary>
    public static readonly IReadOnlyDictionary<int, IReadOnlySet<string>> Table =
        Vision.AwakeningReader.Classes.ToDictionary(c => c, c => (IReadOnlySet<string>)new HashSet<string> { Vision.AwakeningReader.IconId(c) });
}

/// <summary>Locks my party's support class from the unique 각성기 buff icon seen in my own buff bar during a raid. A 각성기
/// fires 1–3 times a fight, so one sighting of a class's icon locks it (user, 2026-11-22). The lock stays until
/// <see cref="Reset"/> (the raid ends). It is the last of the deciders (panel, then 낙인, then this; decisions.md).
/// Not thread-safe: one caller.</summary>
public sealed class SupportBuffLock(IReadOnlyDictionary<int, IReadOnlySet<string>>? table = null)
{
    /// <summary>Whether the lock watches my buff row: in a dungeon, and only while I play a dealer. Playing a support, my own
    /// 각성기 buff is in my row too, so the lock would name me as my party's support (all six 2026-12-05 해방자 records;
    /// support-proof.plan.md phase 0); my party's support is me then, and the panel names the others.</summary>
    public static bool Watched(bool inDungeon, bool iAmSupport) => inDungeon && !iAmSupport;

    /// <summary>The buff row's read, twice a second.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);

    /// <summary>The buff row to capture for the lock this step (<see cref="Geometry.BuffArea(Viewport, Fit, int, int)"/> at
    /// <paramref name="buffSize"/>), or null: a class already locked, no fit, the HUD hidden (not known yet still reads), or
    /// less than <see cref="Every"/> since <paramref name="last"/>. Whether the lock is watched at all is the engine's.</summary>
    public static PixelRect? Area(in StepView v, bool locked, int buffSize, TimeSpan last) =>
        locked || v.Fit is not { } fit || v.HudVisible == false || !StepDue.Elapsed(v.Due, last, Every) ? null : Geometry.BuffArea(v.Vp, fit, buffSize);

    readonly IReadOnlyDictionary<int, IReadOnlySet<string>> _table = table ?? SupportBuffIcons.Table;

    /// <summary>My party's support class, or null until it locks.</summary>
    public int? ClassId { get; private set; }

    /// <summary>The icons in my buff bar this frame (call every frame the bar is read).</summary>
    public void Observe(IEnumerable<string> icons)
    {
        if (ClassId is not null) return;
        foreach (string icon in icons)
            foreach (var (cls, own) in _table)
                if (own.Contains(icon)) { ClassId = cls; return; }
    }

    public void Reset() => ClassId = null;
}
