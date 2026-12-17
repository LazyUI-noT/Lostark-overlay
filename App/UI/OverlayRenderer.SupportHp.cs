using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The 서포터 창 (support-hp.plan.md, look: support-hp-display.plan.md and its mock): my party's other members, in the
/// game's slot order, as a bar (→ or ↑) or a box each, one under another or side by side, the class icon on its side. HP in its
/// band's colour, the shield after it (white, see-through), the 광기 lock at the end (grey stripes), the rest the empty colour.
/// 깜빡임 blinks the fill only. Dead or away: dimmed, the game's red X on the icon; no fresh read: greyed, a dashed edge and a clock.</summary>
public sealed partial class OverlayRenderer
{
    /// <summary>The mock's unit in DIPs at scale 1 (its sizes are in these).</summary>
    const double SupportUnit = 28, SupportChipGap = 8, SupportDim = 0.45, SupportStaleDim = 0.65;

    /// <summary>간격 between members (SupportHpSettings.Gap; 0: touching).</summary>
    double SupportMemberGap => Settings.SupportHp.SafeGap;

    /// <summary>The 서포터 창: my party's other members' HP.</summary>
    public bool SupportOnly { get; set; }

    IReadOnlyList<SupportBar> SupportBars => _player?.Snapshot.SupportBars ?? [];

    /// <summary>One member's cell: the gauge and the icon chip beside it (0 when off).</summary>
    readonly record struct SupportCell(double GaugeW, double GaugeH, double Chip, double W, double H, bool Upright);

    static double SupportUnits(double setting, double units) => BoxSize(setting, units * SupportUnit / FreeLayout.Box, SupportHpSettings.MinScale);

    /// <summary>Below this short side the member number (16 px at its least), HP number and clock would cover the gauge: colour
    /// and X only (bars under about 0.6× thickness, boxes under about 0.4×).</summary>
    const double SupportTiny = 18;

    static bool Tiny(Rect g) => Math.Min(g.Width, g.Height) < SupportTiny;

    SupportCell SupportCellSize()
    {
        var s = Settings.SupportHp;
        bool upright = s.View == SupportView.막대 && s.Fill == SupportFill.세로;
        var (gw, gh) = s.View == SupportView.상자 ? (SupportUnits(s.Height, 1.7), SupportUnits(s.Height, 1.7))
            : upright ? (SupportUnits(s.Height, 1.1), SupportUnits(s.Width, 4)) : (SupportUnits(s.Width, 5), SupportUnits(s.Height, 1.1));
        double chip = s.Icon ? SupportUnits(s.Height, 1.1) * s.SafeIconScale : 0, room = chip > 0 ? chip + SupportChipGap : 0;
        bool sideways = s.IconSide is IconSide.왼쪽 or IconSide.오른쪽;
        // Icon overhangs its bar without expanding the cell's cross-axis size, so member bar spacing never grows (user, 2026-12-09).
        return sideways ? new(gw, gh, chip, gw + room, gh, upright) : new(gw, gh, chip, gw, gh + room, upright);
    }

    /// <summary>Room round the members: a member number pushed off its gauge, or an icon overhanging the bar, needs more than the window's bleed.</summary>
    double SupportPad
    {
        get
        {
            var c = SupportCellSize();
            bool sideways = Settings.SupportHp.IconSide is IconSide.왼쪽 or IconSide.오른쪽;
            double iconOverhang = c.Chip > 0 ? Math.Ceiling(Math.Max(0, (c.Chip - (sideways ? c.H : c.W)) / 2)) : 0;
            double pad = Math.Max(Bleed, iconOverhang);
            return Settings.SupportHp.Number && !Tiny(new Rect(0, 0, c.GaugeW, c.GaugeH)) ? Math.Max(pad, Math.Ceiling(18 * Math.Max(1, Settings.SupportHp.Height))) : pad;
        }
    }

    Point SupportOrigin(int i, SupportCell c) => Settings.SupportHp.Placement == SupportPlacement.나란히
        ? new(SupportPad + i * (c.W + SupportMemberGap), SupportPad) : new(SupportPad, SupportPad + i * (c.H + SupportMemberGap));

    Size SupportPanelSize()
    {
        var c = SupportCellSize();
        var last = SupportOrigin(Math.Max(1, SupportBars.Count) - 1, c);
        return new(last.X + c.W + SupportPad, last.Y + c.H + SupportPad);
    }

    void DrawSupportHp(DrawingContext dc, TimeSpan now, bool reduced)
    {
        var s = Settings.SupportHp;
        var c = SupportCellSize();
        dc.PushOpacity(Math.Clamp(s.Opacity, MinOpacity, 1));   // 체력 창 불투명도 (user, 2026-12-17)
        bool flashOn = reduced || SupportHpTracker.FlashRed(now), flashing = false;
        for (int i = 0; i < SupportBars.Count; i++)
        {
            var b = SupportBars[i];
            var band = b.Dead || b.Away ? HpBand.Normal : s.Band(b.Hp);
            flashing |= band == HpBand.Flash;
            DrawSupportMember(dc, SupportOrigin(i, c), c, b, band, flashOn);
        }
        dc.Pop();
        if (flashing && !reduced && _frozenAt is null) _blinking = true;
    }

    void DrawSupportMember(DrawingContext dc, Point at, SupportCell c, SupportBar b, HpBand band, bool flashOn)
    {
        var s = Settings.SupportHp;
        bool gone = b.Dead || b.Away;
        double gx = at.X + (c.W - c.GaugeW) / 2, gy = at.Y + (c.H - c.GaugeH) / 2, cx = at.X + (c.W - c.Chip) / 2, cy = at.Y + (c.H - c.Chip) / 2;
        if (c.Chip > 0)
            switch (s.IconSide)
            {
                case IconSide.왼쪽: cx = at.X; gx = at.X + c.Chip + SupportChipGap; break;
                case IconSide.오른쪽: gx = at.X; cx = at.X + c.GaugeW + SupportChipGap; break;
                case IconSide.위: cy = at.Y; gy = at.Y + c.Chip + SupportChipGap; break;
                case IconSide.아래: gy = at.Y; cy = at.Y + c.GaugeH + SupportChipGap; break;
            }
        var g = new Rect(gx, gy, c.GaugeW, c.GaugeH);
        dc.PushOpacity(gone ? SupportDim : b.Stale ? SupportStaleDim : 1);
        var icon = Rect.Empty;
        if (c.Chip > 0 && b.ClassId is { } cls && Emblems.For(cls) is { } emblem) dc.DrawImage(emblem, icon = new Rect(cx, cy, c.Chip, c.Chip));
        bool box = s.View == SupportView.상자;
        Geometry shape = box ? new RectangleGeometry(g, BoxCorner, BoxCorner) : new RectangleGeometry(g);
        dc.PushClip(shape);
        DrawSupportFill(dc, g, b, band, flashOn, upright: box || c.Upright, ticks: !box);
        if (!gone && band == HpBand.Flash) DrawSupportLowEdge(dc, shape, g, flashOn);
        dc.Pop();
        DrawSupportEdge(dc, shape, b.Stale);
        DrawSupportNumber(dc, g, b, c.Upright);
        dc.Pop();
        if (gone) DrawSupportX(dc, icon, g);
        if (Tiny(g)) return;
        if (b.Stale) DrawSupportClock(dc, g, c.Upright);
        DrawSupportBadge(dc, g, b, band, c.Upright);   // after the dim: which slot died stays readable
    }

    /// <summary>Empty, then HP (never under 4 px while some is left, 8 px while flashing), shield and lock, from the fill's
    /// start; the 노랑 / 빨강 ticks once HP is below 노랑. Dead or away: empty only.</summary>
    void DrawSupportFill(DrawingContext dc, Rect g, SupportBar b, HpBand band, bool flashOn, bool upright, bool ticks)
    {
        var s = Settings.SupportHp;
        dc.DrawRectangle(Solid(Wpf(s.EmptyRgb)), null, g);
        if (b.Dead || b.Away) return;
        double len = upright ? g.Height : g.Width, lockLen = len * Math.Clamp(b.Fill.Lock, 0, 1), cap = len - lockLen;
        double floor = Math.Min(band == HpBand.Flash ? 8 : 4, len * 0.06);   // a short bar keeps its share true
        double hp = b.Fill.Hp > 0 ? Math.Min(len, Math.Max(floor, len * Math.Clamp(b.Fill.Hp, 0, 1))) : 0;
        // The game draws a shield over the bar's end (party-hp-read.plan.md): past full it covers the HP's end, as there.
        double shield = Math.Min(cap, len * Math.Clamp(b.Fill.Shield, 0, 1)), shieldAt = Math.Min(hp, cap - shield);
        void Part(double from, double length, Brush brush)
        {
            if (length > 0) dc.DrawRectangle(brush, null, upright ? new Rect(g.X, g.Bottom - from - length, g.Width, length) : new Rect(g.X + from, g.Y, length, g.Height));
        }
        Part(0, hp, Solid(SupportFillColor(band, flashOn, b.Stale)));
        Part(shieldAt, shield, Solid(SupportShield));
        if (lockLen > 0)
        {
            Part(cap, lockLen, Solid(SupportLock));
            Part(cap, lockLen, SupportLockStripes);
            Part(cap - 1, 2, Solid(SupportCapEdge));   // where the cap ends
        }
        if (!ticks || band == HpBand.Normal) return;
        foreach (int t in (int[])[s.Yellow, s.Red])
        {
            double tick = cap * t / 100;
            if (t > 0 && !(lockLen > 0 && cap - tick < 3)) Part(tick - 0.5, 1, Solid(SupportTick));
        }
    }

    /// <summary>The band's colour; 깜빡임's off phase darkened (never empty, so the length stays true); greyed when stale.</summary>
    Color SupportFillColor(HpBand band, bool flashOn, bool stale)
    {
        var c = Wpf(Settings.SupportHp.ColorOf(band));
        if (band == HpBand.Flash && !flashOn) c = Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55));
        return stale ? Mix(c, Grey(c), 0.8) : c;
    }

    /// <summary>The HP number: bar → mid-bar, or the end away from the member number; bar ↑ just inside the HP fill's top,
    /// clear of a bottom badge; box centred.</summary>
    void DrawSupportNumber(DrawingContext dc, Rect g, SupportBar b, bool upright)
    {
        var s = Settings.SupportHp;
        if (Tiny(g) || SupportHpSettings.HpText(b, s.HpNumberNow) is not { } n) return;
        string text = n.ToString(CultureInfo.InvariantCulture);
        Point at;
        double size;
        if (s.View == SupportView.상자) (at, size) = (new(g.X + g.Width / 2, g.Y + g.Height / 2), Math.Max(10, g.Height * (text.Length > 2 ? 0.34 : 0.42)));
        else
        {
            size = Math.Max(10, Math.Min(upright ? g.Width : g.Height, 26) * 0.62);
            var (l, r, _, bottom) = Spot(s.SlotPos);
            if (upright)
            {
                double fillTop = g.Bottom - g.Height * Math.Clamp(b.Fill.Hp, 0, 1), end = size * 0.7 + 4;
                double low = g.Bottom - end - (s.Number && bottom ? size * 0.9 : 0);
                at = new(g.X + g.Width / 2, Math.Min(low, Math.Max(g.Y + end, fillTop + end)));
            }
            else
            {
                double end = size * 0.95 + 4 + (b.Stale && s.Number ? 2 * SupportClockRadius(g) + 2 : 0);   // clear of the clock at that end
                at = new(!s.Number ? g.X + g.Width / 2 : r && !l ? g.X + end : g.Right - end, g.Y + g.Height / 2);
            }
        }
        DrawOutlined(dc, new Rect(at, at), text, Math.Round(size / TimerFontStep) * TimerFontStep, Wpf(s.TextRgb), SupportHalo(size));
    }

    /// <summary>Which edges a member-number spot touches.</summary>
    static (bool Left, bool Right, bool Top, bool Bottom) Spot(SlotSpot p) => (
        p is SlotSpot.왼쪽위 or SlotSpot.왼쪽 or SlotSpot.왼쪽아래, p is SlotSpot.오른쪽위 or SlotSpot.오른쪽 or SlotSpot.오른쪽아래,
        p is SlotSpot.왼쪽위 or SlotSpot.위 or SlotSpot.오른쪽위, p is SlotSpot.왼쪽아래 or SlotSpot.아래 or SlotSpot.오른쪽아래);

    static Color Wpf(Rgb c) => Color.FromRgb(c.R, c.G, c.B);

    static Color Mix(Color a, Color b, double k) =>
        Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
}
