using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.OverGame;

namespace GaugeOverlay.App.UI;

/// <summary>시작하기 over the game (auto-fit.plan.md, phase 4; <see cref="SetupGuide"/>): the list of steps, click-through, under a small
/// bar that takes clicks (the current step's buttons and ✕) without taking the keyboard from the game. Window and colours: <see cref="OverGame"/>.</summary>
sealed class SetupGuideWindow
{
    const double ListWidth = 360, Pad = 14;
    readonly Window _list, _bar;
    readonly StackPanel _rows = new() { Margin = new(Pad, Pad - 2, Pad, Pad) };
    readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _title = new() { Foreground = Ink, FontSize = Tokens.Font.Body, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly ScaleTransform _listScale = new(), _barScale = new();
    readonly FrameworkElement _listRoot, _barRoot;
    readonly WindowFade _listFade, _barFade;
    IReadOnlyList<GuideRow> _shownRows = [];
    PixelRect? _at;
    bool _shown, _fresh = true;

    /// <summary>A button of the bar.</summary>
    public event Action<GuideAction, GuideStep>? Chosen;
    public event Action? CloseRequested;

    /// <param name="capturable">--demo: screenshots may see it.</param>
    public SetupGuideWindow(Settings settings, bool capturable = false)
    {
        _listRoot = new Border { Background = Plate, Width = ListWidth, Child = _rows, LayoutTransform = _listScale };
        _barRoot = new Border { Background = BarPlate, Width = ListWidth, Child = Bar(), LayoutTransform = _barScale };
        (_list, _bar) = (Make("GaugeOverlay 안내 목록", _listRoot, clicks: false, capturable), Make("GaugeOverlay 시작하기", _barRoot, clicks: true, capturable));
        _listFade = new WindowFade(_list, _listRoot, settings, _list.Show, _list.Hide);
        _barFade = new WindowFade(_bar, _barRoot, settings, _bar.Show, _bar.Hide);
    }

    internal nint DemoHandle => new WindowInteropHelper(_list).Handle;
    internal double? DemoOpacity => _list.IsVisible ? _list.Opacity : null;

    UIElement Bar()
    {
        var close = FlatButton("✕", "튜토리얼 닫기 (트레이 메뉴 → 튜토리얼 시작하기에서 다시 엽니다)");
        System.Windows.Automation.AutomationProperties.SetName(close, "시작하기 닫기");
        close.Click += (_, _) => CloseRequested?.Invoke();
        var bar = new DockPanel { Margin = new(Pad, 6, 6, 6) };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(_buttons, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(_buttons);
        bar.Children.Add(_title);
        return bar;
    }

    static string Label(GuideAction action) => action switch
    {
        GuideAction.AutoFit => FitList.AutoFit,
        GuideAction.OpenApi => "로아 API 열기",
        GuideAction.OpenSizes => "인게임 설정 열기",
        _ => "건너뛰기",
    };

    /// <summary>Shows <paramref name="rows"/>: the list only when one changed.</summary>
    public void Set(IReadOnlyList<GuideRow> rows)
    {
        if (rows.SequenceEqual(_shownRows)) return;
        _shownRows = rows;
        var current = SetupGuide.Current(rows);
        int done = rows.Count(r => r.Mark == GuideMark.Done);
        _title.Text = current is null ? "시작하기 완료" : $"시작하기 {done}/{rows.Count}";
        _rows.Children.Clear();
        foreach (var row in rows) _rows.Children.Add(RowView(row, row.Step == current));
        _buttons.Children.Clear();
        if (rows.FirstOrDefault(r => r.Step == current) is not { } now) return;
        foreach (var action in SetupGuide.Actions(now.Step, now.Mark))
        {
            var b = FlatButton(Label(action));
            b.Click += (_, _) => Chosen?.Invoke(action, now.Step);
            _buttons.Children.Add(b);
        }
    }

    /// <summary>One step: its mark, its name, and what was found or is to be done under it.</summary>
    static UIElement RowView(GuideRow row, bool current)
    {
        var (glyph, ink) = row.Mark switch
        {
            GuideMark.Done => ("✓", Ok),
            GuideMark.Wrong => ("✗", Bad),
            GuideMark.Unsure => ("?", Muted),
            _ => ("○", Muted),
        };
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = Tokens.Font.Hint, Foreground = row.Mark == GuideMark.Wrong ? Bad : Muted };
        text.Inlines.Add(new Run(row.Title) { FontSize = Tokens.Font.Body, Foreground = Ink, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal });
        text.Inlines.Add(new LineBreak());
        text.Inlines.Add(new Run(row.Detail));
        var g = MarkedRow(glyph, ink, text, new(0, 2, 0, 6));
        if (row.Mark == GuideMark.Todo && !current) g.Opacity = 0.7;
        return g;
    }

    /// <summary>Places the guide in <paramref name="view"/> (the game's client area or the work area, screen pixels) off the read areas
    /// and shows or hides it. Scaled with the game's height, never under 100 %.</summary>
    public void Update(PixelRect view, IReadOnlyCollection<PixelRect> reads, bool shown)
    {
        if (!shown)
        {
            if (!_shown) return;
            _shown = false;
            _listFade.Apply(false, WindowChange.Snap);
            _barFade.Apply(false, WindowChange.Snap);
            return;
        }
        var (dpi, k) = ScaleIn(view);
        (_listScale.ScaleX, _listScale.ScaleY, _barScale.ScaleX, _barScale.ScaleY) = (k, k, k, k);
        int width = (int)Math.Ceiling(ListWidth * k * dpi), barHeight = PixelHeight(_barRoot, dpi), listHeight = PixelHeight(_listRoot, dpi);
        var at = SetupGuide.Place(view, width, barHeight + listHeight, reads, _at);
        if (!_shown)
        {
            _shown = true;
            // Opening fades in; coming back with the game (Alt+Tab) is at once, as the other overlays.
            var change = _fresh ? WindowChange.FadeIn : WindowChange.Snap;
            (_fresh, _at) = (false, null);
            _barFade.Apply(true, change);
            _listFade.Apply(true, change);
        }
        if (at == _at) return;
        _at = at;
        Place(_bar, at with { Height = barHeight });
        Place(_list, new PixelRect(at.X, at.Y + barHeight, at.Width, listHeight));
    }

    public void Close()
    {
        _list.Close();
        _bar.Close();
    }
}
