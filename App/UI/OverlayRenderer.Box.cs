using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// A box's icon, its progress and its gold edge.
public sealed partial class OverlayRenderer
{
    /// <summary>The icon filling <paramref name="r"/> (centred, cropped to the box's shape), inside <paramref name="shape"/>,
    /// darkened to <paramref name="level"/> as a colour box would be.</summary>
    static void DrawIcon(DrawingContext dc, Geometry shape, Rect r, ImageSource icon, double level)
    {
        double s = Math.Max(r.Width / icon.Width, r.Height / icon.Height), w = icon.Width * s, h = icon.Height * s;
        dc.PushClip(shape);
        dc.DrawImage(icon, new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h));
        if (level < 1)
        {
            dc.PushOpacity(1 - level);
            dc.DrawRectangle(Brushes.Black, null, r);
            dc.Pop();
        }
        dc.Pop();
    }

    /// <summary>A stack skill with no use left: its icon in greys, as the game shows it (made once per icon).</summary>
    static ImageSource GreyIcon(ImageSource icon) =>
        icon is BitmapSource b ? GreyIcons.GetValue(b, k => Frozen(new FormatConvertedBitmap(k, PixelFormats.Gray8, null, 0))) : icon;
    static readonly ConditionalWeakTable<BitmapSource, BitmapSource> GreyIcons = new();

    /// <summary>Time gone by, <paramref name="p"/> of the cooldown, as the 쿨타임 표시 setting draws it: a sweep or a fill
    /// in the refill colour (slashed if the look says so), or only a white line at the progress edge (a stack skill with
    /// a use left): the clock hand of the sweep, or the fill's edge.</summary>
    void DrawProgress(DrawingContext dc, Rect r, Color c, Color? dim, CooldownLook look, CooldownView o, double p, double unit, ImageSource? icon)
    {
        bool sweep = o.Style == CooldownStyle.Sweep;
        var (x, y, w, h) = CooldownLook.FillRect(r.X, r.Y, r.Width, r.Height, p, o.From);
        var fill = new Rect(x, y, w, h);
        dc.PushClip(BoxClip(r));
        if (look.Refill is { } refill)
        {
            Geometry part = sweep ? Pie(r, p) : new RectangleGeometry(fill);
            if (icon is not null) DrawIcon(dc, part, r, icon, refill);
            else dc.DrawGeometry(Solid(Shade(c, dim, refill)), null, part);
            if (look.Hatched) dc.DrawGeometry(HatchFor(unit, dark: true), null, part);
        }
        else
        {
            double t = Math.Max(1, Math.Round(LineWidth * unit / Box * 2) / 2);   // half-pixel steps keep _linePens small
            if (sweep)
            {
                var centre = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
                double rad = Math.Sqrt(r.Width * r.Width + r.Height * r.Height) / 2, ang = p * 2 * Math.PI;
                dc.DrawLine(LinePen(t), centre, new Point(centre.X + rad * Math.Sin(ang), centre.Y - rad * Math.Cos(ang)));
            }
            else
            {
                // The fill's moving edge.
                var edge = o.From switch
                {
                    FillFrom.Bottom => new Rect(r.X, y, r.Width, t),
                    FillFrom.Top => new Rect(r.X, y + h - t, r.Width, t),
                    FillFrom.Left => new Rect(x + w - t, r.Y, t, r.Height),
                    _ => new Rect(x, r.Y, t, r.Height),
                };
                dc.DrawRectangle(Brushes.White, null, edge);
            }
        }
        dc.Pop();
    }

    /// <summary>The game's gold frame on this skill: a band of the user's colour and width inside the box edge (so the
    /// layout never moves), at most half the box.</summary>
    void DrawGold(DrawingContext dc, Rect r)
    {
        double t = Math.Min(Settings.Overlay.GoldThickness, Math.Min(r.Width, r.Height) / 2);
        if (t <= 0) return;
        var brush = Solid(Parse(Settings.Overlay.GoldColor));
        dc.PushClip(BoxClip(r));   // follow the box's rounded corners
        dc.DrawRectangle(brush, null, new Rect(r.X, r.Y, r.Width, t));
        dc.DrawRectangle(brush, null, new Rect(r.X, r.Bottom - t, r.Width, t));
        dc.DrawRectangle(brush, null, new Rect(r.X, r.Y + t, t, r.Height - 2 * t));
        dc.DrawRectangle(brush, null, new Rect(r.Right - t, r.Y + t, t, r.Height - 2 * t));
        // A dark line inside the band, so the frame stays visible on a box colour close to the gold (a member's own too).
        if (r.Width > 2 * t + GoldEdge && r.Height > 2 * t + GoldEdge)
            dc.DrawRectangle(null, GoldEdgePen, new Rect(r.X + t + GoldEdge / 2, r.Y + t + GoldEdge / 2, r.Width - 2 * t - GoldEdge, r.Height - 2 * t - GoldEdge));
        dc.Pop();
    }
}
