using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The gold ring round the setting picked in 설정 검색 or 즐겨찾기 (user, 2026-12-13); when it ends is
/// <see cref="SearchRingRule"/>. An adorner: in a scrolling page it lies in the scroll area's own layer, so it moves with
/// its row and is cut off there, never over the header; it takes no clicks and moves no layout. The window's events are
/// hooked only while a ring is up.</summary>
sealed class SearchRing(Window window, Func<string, FrameworkElement?> rowOf, Func<string> page, Func<Brush> gold)
{
    SearchRingState? _state;
    Ring? _ring;
    AdornerLayer? _layer;

    /// <summary>The ring's opacity now (the motion recording's number for a frame); null with no ring.</summary>
    public double? Opacity => _ring?.Opacity;

    public void Show(string id)
    {
        End();
        _state = SearchRingRule.Pick(id, page(), Pointer());
        window.LayoutUpdated += Track;
        window.PreviewMouseMove += Moved;
        window.IsVisibleChanged += Closed;
        Track(null, EventArgs.Empty);
    }

    public void End()
    {
        if (_state is null) return;
        _state = null;
        window.LayoutUpdated -= Track;
        window.PreviewMouseMove -= Moved;
        window.IsVisibleChanged -= Closed;
        Remove();
    }

    /// <summary>What stands for <paramref name="row"/> on screen: itself, or, for a row its page hides now (a setting that
    /// doesn't apply, such as a colour under 색 통일), the visible thing before it, usually the switch that hides it. Null:
    /// the row is not on the page.</summary>
    public static FrameworkElement? StandIn(FrameworkElement? row)
    {
        if (row is null || PresentationSource.FromVisual(row) is null) return null;
        UIElement? hidden = null;   // the outermost one
        for (DependencyObject? at = row; at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is UIElement { Visibility: not Visibility.Visible } u) hidden = u;
        if (hidden is null) return row.IsVisible ? row : null;
        var parent = VisualTreeHelper.GetParent(hidden);
        while (parent is WrapPanel wrap) (hidden, parent) = (wrap, VisualTreeHelper.GetParent(wrap));   // one row's controls
        if (parent is Panel panel)
            for (int i = panel.Children.IndexOf(hidden) - 1; i >= 0; i--)
                if (panel.Children[i] is FrameworkElement { IsVisible: true, ActualHeight: > 0 } before) return before;
        return parent is FrameworkElement { IsVisible: true } around ? around : null;
    }

    /// <summary>Follows the row: the page left ends the ring, a refilled or re-shown row takes it over.</summary>
    void Track(object? sender, EventArgs e)
    {
        if (_state is null) return;
        if (SearchRingRule.OnPage(_state, page()) is null) { End(); return; }
        var target = StandIn(rowOf(_state.Id));
        var layer = target is null ? null : AdornerLayer.GetAdornerLayer(target);
        if (_ring?.AdornedElement == target && _layer == layer) return;
        Remove();
        if (target is null || layer is null) return;
        (_ring, _layer) = (new Ring(target, gold()), layer);
        layer.Add(_ring);
        UiMotion.Blink(_ring);
    }

    void Remove()
    {
        if (_ring is null) return;
        _ring.BeginAnimation(UIElement.OpacityProperty, null);
        _layer?.Remove(_ring);
        (_ring, _layer) = (null, null);
    }

    void Moved(object sender, MouseEventArgs e)
    {
        bool over = _ring?.AdornedElement is FrameworkElement row && VisibleBounds(row).Contains(e.GetPosition(window));
        if (SearchRingRule.OnPointer(_state, Pointer(), over) is { } left) _state = left;
        else End();
    }

    void Closed(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!window.IsVisible) End();
    }

    /// <summary>The row's part that can be seen, in the window's units.</summary>
    Rect VisibleBounds(FrameworkElement row)
    {
        var seen = row.TransformToAncestor(window).TransformBounds(new Rect(row.RenderSize));
        for (var at = VisualTreeHelper.GetParent(row); at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is ScrollContentPresenter view) seen.Intersect(view.TransformToAncestor(window).TransformBounds(new Rect(view.RenderSize)));
        return seen;
    }

    static (int X, int Y) Pointer()
    {
        var p = System.Windows.Forms.Cursor.Position;
        return (p.X, p.Y);
    }

    sealed class Ring : Adorner
    {
        const double Out = Tokens.Space.Tight, Corner = 6;
        readonly Pen _pen;

        public Ring(UIElement row, Brush brush) : base(row)
        {
            IsHitTestVisible = false;
            _pen = new Pen(brush, Tokens.Gold.Thickness);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var box = new Rect(AdornedElement.RenderSize);
            box.Inflate(Out, Out / 2);
            dc.DrawRoundedRectangle(null, _pen, box, Corner, Corner);
        }
    }
}
