using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// The figures at each 구간's place in the chart (user's row 15): a line per fight under its number, 전체 in a column at the
// right, and a card with the rest behind a click or Enter. What they say and what fits are Core's (PhaseView).
sealed partial class TimelineView
{
    /// <summary>A text of the figure rows, laid out once and drawn every frame. <paramref name="At"/>: from the strip's top.</summary>
    sealed record Figure(FormattedText Text, Point At);

    List<Figure>? _figures;
    List<Rect> _slotRects = [];   // per 구간: its number and figures, what a click opens; empty when out of view
    double _figuresFor = double.NaN;   // the width they were laid out for
    bool _figuresLight;   // and the card's lightness: the texts carry their colour
    double _totalW;
    readonly List<Button> _slotButtons = [];

    bool FiguresOn => PhasesOn && _comparison is { Slots.Count: > 0 };
    double FigRowH => 13 * _font;
    /// <summary>Rows reserved for the figures: two a fight where a skill is picked (DPS over the skill when a 구간 is narrow).</summary>
    double FiguresH => !FiguresOn ? 0 : PhaseView.FigureFights(_fights.Count).Sum(f => PickOf(f) is null ? 1 : 2) * FigRowH + 2;

    FigureLine LineOf(ComparedSlot slot, int f) => slot.Fights[f] is { } part ? PhaseView.Figure(part.Figures, PickOf(f), KeyName) : PhaseView.Absent(slot.States[f]);

    string NameOfFight(int f) => f == 0 ? "열린 전투" : _fights[f].Label;

    FormattedText FigureText(string text, int f) => Format(text, 10.5 * _font, Frozen(new SolidColorBrush(FightColour(f))), f == 0, 2000);

    void InvalidateFigures()
    {
        _figures = null;
        _totalW = FiguresOn ? TotalWidth() : 0;
        InvalidateArrange();
        InvalidateVisual();
    }

    double TotalWidth() => PhaseView.FigureFights(_fights.Count)
        .Select(f => PhaseView.Figure(_comparison!.Totals[f], PickOf(f), KeyName))
        .SelectMany(l => new[] { l.Rate, l.Skill ?? "" })
        .Select(t => FigureText(t, 0).WidthIncludingTrailingWhitespace).DefaultIfEmpty(0).Max() + 10;

    // The texts and click areas for this width and zoom: made again only when something they show changes.
    void LayFigures()
    {
        if (_figures is not null && _figuresFor == ViewW && _figuresLight == _lightBg) return;
        _figures = [];
        (_figuresFor, _figuresLight) = (ViewW, _lightBg);
        _slotRects = [];
        if (!FiguresOn) return;
        var c = _comparison!;
        var fights = PhaseView.FigureFights(_fights.Count);
        double top = StripTop + (PhaseNote.Length > 0 ? 4 : 3) * PhaseRowH + 2, left = LabelW, right = LabelW + PlotW;
        foreach (var slot in c.Slots)
        {
            var (at, room) = PhaseView.Visible(Xc(slot.Start), Xc(slot.Start + slot.Width), left, right);
            _slotRects.Add(room <= 0 ? Rect.Empty : new Rect(at, StripTop + 2 * PhaseRowH, room, PhaseRowH + FiguresH + 2));
            var lines = fights.Select(f => (Fight: f, Line: LineOf(slot, f))).ToList();
            var joined = lines.Select(l => FigureText(l.Line.Joined, l.Fight)).ToList();
            var parts = lines.Select(l => (Rate: FigureText(l.Line.Rate, l.Fight), Skill: l.Line.Skill is { } s ? FigureText(s, l.Fight) : null)).ToList();
            var fit = PhaseView.Fit(room - 6, joined.Max(t => t.WidthIncludingTrailingWhitespace),
                parts.Max(p => Math.Max(p.Rate.WidthIncludingTrailingWhitespace, p.Skill?.WidthIncludingTrailingWhitespace ?? 0)));
            double y = top;
            for (int i = 0; i < lines.Count; i++)
            {
                if (fit == FigureFit.Joined) { _figures.Add(new(joined[i], new(at + 3, y))); y += FigRowH; }
                if (fit != FigureFit.Stacked) continue;
                _figures.Add(new(parts[i].Rate, new(at + 3, y)));
                y += FigRowH;
                if (parts[i].Skill is { } skill) { _figures.Add(new(skill, new(at + 3, y))); y += FigRowH; }
            }
        }
        double total = top, column = right + 6;
        foreach (int f in fights)
        {
            var line = PhaseView.Figure(c.Totals[f], PickOf(f), KeyName);
            _figures.Add(new(FigureText(line.Rate, f), new(column, total)));
            total += FigRowH;
            if (line.Skill is not { } skill) continue;
            _figures.Add(new(FigureText(skill, f), new(column, total)));
            total += FigRowH;
        }
    }

    double StripTop => HeadH + LegendH + StripH;

    void DrawFigures(DrawingContext dc, Brush fg)
    {
        if (!FiguresOn) return;
        LayFigures();
        Text(dc, "전체", new(LabelW + PlotW + 6, StripTop + 2 * PhaseRowH + 1), 10, fg, bold: true, opacity: 0.8, width: RightW - 6);
        foreach (var figure in _figures!) dc.DrawText(figure.Text, figure.At);
    }

    // One transparent button over each 구간's number and figures: the mouse and the keyboard open its card, and a screen
    // reader reads its figures out.
    void MakeSlotButtons()
    {
        int count = FiguresOn ? _comparison!.Slots.Count : 0;
        while (_slotButtons.Count > count)
        {
            RemoveVisualChild(_slotButtons[^1]);
            RemoveLogicalChild(_slotButtons[^1]);
            _slotButtons.RemoveAt(_slotButtons.Count - 1);
        }
        while (_slotButtons.Count < count)
        {
            int at = _slotButtons.Count;
            var button = new Button { Template = SlotTemplate, Cursor = Cursors.Hand };
            button.Click += (_, _) => OpenCard(at);
            button.GotKeyboardFocus += (_, _) => ShowSlot(at);
            _slotButtons.Add(button);
            AddVisualChild(button);
            AddLogicalChild(button);
        }
        for (int i = 0; i < count; i++)
        {
            var slot = _comparison!.Slots[i];
            System.Windows.Automation.AutomationProperties.SetName(_slotButtons[i], PhaseView.ReadOut(i + 1, StartOfSlot(slot),
                [.. PhaseView.FigureFights(_fights.Count).Select(f => (NameOfFight(f), LineOf(slot, f)))]));
        }
    }

    static readonly ControlTemplate SlotTemplate = MakeSlotTemplate();

    static ControlTemplate MakeSlotTemplate()
    {
        var area = new FrameworkElementFactory(typeof(System.Windows.Controls.Border));
        area.SetValue(System.Windows.Controls.Border.BackgroundProperty, Brushes.Transparent);
        return new ControlTemplate(typeof(Button)) { VisualTree = area };
    }

    protected override int VisualChildrenCount => _slotButtons.Count;
    protected override Visual GetVisualChild(int index) => _slotButtons[index];

    protected override Size ArrangeOverride(Size size)
    {
        (_figures, _arranging) = (null, size.Width);
        LayFigures();
        _arranging = double.NaN;
        for (int i = 0; i < _slotButtons.Count; i++)
            _slotButtons[i].Arrange(i < _slotRects.Count && !_slotRects[i].IsEmpty ? _slotRects[i] : new Rect(LabelW, StripTop, 0, 0));
        return size;
    }

    // The keyboard reached a 구간 zoomed or scrolled out of view: the same zoom, moved so it shows.
    void ShowSlot(int at)
    {
        if (_comparison is not { } c || at >= c.Slots.Count || at >= _slotRects.Count || !_slotRects[at].IsEmpty) return;
        double span = _window.Span, from = Math.Clamp(c.Slots[at].Start, 0, Math.Max(0, _length - span));
        Move(new TimeWindow(from, from + span));
    }

    string StartOfSlot(ComparedSlot slot) => _comparison is { } c ? PhaseView.StartOf(slot.Key, c) : PhaseView.StartOf(slot.Key);

    /// <summary>The card of 구간 <paramref name="at"/> (0-based): the opened fight, and the followed one when comparing.</summary>
    void OpenCard(int at)
    {
        if (_comparison is not { } c || at < 0 || at >= c.Slots.Count) return;
        var slot = c.Slots[at];
        var fights = PhaseView.FigureFights(_fights.Count);
        var rows = PhaseView.Card([.. fights.Select(f => slot.Fights[f])], [.. fights.Select(f => slot.States[f])],
            Followed is { } f ? slot.Diffs[f - 1] : null, KeyName, BuffShareShown);
        var fg = TextElement.GetForeground(this) ?? Brushes.Gray;
        PhaseCard.Open(this, _slotButtons.ElementAtOrDefault(at), $"구간 {at + 1} · {StartOfSlot(slot)}",
            [.. fights.Select(x => (NameOfFight(x), (Brush)Frozen(new SolidColorBrush(FightColour(x)))))], rows, fg, LeftOutVeil);
    }

    /// <summary>--phases-card=n: 구간 n's card, for shot.ps1.</summary>
    internal void DemoCard(int number) => Dispatcher.BeginInvoke(() => OpenCard(number - 1), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    /// <summary>--phases-zoom=from,to: the chart zoomed to these seconds, for shot.ps1.</summary>
    internal void DemoZoom(double from, double to) =>
        Dispatcher.BeginInvoke(() => Move(new TimeWindow(Math.Max(0, from), Math.Min(_length, to))), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
}
