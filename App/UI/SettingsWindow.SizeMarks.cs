using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiBuild;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// 게임 설정 값's ✓ ? ✗ (auto-fit.plan.md, phase 1): what the engine saw on screen against each size 설정 has (Snapshot.Sizes).
public partial class SettingsWindow
{
    static readonly Brush MarkOk = Frozen(new SolidColorBrush(Color.FromRgb(0x2F, 0x9E, 0x44))),
        MarkWrong = Frozen(new SolidColorBrush(Color.FromRgb(0xE0, 0x31, 0x31)));

    /// <summary>Each shown mark by where it sits ("fit": 인게임 설정, "map": 기능 맵's box) and size: a refill replaces its own.</summary>
    readonly Dictionary<(string Where, GameSize Size), TextBlock> _sizeMarkText = [];
    SizeMarks? _sizeMarks;

    /// <summary><paramref name="control"/> with its size's mark after it, kept up to date while the page shows.</summary>
    WrapPanel Marked(GameSize size, FrameworkElement control, string where = "fit")
    {
        // On the page the marks share one column, so the controls before them stay lined up whatever each mark says.
        var mark = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Gap, 0, 0, 0), MinWidth = where == "fit" ? 84 : 0 };
        _sizeMarkText[(where, size)] = mark;
        ShowMark(mark, size);
        return Wrap(control, mark);
    }

    /// <summary>The engine's latest marks (each snapshot): only a changed text is redrawn.</summary>
    public void SetSizes(SizeMarks? marks)
    {
        if (marks == _sizeMarks) return;
        _sizeMarks = marks;
        foreach (var ((_, size), mark) in _sizeMarkText) ShowMark(mark, size);
    }

    /// <summary>Where it is in screen pixels while it shows; null when hidden or minimized.</summary>
    internal PixelRect? ScreenRect()
    {
        if (!IsVisible || WindowState == WindowState.Minimized || PresentationSource.FromVisual(this) is null) return null;
        var (a, b) = (PointToScreen(new Point(0, 0)), PointToScreen(new Point(ActualWidth, ActualHeight)));
        return new((int)a.X, (int)a.Y, (int)(b.X - a.X), (int)(b.Y - a.Y));
    }

    void ShowMark(TextBlock mark, GameSize size)
    {
        var s = _sizeMarks?[size];
        string text = s is null ? "" : SizeWatch.Text(s);
        if (mark.Text == text) return;
        mark.Text = text;
        mark.ToolTip = s is null ? null : SizeWatch.Why(size, s);
        if (s?.Mark is SizeMark.Confirmed or SizeMark.Wrong) mark.Foreground = s.Mark == SizeMark.Confirmed ? MarkOk : MarkWrong;
        else mark.ClearValue(TextBlock.ForegroundProperty);   // ? in the page's own ink, dimmed
        mark.Opacity = s?.Mark is SizeMark.Unsure ? 0.6 : 1;
    }
}
