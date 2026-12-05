using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The capture buffers kept by exact area, so a read of the same area doesn't allocate each step. The areas move with
/// what they follow (파티 창, 서포터 HP bars, the boss bar's text row, 암수's strip, 그림자, 전분's search), and each new spot used
/// to keep its buffer until the next fit: a long session grew one buffer per layout seen. Past <see cref="Kept"/> buffers, the
/// ones unused for <see cref="Idle"/> are let go; the ones in use stay, so a step never loses a buffer it is reading into.
/// Not thread-safe: the engine thread's only.</summary>
public sealed class AreaBuffers
{
    /// <summary>Kept without a sweep: well above one step's areas, so a steady session never sweeps.</summary>
    public const int Kept = 64;

    /// <summary>A buffer unused this long goes at the next sweep: longer than the slowest read's pace (the 던전 panel's 10 s).</summary>
    public static readonly TimeSpan Idle = TimeSpan.FromSeconds(30);

    readonly Dictionary<PixelRect, (Image Image, TimeSpan Used)> _byArea = [];

    public int Count => _byArea.Count;

    /// <summary>The buffer for <paramref name="area"/> (made at its size when new), marked used at <paramref name="now"/>.</summary>
    public Image Get(PixelRect area, TimeSpan now)
    {
        if (_byArea.TryGetValue(area, out var kept))
        {
            _byArea[area] = (kept.Image, now);
            return kept.Image;
        }
        if (_byArea.Count >= Kept)
            foreach (var (key, value) in _byArea.ToList())
                if (now - value.Used > Idle) _byArea.Remove(key);
        var made = new Image(area.Width, area.Height);
        _byArea[area] = (made, now);
        return made;
    }

    public void Clear() => _byArea.Clear();
}
