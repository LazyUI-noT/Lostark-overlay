using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// 구간 비교 on the timeline (phase-timeline.plan.md, job 4): a strip under the regions with the cutscene pennants, the line marks and the
// phase numbers, and the tier lines down the block. Everything comes from one PhaseScene (Core); this file only draws it and hit-tests it.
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
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    bool PhasesOn => _phases is { On: true };
    double PhaseRowH => 15 * _font;
    /// <summary>Three rows: the cutscene pennants, the line marks, the phase numbers.</summary>
    double PhaseH => PhasesOn ? (3 + (PhaseNote.Length > 0 ? 1 : 0)) * PhaseRowH + 2 : 0;

    /// <summary>The strip's note (no places, aligned fights); it has a row of its own under the numbers, so no mark or number can touch it.</summary>
    string PhaseNote => _phases is { On: true } s ? string.Join(" · ", new[] { s.NoPlaces ? "지역 기록 없음" : "", s.Aligned ? "구간 맞춤: 시간은 느린 쪽 기준" : "" }.Where(t => t.Length > 0)) : "";

    /// <summary>A click on a line mark: its tier menu (T1–T3 lines only), at the mouse.</summary>
    public event Action<PhaseLine>? MarkClicked;

    /// <summary>A right click on a line mark: the 줄 수 창 alert at that line, on or off.</summary>
    public event Action<PhaseLine>? MarkFlashed;

    static readonly Color GameCut = Color.FromRgb(0x1A, 0xA3, 0xE8), AwakeCut = Color.FromRgb(0xE8, 0x26, 0x2B), UnknownCut = Color.FromRgb(0x8A, 0x8F, 0x99), StarGold = Color.FromRgb(0xFF, 0xD2, 0x3F);
    static readonly Brush FlashOn = Frozen(new SolidColorBrush(Colors.White)), FlashOff = Frozen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)));
    static readonly Pen FirstLinePen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255))), 1.2));   // T0: a fresh bar, always a solid white line
    static readonly DashStyle TierDashed = Frozen(new DashStyle([4, 3], 0)), TierDotted = Frozen(new DashStyle([1, 3], 0));
    readonly Dictionary<(string, PhaseDash, double), Pen> _tierPens = [];

    /// <summary>The line between two 원정대 bars (T0): solid white while 구간 비교 is on, else the dashed phase line as before.</summary>
    Pen RegionLinePen => PhasesOn ? FirstLinePen : PhasePen;

    Pen TierPen(PhaseLine l)
    {
        if (_tierPens.TryGetValue((l.Colour, l.Dash, l.Width), out var pen)) return pen;
        pen = Frozen(new Pen(Frozen(new SolidColorBrush(UiColor.Parse(l.Colour, Colors.Gray))), l.Width) { DashStyle = l.Dash switch { PhaseDash.Dashed => TierDashed, PhaseDash.Dotted => TierDotted, _ => DashStyles.Solid } });
        return _tierPens[(l.Colour, l.Dash, l.Width)] = pen;
    }

    static string KindName(LineKind kind) => kind switch { LineKind.A => "맵 변화", LineKind.B => "컷신", LineKind.C => "기믹", _ => "" };

    /// <summary>What the line mark says when hovered.</summary>
    internal static string MarkTip(PhaseLine l)
    {
        string name = l.Line is { } n ? $"{n}줄" : "지역 변화";
        string kind = KindName(l.Kind) is { Length: > 0 } k ? $" · {k}" : "";
        string tier = l.Event ? "T4 · 이벤트 표시, 구간을 나누지 않습니다" : $"T{l.Tier}{(l.Edited ? " (바꿈)" : "")}";
        string alert = l.Line is null ? "" : $" 오른쪽 클릭: 줄 수 창 알림 {(l.Flash ? "끄기" : "켜기")} (지금 {(l.Flash ? "켜짐" : "꺼짐")}).";
        string click = l.Event ? "" : " 클릭: 단계를 바꿉니다.";
        return $"{name}{kind} · {tier}.{click}{alert}";
    }

    // The strip: pennants on the first row, line marks on the second, phase numbers on the third; the tier lines run down the whole block.
    void DrawPhases(DrawingContext dc, double offset, double y, double bottom, Brush fg)
    {
        _phaseHits.Clear();
        if (_phases is not { On: true } scene) return;
        double row = PhaseRowH, left = LabelW, right = LabelW + PlotW;
        Text(dc, "구간", new(0, y + 2 * row + 1), 10, fg, opacity: 0.7, width: LabelW - 4);
        dc.PushClip(new RectangleGeometry(new(left, y, PlotW, bottom - y)));
        var faint = Faint(fg, 0.65).Brush;

        foreach (var n in scene.Numbers)   // the numbers sit between the cuts
        {
            double x0 = Math.Max(left, X(n.From, offset)), x1 = Math.Min(right, X(n.To, offset));
            if (x1 - x0 < 11 * _font) continue;
            var text = Format(n.No.ToString(), 10 * _font, faint, true, 40);
            dc.DrawText(text, new((x0 + x1 - text.Width) / 2, y + 2 * row + 1));
        }
        foreach (var l in scene.Lines)
        {
            double x = X(l.T, offset);
            if (x < left - 1 || x > right + 1) continue;
            if (!l.Event) dc.DrawLine(TierPen(l), new(x, y + row), new(x, bottom));
            else dc.DrawLine(TierPen(l), new(x, y + row), new(x, y + 2 * row));   // T4: a small event mark, no line down the block
            DrawMark(dc, l, x, y + row, row);
        }
        foreach (var t in scene.Tags) DrawPennant(dc, t, offset, y, row);

        string note = PhaseNote;
        if (note.Length > 0)
        {
            var text = Format(note, 10 * _font, faint, false, PlotW * 0.6);
            double ny = y + 3 * row + 1;
            dc.DrawText(text, new(left + 4, ny));
            string tip = (scene.NoPlaces ? "이 기록에는 지역 이름이 없습니다. 맵 변화 줄은 지역을 기다리지 않고 줄에서 자르고, 지역만으로 나누는 선은 그리지 않습니다. " : "")
                + (scene.Aligned ? "같은 관문의 두 전투를 구간끼리 맞췄습니다. 두 전투 모두 느린 쪽 구간 너비로 그리므로 시간 눈금은 느린 쪽 시간입니다." : "");
            _phaseHits.Add((new(left, ny - 1, text.WidthIncludingTrailingWhitespace + 8, row), null, tip.Trim()));
        }
        dc.Pop();
    }

    // The line's mark: a dot, white while the 줄 수 창 flashes at it and dimmed when not, then its number.
    void DrawMark(DrawingContext dc, PhaseLine l, double x, double y, double row)
    {
        double r = 3.5 * _font, cy = y + row / 2;
        var ink = Frozen(new SolidColorBrush(UiColor.Parse(l.Colour, Colors.Gray)));
        dc.DrawEllipse(l.Line is null ? ink : l.Flash ? FlashOn : FlashOff, new Pen(ink, 1), new(x, cy), r, r);
        string label = l.Line is { } n ? n.ToString() : "지역";
        var text = Format(label, 9 * _font, ink, false, 60);
        dc.DrawText(text, new(x + r + 2, y + (row - text.Height) / 2));
        _phaseHits.Add((new(x - r - 2, y, 2 * r + 6 + text.WidthIncludingTrailingWhitespace, row), l, MarkTip(l)));
    }

    // A cutscene (record: 게임 blue, 초각성기 red with a star, 모름 grey): a pennant at its start, a thin band for how long; a 초각성기 a game
    // cutscene cut off is faded with a hollow star, left of the blue one.
    void DrawPennant(DrawingContext dc, CutsceneTag t, double offset, double y, double row)
    {
        double x = X(t.T, offset);
        if (x < LabelW - 8 || x > LabelW + PlotW + 8) return;
        var colour = t.Kind switch { CutsceneKind.게임 => GameCut, CutsceneKind.초각성기 => AwakeCut, _ => UnknownCut };
        var brush = Frozen(new SolidColorBrush(colour) { Opacity = t.Faded ? 0.55 : 1 });
        double w = 12 * _font, h = 9 * _font, cx = t.Left ? x - w - 1 : x;
        double bandEnd = t.Faded ? x : X(t.T + t.Seconds, offset);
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

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (MarkAt(e.GetPosition(this)) is not { Line: not null } mark) return;
        e.Handled = true;
        MarkFlashed?.Invoke(mark);
    }

    // A left press on a mark: its tier menu (a T4 mark has none: its tier is fixed). True: the press was the mark's.
    bool PressMark(Point at)
    {
        if (MarkAt(at) is not { } mark) return false;
        if (!mark.Event) MarkClicked?.Invoke(mark);
        return true;
    }
}
