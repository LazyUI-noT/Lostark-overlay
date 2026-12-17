using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.OverGame;

namespace GaugeOverlay.App.UI;

/// <summary>세팅 정보 over the game (settings-card.plan.md, was 상태 카드; <see cref="SettingsCard"/>): the character, the fit and the two game
/// sizes with their ✓ ? ✗, then one row per read (name, R, ✓, 표시 안 함) and the fix lines. Click-through, on the 전분's spot.</summary>
sealed class StatusCardWindow
{
    const double CardWidth = 320, Pad = 14, Mark = 18, Column = 30, HiddenColumn = 64;   // 표시 안 함's room always kept: the marks stay put
    /// <summary>Not seen yet; the red of a slash (stronger than <see cref="OverGame.Bad"/>, so it reads over white).</summary>
    static readonly Brush Warn = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD4, 0x3B))), Slash = Frozen(new SolidColorBrush(Color.FromRgb(0xFA, 0x52, 0x52))),
        OnPlate = Frozen(new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1A))), Rule = Frozen(new SolidColorBrush(Color.FromArgb(0x40, 0xB4, 0xB8, 0xBE)));
    readonly Window _window;
    readonly Settings _settings;
    readonly StackPanel _rows = new() { Margin = new(Pad, Pad - 4, Pad, Pad - 4) };
    readonly ScaleTransform _scale = new();
    readonly Border _root;
    readonly WindowFade _fade;
    bool _shown;

    /// <summary>On screen now (fading in or shown); the app's card state may already have moved on (a loading screen ended).</summary>
    public bool Shown => _shown;
    PixelRect? _at;
    CardView? _content;

    /// <param name="capturable">--demo: screenshots may see it.</param>
    public StatusCardWindow(Settings settings, bool capturable = false)
    {
        _settings = settings;
        _root = new Border { Background = Plate, Width = CardWidth, Child = _rows, LayoutTransform = _scale };
        _window = Make("GaugeOverlay 앱 설정 오버레이", _root, clicks: false, capturable);
        _fade = new WindowFade(_window, _root, settings, _window.Show, _window.Hide);
    }

    static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }

    internal nint DemoHandle => new WindowInteropHelper(_window).Handle;
    internal double? DemoOpacity => _window.IsVisible ? _window.Opacity : null;

    void Set(CardView view)
    {
        if (view.Same(_content)) return;
        _content = view;
        Trace.WriteLine($"[card] drawn: {view.Who}; sizes {string.Join(" ", view.Sizes.Select(r => r.Mark))}; reads {string.Join(" ", view.Reads.Select(r => r.Mark))}");
        Fill(_rows, view);
    }

    /// <summary>The card as 정보 캔버스 draws it (user, 2026-12-06): the same rows on the same plate; the canvas scales it as the game would.
    /// <paramref name="opacity"/>: 불투명도 (<see cref="Settings.CardOpacity"/>).</summary>
    internal static Border Drawn(CardView view, double opacity = 1)
    {
        var rows = new StackPanel { Margin = new(Pad, Pad - 4, Pad, Pad - 4) };
        Fill(rows, view);
        return new Border { Background = Plate, Width = CardWidth, Child = rows, Opacity = Math.Clamp(opacity, Settings.MinOpacity, 1) };
    }

    static void Fill(StackPanel rows, CardView view)
    {
        rows.Children.Clear();
        rows.Children.Add(Line(view.Who, Ink, Tokens.Font.Body, default, bold: true));
        rows.Children.Add(Line(view.Title, Muted, Tokens.Font.Hint, new(0, 0, 0, 6)));
        foreach (var row in view.Sizes)
        {
            var (glyph, ink) = row.Mark switch { SizeMark.Confirmed => ("✓", Ok), SizeMark.Wrong => ("✗", Bad), _ => ("?", Muted) };
            rows.Children.Add(MarkedRow(glyph, ink, Line(row.Text, row.Mark == SizeMark.Wrong ? Bad : Muted, Tokens.Font.Hint, default), new(0, 2, 0, 2)));
        }
        if (view.Reads.Count > 0) rows.Children.Add(Reads(view.Reads));
        foreach (var fix in view.Fixes) rows.Children.Add(Line(fix, Muted, Tokens.Font.Hint, new(0, 4, 0, 0)));
    }

    /// <summary>The reads under a rule: a header naming the two columns, then name | R | ✓ | 표시 안 함.</summary>
    static Grid Reads(IReadOnlyList<ReadRow> reads)
    {
        var g = new Grid { Margin = new(0, 6, 0, 2) };
        foreach (var w in new[] { new GridLength(1, GridUnitType.Star), new GridLength(Column), new GridLength(Column), new GridLength(HiddenColumn) })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var rule = new Border { Height = 1, Background = Rule, Margin = new(0, 0, 0, 4) };
        Grid.SetColumnSpan(rule, 4);
        g.Children.Add(rule);
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Put(g, 1, 1, Head("읽기"));
        Put(g, 1, 2, Head("켜짐"));
        for (int i = 0; i < reads.Count; i++)
        {
            var r = reads[i];
            int row = i + 2;
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Put(g, row, 0, Line(r.Name, r.Mark == ReadMark.Blocked ? Bad : Ink, Tokens.Font.Hint, new(0, 2, 0, 2)));
            Put(g, row, 1, RMark(r.Mark, r.On));
            Put(g, row, 2, Check(r.On));
            if (r.Hidden) Put(g, row, 3, Line("표시 안 함", Muted, Tokens.Font.Hint, new(4, 0, 0, 0)));
        }
        return g;
    }

    static TextBlock Head(string text) => new() { Text = text, Foreground = Muted, FontSize = Tokens.Font.Hint - 1, HorizontalAlignment = HorizontalAlignment.Center };

    static void Put(Grid g, int row, int column, UIElement e)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, column);
        g.Children.Add(e);
    }

    /// <summary>The read's R (user, 2026-12-06): filled green when seen, outlined yellow (grey when the read is off) when not seen
    /// yet, white with a red slash when it can't read. The shape tells it as well as the colour.</summary>
    static Grid RMark(ReadMark mark, bool on)
    {
        var outline = on ? Warn : Muted;
        var g = new Grid { Width = Mark, Height = Mark, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (mark != ReadMark.Blocked)
            g.Children.Add(new Border
            {
                CornerRadius = new(4), Background = mark == ReadMark.Seen ? Ok : Brushes.Transparent,
                BorderBrush = mark == ReadMark.Seen ? Ok : outline, BorderThickness = new(mark == ReadMark.Seen ? 0 : 1.5),
            });
        g.Children.Add(new TextBlock
        {
            Text = "R", FontSize = 12, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Foreground = mark switch { ReadMark.Seen => OnPlate, ReadMark.Blocked => Ink, _ => outline },
        });
        if (mark == ReadMark.Blocked) g.Children.Add(new Line { X1 = 2, Y1 = Mark - 2, X2 = Mark - 2, Y2 = 2, Stroke = Slash, StrokeThickness = 2.4, StrokeEndLineCap = PenLineCap.Round, StrokeStartLineCap = PenLineCap.Round });
        return g;
    }

    /// <summary>The feature's ✓: a drawn box, ticked when it is on.</summary>
    static Grid Check(bool on)
    {
        const double side = 14;
        var g = new Grid { Width = side, Height = side, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        g.Children.Add(new Border { CornerRadius = new(3), BorderBrush = Muted, BorderThickness = new(1.2) });
        if (on) g.Children.Add(new Polyline { Points = [new(3, 7.5), new(6, 10.5), new(11.5, 4)], Stroke = Ink, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeEndLineCap = PenLineCap.Round, StrokeStartLineCap = PenLineCap.Round });
        return g;
    }

    static TextBlock Line(string text, Brush ink, double size, Thickness margin, bool bold = false) => new()
    {
        Text = text, Foreground = ink, FontSize = size, Margin = margin, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
    };

    /// <param name="panel">The 전분's spot (found or saved); null: the usual one.</param>
    /// <param name="seen">The reads see the card: it keeps off the 전분's spot (<see cref="SettingsCard.Place"/>).</param>
    public void Show(CardView content, PixelRect view, PixelRect? panel, bool seen = false)
    {
        Set(content);
        _root.Opacity = Math.Clamp(_settings.CardOpacity, Settings.MinOpacity, 1);   // 불투명도 (user, 2026-12-17): the content's, not the window's (WindowFade)
        var (dpi, game) = ScaleIn(view);
        double k = game * _settings.CardScale;   // 크기 (user, 2026-12-06)
        (_scale.ScaleX, _scale.ScaleY) = (k, k);
        var at = SettingsCard.Place(view, (int)Math.Ceiling(CardWidth * k * dpi), PixelHeight(_root, dpi), panel, _settings.CardLeft, _settings.CardTop, seen);
        _fade.Apply(true, _shown ? WindowChange.None : WindowChange.FadeIn);
        _shown = true;
        if (at == _at) return;
        _at = at;
        Place(_window, at);
    }

    /// <param name="atOnce">A fight began, the 전분 showed up or the game is gone; else it fades out.</param>
    public void Hide(bool atOnce)
    {
        if (!_shown) return;
        (_shown, _at) = (false, null);
        _fade.Apply(false, atOnce ? WindowChange.Snap : WindowChange.FadeOut);
    }
}
