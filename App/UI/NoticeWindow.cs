using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.OverGame;

namespace GaugeOverlay.App.UI;

/// <summary>알림 오버레이 over the game (notice-overlay.plan.md): up to three notice lines on the overlay's dark plate, newest on top,
/// a 문제 with a red !. Click-through; out of capture while 방송·캡처에서 숨김 is on; placed by the user on 정보 캔버스 (<see cref="NoticeFeed.Place"/>).</summary>
sealed class NoticeWindow
{
    const double PanelWidth = 380, Pad = 12;
    readonly Window _window;
    readonly Settings _settings;
    readonly StackPanel _rows = new() { Margin = new(Pad, Pad - 4, Pad, Pad - 4) };
    readonly ScaleTransform _scale = new();
    readonly Border _root;
    readonly WindowFade _fade;
    bool _shown;
    PixelRect? _at;
    string? _drawn;

    /// <param name="capturable">--demo: screenshots may see it.</param>
    public NoticeWindow(Settings settings, bool capturable = false)
    {
        _settings = settings;
        _root = new Border { Background = Plate, Width = PanelWidth, Child = _rows, LayoutTransform = _scale, CornerRadius = new(Tokens.Radius.Card) };
        _window = Make("GaugeOverlay 알림 오버레이", _root, clicks: false, capturable);
        _fade = new WindowFade(_window, _root, settings, _window.Show, _window.Hide);
    }

    internal nint DemoHandle => new WindowInteropHelper(_window).Handle;

    /// <summary>The panel as 정보 캔버스 draws it: the same lines on the same plate.</summary>
    internal static Border Drawn(IEnumerable<(string Text, bool Problem)> lines, double opacity = 1)
    {
        var rows = new StackPanel { Margin = new(Pad, Pad - 4, Pad, Pad - 4) };
        Fill(rows, lines);
        return new Border { Background = Plate, Width = PanelWidth, Child = rows, CornerRadius = new(Tokens.Radius.Card), Opacity = Math.Clamp(opacity, Settings.MinOpacity, 1) };
    }

    static void Fill(StackPanel rows, IEnumerable<(string Text, bool Problem)> lines)
    {
        rows.Children.Clear();
        foreach (var (text, problem) in lines)
        {
            // A 문제's red ! sits in the line, so every line starts at the same left edge (a gutter only on 문제 lines left them ragged).
            var line = new TextBlock { Foreground = Ink, FontSize = Tokens.Font.Body, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 4) };
            if (problem) line.Inlines.Add(new System.Windows.Documents.Run("! ") { Foreground = Bad, FontWeight = FontWeights.Bold });
            line.Inlines.Add(new System.Windows.Documents.Run(text));
            rows.Children.Add(line);
        }
    }

    /// <param name="view">The game area (or the main screen without a game).</param>
    public void Show(IReadOnlyList<NoticeItem> items, PixelRect view)
    {
        string key = string.Join("\n", items.Select(i => i.Id));
        if (key != _drawn)
        {
            _drawn = key;
            Fill(_rows, items.Select(i => (i.Text, i.Problem)));
        }
        _root.Opacity = Math.Clamp(_settings.Notices.Opacity, Settings.MinOpacity, 1);   // 불투명도 (user, 2026-12-17): the content's, not the window's (WindowFade)
        var (dpi, game) = ScaleIn(view);
        double k = game * _settings.Notices.PanelScale;
        (_scale.ScaleX, _scale.ScaleY) = (k, k);
        var at = NoticeFeed.Place(view, (int)Math.Ceiling(PanelWidth * k * dpi), PixelHeight(_root, dpi), _settings.Notices.Left, _settings.Notices.Top);
        _fade.Apply(true, _shown ? WindowChange.None : WindowChange.FadeIn);
        _shown = true;
        if (at == _at) return;
        _at = at;
        Place(_window, at);
    }

    public void Hide()
    {
        if (!_shown) return;
        (_shown, _at, _drawn) = (false, null, null);
        _fade.Apply(false, WindowChange.FadeOut);
    }
}
