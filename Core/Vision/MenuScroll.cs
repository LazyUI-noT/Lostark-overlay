using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Where the 다른 캐릭터 접속 grid's scroll thumb sits (menu-read-cost.plan.md 1, user 2026-12-08): the grid scrolls a row at a
/// time and opens at the top, so the thumb says which row is the top one. <paramref name="Positions"/>: how many top rows the grid
/// has (the track over the thumb's length).</summary>
public sealed record MenuThumb(int TopRow, int Positions);

/// <summary>The thumb read from one pixel column of the track, at 1080p in the 16:9 frame (homework_minor.mp4: track y 353-667, the
/// thumb 156 px at 4 rows); <see cref="Geometry.MenuArea"/> places it on any screen (the game area's height and centre only, not HUD
/// 크기 or the other in-game sizes). Thumb grey ~45 with caps 80-240, track ~9. Pure.</summary>
public static class MenuScroll
{
    /// <summary>The track's middle column, between its arrows.</summary>
    public static readonly PixelRect RefColumn = new(1369, 353, 1, 315);
    const int Lit = 27;   // thumb ≥ 42 (its body), track ≤ 13
    const double MinShare = 0.06;   // a lit run shorter than this share of the track is a mark, not a thumb

    /// <summary>The scroll positions a grid of <paramref name="characters"/> has (user, 2026-12-08): rows = characters ÷ 3 rounded up,
    /// the played one included; the grid shows <see cref="MenuSlots.Rows"/> at once, so positions = rows − 3 + 1 (10 or 12 ⇒ 2, 13 ⇒ 3).</summary>
    public static int Positions(int characters) =>
        Math.Max(1, (characters + MenuSlots.Columns - 1) / MenuSlots.Columns - MenuSlots.Rows + 1);

    /// <summary>The grid's top row, or null when it isn't known: a thumb lost after one was seen this open, or one whose positions
    /// disagree with <paramref name="characters"/> (null or 0: no count, the thumb decides). <paramref name="exact"/>: the API's 원정대,
    /// which must match; 숙제's list may lack characters (deleted, never added), so it is a floor: only a thumb with fewer positions
    /// disagrees. No thumb yet is row 0: the grid opens at the top (user, 2026-12-08), before its thumb shows.</summary>
    public static int? TopRow(MenuThumb? thumb, bool thumbSeen, int? characters, bool exact = true)
    {
        if (thumb is null) return thumbSeen ? null : 0;
        if (characters is not (> 0 and int n)) return thumb.TopRow;
        int want = Positions(n);
        return (exact ? thumb.Positions != want : thumb.Positions < want) ? null : thumb.TopRow;
    }

    public static PixelRect ColumnArea(Viewport vp) => Geometry.MenuArea(vp, RefColumn);

    /// <summary>The track's length at <paramref name="scale"/> × 1080p.</summary>
    public static int TrackLength(double scale) => (int)Math.Round(RefColumn.Height * scale);

    /// <summary>The column's grey pixels, top to bottom, from <paramref name="img"/>, which holds <paramref name="area"/>.</summary>
    public static byte[] Column(Image img, PixelRect area, Viewport vp) => MenuSlots.Grey(img, area, ColumnArea(vp));

    /// <summary>The thumb in <paramref name="column"/> (the track's pixels), or null when no run of it is lit.</summary>
    public static MenuThumb? Thumb(byte[] column)
    {
        int track = column.Length, bestStart = 0, bestLength = 0;
        for (int y = 0; y < track;)
        {
            if (column[y] < Lit) { y++; continue; }
            int start = y;
            while (y < track && column[y] >= Lit) y++;
            if (y - start > bestLength) (bestStart, bestLength) = (start, y - start);
        }
        if (track == 0 || bestLength < track * MinShare) return null;
        int positions = Math.Max(1, (int)Math.Round((double)track / bestLength));
        if (positions == 1) return new MenuThumb(0, 1);
        double step = (double)(track - bestLength) / (positions - 1);
        return new MenuThumb(Math.Clamp((int)Math.Round(bestStart / step), 0, positions - 1), positions);
    }
}
