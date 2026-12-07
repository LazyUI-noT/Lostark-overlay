using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace GaugeOverlay.App.UI;

/// <summary>A thin white line across a slider's track at its default value (user, 2026-12-06): what is recommended, on the
/// 시스템 성능 rows and where those rows also live. Drawn over the slider, under nothing it covers for long (1 px).</summary>
internal sealed class DefaultMark : Adorner
{
    static readonly Pen Line = Freeze(new Pen(Brushes.White, 1.5)), Halo = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), 3.5));
    readonly Slider _slider;
    readonly Func<double> _value;

    DefaultMark(Slider slider, Func<double> value) : base(slider) => (_slider, _value, IsHitTestVisible) = (slider, value, false);

    static Pen Freeze(Pen p) { p.Freeze(); return p; }

    /// <summary>Marks the slider in <paramref name="row"/> (a SliderRow) at <paramref name="value"/>; returns the row.</summary>
    internal static UIElement On(UIElement row, double value) => On(row, () => value);

    /// <summary>The same with a default that moves: a capped row's follows 인식 속도 상한 (CapMark), redrawn when it moves.</summary>
    internal static UIElement On(UIElement row, Func<double> value)
    {
        if (Find(row) is not { } slider) return row;
        // On while shown: a page switch or a Refill unloads the slider, and the mark leaves its layer with it (review: no leak).
        DefaultMark? mark = null;
        slider.Loaded += (_, _) =>
        {
            if (mark is not null || AdornerLayer.GetAdornerLayer(slider) is not { } layer) return;
            layer.Add(mark = new DefaultMark(slider, value));
            CapMark.Moved += Redraw;
        };
        slider.Unloaded += (_, _) =>
        {
            CapMark.Moved -= Redraw;
            if (mark is null) return;
            AdornerLayer.GetAdornerLayer(slider)?.Remove(mark);
            (mark.Parent as AdornerLayer)?.Remove(mark);
            mark = null;
        };
        slider.SizeChanged += (_, _) => mark?.InvalidateVisual();   // the track had no width yet when first drawn
        return row;
        void Redraw() => mark?.InvalidateVisual();
    }

    internal static Slider? Find(DependencyObject e)
    {
        if (e is Slider s) return s;
        foreach (var child in LogicalTreeHelper.GetChildren(e).OfType<DependencyObject>())
            if (Find(child) is { } found) return found;
        return null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double span = _slider.Maximum - _slider.Minimum;
        if (span <= 0 || _slider.Template?.FindName("PART_Track", _slider) is not Track track || track.ActualWidth <= 0) return;
        double thumb = track.Thumb?.ActualWidth ?? 0;
        var origin = track.TranslatePoint(new Point(0, 0), _slider);
        double frac = Math.Clamp((_value() - _slider.Minimum) / span, 0, 1);
        if (_slider.IsDirectionReversed) frac = 1 - frac;
        double x = Math.Round(origin.X + thumb / 2 + frac * (track.ActualWidth - thumb)) + 0.5;
        double mid = origin.Y + track.ActualHeight / 2, half = Math.Min(8, track.ActualHeight / 2);
        var (a, b) = (new Point(x, mid - half), new Point(x, mid + half));
        dc.DrawLine(Halo, a, b);
        dc.DrawLine(Line, a, b);
    }
}
