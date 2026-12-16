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

// The mouse and keys on the timeline: zoom, pan, range, fold.
sealed partial class TimelineView
{
    void Move(TimeWindow w) { _window = w; InvalidateFigures(); }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        double at = ChartAt(e.GetPosition(this).X);
        Move(_window.Zoom(e.Delta > 0 ? 0.8 : 1.25, Math.Clamp(at, _window.From, _window.To), _length, NarrowestSpan));
        e.Handled = true;
    }

    /// <summary>The label of a part that folds, under <paramref name="at"/>: what a click there does.</summary>
    Action? FoldAt(Point at)
    {
        if (at.X >= LabelW || _fights.Count == 0) return null;
        bool In(double top, double height) => at.Y >= top && at.Y < top + height;
        if (In(_skillTop, SkillRowH(false))) return () => SkillsFolded = !SkillsFolded;
        if (In(_buffTop, BuffsH(0))) return () => BuffsFolded = !BuffsFolded;
        if (Followed is not { } f) return null;
        if (In(_skill2Top, SkillRowH(true))) return () => Fold(ref _skills2Folded);
        if (In(_buff2Top, BuffsH(f))) return () => Fold(ref _buffs2Folded);
        return null;
    }

    void Fold(ref bool folded)
    {
        folded = !folded;
        InvalidateMeasure();
        InvalidateVisual();
    }

    double SecondAt(double x) => _window.From + Math.Clamp((x - LabelW) / PlotW, 0, 1) * _window.Span;

    // Dragging marks a range (user, 2026-12-06), Shift+drag moves the chart. Any click lets the range go; a click no longer pins
    // the line (user, 2026-12-07: the hover line follows the mouse only).
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        e.Handled = true;
        if (_span is not null) { _span = null; InvalidateVisual(); }
        var at = e.GetPosition(this);
        if (HoldLine(at) || PressMark(at)) return;
        if (LaneSwitchAt(at) is { } icons) { if (icons != _useIcons) IconsPicked?.Invoke(icons); return; }
        if (FoldAt(at) is { } fold) { if (e.ClickCount == 1) fold(); return; }   // a double click's second press doesn't undo it
        CaptureMouse();
        (_drag, _dragged, _pressedAt, _panning) = (at, false, at.X, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
    }

    /// <summary>--timeline-span=from,to: a dragged range, for shot.ps1.</summary>
    internal void DemoSpan(double from, double to) =>
        Dispatcher.BeginInvoke(() => { _span = (from, to); InvalidateVisual(); }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var now = e.GetPosition(this);
        if (DragLine(now.X)) return;
        if (_drag is not { } from || e.LeftButton != MouseButtonState.Pressed)
        {
            bool line = MarkAt(now) is null && FoldAt(now) is null && LaneSwitchAt(now) is null && LineUnder(now) is not null;
            ToolTip = PhaseTipAt(now) is { Length: > 0 } phaseTip ? phaseTip : UnreadTipAt(now) ?? (line ? LineTip : null);
            Cursor = FoldAt(now) is not null || LaneSwitchAt(now) is not null || MarkAt(now) is not null ? Cursors.Hand : line || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Cursors.SizeWE : Cursors.Cross;
            _hover = now.X;
            InvalidateVisual();
            return;
        }
        _hover = null;
        _dragged |= Math.Abs(now.X - _pressedAt) >= DragStart;
        if (!_dragged) return;
        if (!_panning)
        {
            double a = SecondAt(_pressedAt), b = SecondAt(now.X);
            _span = (Math.Min(a, b), Math.Max(a, b));
            InvalidateVisual();
            return;
        }
        Move(_window.Pan(-(now.X - from.X) / PlotW * _window.Span, _length));
        _drag = now;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _drag = null;
        DropLine(e.GetPosition(this));
        ReleaseMouseCapture();
    }

    protected override void OnMouseLeave(MouseEventArgs e) { _hover = null; InvalidateVisual(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CancelLine()) { ReleaseMouseCapture(); e.Handled = true; return; }
        if (e.Key == Key.Escape && _span is not null) { _span = null; InvalidateVisual(); e.Handled = true; return; }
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
