using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GaugeOverlay.App.Platform;

namespace GaugeOverlay.App.UI;

/// <summary>게임 화면 찍기's 3, 2, 1: big white digits with a black outline in the middle of the game's monitor. Topmost,
/// click-through and out of screen capture as 방송·캡처에서 숨김 says (user, 2026-12-09: a window kept out stops NVIDIA's
/// recording; it closes before the picture is taken either way); raised again every second so it stays in front if another
/// window comes up. No edit mode.</summary>
sealed class CountdownWindow : Window
{
    const double DigitSize = 220, Outline = 10;
    static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    static readonly Pen OutlinePen = new(Brushes.Black, Outline) { LineJoin = PenLineJoin.Round };

    readonly Digit _digit = new();
    readonly bool _excluded;

    CountdownWindow(Rect monitor, bool excluded)
    {
        _excluded = excluded;
        (WindowStyle, AllowsTransparency, Background, Topmost, ShowInTaskbar, ShowActivated, ResizeMode) =
            (WindowStyle.None, true, Brushes.Transparent, true, false, false, ResizeMode.NoResize);
        (Width, Height) = (DigitSize * 1.5, DigitSize * 1.5);
        (Left, Top) = (monitor.Left + (monitor.Width - Width) / 2, monitor.Top + (monitor.Height - Height) / 2);
        Content = _digit;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        WindowStyles.Set(hwnd, ExStyle.ToolWindow | ExStyle.NoActivate | ExStyle.ClickThrough, true);
        WindowStyles.SetExcludeFromCapture(hwnd, _excluded);
    }

    /// <summary>Counts <paramref name="from"/> … 1 a second apart over <paramref name="monitor"/> (DIP), then closes.</summary>
    /// <paramref name="excluded"/>: 방송·캡처에서 숨김.
    public static async Task Run(Rect monitor, bool excluded, int from = 3)
    {
        var w = new CountdownWindow(monitor, excluded);
        w.Show();
        try
        {
            for (int n = from; n >= 1; n--)
            {
                w._digit.Text = n.ToString(CultureInfo.InvariantCulture);
                w.Topmost = false;   // back in front of whatever came up
                w.Topmost = true;
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }
        finally { w.Close(); }
    }

    sealed class Digit : FrameworkElement
    {
        string _text = "";
        public string Text { set { _text = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext dc)
        {
            var geo = new FormattedText(_text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, DigitSize, Brushes.White, 1.0)
                .BuildGeometry(new Point(0, 0));
            var b = geo.Bounds;
            if (b.IsEmpty) return;
            dc.PushTransform(new TranslateTransform((ActualWidth - b.Width) / 2 - b.X, (ActualHeight - b.Height) / 2 - b.Y));
            dc.DrawGeometry(null, OutlinePen, geo);   // the outline under the fill: half of it shows outside the glyph
            dc.DrawGeometry(Brushes.White, null, geo);
            dc.Pop();
        }
    }
}
