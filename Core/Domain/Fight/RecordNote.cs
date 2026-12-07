namespace GaugeOverlay.Core.Domain;

/// <summary>A fight's 메모 (user, 2026-12-07, timeline-list.plan.md): the player's own plain text, written on the opened timeline,
/// shown in the list on hover over its icon. Kept on this PC only: <see cref="Data.RecordExport"/> drops it. Pure.</summary>
public static class RecordNote
{
    /// <summary>The most a 메모 holds, in characters.</summary>
    public const int Max = 200;

    /// <summary>The text as saved: line breaks as \n, trimmed, cut at <see cref="Max"/>; null when nothing is left (no 메모).</summary>
    public static string? Clean(string? text)
    {
        if (text is null) return null;
        string t = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (t.Length > Max) t = t[..Max].TrimEnd();
        return t.Length == 0 ? null : t;
    }
}
