using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>리소스 검사 (Phase 6): a button above the 표시 map; while it is on, each map box shows its CPU and a table under the map
/// shows the same, the app's GPU and the gaps between the game's captured frames. Measured only while the 표시 page shows; kept
/// on this PC, never sent or written to a record.</summary>
public sealed partial class SettingsWindow
{
    /// <summary>Hands the engine the frame-gap tracker (null: stop).</summary>
    public Action<Core.Domain.FrameGaps?>? WatchFrames { get; set; }

    bool _checkOn;
    ResourceMeter? _check;
    ResourceSample? _checkSample;
    bool _checkDemo;
    readonly StackPanel _checkTable = new() { Margin = new(0, Tokens.Space.Gap, 0, 0), Visibility = Visibility.Collapsed };
    readonly DispatcherTimer _checkTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly ResourceGraphView _graph = new() { Margin = new(0, Tokens.Space.Gap, 0, Tokens.Space.Block) };
    StackPanel? _graphControls;
    double _graphRange = ResourceHistory.Ranges[0];   // kept while the window is open, not saved
    bool _graphPerPart;
    ResourceHistory? _demoHistory;

    /// <summary>The graph's range (30초 / 1분 / 5분 / 10분) and CPU view (전체 / 부분별): made once, kept across refills.</summary>
    StackPanel GraphControls()
    {
        if (_graphControls is not null) return _graphControls;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, Tokens.Space.Block, 0, 0) };
        var toggle = (Style)FindResource(typeof(ToggleButton));
        RadioButton Choice(string text, string group, bool on, Action pick)
        {
            var b = new RadioButton { Content = text, GroupName = group, IsChecked = on, Style = toggle, Padding = new(Tokens.Space.Gap, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair), Margin = new(0, 0, Tokens.Space.Tight, 0) };
            b.Checked += (_, _) => { pick(); DrawGraph(); };
            return b;
        }
        foreach (double range in ResourceHistory.Ranges)
            row.Children.Add(Choice(range >= 60 ? Strings.T($"{range / 60:0}분", $"{range / 60:0}m") : Strings.T($"{range:0}초", $"{range:0}s"), "resRange", range == _graphRange, () => _graphRange = range));
        row.Children.Add(new Border { Width = Tokens.Space.Card });
        row.Children.Add(Choice(Strings.T("전체"), "resView", !_graphPerPart, () => _graphPerPart = false));
        row.Children.Add(Choice(Strings.T("부분별"), "resView", _graphPerPart, () => _graphPerPart = true));
        return _graphControls = row;
    }

    void DrawGraph() => _graph.Show(_check?.History ?? _demoHistory, _graphRange, _graphPerPart, _checkSample?.Report.Cores ?? Environment.ProcessorCount);

    /// <summary>The 리소스 검사 button, made with the map.</summary>
    ToggleButton CheckButton()
    {
        if (_checkTimer.Tag is null) { _checkTimer.Tag = true; _checkTimer.Tick += (_, _) => TakeCheck(); }
        var button = new ToggleButton { Content = Strings.T("리소스 검사"), Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight), Margin = new(Tokens.Space.Block, 0, 0, 0), IsChecked = _checkOn };
        button.Click += (_, _) =>
        {
            _checkOn = button.IsChecked == true;
            if (!_checkOn) _checkSample = null;
            CheckRun();
            Dispatcher.BeginInvoke(FillShow);   // the map is built with or without its CPU lines
        };
        return button;
    }

    /// <summary>Measuring runs only while the check is on and the 표시 page shows.</summary>
    void CheckRun()
    {
        bool run = _checkOn && _secShow.IsVisible && !_checkDemo;
        if (run && _check is null) { _check = new ResourceMeter(g => WatchFrames?.Invoke(g)); _checkTimer.Start(); }
        else if (!run && _check is not null) { _checkTimer.Stop(); _check.Dispose(); _check = null; }
    }

    void TakeCheck()
    {
        if (_check is null) return;
        _checkSample = _check.Sample();
        ShowCheck();
    }

    /// <summary>The map's CPU lines and the table from the latest sample (also after the page was refilled).</summary>
    void ShowCheck()
    {
        _checkTable.Visibility = _checkOn ? Visibility.Visible : Visibility.Collapsed;
        _checkTable.Children.Clear();
        if (!_checkOn) return;
        var note = (string text, double opacity) => opacity < 1 ? UiBuild.Muted(new TextBlock { Text = text, FontSize = Tokens.Font.Hint, TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair) }) : new TextBlock { Text = text, FontSize = Tokens.Font.Hint, TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair) };
        if (_checkSample is not { } sample)
        {
            _checkTable.Children.Add(note(Strings.T("재는 중입니다. 2초마다 갱신됩니다.", "Measuring… updates every 2s."), 0.8));
            return;
        }
        var cores = sample.Report.Cores;
        string Value(ResourceRow r) => !r.Ran ? Strings.T(NotRun, "Not run") : (r.Approx ? "≤ " : "") + ResourceCheck.Label(r.Percent, cores) + Strings.T(" · 실행 중 평균", " · active avg");
        _map?.SetResources(sample.Report.Rows.ToDictionary(r => r.Id, Value));
        // Boxes over their own active time (user, 2026-11-18), the shared rows and the total over the whole check.
        string cpuSummary = ResourceCheck.Label(sample.Report.Total, cores);
        string gpuSummary = sample.Gpu is { } gpu ? $", GPU {gpu:0.0}%." : Strings.T(", GPU 측정할 수 없음.", ", GPU unavailable.");
        _checkTable.Children.Add(note(Strings.T($"CPU 값은 기능 박스마다 표시합니다. 앱 전체 CPU {cpuSummary}{gpuSummary}", $"Per-feature CPU is shown on each box. App total CPU {cpuSummary}{gpuSummary}"), 1));
        _checkTable.Children.Add(GraphControls());
        _checkTable.Children.Add(_graph);
        _checkTable.Children.Add(note(Strings.T("그래프는 2초마다 그동안 쓴 CPU를 찍습니다. 기능 박스의 값은 그 기능이 돈 시간 기준이라 그래프보다 높을 수 있습니다.", "The graph plots CPU used every 2s. Per-box values are active-time averages and may be higher than the graph."), 0.7));
        DrawGraph();
        var gaps = sample.Gaps;
        if (gaps.Top.Count == 0)
        {
            _checkTable.Children.Add(note(Strings.T("프레임 지연 현상 관찰 결과: 없음.", "Observed frame delays: none."), 1));
            return;
        }
        _checkTable.Children.Add(new TextBlock { Text = Strings.T($"프레임 지연 현상 관찰 결과 (상위 {gaps.Top.Count}건, 앱 처리 평균 {gaps.AverageAppMs:0} ms)", $"Observed frame delays (top {gaps.Top.Count}, app avg {gaps.AverageAppMs:0} ms)"), FontWeight = FontWeights.SemiBold, Margin = new(0, Tokens.Space.Tight, 0, Tokens.Space.Hair) });
        for (int i = 0; i < gaps.Top.Count; i++)
        {
            var g = gaps.Top[i];
            string did = g.Parts.Count == 0 ? Strings.T("없음", "none") : string.Join(", ", g.Parts.Select(p => $"{Strings.T(p.Part)} {p.Ms:0} ms"));
            _checkTable.Children.Add(note(Strings.T($"{i + 1}: {g.Gap.TotalMilliseconds:0} ms, 앱이 처리한 것: {did}", $"{i + 1}: {g.Gap.TotalMilliseconds:0} ms, app work: {did}"), 1));
        }
        _checkTable.Children.Add(note(Strings.T("프레임 드랍 중 앱이 실제 한 결과값을 표시합니다.", "Shows actual app work recorded during frame drops."), 0.7));
    }

    const string NotRun = "실행 안 됨";   // a box that never ran while the check was on, not 0%

    /// <summary>--demo --map-hover-test: logs what hovering over the map's boxes costs ([map] line in the trace).</summary>
    internal void DemoHoverTest() => Dispatcher.BeginInvoke(() => _map?.HoverCost(), DispatcherPriority.ApplicationIdle);

    /// <summary>--demo --resources: the check on with realistic 5-minute raid figures (the demo has no engine).</summary>
    internal void DemoResources(bool perPart = false)
    {
        (_checkOn, _checkDemo, _graphPerPart, _graphRange) = (true, true, perPart, perPart ? 300 : _graphRange);
        // Realistic 12-thread raid averages (~2.1% total CPU = ~25% of 1 core, ~1.9% GPU)
        var parts = new Dictionary<string, double>
        {
            ["화면 캡처 (새 프레임 대기 포함)" + ResourceCheck.CpuTag] = 7.4, ["스킬 쿨다운" + ResourceCheck.CpuTag] = 5.8,
            ["버프" + ResourceCheck.CpuTag] = 2.9, ["그리기: 스킬 창" + ResourceCheck.CpuTag] = 2.4,
            ["DPS 미터기 (보스 HP · 전분)" + ResourceCheck.CpuTag] = 2.1, ["암수" + ResourceCheck.CpuTag] = 1.4,
            ["각성기 표시" + ResourceCheck.CpuTag] = 0.5, ["Live" + ResourceCheck.CpuTag] = 0.4,
            ["던전 이름 (Windows OCR)"] = 0.3, ["지도 선 강조" + ResourceCheck.CpuTag] = 0.1,
        };
        var gaps = new Core.Domain.FrameGaps();
        gaps.Add(TimeSpan.FromSeconds(1), new Dictionary<string, double>());
        gaps.Add(TimeSpan.FromSeconds(1.18), new Dictionary<string, double> { ["스킬 쿨다운"] = 8, ["암수"] = 11, ["화면 캡처 (새 프레임 대기 포함)"] = 142 });
        gaps.Add(TimeSpan.FromSeconds(1.29), new Dictionary<string, double> { ["버프"] = 3 });
        var active = new Dictionary<string, double> { ["skill"] = 100, ["buff"] = 100, ["amsu"] = 35, ["meter"] = 45, ["skillview"] = 100, ["dungeon"] = 10, ["live"] = 100, ["map"] = 100 };
        _checkSample = new ResourceSample(ResourceCheck.Build(parts, 25.2, 100, 12, active), 1.9, gaps.Summary(), 100);
        _demoHistory = DemoHistory(parts);
        FillShow();
        Dispatcher.BeginInvoke(() => _checkTable.BringIntoView(), DispatcherPriority.ApplicationIdle);   // under the map: scroll to it for a screenshot
    }

    /// <summary>The demo's graph: 5 minutes of realistic raid load (prep, combat jitter, wipe dip, burst spikes) with deterministic noise.</summary>
    static ResourceHistory DemoHistory(IReadOnlyDictionary<string, double> parts)
    {
        var history = new ResourceHistory();
        var totals = parts.Keys.ToDictionary(k => k, _ => 0.0);
        var rng = new Random(20261209);
        double cpu = 0;
        double smooth = 1.0, gpuSmooth = 1.9;
        for (int t = 0; t <= 300; t += 2)
        {
            // Phase envelope: prep (0..32s), active combat (32..164s), brief reset/cutscene (164..196s), second pull (196..300s)
            double phase = t < 32 ? 0.55 : t < 164 ? 1.02 : t < 196 ? 0.62 : 1.08;
            double jitter = (rng.NextDouble() - 0.5) * 0.24;
            double spike = (t is 68 or 132 or 224 or 276) ? 0.35 : 0.0;   // occasional OCR / phase transition reads
            smooth = smooth * 0.55 + (phase + jitter + spike) * 0.45;
            double load = Math.Clamp(smooth, 0.35, 1.65);

            double stepSum = 0;
            foreach (var (k, v) in parts)
            {
                double partJitter = 1.0 + (rng.NextDouble() - 0.5) * 0.18;
                double inc = v / 100.0 * 2.0 * load * partJitter;
                totals[k] += inc;
                stepSum += inc;
            }
            // Add small unattributed runtime overhead (~10%) so stacked parts add cleanly into total
            cpu += stepSum * 1.08;
            double gpuTarget = (t < 32 || t is >= 164 and < 196 ? 1.3 : 2.05) + (rng.NextDouble() - 0.5) * 0.45;
            gpuSmooth = gpuSmooth * 0.5 + gpuTarget * 0.5;
            history.Add(t, totals, cpu, 12, Math.Clamp(gpuSmooth, 0.8, 3.2));
        }
        return history;
    }
}
