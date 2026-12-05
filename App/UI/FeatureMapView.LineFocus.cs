using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>One line in focus (timeline-fold-map-focus.plan.md B): while a box's needs view is up, the mouse moved onto one of
/// its lines thickens that line, fades the rest and their rings, rings the inner part it feeds, and shows a card by the mouse
/// (<see cref="FeatureMap.LineCard"/>). Leaving both box and line for <see cref="LeaveGrace"/> ends the view.</summary>
internal sealed partial class FeatureMapView
{
    /// <summary>How far from a line the mouse still takes it (the 30 px the user tried in the mock), and the focus line's ends.</summary>
    const double Reach = 30, StationGrown = 2, CardWidth = 300, CardGap = 16;
    static readonly TimeSpan LeaveGrace = TimeSpan.FromMilliseconds(250);
    readonly DispatcherTimer _leaveWait = new() { Interval = LeaveGrace };
    static readonly Transform Grown = Frozen(new ScaleTransform(StationGrown, StationGrown));
    Drawn? _focusLine;

    readonly List<UIElement> _focusMarks = [];   // the card and the inner part's ring, cleared with the focus
    string? _demoLine;

    /// <summary>--map-line-hover=from:to: that line in focus, the card at its middle, through rebuilds (with --map-hover on its box).</summary>
    internal string? DemoLineFocus { init => _demoLine = value; }

    /// <summary>가장 가까운 선 (user 2026-11-23, picked over wider hit rings): on the empty map, while a box's lines are lit, the
    /// lit line nearest the mouse within <see cref="Reach"/> takes the focus; no aiming at a 3 px line or its station.
    /// Also on the bare face of the hovered box's group (<see cref="OnGroupFace"/>); over a title, a toggle or anything else on
    /// the map, the focus lets go (the box's own grace keeps its view).</summary>
    void Aim(MouseEventArgs e)
    {
        if (_pan is not null) return;
        var at = e.GetPosition(this);
        if (e.OriginalSource != this && !OnGroupFace(e.OriginalSource))
        {
            if (_focusLine is { } held) LeaveLine(held);
            return;
        }
        var need = NeedFocus()?.Boxes;   // once per move, not once per line
        var lit = _hover is null ? [] : _lines.Where(d => Answers(d, need)).ToList();
        int? k = MetroRoute.Nearest(new(at.X, at.Y), [.. lit.Select(d => d.Corners)], Reach);
        if (k is not { } i)
        {
            if (_focusLine is { } held) LeaveLine(held);
            return;
        }
        if (lit[i] == _focusLine) PlaceCard(at);
        else
        {
            HidePreview();   // on a box's face: the line's card, not the box's
            EnterLine(lit[i], at);
        }
    }

    /// <summary>The bare face (not a title, switch or chip) of the hovered box or a box of its group: the lines into the boxes
    /// inside 타임라인 end within its frame, so the frame aims like the empty map (user 2026-11-23).</summary>
    bool OnGroupFace(object source) =>
        source is Border b && _hover is { } h && _faces.Any(kv => kv.Value == b && TopOf(kv.Key) == TopOf(h));

    /// <summary>Lines answer while a box is hovered, only the ones it keeps bright: in a needs view where the data comes from
    /// (trigger A, user 2026-11-22), over a box without one (the 화면 인식 column) where its own lines lead (user 2026-11-23).</summary>
    bool Answers(Drawn d) => Answers(d, NeedFocus()?.Boxes);

    bool Answers(Drawn d, IReadOnlyDictionary<string, (MapNeedRole Role, bool Off, bool Optional)>? need) =>
        need is not null ? InNeedView(d, need) : _hover is { } box && OfGroup(d, box);

    /// <summary>A line of <paramref name="box"/>'s group: an outer box and the boxes inside it count as one, so the lines of
    /// 스킬 아이콘 answer over 타임라인 and the other way round (user 2026-11-23).</summary>
    bool OfGroup(Drawn d, string box) => TopOf(d.Link.From) == TopOf(box) || TopOf(d.Link.To) == TopOf(box);

    void EnterLine(Drawn drawn, Point at)
    {
        if (!Answers(drawn)) return;
        _leaveWait.Stop();
        if (_focusLine != drawn) ClearFocusMarks();   // straight from one line to the next: the old card goes
        _focusLine = drawn;
        Highlight();
        ShowCard(drawn, at);
    }

    void LeaveLine(Drawn drawn)
    {
        if (_focusLine != drawn) return;
        _focusLine = null;
        Highlight();
        LeaveSoon();
    }

    /// <summary>Off the box: the view waits <see cref="LeaveGrace"/> for the mouse to reach one of its lines.</summary>
    void LeaveSoon()
    {
        _leaveWait.Stop();
        _leaveWait.Start();
    }

    void LeftForGood(object? sender, EventArgs e)
    {
        _leaveWait.Stop();
        if (_focusLine is not null || _demoHover is not null || _hover is { } id && _faces.TryGetValue(id, out var face) && face.IsMouseOver) return;
        // From an inner box onto its outer frame: the outer face's MouseEnter doesn't fire again, so the group keeps the hover here.
        _hover = _hover is { } was ? _faces.FirstOrDefault(kv => kv.Value.IsMouseOver && TopOf(kv.Key) == TopOf(was)).Key : null;
        Highlight();
    }

    bool InNeedView(Drawn d, IReadOnlyDictionary<string, (MapNeedRole Role, bool Off, bool Optional)> boxes) =>
        boxes.ContainsKey(d.Link.From) && (d.Link.To == _hover || boxes.ContainsKey(d.Link.To));

    /// <summary>The focus line's part of <see cref="Highlight"/>: its rings and line words; the card and inner ring drawn once.</summary>
    void HighlightLine()
    {
        foreach (var d in _lines)
            foreach (var s in d.Stations) s.RenderTransform = d == _focusLine ? Grown : Transform.Identity;   // the ends grow in focus
        if (_focusLine is not { } f)
        {
            ClearFocusMarks();
            foreach (var ring in _rings) ring.Opacity = 1;
            return;
        }
        foreach (var d in _lines)
        {
            bool mine = d == f;
            d.Line.StrokeThickness = mine ? FocusWidth : LineWidth;
            d.Line.Opacity = mine ? 1 : FadedLine;
            d.Casing.Opacity = mine ? 1 : FadedCasing;
            foreach (var s in d.Stations) s.Opacity = mine ? 1 : FadedCasing;
            if (d.Tag is not null) d.Tag.Visibility = mine ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var (id, parts) in _ringParts) foreach (var part in parts) part.Opacity = id == f.Link.From ? 1 : FadedBox;
        if (_focusMarks.Count == 0 && _byId[f.Link.To].Inside is not null)
            _focusMarks.AddRange(Ring(f.Link.To, HoverRing, false, null));
    }

    void ClearFocusMarks()
    {
        foreach (var mark in _focusMarks) Children.Remove(mark);
        _focusMarks.Clear();
        _card = null;
    }

    Border? _card;

    void ShowCard(Drawn drawn, Point at)
    {
        var edges = FeatureMap.Edges.Where(e => !e.Party && Shown(e.From) == drawn.Link.From && Shown(e.To) == drawn.Link.To);
        var body = new StackPanel { Width = CardWidth };
        foreach (var card in edges.Select(FeatureMap.LineCard)) body.Children.Add(CardPart(card, body.Children.Count > 0));
        if (body.Children.Count == 0) return;
        _card = new Border { Child = body, Padding = new(Tokens.Space.Gap + 2), CornerRadius = new(8), BorderThickness = new(1), IsHitTestVisible = false };
        _card.SetResourceReference(Border.BackgroundProperty, Themes.CardBrushKey);
        _card.SetResourceReference(Border.BorderBrushProperty, Themes.StrokeBrushKey);
        Panel.SetZIndex(_card, 10);
        Children.Add(_card);
        _focusMarks.Add(_card);
        PlaceCard(at);
    }

    static StackPanel CardPart(MapLineCard card, bool notFirst)
    {
        var part = new StackPanel { Margin = new(0, notFirst ? Tokens.Space.Gap : 0, 0, 0) };
        part.Children.Add(new TextBlock { Text = $"{card.Source} → {card.Box}{(card.Part is { } p ? $" · {p}" : "")}", FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        if (card.Word is { } word) part.Children.Add(new TextBlock { Text = word, FontSize = Tokens.Font.Hint, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
        part.Children.Add(new TextBlock { Text = card.Gives, Margin = new(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
        if (card.Picture is { } file)
            part.Children.Add(new System.Windows.Controls.Image { Source = Picture(file), Margin = new(0, Tokens.Space.Gap, 0, 0), Stretch = Stretch.Uniform, MaxHeight = 160 });
        return part;
    }

    static readonly Dictionary<string, BitmapImage> Pictures = [];

    /// <summary>설정 hid: the decoded line pictures go (decoded again when a line is focused). UI thread only.</summary>
    internal static void LetGoPictures() => Pictures.Clear();

    /// <summary>A line picture, decoded once while 설정 is open (24 files, UI thread only).</summary>
    static BitmapImage Picture(string file)
    {
        if (Pictures.TryGetValue(file, out var cached)) return cached;
        var image = new BitmapImage(new Uri($"pack://application:,,,/Assets/map/lines/{file}"));
        image.Freeze();
        return Pictures[file] = image;
    }

    /// <summary>Right of and below the mouse, flipped left or up where the shown part of the map ends, then kept inside it
    /// (top and left win when the card is taller or wider than what the viewer shows).</summary>
    void PlaceCard(Point at)
    {
        if (_card is null) return;
        _card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _card.DesiredSize;
        var shown = ShownArea();
        double x = at.X + CardGap + size.Width > shown.Right ? at.X - CardGap - size.Width : at.X + CardGap;
        double y = at.Y + CardGap + size.Height > shown.Bottom ? at.Y - CardGap - size.Height : at.Y + CardGap;
        SetLeft(_card, Math.Max(shown.Left, Math.Min(x, shown.Right - size.Width)));
        SetTop(_card, Math.Max(shown.Top, Math.Min(y, shown.Bottom - size.Height)));
    }

    /// <summary>The part of the map on screen, in the map's own coordinates: the map cut by every scroll viewer round it (its
    /// own and the page's) and by the window.</summary>
    Rect ShownArea()
    {
        var shown = new Rect(0, 0, Width, Height);
        for (var at = VisualTreeHelper.GetParent(this); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is ScrollViewer viewer)
                shown.Intersect(new Rect(viewer.TranslatePoint(new Point(0, 0), this), new Size(viewer.ViewportWidth, viewer.ViewportHeight)));
            else if (at is Window window && window.Content is FrameworkElement content)
                shown.Intersect(new Rect(content.TranslatePoint(new Point(0, 0), this), new Size(content.ActualWidth, content.ActualHeight)));
        }
        return shown.IsEmpty ? new Rect(0, 0, Width, Height) : shown;
    }

    /// <summary>--map-line-hover: once the map is drawn, the line as if the mouse were on its middle.</summary>
    void DemoFocusLine()
    {
        if (_demoLine?.Split(':') is not [var from, var to] || _lines.FirstOrDefault(d => d.Link.From == Shown(from) && d.Link.To == Shown(to)) is not { } drawn) return;
        var bounds = drawn.Line.Data.Bounds;
        EnterLine(drawn, new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2));
    }
}
