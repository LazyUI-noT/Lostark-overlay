using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.OverGame;

namespace GaugeOverlay.App.UI;

/// <summary>The status card over the game (auto-fit.plan.md, phase 5; <see cref="StatusCard"/>): the fit and the two game sizes with their
/// ✓ ? ✗, click-through, in its 8 seconds.</summary>
sealed class StatusCardWindow
{
    const double CardWidth = 320, Pad = 14;
    readonly Window _window;
    readonly StackPanel _rows = new() { Margin = new(Pad, Pad - 4, Pad, Pad - 4) };
    readonly ScaleTransform _scale = new();
    readonly Border _root;
    readonly WindowFade _fade;
    bool _shown;
    PixelRect? _at;
    (string Title, IReadOnlyList<CardRow> Rows)? _content;

    /// <param name="capturable">--demo: screenshots may see it.</param>
    public StatusCardWindow(Settings settings, bool capturable = false)
    {
        _root = new Border { Background = Plate, Width = CardWidth, Child = _rows, LayoutTransform = _scale };
        _window = Make("GaugeOverlay 상태 카드", _root, clicks: false, capturable);
        _fade = new WindowFade(_window, _root, settings, _window.Show, _window.Hide);
    }

    internal nint DemoHandle => new WindowInteropHelper(_window).Handle;
    internal double? DemoOpacity => _window.IsVisible ? _window.Opacity : null;

    void Set(string title, IReadOnlyList<CardRow> rows)
    {
        if (_content is { } was && was.Title == title && was.Rows.SequenceEqual(rows)) return;
        _content = (title, rows);
        _rows.Children.Clear();
        _rows.Children.Add(Line(title, Ink, Tokens.Font.Body, new(0, 0, 0, 4), bold: true));
        foreach (var row in rows)
        {
            var (glyph, ink) = row.Mark switch { SizeMark.Confirmed => ("✓", Ok), SizeMark.Wrong => ("✗", Bad), _ => ("?", Muted) };
            _rows.Children.Add(MarkedRow(glyph, ink, Line(row.Text, row.Mark == SizeMark.Wrong ? Bad : Muted, Tokens.Font.Hint, default), new(0, 2, 0, 2)));
        }
        if (StatusCard.Hint(rows) is { } hint) _rows.Children.Add(Line(hint, Muted, Tokens.Font.Hint, new(0, 4, 0, 0)));
    }

    static TextBlock Line(string text, Brush ink, double size, Thickness margin, bool bold = false) => new()
    {
        Text = text, Foreground = ink, FontSize = size, Margin = margin, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
    };

    public void Show(string title, IReadOnlyList<CardRow> rows, PixelRect view, IReadOnlyCollection<PixelRect> reads)
    {
        Set(title, rows);
        var (dpi, k) = ScaleIn(view);
        (_scale.ScaleX, _scale.ScaleY) = (k, k);
        var at = SetupGuide.Place(view, (int)Math.Ceiling(CardWidth * k * dpi), PixelHeight(_root, dpi), reads, _shown ? _at : null);
        _fade.Apply(true, _shown ? WindowChange.None : WindowChange.FadeIn);
        _shown = true;
        if (at == _at) return;
        _at = at;
        Place(_window, at);
    }

    /// <param name="atOnce">A fight began or the game is gone; else it fades out.</param>
    public void Hide(bool atOnce)
    {
        if (!_shown) return;
        (_shown, _at) = (false, null);
        _fade.Apply(false, atOnce ? WindowChange.Snap : WindowChange.FadeOut);
    }
}
