using System.Windows;
using System.Windows.Input;

namespace GaugeOverlay.App.UI;

/// <summary>The right-click quick menu (canvas-quick-menu.plan.md 3): a right-click that doesn't pan names the box or window
/// under it; the host opens the menu. A right drag still pans.</summary>
public sealed partial class OverlayCanvas
{
    const double ClickSlop = 4;   // px a right press may move and still be a click, not a pan

    Point? _rightAt;
    CanvasBox? _rightBox;

    /// <summary>A right-click (no pan) on a window or box: its quick menu.</summary>
    public event Action<CanvasBox>? QuickMenuRequested;

    /// <summary>This canvas offers quick menus (the editor and the page previews; not the 기능 맵 scene).</summary>
    public bool QuickMenus { get; init; }

    void WireQuickMenu()
    {
        PreviewMouseRightButtonDown += (_, e) =>
        {
            bool offered = QuickMenus && (!Play.Running || Play.Once);   // a page preview (재생) offers them while a cycle plays too
            _rightAt = offered ? e.GetPosition(this) : null;
            _rightBox = offered ? BoxUnder(e.OriginalSource, e) : null;
        };
        PreviewMouseRightButtonUp += (_, e) =>
        {
            if (_rightAt is not { } down || _rightBox is not { } box) return;
            var at = e.GetPosition(this);
            (_rightAt, _rightBox) = (null, null);
            if (Math.Abs(at.X - down.X) > ClickSlop || Math.Abs(at.Y - down.Y) > ClickSlop) return;   // a pan
            QuickMenuRequested?.Invoke(box);
        };
    }

    /// <summary>The box or window under the pointer, as a left-click would pick it; null over the picture.</summary>
    CanvasBox? BoxUnder(object source, MouseEventArgs e)
    {
        if (TagAt(source) is { R: { IsHitTestVisible: true } named }) return named == _meter ? null : Box(named, null);   // a name: the whole window
        if (source is not OverlayRenderer r || !r.IsHitTestVisible || r == _meter) return null;   // the 미터기 has no quick menu
        var at = e.GetPosition(r);
        return r == _debuffs ? new("Debuff", null, r.DebuffAt(at)) : Box(r, r.PartAt(at)?.Part);
    }
}
