using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// The mouse and keys on the timeline: zoom, pan, pin, fold.
sealed partial class TimelineView
{
    void Move(TimeWindow w) { _window = w; InvalidateVisual(); }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        double at = _window.From + (e.GetPosition(this).X - LabelW) / PlotW * _window.Span;
        Move(_window.Zoom(e.Delta > 0 ? 0.8 : 1.25, Math.Clamp(at, _window.From, _window.To), _length, NarrowestSpan));
        e.Handled = true;
    }

    /// <summary>The label of a part that folds, under <paramref name="at"/>: what a click there does.</summary>
    Action? FoldAt(Point at)
    {
        if (at.X >= LabelW || _shown.Count == 0) return null;
        if (at.Y >= _skillTop && at.Y < _skillTop + SkillRowH) return () => SkillsFolded = !SkillsFolded;
        if (at.Y >= _buffTop && at.Y < _buffTop + BuffsH) return () => BuffsFolded = !BuffsFolded;
        return null;
    }

    double SecondAt(double x) => _window.From + Math.Clamp((x - LabelW) / PlotW, 0, 1) * _window.Span;

    // A click pins the line, a double click lets it go; dragging the pinned line moves it, dragging anywhere else moves the chart.
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        e.Handled = true;
        _movingLine = false;   // a press lost to another window never let go
        var at = e.GetPosition(this);
        if (FoldAt(at) is { } fold) { if (e.ClickCount == 1) fold(); return; }   // a double click's second press doesn't undo it
        if (e.ClickCount == 2) { _pinned = null; InvalidateVisual(); return; }
        CaptureMouse();
        if (_pinned is { } pin && Math.Abs(LabelW + _window.X(pin, PlotW) - at.X) <= GrabLine) { _movingLine = true; return; }
        (_drag, _dragged, _pressedAt) = (at, false, at.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var now = e.GetPosition(this);
        if (_movingLine && e.LeftButton == MouseButtonState.Pressed)
        {
            _pinned = SecondAt(now.X);
            InvalidateVisual();
            return;
        }
        if (_drag is not { } from || e.LeftButton != MouseButtonState.Pressed)
        {
            Cursor = FoldAt(now) is null ? Cursors.SizeWE : Cursors.Hand;
            _hover = now.X;
            InvalidateVisual();
            return;
        }
        _hover = null;
        _dragged |= Math.Abs(now.X - _pressedAt) >= DragStart;
        if (!_dragged) return;
        Move(_window.Pan(-(now.X - from.X) / PlotW * _window.Span, _length));
        _drag = now;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag is not null && !_dragged) { _pinned = SecondAt(e.GetPosition(this).X); InvalidateVisual(); }
        (_drag, _movingLine) = (null, false);
        ReleaseMouseCapture();
    }

    protected override void OnMouseLeave(MouseEventArgs e) { _hover = null; InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _pinned is not null) { _pinned = null; InvalidateVisual(); e.Handled = true; return; }
        double mid = (_window.From + _window.To) / 2;
        TimeWindow? next = e.Key switch
        {
            Key.Left => _window.Pan(-_window.Span / 5, _length),
            Key.Right => _window.Pan(_window.Span / 5, _length),
            Key.OemPlus or Key.Add => _window.Zoom(0.8, mid, _length, NarrowestSpan),
            Key.OemMinus or Key.Subtract => _window.Zoom(1.25, mid, _length, NarrowestSpan),
            _ => null,
        };
        if (next is null) return;
        Move(next);
        e.Handled = true;
    }
}
