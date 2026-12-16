using System.Windows;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// Several fights on one chart (plan job 6): where each one's seconds sit (ChartMap), the hatched gaps a faster one leaves, a
// clock per fight and the end flags. The maths and the words come from Core (PhaseCompare, PhaseView); this file only draws.
sealed partial class TimelineView
{
    ChartMap _map = ChartMap.Offsets([]);
    PhaseComparison? _comparison;
    IReadOnlyList<GapSpan> _gaps = [];

    /// <summary>The fights split at the gate's lines, on the chart's own axis; null where the gate has none (the chart is then
    /// lined up by 비교 맞추기).</summary>
    public PhaseComparison? Comparison
    {
        get => _comparison;
        set
        {
            _comparison = value;
            _gaps = value is null ? [] : PhaseView.Gaps(value);
            MakeSlotButtons();
            InvalidateFigures();
        }
    }

    bool Comparing => _fights.Count > 1;
    /// <summary>The fight whose lanes and figures show beside the opened one's: the one pressed last.</summary>
    int? Followed => PhaseView.Followed(_fights.Count);
    double ClockRowH => 16 * _font;
    bool ClockRestarts => PhasesOn && _comparison?.ClockPerPhase == true;

    /// <summary>The clock of fight <paramref name="f"/> at <paramref name="chart"/>, as its clock row reads.</summary>
    string ClockAt(int f, double chart) => _comparison is { } c ? PhaseView.HoverClock(c.Axis.At(f, chart, ClockRestarts))
        : _map.TimeAt(f, chart) is { } t ? Clock(t) : "–";

    // The hatched stretch after a fight finished a 구간, on its lanes and its clock row; the row says by how much.
    void DrawGaps(DrawingContext dc, int f, double top, double height)
    {
        var hatch = _lightBg ? LeftOutHatchLight : LeftOutHatchDark;
        foreach (var gap in _gaps.Where(g => g.Fight == f))
        {
            double x0 = Math.Max(LabelW, Xc(gap.From)), x1 = Math.Min(LabelW + PlotW, Xc(gap.To));
            if (x1 <= x0) continue;
            dc.DrawRectangle(hatch, null, new Rect(x0, top, x1 - x0, height));
            if (height > ClockRowH) continue;   // the lanes: the hatch only
            var text = Format(PhaseView.GapText(gap.To - gap.From), 10 * _font, Frozen(new SolidColorBrush(FightColour(f))), false, 200);
            if (text.WidthIncludingTrailingWhitespace + 8 <= x1 - x0) dc.DrawText(text, new(x1 - text.WidthIncludingTrailingWhitespace - 4, top + 1));
        }
    }

    // Where each fight ended, with its whole time: a dashed line down the curves and a flag, one row per fight.
    void DrawEndFlags(DrawingContext dc, double y, Brush fg)
    {
        if (!Comparing) return;
        double right = LabelW + PlotW;
        for (int f = 0; f < _fights.Count; f++)
        {
            var r = _fights[f].Record;
            double x = XEnd(f, r.Duration), top = y + (16 + f * 19) * _font;
            if (x < LabelW - 1 || x > right + 1) continue;
            var ink = Frozen(new SolidColorBrush(FightColour(f)));
            var text = Format(PhaseView.EndFlag(r.Cleared, r.Duration), 11 * _font, TipText, true, 240 * _font);
            double w = text.WidthIncludingTrailingWhitespace + 10, h = text.Height + 2;
            dc.DrawLine(new Pen(ink, 1.2) { DashStyle = Dashed }, new(x, top), new(x, y + _curveH));
            double left = x + w > right ? x - w : x;
            dc.DrawRoundedRectangle(TipBack, new Pen(ink, 1.4), new Rect(left, top, w, h), 3, 3);
            dc.DrawText(text, new(left + 5, top + 1));
        }
    }
}
