using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>The 서포터 창's marks over a gauge (support-hp-display.plan.md): its edge and 깜빡임 glow, the member-number badge,
/// dead / away's red X and stale's clock.</summary>
public sealed partial class OverlayRenderer
{
    const double BoxCorner = 4;
    static readonly Color SupportShield = Color.FromArgb(0xB3, 0xEC, 0xE8, 0xE8), SupportLock = Color.FromRgb(0x3B, 0x3B, 0x3B),
        SupportCapEdge = Color.FromRgb(0xE6, 0xE6, 0xE6), SupportTick = Color.FromArgb(0x73, 0xFF, 0xFF, 0xFF),
        SupportBadge = Color.FromArgb(0xE6, 0x0C, 0x0E, 0x12);
    static readonly Brush SupportLockStripes = MakeHatch(6, Color.FromRgb(0x7A, 0x7A, 0x7A));
    static readonly Pen SupportEdgePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xA6, 0, 0, 0)), 1.5)),
        SupportStalePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xE6, 0xE6, 0xE6, 0xE6)), 2.5) { DashStyle = new DashStyle([1.6, 1.2], 0) }),
        SupportClockPen = Frozen(new Pen(new SolidColorBrush(SupportCapEdge), 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

    /// <summary>깜빡임: a red line just inside the gauge's edge, thinner on a smaller gauge, and in the bright phase a soft red
    /// glow inward from it (wider see-through strokes, not a per-frame blur). In 빨강 색, not the flash colour: the fill
    /// left is a sliver, so the edge says "low" on its own. Drawn inside the gauge's clip, so only the inner half shows.</summary>
    void DrawSupportLowEdge(DrawingContext dc, Geometry shape, Rect g, bool flashOn)
    {
        var c = Wpf(Settings.SupportHp.ColorOf(HpBand.Red));
        double min = Math.Min(g.Width, g.Height), line = Math.Clamp(min * 0.08, 0.75, 3), glow = Math.Min(3 * line, min * 0.3);
        if (flashOn)
        {
            dc.DrawGeometry(null, new Pen(Solid(Color.FromArgb(0x30, c.R, c.G, c.B)), 2 * glow), shape);
            dc.DrawGeometry(null, new Pen(Solid(Color.FromArgb(0x60, c.R, c.G, c.B)), line + glow), shape);
        }
        dc.DrawGeometry(null, new Pen(Solid(c), 2 * line), shape);
    }

    /// <summary>A thin dark edge on every gauge; stale a dashed light one.</summary>
    static void DrawSupportEdge(DrawingContext dc, Geometry shape, bool stale) =>
        dc.DrawGeometry(null, stale ? SupportStalePen : SupportEdgePen, shape);

    /// <summary>The HP number's halo: thick and dark, so it holds over shield, stripes and bright game art.</summary>
    Pen SupportHalo(double size) => Frozen(new Pen(Solid(Color.FromArgb(0xE6, 0, 0, 0)), Math.Max(2.5, size / 3.5)) { LineJoin = PenLineJoin.Round });

    /// <summary>The game's dead mark on a party emblem (ig_77_dead): two brush strokes, widest where they cross and tapered to
    /// points, bright red-orange in the middle and crimson at the tips, with a dark edge. Built once on a 100-wide square
    /// (Geometry.Combine flattens curves to 0.25 units, so a unit square would lose them).</summary>
    static readonly Geometry SupportXShape = MakeSupportX();
    static readonly Brush SupportXFill = Frozen(new RadialGradientBrush(Color.FromRgb(0xEE, 0x3A, 0x1E), Color.FromRgb(0x96, 0x12, 0x10))
    { GradientOrigin = new Point(0.5, 0.5), Center = new Point(0.5, 0.5), RadiusX = 0.55, RadiusY = 0.55 });
    static readonly Pen SupportXEdge = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0x30, 0x04, 0x04)), 3.5) { LineJoin = PenLineJoin.Round });

    static Geometry MakeSupportX()
    {
        // One stroke from tip to tip, its sides bowed out to half-width w at the middle (a quadratic's peak is half its control's
        // offset), so the two strokes meet as one red blob like the game's.
        static PathGeometry Stroke(Point a, Point b, double w)
        {
            var m = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var d = b - a;
            var n = new Vector(-d.Y, d.X);
            n.Normalize();
            var f = new PathFigure { StartPoint = a, IsClosed = true };
            f.Segments.Add(new QuadraticBezierSegment(m + n * 2 * w, b, true));
            f.Segments.Add(new QuadraticBezierSegment(m - n * 2 * w, a, true));
            return new PathGeometry([f]);
        }
        var x = Geometry.Combine(Stroke(new(4, 4), new(96, 96), 13), Stroke(new(96, 4), new(4, 96), 13),
            GeometryCombineMode.Union, null);
        x.Freeze();
        return x;
    }

    /// <summary>Dead or away: the game's red X (<see cref="SupportXShape"/>), over the class icon as in the game; with no icon, a
    /// square one on the gauge's middle, the gauge's short side wide. Drawn after the dim, so it stays bright.</summary>
    static void DrawSupportX(DrawingContext dc, Rect icon, Rect g)
    {
        double side = icon.IsEmpty ? Math.Min(g.Width, g.Height) : icon.Width;
        if (side <= 0) return;
        var at = icon.IsEmpty ? new Point(g.X + (g.Width - side) / 2, g.Y + (g.Height - side) / 2) : icon.TopLeft;
        dc.PushTransform(new MatrixTransform(side / 100, 0, 0, side / 100, at.X, at.Y));
        dc.DrawGeometry(SupportXFill, SupportXEdge, SupportXShape);
        dc.Pop();
    }

    static double SupportClockRadius(Rect g) => Math.Max(5, Math.Min(g.Width, g.Height) * 0.2);

    /// <summary>Stale: a small clock in the corner away from the member number (bar ↑: the far end, centred).</summary>
    void DrawSupportClock(DrawingContext dc, Rect g, bool upright)
    {
        var s = Settings.SupportHp;
        double r = SupportClockRadius(g);
        var (_, right, top, bottom) = s.Number ? Spot(s.SlotPos) : default;
        var c = upright ? new Point(g.X + g.Width / 2, top ? g.Bottom - r - 2 : g.Y + r + 2)
            : new Point(right ? g.X + r + 2 : g.Right - r - 2, bottom ? g.Y + r + 2 : g.Bottom - r - 2);
        dc.DrawEllipse(Solid(SupportBadge), SupportClockPen, c, r, r);
        dc.DrawLine(SupportClockPen, new Point(c.X, c.Y - r * 0.6), c);
        dc.DrawLine(SupportClockPen, c, new Point(c.X + r * 0.45, c.Y));
    }

    /// <summary>The member number: gold digits with a dark halo, no box, on the gauge's edge or corner. A low member's number
    /// on the fill's start side moves fully off, so it never covers the little fill left.</summary>
    void DrawSupportBadge(DrawingContext dc, Rect g, SupportBar b, HpBand band, bool upright)
    {
        var s = Settings.SupportHp;
        if (!s.Number) return;
        double size = Math.Max(13, Math.Min(15 * Math.Max(1, s.Height), Math.Min(g.Width, g.Height) * 0.5));
        var (left, right, top, bottom) = Spot(s.SlotPos);
        // A number on the side that faces the next member stays within the 간격 (SupportHpSettings.BadgeFit): smaller, then in.
        bool sideBySide = s.Placement == SupportPlacement.나란히;
        bool faces = sideBySide ? left || right : top || bottom;
        double inward = 0;
        if (faces) (size, inward) = SupportHpSettings.BadgeFit(size, SupportMemberGap);
        double r = size * 0.62, inset = r * 0.25;
        double x = left ? g.X + inset : right ? g.Right - inset : g.X + g.Width / 2, y = top ? g.Y + inset : bottom ? g.Bottom - inset : g.Y + g.Height / 2;
        if (sideBySide) x += left ? inward : right ? -inward : 0;
        else y += top ? inward : bottom ? -inward : 0;
        bool low = !b.Dead && !b.Away && band is HpBand.Red or HpBand.Flash;
        if (low && s.View == SupportView.막대)
        {
            // Off the fill, but toward the next member only as far as the 간격 has room (faces: this side has a neighbour).
            if (!upright && left) x -= SupportHpSettings.LowShift(size, inward, SupportMemberGap, faces && sideBySide);
            if (upright && bottom) y += SupportHpSettings.LowShift(size, inward, SupportMemberGap, faces && !sideBySide);
        }
        var at = new Point(x, y);
        double digits = Math.Round(size * 0.95 / TimerFontStep) * TimerFontStep;
        DrawOutlined(dc, new Rect(at, at), b.Number.ToString(CultureInfo.InvariantCulture), digits, Parse(Settings.Overlay.GoldColor), SupportHalo(digits));
    }
}
