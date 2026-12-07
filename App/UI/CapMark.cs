using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>인식 속도 상한 on a read's slider (user, 2026-12-06): the part of the track above the 상한 is greyed and the thumb
/// can't go there. A saved value above it is kept (FeatureRates.Capped uses the 상한) and shown at the 상한; raising the 상한
/// shows it again. Moving the 상한 moves every shown row's grey part and thumb at once.</summary>
internal sealed class CapMark : Adorner
{
    static readonly Brush Shade = Freeze(new SolidColorBrush(Color.FromArgb(0xD0, 0x30, 0x30, 0x34)));
    static readonly Pen Hatch = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0x9A, 0x9A, 0xA0)), 1));
    static readonly Pen Edge = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xA0, 0x8A, 0x8A, 0x90)), 1));
    readonly Slider _slider;

    CapMark(Slider slider) : base(slider) => (_slider, IsHitTestVisible) = (slider, false);

    static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>The 상한 the rows are drawn against (Settings.ReadsPerSecond, clamped).</summary>
    internal static int Cap { get; private set; } = ReadSteps.Default;

    /// <summary>True while the rows follow a moved 상한: their sliders move, but nothing is saved (the saved value is kept).</summary>
    internal static bool Syncing { get; private set; }

    internal static event Action? Moved;

    internal static void Set(int cap)
    {
        cap = ReadSteps.Clamp(cap);
        if (cap == Cap) return;
        Cap = cap;
        Quiet(() => Moved?.Invoke());
    }

    static void Quiet(Action a)
    {
        bool was = Syncing;
        Syncing = true;
        try { a(); }
        finally { Syncing = was; }
    }

    /// <summary>A row's setter that leaves the saved value alone while the row only follows the 상한.</summary>
    internal static Action<double> Keep(Action<double> set) => v => { if (!Syncing) set(v); };

    /// <summary>Caps the slider in <paramref name="row"/> (a SliderRow whose setter went through <see cref="Keep"/>);
    /// <paramref name="saved"/> reads the value as saved. Returns the row.</summary>
    internal static UIElement On(UIElement row, Func<double> saved)
    {
        if (DefaultMark.Find(row) is not { } slider) return row;
        CapMark? mark = null;
        void Follow()
        {
            mark?.InvalidateVisual();
            double want = Math.Max(slider.Minimum, Math.Min(saved(), Cap));
            if (slider.Value != want) Quiet(() => slider.Value = want);
        }
        slider.ValueChanged += (_, e) => { if (!Syncing && e.NewValue > Cap) slider.Value = Cap; };   // after the row's own handler
        slider.Loaded += (_, _) =>
        {
            if (mark is not null || AdornerLayer.GetAdornerLayer(slider) is not { } layer) return;
            layer.Add(mark = new CapMark(slider));
            Moved += Follow;
            Follow();
        };
        slider.Unloaded += (_, _) =>
        {
            Moved -= Follow;
            if (mark is null) return;
            AdornerLayer.GetAdornerLayer(slider)?.Remove(mark);
            (mark.Parent as AdornerLayer)?.Remove(mark);
            mark = null;
        };
        slider.SizeChanged += (_, _) => mark?.InvalidateVisual();
        return row;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double span = _slider.Maximum - _slider.Minimum;
        if (span <= 0 || Cap >= _slider.Maximum || _slider.Template?.FindName("PART_Track", _slider) is not Track track || track.ActualWidth <= 0) return;
        double thumb = track.Thumb?.ActualWidth ?? 0;
        var origin = track.TranslatePoint(new Point(0, 0), _slider);
        double X(double v)
        {
            double frac = Math.Clamp((v - _slider.Minimum) / span, 0, 1);
            if (_slider.IsDirectionReversed) frac = 1 - frac;
            return origin.X + thumb / 2 + frac * (track.ActualWidth - thumb);
        }
        double a = X(Cap), b = X(_slider.Maximum);
        double mid = origin.Y + track.ActualHeight / 2;
        var rect = new Rect(Math.Min(a, b), mid - 4, Math.Abs(b - a), 8);
        dc.DrawRoundedRectangle(Shade, Edge, rect, 4, 4);
        // Diagonal hatching: out of reach, not just unfilled track.
        dc.PushClip(new RectangleGeometry(rect, 4, 4));
        for (double x = rect.Left - rect.Height; x < rect.Right; x += 5)
            dc.DrawLine(Hatch, new Point(x, rect.Bottom), new Point(x + rect.Height, rect.Top));
        dc.Pop();
    }
}
