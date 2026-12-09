using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>리소스 검사's graphs (user, 2026-12-06): CPU (전체: one line; 부분별: the busiest rows stacked) over the chosen range, and
/// the GPU in its own chart under it on the same time axis. CPU in % of one core, as the table. Draws what <see cref="Show"/> gave.</summary>
sealed class ResourceGraphView : FrameworkElement
{
    const double ChartH = 120, GapH = 28, AxisH = 16, LeftW = 44, LegendH = 26, MaxBands = 6;

    // Distinct on a dark and a light page; the last is 그 밖.
    static readonly Color[] BandColours =
    [
        Color.FromRgb(0x4C, 0x9A, 0xFF), Color.FromRgb(0xF2, 0x9D, 0x38), Color.FromRgb(0x3F, 0xB9, 0x8A),
        Color.FromRgb(0xD9, 0x5D, 0x8C), Color.FromRgb(0x9B, 0x7B, 0xE0), Color.FromRgb(0xC9, 0xB0, 0x3A),
    ];
    static readonly Color RestColour = Color.FromRgb(0x8A, 0x8A, 0x8A), TotalColour = Color.FromRgb(0x4C, 0x9A, 0xFF), GpuColour = Color.FromRgb(0x3F, 0xB9, 0x8A);

    IReadOnlyList<ResourcePoint> _points = [];
    IReadOnlyList<ResourceBand> _bands = [];
    double _range = ResourceHistory.Ranges[0];
    bool _perPart;
    int _cores = 1;

    public ResourceGraphView() => Height = LegendH + ChartH + GapH + LegendH + ChartH + AxisH;

    /// <summary>The points of the range, and the bands when 부분별 is on.</summary>
    public void Show(ResourceHistory? history, double range, bool perPart, int cores)
    {
        (_range, _perPart, _cores) = (range, perPart, Math.Max(1, cores));
        _points = history?.In(range) ?? [];
        _bands = perPart && history is not null ? history.Bands(_points, (int)MaxBands) : [];
        InvalidateVisual();
    }

    Brush Ink => TextElement.GetForeground(this) ?? Brushes.Gray;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        if (w < LeftW + 40) return;
        var ink = Ink;
        double top = 0;
        double cpuTop = TopOf(_points.Select(p => _perPart ? _bands.Sum(b => ResourceHistory.ValueOf(p, b, _bands)) : p.Total));
        DrawLegend(dc, top, Strings.T($"CPU (코어 1개 기준, {_cores}코어)", $"CPU (1 core = 100%, {_cores} cores)"),
            _perPart ? [.. _bands.Select((b, i) => (Strings.T(b.Title), ColourOf(b, i)))] : [(Strings.T("앱 전체", "App Total"), TotalColour)], ink);
        top += LegendH;
        var cpu = new Rect(LeftW, top, w - LeftW, ChartH);
        DrawFrame(dc, cpu, cpuTop, ink);
        if (_perPart) DrawStack(dc, cpu, cpuTop);
        else DrawLine(dc, cpu, cpuTop, [.. _points.Select(p => (p.T, (double?)p.Total))], TotalColour);
        top += ChartH + GapH;

        var gpuValues = _points.Select(p => p.Gpu).ToList();
        bool gpuRead = gpuValues.Any(g => g is not null);
        DrawLegend(dc, top, "GPU", [(Strings.T("앱 GPU", "App GPU"), GpuColour)], ink);
        top += LegendH;
        var gpu = new Rect(LeftW, top, w - LeftW, ChartH);
        double gpuTop = TopOf(gpuValues.OfType<double>());
        DrawFrame(dc, gpu, gpuTop, ink);
        if (gpuRead) DrawLine(dc, gpu, gpuTop, [.. _points.Select(p => (p.T, p.Gpu))], GpuColour);
        else Centred(dc, gpu, Strings.T("GPU를 측정할 수 없습니다.", "GPU measurement unavailable."), ink);
        DrawAxis(dc, gpu.Bottom, ink);
        if (_points.Count < 2) { Centred(dc, cpu, Strings.T("재는 중입니다. 2초마다 점을 찍습니다.", "Measuring… plotting every 2s."), ink); }
    }

    Color ColourOf(ResourceBand b, int i) => b.Id == ResourceHistory.Rest ? RestColour : BandColours[i % BandColours.Length];

    /// <summary>A round top just above the highest value (1, 1.5, 2, 2.5, 3, 4, 5, 6, 8 × 10ⁿ, at least 1%): the line fills most of the
    /// chart (user, 2026-12-08: the GPU chart was about 70% empty).</summary>
    static double TopOf(IEnumerable<double> values) => ResourceHistory.NiceTop(values.DefaultIfEmpty(0).Max());

    double XOf(Rect area, double t) => area.Right - (_points.Count == 0 ? 0 : (_points[^1].T - t) / _range * area.Width);

    static double YOf(Rect area, double v, double top) => area.Bottom - Math.Clamp(v / top, 0, 1) * area.Height;

    void DrawFrame(DrawingContext dc, Rect area, double top, Brush ink)
    {
        var grid = new Pen(Faint(ink, 0.15), 1);
        for (int k = 0; k <= 2; k++)
        {
            double v = top * k / 2, y = YOf(area, v, top);
            dc.DrawLine(grid, new(area.Left, y), new(area.Right, y));
            var label = Format($"{v:0.#}%", 11, Faint(ink, 0.7));
            dc.DrawText(label, new(area.Left - 6 - label.Width, y - label.Height / 2));
        }
    }

    void DrawAxis(DrawingContext dc, double y, Brush ink)
    {
        var area = new Rect(LeftW, y, ActualWidth - LeftW, AxisH);
        for (int k = 0; k <= 4; k++)
        {
            double ago = _range * (4 - k) / 4;
            var label = Format(ago == 0 ? Strings.T("지금", "Now") : Ago(ago), 11, Faint(ink, 0.7));
            double x = area.Left + area.Width * k / 4 - label.Width * k / 4;
            dc.DrawText(label, new(x, y + 2));
        }
    }

    static string Ago(double s) => s >= 60 ? Strings.T($"-{s / 60:0.#}분", $"-{s / 60:0.#}m") : Strings.T($"-{s:0}초", $"-{s:0}s");

    void DrawLine(DrawingContext dc, Rect area, double top, IReadOnlyList<(double T, double? V)> values, Color colour)
    {
        dc.PushClip(new RectangleGeometry(area));
        var pen = new Pen(new SolidColorBrush(colour), 1.5) { LineJoin = PenLineJoin.Round };
        var run = new List<Point>();
        void Flush()
        {
            if (run.Count >= 2) dc.DrawGeometry(null, pen, Poly(run, false));
            else if (run.Count == 1) dc.DrawEllipse(pen.Brush, null, run[0], 2, 2);
            run.Clear();
        }
        foreach (var (t, v) in values)
        {
            if (v is not { } value) { Flush(); continue; }
            run.Add(new(XOf(area, t), YOf(area, value, top)));
        }
        Flush();
        dc.Pop();
    }

    void DrawStack(DrawingContext dc, Rect area, double top)
    {
        if (_points.Count < 2) return;
        dc.PushClip(new RectangleGeometry(area));
        var below = _points.Select(_ => 0.0).ToArray();
        for (int i = 0; i < _bands.Count; i++)
        {
            var band = _bands[i];
            var above = _points.Select((p, k) => below[k] + ResourceHistory.ValueOf(p, band, _bands)).ToArray();
            var outline = _points.Select((p, k) => new Point(XOf(area, p.T), YOf(area, above[k], top)))
                .Concat(_points.Select((p, k) => new Point(XOf(area, p.T), YOf(area, below[k], top))).Reverse()).ToList();
            var colour = ColourOf(band, i);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0xB0, colour.R, colour.G, colour.B)), null, Poly(outline, true));
            below = above;
        }
        dc.Pop();
    }

    static StreamGeometry Poly(IReadOnlyList<Point> points, bool closed)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(points[0], closed, closed);
            c.PolyLineTo([.. points.Skip(1)], true, true);
        }
        g.Freeze();
        return g;
    }

    void DrawLegend(DrawingContext dc, double y, string title, IReadOnlyList<(string Name, Color Colour)> items, Brush ink)
    {
        var head = Format(title, 12, ink, bold: true);
        dc.DrawText(head, new(0, y));
        double x = head.Width + 14;
        foreach (var (name, colour) in items)
        {
            var text = Format(name, 11, Faint(ink, 0.85));
            if (x + 12 + text.Width > ActualWidth) break;
            dc.DrawRectangle(new SolidColorBrush(colour), null, new Rect(x, y + 5, 8, 8));
            dc.DrawText(text, new(x + 11, y + 1));
            x += 11 + text.Width + 12;
        }
    }

    void Centred(DrawingContext dc, Rect area, string text, Brush ink)
    {
        var f = Format(text, 12, Faint(ink, 0.7));
        dc.DrawText(f, new(area.Left + (area.Width - f.Width) / 2, area.Top + (area.Height - f.Height) / 2));
    }

    static Brush Faint(Brush ink, double opacity)
    {
        var b = ink.CloneCurrentValue();
        b.Opacity = opacity;
        b.Freeze();
        return b;
    }

    FormattedText Format(string text, double size, Brush brush, bool bold = false) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
