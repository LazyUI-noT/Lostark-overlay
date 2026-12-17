using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>정보 캔버스's over-game panels (user, 2026-12-06): 앱 설정 오버레이's card (<see cref="Settings.CardLeft"/> /
/// <see cref="Settings.CardTop"/>; never placed: the 전분's spot) and 알림 오버레이 (notice-overlay.plan.md,
/// <see cref="NoticeOverlaySettings.Left"/>; never placed: top centre), drawn as they show over the game and dragged to their spot
/// (shares of the screen, one for all). Only on 정보 캔버스 (<see cref="InfoOnly"/>).</summary>
public sealed partial class OverlayCanvas
{
    /// <summary>One dragged panel: its element, the box it picks, where it goes and how big it is over the game.</summary>
    sealed class InfoPanel(string kind, string tip, Func<Settings, (double L, double T)> spot, Action<Settings, double, double> setSpot,
        Func<Settings, double> scale, Func<PixelRect, int, int, double, double, PixelRect> place, Func<Settings, double> opacity)
    {
        public readonly string Kind = kind, Tip = tip;
        public readonly Func<Settings, (double L, double T)> Spot = spot;
        public readonly Action<Settings, double, double> SetSpot = setSpot;
        public readonly Func<Settings, double> Scale = scale, Opacity = opacity;
        public readonly Func<PixelRect, int, int, double, double, PixelRect> Place = place;
        public FrameworkElement? Element;
        public Point? Grab;
        public (double L, double T) From;
        public bool Moved;
    }

    readonly InfoPanel _card = new("AppCard", "끌어서 앱 설정 오버레이의 자리를 옮깁니다.", s => (s.CardLeft, s.CardTop), (s, l, t) => (s.CardLeft, s.CardTop) = (l, t),
        s => s.CardScale, (v, w, h, l, t) => SettingsCard.Place(v, w, h, null, l, t), s => s.CardOpacity);
    readonly InfoPanel _notices = new("Notices", "끌어서 알림 오버레이의 자리를 옮깁니다.", s => (s.Notices.Left, s.Notices.Top), (s, l, t) => (s.Notices.Left, s.Notices.Top) = (l, t),
        s => s.Notices.PanelScale, NoticeFeed.Place, s => s.Notices.Opacity);

    /// <summary>The card to draw (its content as now), or null for none.</summary>
    public void SetCard(FrameworkElement? card) => SetPanel(_card, card);

    /// <summary>알림 오버레이's sample lines to draw, or null for none.</summary>
    public void SetNotices(FrameworkElement? panel) => SetPanel(_notices, panel);

    void SetPanel(InfoPanel p, FrameworkElement? element)
    {
        if (p.Element is not null) _world.Children.Remove(p.Element);
        p.Element = element;
        if (element is null) return;
        element.Cursor = Cursors.SizeAll;
        element.ToolTip = p.Tip;
        element.MouseLeftButtonDown += (_, e) => PanelDown(p, e);
        element.MouseMove += (_, e) => PanelMove(p, e);
        element.MouseLeftButtonUp += (_, e) => PanelUp(p, e);
        element.LostMouseCapture += (_, _) => (p.Grab, p.Moved) = (null, false);
        _world.Children.Insert(_world.Children.IndexOf(_hover), element);   // under the hover and pick outlines
        PlacePanel(p);
        if (_infoOnly && !_scene && ActualWidth > 0) { _v = FirstView(); ShowView(); }   // the view takes it in (FirstView)
    }

    /// <summary>The panels' rects for <see cref="FirstView"/>, while drawn.</summary>
    IEnumerable<ViewRect> CardBounds() => new[] { _card.Element, _notices.Element }.OfType<FrameworkElement>().Where(c => c.Visibility == Visibility.Visible)
        .Select(c => new ViewRect(Canvas.GetLeft(c), Canvas.GetTop(c), c.DesiredSize.Width, c.DesiredSize.Height));

    void PlaceCard()
    {
        PlacePanel(_card);
        PlacePanel(_notices);
    }

    void PlacePanel(InfoPanel p)
    {
        if (p.Element is not { } e) return;
        e.Visibility = _infoOnly ? Visibility.Visible : Visibility.Collapsed;
        if (!_infoOnly) return;
        e.Opacity = Math.Clamp(p.Opacity(_live), Settings.MinOpacity, 1);   // 불투명도 (user, 2026-12-17), live as the slider moves
        // as big as over the game (OverGame.ScaleIn: the game's height, never under 100 %, × 크기), so the spot matches: a card
        // drawn smaller here stood clear of the edge where the real one was pushed back in (user, 2026-12-06)
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, k = Math.Max(1, _screen.Height / 1080.0 / dpi) * dpi * p.Scale(_live);
        e.LayoutTransform = new ScaleTransform(k, k);
        e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (l, t) = p.Spot(_live);
        var at = p.Place(new PixelRect(0, 0, (int)_screen.Width, (int)_screen.Height), (int)Math.Ceiling(e.DesiredSize.Width), (int)Math.Ceiling(e.DesiredSize.Height), l, t);
        Canvas.SetLeft(e, at.X);
        Canvas.SetTop(e, at.Y);
    }

    void PanelDown(InfoPanel p, MouseButtonEventArgs e)
    {
        if (p.Element is not { } el) return;
        (_picked, _pickedDebuff) = (null, null);
        ShowPick();
        Selected?.Invoke(new(p.Kind, null, null));
        (p.Grab, p.From, p.Moved) = (e.GetPosition(_world), (Canvas.GetLeft(el), Canvas.GetTop(el)), false);
        el.CaptureMouse();
        Focus();
        e.Handled = true;   // the canvas's own drag never starts
    }

    void PanelMove(InfoPanel p, MouseEventArgs e)
    {
        if (p.Element is not { } el || p.Grab is not { } grab || !el.IsMouseCaptured) return;
        var at = e.GetPosition(_world);
        if (!p.Moved) { GestureStarted?.Invoke(); p.Moved = true; }
        double l = Math.Clamp(p.From.L + at.X - grab.X, 0, Math.Max(0, _screen.Width - el.ActualWidth));
        double t = Math.Clamp(p.From.T + at.Y - grab.Y, 0, Math.Max(0, _screen.Height - el.ActualHeight));
        Canvas.SetLeft(el, l);
        Canvas.SetTop(el, t);
        p.SetSpot(_live, l / _screen.Width, t / _screen.Height);
        e.Handled = true;
    }

    void PanelUp(InfoPanel p, MouseButtonEventArgs e)
    {
        if (p.Element is not { } el || p.Grab is null) return;
        bool moved = p.Moved;
        el.ReleaseMouseCapture();
        if (moved) Changed?.Invoke();
        e.Handled = true;
    }
}
