using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The support 각성기 buff icons in my buff row (홀리나이트, 바드, 발키리, 도화가; user 2026-11-22), for
/// <see cref="SupportBuffLock"/>. Matched as BuffReader matches the party buffs (structure and hue) at a bar of its own:
/// one sighting locks the party's support. The row follows the resolution, the ratio, HUD 크기 and 버프 크기 through
/// <see cref="Geometry.BuffBoxes"/>; the thumbnail match is meant to be size-free, but icons have been seen only at
/// 1080p, HUD 110, buff 120% (other sizes are tested as rows without them).</summary>
public static class AwakeningReader
{
    static readonly int[] ClassIds = [.. AwakeningTemplates.Icons.Select(t => t.Class)];
    static readonly Image[] Templates = [.. AwakeningTemplates.Icons.Select(t => Image.FromBytes(Convert.FromBase64String(t.Icon))!)];
    static readonly float[][] Thumbs = [.. Templates.Select(BuffReader.Thumb)];
    static readonly double[] Hues = [.. Templates.Select(t => SlotClassifier.ColourStats(t).MeanHue)];

    // Each icon 0.99+ on its own frames; nothing else in any fixture row above 0.71 (발키리 vs buffrow_b80, 2026-11-22).
    internal const double MinIcon = 0.85;

    /// <summary>The classes with an icon (class ids, <c>ClassInfo.Id</c>).</summary>
    public static IReadOnlyList<int> Classes => ClassIds;

    /// <summary>The id <see cref="SupportBuffIcons.Table"/> names a class's icon by.</summary>
    public static string IconId(int classId) => $"awk:{classId}";

    /// <summary>The support class whose 각성기 icon is in the box at <paramref name="icon"/> (relative to
    /// <paramref name="area"/>), or null.</summary>
    public static int? ClassOf(Image area, PixelRect icon)
    {
        var (structure, hue, _) = BuffReader.Match(area, icon, Thumbs, Hues, []);
        int best = -1;
        for (int k = 0; k < structure.Length; k++)
            if (structure[k] >= MinIcon && hue[k] <= BuffReader.MaxHueDistance && (best < 0 || structure[k] > structure[best])) best = k;
        return best < 0 ? null : ClassIds[best];
    }
}
