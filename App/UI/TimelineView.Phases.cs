using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// 구간 비교 on the timeline (phase-timeline.plan.md, job 4): a strip under the regions with the cutscene pennants, the line marks and the
// phase numbers, and the split lines down the block. Everything comes from one PhaseScene (Core); this file only draws it and hit-tests it.
// A line's circle is also a toggle button on MarkLayer, so the keyboard and a screen reader reach it.
sealed partial class TimelineView
{
    PhaseScene? _phases;
    readonly List<(Rect Hit, PhaseLine? Line, string Tip)> _phaseHits = [];

    /// <summary>What 구간 비교 adds (null or off: the timeline looks as it did before).</summary>
    public PhaseScene? Phases
    {
        get => _phases;
        set
        {
            if (ReferenceEquals(_phases, value)) return;
            _phases = value;
            MakeSlotButtons();
            MakeMarks();
            InvalidateMeasure();
            InvalidateFigures();
        }
    }

    bool PhasesOn => _phases is { On: true };
    double PhaseRowH => 15 * _font;
    /// <summary>Three rows: the cutscene pennants, the line marks, the phase numbers.</summary>
    double PhaseH => PhasesOn ? (3 + (PhaseNote.Length > 0 ? 1 : 0)) * PhaseRowH + 2 + FiguresH : 0;

    /// <summary>The strip's note (no places); it has a row of its own under the numbers, so no mark or number can touch it.</summary>
    string PhaseNote => _phases is { On: true } s ? string.Join(" · ", new[] { s.NoPlaces ? "지역 기록 없음" : "" }.Where(t => t.Length > 0)) : "";

    /// <summary>The user's memos of the shown gate's lines, by line key; a mark's tooltip ends with its own.</summary>
    public IReadOnlyDictionary<string, string>? LineMemos { get; set; }

    /// <summary>A line's circle was pressed (click, Enter or Space): the line starts or stops splitting.</summary>
    public event Action<PhaseLine>? MarkClicked;

    /// <summary>The opened fight's gate, for a line's name; null where it is unknown.</summary>
    public RaidGate? PhaseGate { get; set; }

    /// <summary>The circles as toggle buttons, laid over the view by whoever places it (it takes no mouse: the view hit-tests).</summary>
    public Canvas MarkLayer { get; } = new() { IsHitTestVisible = false };

    readonly Dictionary<string, ToggleButton> _marks = [];
    string? _markFocus;   // the circle that keeps the keyboard focus through the redraw its own press caused
    bool _viewFocus;   // the same for the view, after a mouse press on a circle
    static readonly ControlTemplate MarkTemplate = MarkFace();

    static ControlTemplate MarkFace()
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        return new ControlTemplate(typeof(ToggleButton)) { VisualTree = face };
    }

    void MakeMarks()
    {
        MarkLayer.Children.Clear();
        _marks.Clear();
        if (_phases is not { On: true } scene) return;
        foreach (var l in scene.Lines.OrderBy(l => l.T))
        {
            if (_marks.ContainsKey(l.Key)) continue;
            var b = new ToggleButton { Template = MarkTemplate, IsChecked = l.Splits, Width = 0, Height = 0 };
            AutomationProperties.SetName(b, $"{(l.Line is { } n ? $"{n}줄" : "지역 변화")} 구간 나누기");
            AutomationProperties.SetHelpText(b, MarkTip(l, LineMemos?.GetValueOrDefault(l.Key)));
            void Pressed(object sender, RoutedEventArgs e)
            {
                var (mark, view) = (b.IsKeyboardFocused ? l.Key : null, IsKeyboardFocused);
                Dispatcher.BeginInvoke(() =>   // after the press: the redraw replaces this button
                {
                    (_markFocus, _viewFocus) = (mark, view);
                    MarkClicked?.Invoke(l);
                    (_markFocus, _viewFocus) = (null, false);   // nothing was redrawn: no later redraw takes the focus
                });
            }
            b.Checked += Pressed;
            b.Unchecked += Pressed;
            b.GotKeyboardFocus += (_, _) => ShowMark(l);
            b.PreviewKeyDown += (_, e) => MarkKey(l, e);
            _marks[l.Key] = b;
            MarkLayer.Children.Add(b);
        }
        if (_markFocus is { } key && _marks.TryGetValue(key, out var again))
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => again.Focus());
        else if (_viewFocus) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Focus());
    }

    // A circle focused while the zoom leaves it out: the window moves to it.
    void ShowMark(PhaseLine l)
    {
        double chart = _comparison is null ? _map.X(0, l.T) : l.T, span = _window.Span;
        if (chart >= _window.From && chart <= _window.To) return;
        double from = Math.Clamp(chart - span / 2, 0, Math.Max(0, _length - span));
        Move(new TimeWindow(from, from + span));
    }

    void PlaceMark(string key, Rect at)
    {
        if (!_marks.TryGetValue(key, out var b)) return;
        Canvas.SetLeft(b, at.X);
        Canvas.SetTop(b, at.Y);
        (b.Width, b.Height) = (at.Width, at.Height);
    }

    static readonly Color GameCut = Color.FromRgb(0x1A, 0xA3, 0xE8), AwakeCut = Color.FromRgb(0xE8, 0x26, 0x2B), UnknownCut = Color.FromRgb(0x8A, 0x8F, 0x99), StarGold = Color.FromRgb(0xFF, 0xD2, 0x3F);
    static readonly Pen FirstLinePen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255))), 1.2));   // a fresh bar, always a solid white line
    static readonly DashStyle LineDashed = Frozen(new DashStyle([4, 3], 0)), LineDotted = Frozen(new DashStyle([1, 3], 0));
    readonly Dictionary<(string, PhaseDash, double), Pen> _linePens = [];

    /// <summary>The line between two 원정대 bars: solid white while 구간 비교 is on, else the dashed phase line as before.</summary>
    Pen RegionLinePen => PhasesOn ? FirstLinePen : PhasePen;

    Pen LinePen(PhaseLine l)
    {
        if (_linePens.TryGetValue((l.Colour, l.Dash, l.Width), out var pen)) return pen;
        pen = Frozen(new Pen(Frozen(new SolidColorBrush(UiColor.Parse(l.Colour, Colors.Gray))), l.Width) { DashStyle = l.Dash switch { PhaseDash.Dashed => LineDashed, PhaseDash.Dotted => LineDotted, _ => DashStyles.Solid } });
        return _linePens[(l.Colour, l.Dash, l.Width)] = pen;
    }

    static string KindName(LineKind kind) => kind switch { LineKind.A => "맵 변화", LineKind.B => "컷신", LineKind.C => "기믹", _ => "" };

    const string MoveTip = "끌기 또는 ←/→: 이 전투를 보는 동안만 줄 옮기기", LineTip = "끌기: 이 전투를 보는 동안만 줄 옮기기";

    /// <summary>What the line's circle says when hovered.</summary>
    internal static string MarkTip(PhaseLine l, string? memo = null)
    {
        string name = l.Line is { } n ? $"{n}줄" : "지역 변화";
        string kind = KindName(l.Kind) is { Length: > 0 } k ? $" · {k}" : "";
        string why = l.Why is { } w ? "\n" + PhaseView.NoSplitText(w) : "";
        string alert = l.Line is null ? "" : $"\n줄 수 창 알림: {(l.Flash ? "켜짐" : "꺼짐")}";
        string move = (l.Movable ? "\n" + MoveTip : "") + (l.Saved is { } was ? $"\n{was}줄에서 {l.Line}줄로 옮겼습니다. 저장하지 않습니다." : "");
        return $"{name}{kind}\n클릭: 구간 나누기 {(l.Splits ? "끄기" : "켜기")}{move}{why}{alert}" + (memo is null ? "" : $"\n메모: {memo}");
    }

    // The strip: pennants on the first row, line marks on the second, phase numbers on the third; the split lines run down the whole block.
    void DrawPhases(DrawingContext dc, double y, double bottom, Brush fg)
    {
        _phaseHits.Clear();
        if (_phases is not { On: true } scene) return;
        double row = PhaseRowH, left = LabelW, right = LabelW + PlotW;
        Text(dc, "구간", new(0, y + 2 * row + 1), 10, fg, opacity: 0.7, width: LabelW - 4);
        dc.PushClip(new RectangleGeometry(new(left, y, PlotW, bottom - y)));
        var faint = Faint(fg, 0.65).Brush;

        foreach (var n in scene.Numbers)   // the numbers sit between the cuts
        {
            double x0 = Math.Max(left, XScene(n.From)), x1 = Math.Min(right, XScene(n.To));
            if (x1 - x0 < 11 * _font) continue;
            var text = Format(n.No.ToString(), 10 * _font, faint, true, 40);
            dc.DrawText(text, new((x0 + x1 - text.Width) / 2, y + 2 * row + 1));
        }
        foreach (var l in scene.Lines)
        {
            if (l is { Saved: not null, SavedAt: { } home } && XScene(home) is var hx && hx >= left && hx <= right) dc.DrawLine(SavedPen(l), new(hx, y + row), new(hx, bottom));
            double x = XScene(l.T);
            if (x < left - 1 || x > right + 1) { PlaceMark(l.Key, new(Math.Clamp(x, left, right), y + row, 0, 0)); continue; }
            if (l.Cuts) dc.DrawLine(l.Saved is null ? LinePen(l) : MovedPen(l), new(x, y + row), new(x, bottom));
            DrawMark(dc, l, x, y + row, row);
        }
        foreach (var t in scene.Tags) DrawPennant(dc, t, y, row);

        string note = PhaseNote;
        if (note.Length > 0)
        {
            var text = Format(note, 10 * _font, faint, false, PlotW * 0.6);
            double ny = y + 3 * row + 1;
            dc.DrawText(text, new(left + 4, ny));
            const string tip = "이 기록에는 지역 이름이 없습니다. 맵 변화 줄은 지역을 기다리지 않고 줄에서 자르고, 지역만으로 나누는 선은 그리지 않습니다.";
            _phaseHits.Add((new(left, ny - 1, text.WidthIncludingTrailingWhitespace + 8, row), null, tip));
        }
        dc.Pop();
    }

    // The scene's seconds: the chart's own where the fights are split on one axis, else the opened fight's.
    double XScene(double t) => _comparison is null ? X(0, t) : Xc(t);

    // The line's circle, filled while the line splits and hollow while it doesn't, then its number.
    void DrawMark(DrawingContext dc, PhaseLine l, double x, double y, double row)
    {
        double r = 3.5 * _font, cy = y + row / 2;
        var ink = l.Saved is null ? Frozen(new SolidColorBrush(UiColor.Parse(l.Colour, Colors.Gray))) : MovedInk;
        dc.DrawEllipse(l.Splits ? ink : Brushes.Transparent, new Pen(ink, 1.2), new(x, cy), r, r);
        string label = l.Line is { } n ? (l.Saved is { } was ? $"{was} → {n}" : n.ToString()) : "지역";
        var text = Format(label, 9 * _font, ink, l.Saved is not null, 90);
        double wide = text.WidthIncludingTrailingWhitespace;
        // A moved line's longer label goes left of its circle when the next line's circle is in its way.
        bool left = l.Saved is not null && _phases!.Lines.Any(o => XScene(o.T) is var ox && ox > x && ox < x + 2 * r + 4 + wide);
        dc.DrawText(text, new(left ? x - r - 2 - wide : x + r + 2, y + (row - text.Height) / 2));
        var hit = new Rect(left ? x - r - 4 - wide : x - r - 2, y, 2 * r + 6 + wide, row);
        _phaseHits.Add((hit, l, MarkTip(l, LineMemos?.GetValueOrDefault(l.Key))));
        PlaceMark(l.Key, hit);
    }

    PhaseComparison? _unrecordedOf;
    IReadOnlyList<GapSpan> _unrecorded = [];

    // A record that starts under a line: its lanes and clock row hatched up to that line, and an arrow where its own data begins,
    // with the words in the lanes (the clock row is too low for them).
    void DrawUnrecorded(DrawingContext dc, int f, double top, double height, bool words)
    {
        if (_comparison is not { } c || _phases is not { On: true } scene) return;
        if (!ReferenceEquals(c, _unrecordedOf)) (_unrecordedOf, _unrecorded) = (c, PhaseView.Unrecorded(c));
        var hatch = _lightBg ? LeftOutHatchLight : LeftOutHatchDark;
        foreach (var span in _unrecorded.Where(s => s.Fight == f))
        {
            double x0 = Math.Max(LabelW, Xc(span.From)), x1 = Math.Min(LabelW + PlotW, Xc(span.To));
            if (x1 > x0) dc.DrawRectangle(hatch, null, new Rect(x0, top, x1 - x0, height));
        }
        foreach (var late in scene.LateStarts.Where(s => s.Fight == f))
        {
            double x = Xc(late.T), cy = top + Math.Min(height, PhaseRowH) / 2;
            if (x < LabelW || x > LabelW + PlotW) continue;
            var ink = Frozen(new SolidColorBrush(FightColour(f)));
            var arrow = new StreamGeometry();
            using (var a = arrow.Open())
            {
                a.BeginFigure(new(x - 1, cy), true, true);
                a.PolyLineTo([new(x + 10, cy - 6), new(x + 10, cy + 6)], true, false);
            }
            arrow.Freeze();
            dc.DrawGeometry(ink, null, arrow);
            string says = PhaseGate is { } gate ? PhaseView.LateStartText(gate, late.Line) : $"{late.Line}줄 전은 기록 없음";
            var hit = new Rect(x - 1, cy - 8, 12, 16);
            if (words)
            {
                var text = Format(says, 10 * _font, ink, false, 200);
                var back = new Rect(x + 12, cy - text.Height / 2, text.WidthIncludingTrailingWhitespace + 6, text.Height);
                dc.DrawRectangle(LeftOutVeil, null, back);
                dc.DrawText(text, new(back.X + 3, back.Y));
                hit.Union(back);
            }
            _phaseHits.Add((hit, null, says));
        }
    }

    // A cutscene (record: 게임 blue, 초각성기 red with a star, 모름 grey): a pennant at its start, a thin band for how long; a 초각성기 a game
    // cutscene cut off is faded with a hollow star, left of the blue one.
    void DrawPennant(DrawingContext dc, CutsceneTag t, double y, double row)
    {
        double x = XScene(t.T);
        if (x < LabelW - 8 || x > LabelW + PlotW + 8) return;
        var colour = t.Kind switch { CutsceneKind.게임 => GameCut, CutsceneKind.초각성기 => AwakeCut, _ => UnknownCut };
        var brush = Frozen(new SolidColorBrush(colour) { Opacity = t.Faded ? 0.55 : 1 });
        double w = 12 * _font, h = 9 * _font, cx = t.Left ? x - w - 1 : x;
        double bandEnd = t.Faded ? x : XScene(t.T + t.Seconds);
        dc.DrawRectangle(brush, null, new Rect(x, y + row - 3, Math.Max(2, bandEnd - x), 3));
        var flag = new StreamGeometry();
        using (var c = flag.Open())
        {
            c.BeginFigure(new(cx - w / 2, y + 1), true, true);
            c.PolyLineTo([new(cx + w / 2, y + 1), new(cx + w / 2, y + 1 + h), new(cx, y + row - 4), new(cx - w / 2, y + 1 + h)], true, false);
        }
        flag.Freeze();
        dc.DrawGeometry(brush, null, flag);
        if (t.Kind == CutsceneKind.초각성기)
        {
            var star = Format("★", 8 * _font, t.Hollow ? Brushes.Transparent : Frozen(new SolidColorBrush(StarGold)), false, 20);
            var geometry = star.BuildGeometry(new(cx - star.Width / 2, y + 1));
            dc.DrawGeometry(t.Hollow ? null : Frozen(new SolidColorBrush(StarGold)), Frozen(new Pen(Frozen(new SolidColorBrush(StarGold)), 0.7)), geometry);
        }
        string tip = t.Tip + (t.Kind == CutsceneKind.게임 ? " HUD를 끄는 키를 눌러도 게임 컷신으로 읽습니다." : "");
        _phaseHits.Add((new(cx - w / 2, y, w + Math.Max(0, bandEnd - x), row), null, tip));
    }

    /// <summary>The line mark under <paramref name="at"/>, null where there is none.</summary>
    PhaseLine? MarkAt(Point at) => _phaseHits.LastOrDefault(h => h.Line is not null && h.Hit.Contains(at)).Line;

    string? PhaseTipAt(Point at) => _phaseHits.LastOrDefault(h => h.Hit.Contains(at)).Tip;

    // A left press on a circle presses its button; the focus stays on the view, whose keys zoom and move. True: the press was the circle's.
    bool PressMark(Point at)
    {
        if (MarkAt(at) is not { } mark || !_marks.ContainsKey(mark.Key)) return false;
        Press(mark);
        return true;
    }

    void Press(PhaseLine mark)
    {
        if (_marks.TryGetValue(mark.Key, out var b)) b.IsChecked = b.IsChecked != true;
    }
}
