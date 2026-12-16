using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>The app's own notes over the game (시작하기, the status card, the 적용 popup): their window, colours and buttons. They never
/// take the keyboard from the game, and follow 방송·캡처에서 숨김 as every overlay (<see cref="WindowStyles.FollowCapture"/>). Colours are the overlay's own, dark whatever the theme.</summary>
static class OverGame
{
    public static readonly Brush Plate = Frozen(new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x16, 0x1A))),
        BarPlate = Frozen(new SolidColorBrush(Color.FromArgb(0xF4, 0x1E, 0x22, 0x28))),
        Ink = Frozen(new SolidColorBrush(Color.FromRgb(0xF1, 0xF1, 0xF1))), Muted = Frozen(new SolidColorBrush(Color.FromRgb(0xB4, 0xB8, 0xBE))),
        Ok = Frozen(new SolidColorBrush(Color.FromRgb(0x69, 0xDB, 0x7C))), Bad = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x87, 0x87)));
    static readonly Brush Hover = Frozen(new SolidColorBrush(Color.FromRgb(0x3C, 0x44, 0x4E))), Fill = Frozen(new SolidColorBrush(Color.FromRgb(0x2C, 0x32, 0x3A)));

    /// <param name="clicks">Takes the mouse (else click-through).</param>
    /// <param name="capturable">--demo: screenshots may see it whatever 방송·캡처에서 숨김 says.</param>
    public static Window Make(string title, UIElement content, bool clicks, bool capturable)
    {
        var w = new Window
        {
            Title = title, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
            ShowActivated = false, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000,
            Width = 1, Height = 1, Content = content, FontFamily = Themes.Pretendard, UseLayoutRounding = true,
        };
        w.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            WindowStyles.Set(hwnd, ExStyle.ToolWindow | ExStyle.NoActivate | (clicks ? 0 : ExStyle.ClickThrough), true);
        };
        WindowStyles.FollowCapture(w, () => capturable);
        return w;
    }

    /// <summary>At <paramref name="r"/> in screen pixels. Twice: the first may move it to a monitor of another DPI, where Windows sizes
    /// it anew (as AdjustLayer).</summary>
    public static void Place(Window w, PixelRect r)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == 0) return;   // closed
        WindowStyles.PlaceInPixels(hwnd, r);
        WindowStyles.PlaceInPixels(hwnd, r);
    }

    /// <summary>The scale of the monitor <paramref name="view"/> is on, and the note's own on top of it: with the game's height, never under 100 %.</summary>
    public static (double Dpi, double Scale) ScaleIn(PixelRect view)
    {
        double dpi = Displays.ScaleAt(view.X + view.Width / 2, view.Y + view.Height / 2);
        return (dpi, Math.Max(1, view.Height / 1080.0 / dpi));
    }

    public static int PixelHeight(UIElement root, double dpi)
    {
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return (int)Math.Ceiling(root.DesiredSize.Height * dpi);
    }

    /// <summary>A plain button of its own: Fluent's theme isn't on these windows, whose colours lie over the game.</summary>
    public static Button FlatButton(string text, string? tip = null)
    {
        var plate = new FrameworkElementFactory(typeof(Border));
        plate.SetValue(Border.CornerRadiusProperty, new CornerRadius(Tokens.Radius.Control));
        plate.SetValue(Border.PaddingProperty, new Thickness(10, 4, 10, 5));
        plate.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Control.Background)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        plate.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Fill));
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Control.BackgroundProperty, Hover));
        style.Triggers.Add(over);
        return new Button
        {
            Content = text, ToolTip = tip, Foreground = Ink, FontSize = Tokens.Font.Hint, Focusable = false, Style = style, Margin = new(Tokens.Space.Tight, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Template = new ControlTemplate(typeof(Button)) { VisualTree = plate },
        };
    }

    /// <summary>A mark and its text, as a row of a note.</summary>
    public static Grid MarkedRow(string glyph, Brush ink, TextBlock text, Thickness margin)
    {
        var g = new Grid { Margin = margin };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = glyph, Foreground = ink, FontSize = Tokens.Font.Body, FontWeight = FontWeights.Bold });
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        return g;
    }
}
