namespace GaugeOverlay.Core.Domain;

/// <summary>레이아웃 편집기: how the screenshot (world = screen DIP) is shown in the editor's view: view = world × Scale +
/// Offset. The wheel zooms around the cursor, a drag pans.</summary>
public sealed class EditorView(double scale, double offsetX, double offsetY)
{
    public const double MinScale = 0.1, MaxScale = 8;
    const double Side = 0.33;   // the first view leaves out this much of the screen on the left, right and top
    /// <summary>World px kept round a window the first view widens to.</summary>
    public const double WindowMargin = 16;

    public double Scale { get; private set; } = scale;
    public double OffsetX { get; private set; } = offsetX;
    public double OffsetY { get; private set; } = offsetY;

    public (double X, double Y) ToView(double x, double y) => (x * Scale + OffsetX, y * Scale + OffsetY);
    public (double X, double Y) ToWorld(double x, double y) => ((x - OffsetX) / Scale, (y - OffsetY) / Scale);

    public void ZoomAt(double x, double y, double factor)
    {
        var (wx, wy) = ToWorld(x, y);
        Scale = Math.Clamp(Scale * factor, MinScale, MaxScale);
        (OffsetX, OffsetY) = (x - wx * Scale, y - wy * Scale);
    }

    public void Pan(double dx, double dy) => (OffsetX, OffsetY) = (OffsetX + dx, OffsetY + dy);

    /// <summary>Pans just enough that the world rect (<paramref name="x"/>, <paramref name="y"/>, <paramref name="w"/>,
    /// <paramref name="h"/>) lies <paramref name="margin"/> inside a <paramref name="viewW"/> × <paramref name="viewH"/> view; one
    /// larger than the view keeps its top-left in.</summary>
    public void PanInto(double x, double y, double w, double h, double viewW, double viewH, double margin)
    {
        static double Shift(double lo, double hi, double size) =>
            lo < 0 || hi - lo > size ? -lo : hi > size ? Math.Max(size - hi, -lo) : 0;
        var (l, t) = ToView(x, y);
        var (r, b) = ToView(x + w, y + h);
        Pan(Shift(l - margin, r + margin, viewW), Shift(t - margin, b + margin, viewH));
    }

    /// <summary>원래 크기: 100%, the screen at the game's own size, around view point (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void ActualSize(double x, double y) => ZoomAt(x, y, 1 / Scale);

    /// <summary>전체 화면: a view that is the screen itself, so everything lies exactly where the game draws it.</summary>
    public static EditorView FullScreen() => new(1, 0, 0);

    /// <summary>The lower middle of a <paramref name="worldW"/> × <paramref name="worldH"/> screen, where the skill bar
    /// is, fitted and centred in a <paramref name="viewW"/> × <paramref name="viewH"/> view.</summary>
    public static EditorView Whole(double viewW, double viewH, double worldW, double worldH)
    {
        double scale = Math.Clamp(Math.Min(viewW / worldW, viewH / worldH), MinScale, MaxScale);
        return new(scale, (viewW - worldW * scale) / 2, (viewH - worldH * scale) / 2);
    }

    /// <summary>설정 → 표시 (user, 2026-11-01): the world rect (<paramref name="x"/>, <paramref name="y"/>, <paramref name="w"/>,
    /// <paramref name="h"/>) round the windows plus <paramref name="margin"/>, fitted and centred; never larger than the game's own size.</summary>
    /// <param name="maxScale">How far it may zoom in: 1 (100%) for the 기능 맵 scene; a page's preview goes further so a small
    /// window reads (user, 2026-11-10).</param>
    public static EditorView Around(double viewW, double viewH, double x, double y, double w, double h, double margin, double maxScale = 1)
    {
        double ww = w + 2 * margin, wh = h + 2 * margin;
        double scale = Math.Clamp(Math.Min(viewW / ww, viewH / wh), MinScale, Math.Clamp(maxScale, MinScale, MaxScale));
        return new(scale, viewW / 2 - (x + w / 2) * scale, viewH / 2 - (y + h / 2) * scale);
    }

    /// <summary>The lower middle of the screen, as <see cref="Initial"/> says; <see cref="Whole"/> above is the whole screen
    /// fitted and centred (설정 → 표시's scene).</summary>
    /// <param name="windows">The windows that are on, in world px: one outside the lower middle (the DPS 미터기 at the right
    /// edge) widens the view to take it in with <see cref="WindowMargin"/> round it (user, 2026-12-03: the meter should show).</param>
    public static EditorView Initial(double viewW, double viewH, double worldW, double worldH, IEnumerable<ViewRect>? windows = null)
    {
        double l = worldW * Side, t = worldH * Side, r = worldW - l, b = worldH;
        foreach (var w in windows ?? [])
        {
            if (!(w.Width > 0 && w.Height > 0) || !double.IsFinite(w.X) || !double.IsFinite(w.Y) || !double.IsFinite(w.Width) || !double.IsFinite(w.Height))
                continue;
            // On the screen only: a window saved off it widens the view to the screen's edge, never to a speck of a view.
            l = Math.Min(l, Math.Max(-WindowMargin, w.X - WindowMargin));
            t = Math.Min(t, Math.Max(-WindowMargin, w.Y - WindowMargin));
            r = Math.Max(r, Math.Min(worldW + WindowMargin, w.X + w.Width + WindowMargin));
            b = Math.Max(b, Math.Min(worldH + WindowMargin, w.Y + w.Height + WindowMargin));
        }
        double width = r - l, height = b - t;
        double scale = Math.Clamp(Math.Min(viewW / width, viewH / height), MinScale, MaxScale);
        return new(scale, viewW / 2 - (l + width / 2) * scale, viewH / 2 - (t + height / 2) * scale);
    }

}

/// <summary>Where an overlay window goes while its spot is unset (NaN): yours centred above the skill bar, the party
/// windows right of the centre one under another, the buff window just under yours. In DIP, from the work area.</summary>
public static class WindowDefaults
{
    public const double AboveBottom = 260;          // the window's bottom this far above the work area's
    public const double PeerOffsetX = 160, PeerRow = 96;   // party slot i: left edge right of the centre, stacked
    public const double BuffsBelow = 40;            // the buff window's top this far under your default spot's bottom
    public const double DebuffsRight = 260;         // the debuff window this far right of the buff window's default spot
    public const double JudgmentRight = -260;       // the 단심 window this far left of it
    public const double GaugeRight = -120;          // the gauge window, unplaced and with no plate to take its spot from: left of the buff window's
    public const double AmsuRight = -400;           // the 암수 창 further left
    public const double RingBelow = 24;             // the 기력·충격 창 this far under the gauge window's default spot
    public const double RaidRight = 420, RaidTop = 110;
    public const double DurabilityLeftRatio = 0.491, DurabilityTopRatio = 0.422;   // 내구도: centred over the character's head (ratio of screen)
    public const double SupportHpLeftRatio = 0.462, SupportHpTopRatio = 0.365;     // 서포터 체력 창: above buff bars (ratio of screen)
    public const double NonCombatLeft = 40, NonCombatTop = 0.3;   // 비전투 오버레이: the left edge, a third down (a share of the height)
    // The DPS 미터기: at the screen's right edge, its bottom this far above your default spot's bottom, so it stays clear of
    // the game's 전분 panel (bottom right), which it must not cover: it is read from the screen.
    public const double MeterFromRight = 20, MeterAbove = 40;

    /// <param name="width">The window's width (yours: to centre it).</param>
    /// <param name="height">The window's height (yours: its bottom sits <see cref="AboveBottom"/> up).</param>
    public static (double Left, double Top) Place(double areaLeft, double areaWidth, double areaBottom, double width, double height,
        int peer, bool buffs)
    {
        if (peer >= 0)
            return (areaLeft + areaWidth / 2 + PeerOffsetX, areaBottom - AboveBottom - (Net.Membership.PartySize - 1 - peer) * PeerRow);
        double left = areaLeft + (areaWidth - width) / 2;
        return buffs ? (left, areaBottom - AboveBottom + BuffsBelow) : (left, areaBottom - height - AboveBottom);
    }
}
