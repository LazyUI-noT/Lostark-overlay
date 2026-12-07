namespace GaugeOverlay.Core.Domain;

/// <summary>한 묶음으로 (decisions V21-V24, user 2026-11-22/23): on the 기능 맵 an outer box and the boxes inside it count as
/// one group. <c>inside</c> gives a box's outer box (<see cref="MapBox.Inside"/>), null for a top box.</summary>
public static class MapGroup
{
    /// <summary>The outermost box of <paramref name="id"/>'s group (itself when it is a top box).</summary>
    public static string Top(string id, Func<string, string?> inside)
    {
        while (inside(id) is { } outer) id = outer;
        return id;
    }

    /// <summary>Two boxes of one group (the face of a box under the mouse and the hovered box).</summary>
    public static bool Same(string a, string b, Func<string, string?> inside) => Top(a, inside) == Top(b, inside);

    /// <summary>A line (from, to) of <paramref name="box"/>'s group: lines of 스킬 아이콘 answer over 타임라인 and the other way round.</summary>
    public static bool LineOf(string from, string to, string box, Func<string, string?> inside) =>
        Same(from, box, inside) || Same(to, box, inside);
}
