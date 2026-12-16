namespace GaugeOverlay.Core.Domain;

/// <summary>The ring round a setting picked in 설정 검색: its setting, the page it showed on and where the mouse last was, in
/// screen pixels.</summary>
public sealed record SearchRingState(string Id, string Page, (int X, int Y) Pointer);

/// <summary>Which ring ends when (user, 2026-12-13): it blinks until the user goes to another page or section, or moves the
/// mouse onto the row. A refill of the page changes neither, so the ring stays on its setting. Each step returns the ring
/// that is left; null: none.</summary>
public static class SearchRingRule
{
    /// <summary>A new ring; it replaces the one before.</summary>
    public static SearchRingState Pick(string id, string page, (int X, int Y) pointer) => new(id, page, pointer);

    public static SearchRingState? OnPage(SearchRingState? ring, string page) => ring?.Page == page ? ring : null;

    /// <summary>How far down to scroll a view <paramref name="viewport"/> high for a row at <paramref name="top"/> in it. 0
    /// while the row and its ring already show; else to <paramref name="room"/> round it, less when the row is nearly as tall as
    /// the view, and to its top when taller.</summary>
    public static double Scroll(double top, double height, double viewport, double room, double ring)
    {
        if (top >= ring && top + height <= viewport - ring) return 0;
        double around = Math.Clamp((viewport - height) / 2, 0, room);
        if (top < around) return top - around;
        return Math.Min(top + height + around - viewport, top - around);
    }

    /// <summary>A mouse event. A row that scrolls in under a still mouse raises one too, so only a new screen position
    /// counts.</summary>
    public static SearchRingState? OnPointer(SearchRingState? ring, (int X, int Y) at, bool overRow) =>
        ring is null || ring.Pointer == at ? ring : overRow ? null : ring with { Pointer = at };
}
