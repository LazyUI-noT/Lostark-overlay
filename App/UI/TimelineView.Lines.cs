using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// Moving a split line on the timeline (user, 2026-12-15): held by its circle or the line itself, it follows the mouse from stop to stop
// (LineTrial.Stops) as a gold line, and the split changes when it is let go. ←/→ on a focused circle does the same. Nothing is saved.
sealed partial class TimelineView
{
    const double LineGrab = 4;   // px either side of a line that hold it

    /// <summary>Where a line can go (<see cref="LineTrial.Stops"/>); null: lines don't move.</summary>
    public Func<PhaseLine, IReadOnlyList<LineStop>>? LineStops { get; set; }

    /// <summary>A line was put at another number.</summary>
    public event Action<PhaseLine, int>? LineMoved;

    sealed record HeldLine(PhaseLine Line, IReadOnlyList<LineStop> Stops, double PressedAt, bool Circle, LineStop? To = null);
    HeldLine? _held;

    /// <summary>The movable line under the mouse, its circle aside.</summary>
    PhaseLine? LineUnder(Point at) =>
        _phases is { On: true } scene && at.X >= LabelW && at.X <= LabelW + PlotW && at.Y >= HeadH + LegendH + StripH + PhaseRowH && at.Y <= Block
            ? scene.Lines.Where(l => l.Cuts && l.Movable && Math.Abs(XScene(l.T) - at.X) <= LineGrab).MinBy(l => Math.Abs(XScene(l.T) - at.X)) : null;

    /// <summary>A press on a movable line or its circle: held until the mouse is let go.</summary>
    bool HoldLine(Point at)
    {
        var mark = MarkAt(at);
        if ((mark ?? LineUnder(at)) is not { Movable: true } line) return false;
        var stops = LineStops?.Invoke(line) ?? [];
        if (mark is null && stops.Count < 2) return false;
        _held = new(line, stops, at.X, mark is not null);
        CaptureMouse();
        return true;
    }

    /// <summary>The mouse moved with a line held. True: one is.</summary>
    bool DragLine(double x)
    {
        if (_held is not { } held) return false;
        if (held.To is null && Math.Abs(x - held.PressedAt) < DragStart) return true;
        _hover = null;
        _held = held with { To = LineTrial.Near(held.Stops, ChartAt(Math.Clamp(x, LabelW, LabelW + PlotW))) };
        InvalidateVisual();
        return true;
    }

    /// <summary>Let go: the line stays where it was dragged; a circle not dragged is pressed.</summary>
    void DropLine(Point at)
    {
        if (_held is not { } held) return;
        _held = null;
        if (held.To is { } to) { if (to.Number != held.Line.Line) RaiseMoved(held.Line, to.Number, null); }
        else if (held.Circle && Math.Abs(at.X - held.PressedAt) < DragStart) Press(held.Line);
        InvalidateVisual();
    }

    bool CancelLine()
    {
        if (_held is null) return false;
        _held = null;
        InvalidateVisual();
        return true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = null;
        CancelLine();
    }

    // ←/→ on a circle: the next stop that way; the keyboard stays on the circle.
    void MarkKey(PhaseLine line, KeyEventArgs e)
    {
        if (!line.Movable || Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Left or Key.Right)) return;
        e.Handled = true;
        if (LineTrial.Next(LineStops?.Invoke(line) ?? [], line, e.Key == Key.Right ? 1 : -1) is { } to) RaiseMoved(line, to.Number, line.Key);
    }

    void RaiseMoved(PhaseLine line, int number, string? markFocus)
    {
        bool view = markFocus is null && IsKeyboardFocused;
        Dispatcher.BeginInvoke(() =>   // after the press: the redraw replaces the buttons
        {
            (_markFocus, _viewFocus) = (markFocus, view);
            LineMoved?.Invoke(line, number);
            (_markFocus, _viewFocus) = (null, false);
        });
    }

    static readonly Color MovedDark = UiColor.Parse(Tokens.Gold.OnDark, Colors.Gold), MovedLight = UiColor.Parse(Tokens.Gold.OnLight, Colors.DarkGoldenrod);
    static readonly Brush MovedInkDark = Frozen(new SolidColorBrush(MovedDark)), MovedInkLight = Frozen(new SolidColorBrush(MovedLight));
    static readonly Pen HeldPenDark = Frozen(new Pen(MovedInkDark, 2)), HeldPenLight = Frozen(new Pen(MovedInkLight, 2));
    Brush MovedInk => _lightBg ? MovedInkLight : MovedInkDark;

    /// <summary>A moved line: gold and dashed, so it can't be taken for a saved one.</summary>
    Pen MovedPen(PhaseLine l) => LinePen(l with { Colour = _lightBg ? Tokens.Gold.OnLight : Tokens.Gold.OnDark, Dash = PhaseDash.Dashed, Width = Math.Max(1.5, l.Width) });

    /// <summary>Where a moved line is saved, faint and dotted.</summary>
    Pen SavedPen(PhaseLine l)
    {
        var c = UiColor.Parse(l.Colour, Colors.Gray);
        return LinePen(l with { Colour = $"#80{c.R:X2}{c.G:X2}{c.B:X2}", Dash = PhaseDash.Dotted, Width = 1 });
    }

    // The line being dragged, over everything: gold at its stop, with the number it would have.
    void DrawHeld(DrawingContext dc, double bottom)
    {
        if (_held is not { To: { } to } held) return;
        double x = Xc(to.X), top = HeadH + LegendH + StripH + PhaseRowH;
        dc.DrawLine(_lightBg ? HeldPenLight : HeldPenDark, new(x, top), new(x, bottom));
        var text = Format(to.Number == held.Line.Line ? $"{to.Number}줄" : $"{held.Line.Line} → {to.Number}줄", 11 * _font, _lightBg ? Brushes.White : Brushes.Black, true, 160);
        double w = text.WidthIncludingTrailingWhitespace + 10, left = Math.Clamp(x - w / 2, LabelW, Math.Max(LabelW, LabelW + PlotW - w));
        dc.DrawRoundedRectangle(MovedInk, null, new(left, top - 2, w, text.Height + 4), 4, 4);
        dc.DrawText(text, new(left + 5, top));
    }
}
