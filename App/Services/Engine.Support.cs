using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>My party's support by its 각성기 buff icon in my buff row (party-mates.plan.md): while <see cref="WatchSupport"/>
/// is on (the app: in a dungeon) the row is read twice a second until one icon locks the class, then not again until the
/// watch ends. It reads the row itself at 버프 크기, so it works with every buff window off.</summary>
public sealed partial class Engine
{
    readonly SupportBuffLock _supportLock = new();
    TimeSpan _lastSupport = TimeSpan.MinValue;
    volatile int _supportClass;   // 0: none yet (class ids start at 1)

    volatile bool _watchSupport, _supportResetPending;

    /// <summary>Set by the app: read the row for the support (in a dungeon). Turning it off resets the lock, at the next
    /// step even if the watch is back on by then (a dungeon left and re-entered between two steps: a new party).</summary>
    public bool WatchSupport
    {
        get => _watchSupport;
        set
        {
            if (_watchSupport && !value) _supportResetPending = true;
            _watchSupport = value;
        }
    }

    /// <summary>My party's support class (<c>ClassInfo.Id</c>) once locked, else null.</summary>
    public int? SupportClass => _supportClass is var c and > 0 ? c : null;

    /// <summary>The buff row to capture for the lock this step, or null (not watching, locked, between reads, HUD hidden).</summary>
    PixelRect? SupportRect(int buffSize, in StepView v)
    {
        if (_supportResetPending)
        {
            _supportResetPending = false;
            _supportLock.Reset();
            _supportClass = 0;
        }
        if (!WatchSupport) return null;
        return SupportBuffLock.Area(v, _supportLock.ClassId is not null, buffSize, _lastSupport);
    }

    /// <summary>Looks for a support's 각성기 icon in each box of <paramref name="row"/>; one sighting locks the class.</summary>
    void ReadSupport(Image row, int buffSize, TimeSpan t)
    {
        _lastSupport = t;
        var origin = Geometry.BuffArea(_vp, _fit!, buffSize);
        var seen = Geometry.BuffBoxes(_vp, _fit!, buffSize)
            .Select(b => AwakeningReader.ClassOf(row, b.Icon with { X = b.Icon.X - origin.X, Y = b.Icon.Y - origin.Y }))
            .OfType<int>().Select(AwakeningReader.IconId);
        _supportLock.Observe(seen);
        if (_supportLock.ClassId is { } locked)
        {
            _supportClass = locked;
            System.Diagnostics.Trace.WriteLine($"[party] support locked by awakening icon: class {locked}");
        }
    }
}
