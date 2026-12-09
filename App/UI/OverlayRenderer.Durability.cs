using System.Windows;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Draws the weapon durability overlay (Option D — minimal flat 2D symbol):
/// Yellow = 30° yellow sword + small white/grey hammer at 90° in the center, breathing smoothly over 1 s.
/// Red = 30° grey sword + short thin red slash across the center, flashing urgently.
/// All brushes, pens, and geometries are frozen once at startup (zero per-frame heap allocations).</summary>
public sealed partial class OverlayRenderer
{
    public bool DurabilityOnly { get; set; }

    const double DurabilityBaseSize = 96;

    static readonly Brush DurYellowSwordFill = FrozenBrush(Color.FromRgb(0xED, 0xD0, 0x52));
    static readonly Brush DurRedSwordLitFill = FrozenBrush(Color.FromRgb(0x8A, 0x1B, 0x18));
    static readonly Brush DurRedSwordShadeFill = FrozenBrush(Color.FromRgb(0x46, 0x0C, 0x0B));
    static readonly Brush DurRedGuardShadeFill = FrozenBrush(Color.FromRgb(0x3B, 0x0A, 0x09));
    static readonly Brush DurRedHiltLitFill = FrozenBrush(Color.FromRgb(0x63, 0x12, 0x10));
    static readonly Brush DurHammerHandleFill = FrozenBrush(Color.FromRgb(0xAD, 0xB5, 0xBD));
    static readonly Brush DurHammerHeadFill = FrozenBrush(Color.FromRgb(0xF8, 0xF9, 0xFA));
    static readonly Pen DurOutlinePen = FrozenPen(Color.FromRgb(0x18, 0x18, 0x18), 1.6, PenLineJoin.Round);
    static readonly Pen DurRedOutlinePen = FrozenPen(Color.FromRgb(0x14, 0x0C, 0x0C), 1.2, PenLineJoin.Miter);
    static readonly Pen DurSlashBgPen = FrozenPen(Color.FromRgb(0x0E, 0x0E, 0x0E), 6.2, PenLineJoin.Miter, PenLineCap.Flat);
    static readonly Pen DurSlashRedPen = FrozenPen(Color.FromRgb(0xFF, 0x2B, 0x2B), 3.6, PenLineJoin.Miter, PenLineCap.Flat);

    static readonly System.Windows.Media.Geometry DurSwordGeo = ParseFrozen(
        "M 48,14 L 51.2,21 L 50.9,61 L 55.5,61 L 55.5,64.2 L 49.8,64.2 L 49.8,75.5 L 46.2,75.5 L 46.2,64.2 L 40.5,64.2 L 40.5,61 L 45.1,61 L 44.8,21 Z");
    static readonly System.Windows.Media.Geometry DurSwordRightShadeGeo = ParseFrozen(
        "M 48,14 L 51.2,21 L 50.9,61 L 55.5,61 L 55.5,64.2 L 49.8,64.2 L 49.8,75.5 L 48,75.5 Z");
    static readonly Rect DurRedGuardShadeRect = new(40.5, 62.6, 15.0, 1.6);
    static readonly Rect DurRedHiltLitRect = new(46.2, 64.2, 1.8, 11.3);
    static readonly RotateTransform DurSwordRotate = FrozenTransform(new RotateTransform(30, 48, 48));
    static readonly TransformGroup DurHammerTransform = FrozenHammerTransform();
    static readonly Rect DurHammerHandleRect = new(45.6, 42, 4.8, 24);
    static readonly Rect DurHammerHeadRect = new(35.5, 30, 25, 11.5);
    static readonly Point DurSlashBgFrom = new(33.9, 35.0), DurSlashBgTo = new(62.1, 61.0);
    static readonly Point DurSlashFrom = new(35, 36), DurSlashTo = new(61, 60);

    static SolidColorBrush FrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    static Pen FrozenPen(Color color, double thickness, PenLineJoin join, PenLineCap cap = PenLineCap.Round)
    {
        var p = new Pen(FrozenBrush(color), thickness) { LineJoin = join, StartLineCap = cap, EndLineCap = cap };
        p.Freeze();
        return p;
    }

    static System.Windows.Media.Geometry ParseFrozen(string data)
    {
        var g = System.Windows.Media.Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    static T FrozenTransform<T>(T t) where T : Transform { t.Freeze(); return t; }

    static TransformGroup FrozenHammerTransform()
    {
        var g = new TransformGroup();
        g.Children.Add(new ScaleTransform(0.66, 0.66, 48, 48));
        g.Children.Add(new RotateTransform(-60, 48, 48));
        g.Freeze();
        return g;
    }

    double _durCachedScale = -1;
    readonly MatrixTransform?[] _durTransforms = new MatrixTransform?[33];

    MatrixTransform DurabilityTransform(double scale, int slot, double animScale)
    {
        if (scale != _durCachedScale)
        {
            Array.Clear(_durTransforms);
            _durCachedScale = scale;
        }
        if (_durTransforms[slot] is { } cached) return cached;
        double cx = Bleed + DurabilityBaseSize * scale / 2.0;
        double drawScale = scale * animScale;
        double offset = cx - 48.0 * drawScale;
        var t = new MatrixTransform(drawScale, 0, 0, drawScale, offset, offset);
        t.Freeze();
        return _durTransforms[slot] = t;
    }

    Size DurabilityPanelSize()
    {
        double size = DurabilityBaseSize * Math.Clamp(Settings.Durability.Width, DurabilitySettings.MinScale, DurabilitySettings.MaxScale);
        return new(size + Bleed * 2, size + Bleed * 2);
    }

    void DrawDurability(DrawingContext dc, double ms, bool reduced)
    {
        var cfg = Settings.Durability;
        var level = _player?.Snapshot is { } snap
            ? DurabilityState.ShownLevel(snap.Durability, cfg.On || ShowHidden, cfg.YellowMode, cfg.RedEnabled, snap.DurabilityInBattle)
            : DurabilityLevel.None;
        if (level == DurabilityLevel.None)
        {
            if (!ShowHidden) return;
            level = DurabilityLevel.Yellow;   // edit mode / preview fallback so the icon is always visible to place
        }

        double scale = Math.Clamp(cfg.Width, DurabilitySettings.MinScale, DurabilitySettings.MaxScale);
        double animScale = 1.0, animOpacity = 1.0;
        int transformSlot = 32;

        if (!reduced && _frozenAt is null)
        {
            if (level == DurabilityLevel.Yellow)
            {
                // Slowly breathe in and out over 1 second (32 quantized frozen transforms -> zero per-frame allocations)
                double phase = 0.5 - 0.5 * Math.Cos((ms % 1000.0) / 1000.0 * (Math.PI * 2.0));
                int step = (int)Math.Round(phase * 31.0);
                double qPhase = step / 31.0;
                animOpacity = 0.72 + 0.28 * qPhase;
                animScale = 0.95 + 0.09 * qPhase;
                transformSlot = step;
                _animating = true;
            }
            else if (level == DurabilityLevel.Red)
            {
                // Urgent crisp flashing
                double phase = (ms % 550.0) / 550.0;
                animOpacity = phase is >= 0.55 and <= 0.85 ? 0.22 : 1.0;
                _blinking = true;
            }
        }

        double totalOpacity = Math.Clamp(cfg.Opacity, DurabilitySettings.MinOpacity, 1.0) * animOpacity;

        dc.PushOpacity(totalOpacity);
        dc.PushTransform(DurabilityTransform(scale, transformSlot, animScale));

        // 30° sword (yellow when damaged, left-lit dim blood-red with thinner outline when broken/red)
        dc.PushTransform(DurSwordRotate);
        if (level == DurabilityLevel.Yellow)
        {
            dc.DrawGeometry(DurYellowSwordFill, DurOutlinePen, DurSwordGeo);
        }
        else
        {
            dc.DrawGeometry(DurRedSwordLitFill, null, DurSwordGeo);
            dc.DrawGeometry(DurRedSwordShadeFill, null, DurSwordRightShadeGeo);
            dc.DrawRectangle(DurRedGuardShadeFill, null, DurRedGuardShadeRect);
            dc.DrawRectangle(DurRedHiltLitFill, null, DurRedHiltLitRect);
            dc.DrawGeometry(null, DurRedOutlinePen, DurSwordGeo);
        }
        dc.Pop();

        if (level == DurabilityLevel.Yellow)
        {
            // Small white+grey hammer at 90° (-60°) in the middle
            dc.PushTransform(DurHammerTransform);
            dc.DrawRoundedRectangle(DurHammerHandleFill, DurOutlinePen, DurHammerHandleRect, 1.4, 1.4);
            dc.DrawRoundedRectangle(DurHammerHeadFill, DurOutlinePen, DurHammerHeadRect, 1.8, 1.8);
            dc.Pop();
        }
        else
        {
            // Smooth (non-pixelated) short thin red slash with full black outline across the middle
            dc.DrawLine(DurSlashBgPen, DurSlashBgFrom, DurSlashBgTo);
            dc.DrawLine(DurSlashRedPen, DurSlashFrom, DurSlashTo);
        }

        dc.Pop();
        dc.Pop();
    }
}
