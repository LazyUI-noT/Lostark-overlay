using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GaugeOverlay.App.UI;

/// <summary>How a stack child that is a title takes part in the cards (<see cref="CardStack.SetTitle"/>).</summary>
public enum CardTitle
{
    /// <summary>Not a title.</summary>
    None,
    /// <summary>A group's heading: drawn inside the top of the card of the rows after it; with no row right after it, a plain heading between cards.</summary>
    Heading,
    /// <summary>A folding group's title: always the top of its own card, with or without rows under it.</summary>
    Fold,
}

/// <summary>A settings section laid out as Windows 11's setting cards: each run of rows sits in one rounded card, a hairline
/// between rows; headings (<see cref="SetBreak"/>) and nested card stacks stand between the cards, at full width. A group's
/// title (<see cref="SetTitle"/>) sits inside the top of its card (settings-redesign.plan.md, titled cards). Children are added as
/// to a StackPanel, so the Fill methods build sections as before.</summary>
public sealed class CardStack : StackPanel
{
    const double PadX = 16, PadY = 8, Gap = 8, TitleGap = 8, Radius = 6;

    public static readonly DependencyProperty CardBrushProperty = DependencyProperty.Register(nameof(CardBrush), typeof(Brush), typeof(CardStack),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeBrushProperty = DependencyProperty.Register(nameof(StrokeBrush), typeof(Brush), typeof(CardStack),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Marks a child that stands between the cards (a heading) rather than in one.</summary>
    public static readonly DependencyProperty BreakProperty = DependencyProperty.RegisterAttached("Break", typeof(bool), typeof(CardStack),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    /// <summary>Marks a heading as a group's title: it starts a card and is drawn inside it.</summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.RegisterAttached("Title", typeof(CardTitle), typeof(CardStack),
        new FrameworkPropertyMetadata(CardTitle.None, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    /// <summary>The page already names this section (a folding header): its first child, a heading, is not shown.</summary>
    public static readonly DependencyProperty HidesLeadHeadingProperty = DependencyProperty.Register(nameof(HidesLeadHeading), typeof(bool), typeof(CardStack),
        new FrameworkPropertyMetadata(false, (d, _) => ((CardStack)d).ApplyLeadHeading()));

    public static void SetBreak(UIElement e, bool value) => e.SetValue(BreakProperty, value);
    public static void SetTitle(UIElement e, CardTitle value) => e.SetValue(TitleProperty, value);
    public static CardTitle GetTitle(UIElement e) => (CardTitle)e.GetValue(TitleProperty);

    public Brush? CardBrush { get => (Brush?)GetValue(CardBrushProperty); set => SetValue(CardBrushProperty, value); }
    public Brush? StrokeBrush { get => (Brush?)GetValue(StrokeBrushProperty); set => SetValue(StrokeBrushProperty, value); }
    public bool HidesLeadHeading { get => (bool)GetValue(HidesLeadHeadingProperty); set => SetValue(HidesLeadHeadingProperty, value); }

    /// <summary>The lead heading's ? text (the section's help), for the header that stands in for it; null: none.</summary>
    public string? LeadHelp => InternalChildren.Count > 0 && InternalChildren[0] is TextBlock t && GetTitle(t) == CardTitle.Heading
        ? t.Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Select(c => (c.Child as FrameworkElement)?.ToolTip as TextBlock).FirstOrDefault(x => x is not null)?.Text : null;

    // What the last arrange laid out, for OnRender: each card's rectangle and the lines between its rows.
    List<Rect> _cards = [];
    List<double> _lines = [];

    public CardStack()
    {
        SetResourceReference(CardBrushProperty, Themes.CardBrushKey);
        SetResourceReference(StrokeBrushProperty, Themes.StrokeBrushKey);
    }

    static bool InCard(UIElement e) => !(bool)e.GetValue(BreakProperty) && e is not CardStack && GetTitle(e) == CardTitle.None;

    /// <summary>A child came or went, so <see cref="LeadHelp"/> may have changed (a section refilled after its fold header was built).</summary>
    public event Action? ChildrenChanged;

    protected override void OnVisualChildrenChanged(DependencyObject added, DependencyObject removed)
    {
        base.OnVisualChildrenChanged(added, removed);
        ChildrenChanged?.Invoke();
        if (HidesLeadHeading) ApplyLeadHeading();
        if (added is UIElement row && row != _switch && _isOn is not null && !_switchScopeEnded)
        {
            _governed.Add(row);
            if (!_isOn()) Grey(row, true);
        }
        if (removed is UIElement gone && gone != _switch)
        {
            _governed.Remove(gone);
            _greyed.Remove(gone);
        }
    }

    void ApplyLeadHeading()
    {
        if (InternalChildren.Count > 0 && InternalChildren[0] is { } lead && GetTitle(lead) == CardTitle.Heading)
            lead.Visibility = HidesLeadHeading ? Visibility.Collapsed : Visibility.Visible;
        PlaceSwitch();
    }

    // ── the section's main switch (copy-merge.plan.md B) ──────────────

    UIElement? _switch;
    Func<bool>? _isOn;
    bool _switchScopeEnded;
    readonly HashSet<UIElement> _governed = [], _greyed = [];

    /// <summary>The section's main switch (its on/off), or null. In a folding page the header shows it (<see cref="SectionFold"/>);
    /// anywhere else (the inspector) it is this stack's first row, under the lead heading.</summary>
    public UIElement? HeaderSwitch => _switch;

    /// <summary>The switch was set or cleared: a header showing it takes the new one.</summary>
    public event Action? HeaderSwitchChanged;

    /// <summary>Sets the main switch (null: none here, as a section greyed by another's switch), right after the section is cleared. With <paramref name="isOn"/>, every row added after it
    /// (until <see cref="EndSwitchScope"/>) greys while it reads off; a <see cref="CheckBox"/> switch regreys them as it is clicked.</summary>
    public void SetHeaderSwitch(UIElement? element, Func<bool>? isOn)
    {
        ClearHeaderSwitch();
        (_switch, _isOn) = (element, isOn);
        if (element is CheckBox check) check.Click += OnSwitchClick;
        PlaceSwitch();
        HeaderSwitchChanged?.Invoke();
    }

    Func<bool>? _shows;

    /// <summary>What says this section's feature is on when it has no switch of its own to ask (it follows another section's).</summary>
    public void Follows(Func<bool> on) => _shows = on;

    /// <summary>The section's feature is on (its header reads bright); a section with nothing to turn off counts as on.</summary>
    public bool IsOn => (_shows ?? _isOn)?.Invoke() ?? true;

    /// <summary>A part with its own switch is on: the section doesn't start folded though its main switch is off.</summary>
    public bool KeepsOpen => _keepsOpen?.Invoke() ?? false;
    Func<bool>? _keepsOpen;

    public void KeepOpenWhile(Func<bool> on) => _keepsOpen = on;

    /// <summary>Rows added from here on don't follow the switch (a part with its own switch, as 전투자원 창).</summary>
    public void EndSwitchScope() => _switchScopeEnded = true;

    /// <summary>No main switch: called when the section is cleared to be filled again.</summary>
    public void ClearHeaderSwitch()
    {
        if (_switch is null && _isOn is null) return;
        if (_switch is CheckBox check) check.Click -= OnSwitchClick;
        if (_switch is not null && InternalChildren.Contains(_switch)) Children.Remove(_switch);
        foreach (var row in _greyed.ToList()) Grey(row, false);
        (_switch, _isOn, _switchScopeEnded) = (null, null, false);
        _governed.Clear();
        _greyed.Clear();
        HeaderSwitchChanged?.Invoke();
    }

    void OnSwitchClick(object sender, RoutedEventArgs e) => RefreshSwitch();

    /// <summary>The rows that follow the switch grey or come back with it.</summary>
    public void RefreshSwitch()
    {
        if (_isOn is null) return;
        bool on = _isOn();
        foreach (var row in _governed) Grey(row, !on);
    }

    void Grey(UIElement row, bool off)
    {
        if (off && row.IsEnabled) { row.IsEnabled = false; _greyed.Add(row); }
        else if (!off && _greyed.Remove(row)) row.IsEnabled = true;   // only what the switch greyed: a row off for its own reason stays off
        else return;
        if (row is not TextBlock) return;   // a note between the cards has no disabled look of its own
        if (off) row.Opacity = 0.5; else row.ClearValue(OpacityProperty);
    }

    /// <summary>The switch sits in the stack unless a header shows it (<see cref="HidesLeadHeading"/>).</summary>
    void PlaceSwitch()
    {
        if (_switch is null) return;
        bool inside = InternalChildren.Contains(_switch);
        if (HidesLeadHeading && inside) Children.Remove(_switch);
        else if (!HidesLeadHeading && !inside && VisualTreeHelper.GetParent(_switch) is null && LogicalTreeHelper.GetParent(_switch) is null)
        {
            int at = InternalChildren.Count > 0 && GetTitle(InternalChildren[0]) == CardTitle.Heading ? 1 : 0;
            Children.Insert(at, _switch);
        }
    }

    enum Kind { Row, Title, Between }

    /// <summary>Each visible child with how it is laid out: a row, a title inside a card, or something between the cards.</summary>
    List<(UIElement Child, Kind Kind)> Plan()
    {
        var shown = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        var plan = new List<(UIElement, Kind)>(shown.Count);
        for (int i = 0; i < shown.Count; i++)
        {
            var c = shown[i];
            var kind = GetTitle(c) switch
            {
                CardTitle.Fold => Kind.Title,
                CardTitle.Heading => i + 1 < shown.Count && InCard(shown[i + 1]) ? Kind.Title : Kind.Between,
                _ => InCard(c) ? Kind.Row : Kind.Between,
            };
            plan.Add((c, kind));
        }
        return plan;
    }

    protected override Size MeasureOverride(Size available)
    {
        double y = Flow(available.Width, null, null, null);
        double width = available.Width;
        double w = double.IsInfinity(width) ? InternalChildren.Cast<UIElement>().Select(c => c.DesiredSize.Width + 2 * PadX).DefaultIfEmpty(0).Max() : width;
        return new Size(w, y);
    }

    protected override Size ArrangeOverride(Size final)
    {
        List<Rect> cards = [];
        List<double> lines = [];
        Flow(final.Width, final, cards, lines);
        if (!cards.SequenceEqual(_cards) || !lines.SequenceEqual(_lines))
        {
            (_cards, _lines) = (cards, lines);
            InvalidateVisual();
        }
        return final;
    }

    /// <summary>The one flow for measuring (<paramref name="arrange"/> null) and arranging: returns the height. A card runs from
    /// its first row (or its title) to its last; the title takes the card's top padding in place of its own top margin, and the
    /// first row under it starts where the title's bottom margin ends.</summary>
    double Flow(double width, Size? arrange, List<Rect>? cards, List<double>? lines)
    {
        double y = 0, top = 0, inner = Math.Max(0, width - 2 * PadX);
        bool inCard = false, afterTitle = false, justClosed = false;
        void Close()
        {
            if (afterTitle) y += PadY;   // a title with no row under it
            cards?.Add(new Rect(0, top, width, y - top));
            y += Gap;
            (inCard, afterTitle, justClosed) = (false, false, true);
        }
        void Place(UIElement c, Rect slot)
        {
            if (arrange is not null) c.Arrange(slot);
        }
        foreach (var (c, kind) in Plan())
        {
            if (arrange is null) c.Measure(new Size(kind == Kind.Between ? width : inner, double.PositiveInfinity));
            double h = c.DesiredSize.Height;
            switch (kind)
            {
                case Kind.Row:
                    if (!inCard) (top, inCard) = (y, true);
                    else if (afterTitle) { y -= PadY; afterTitle = false; }
                    else lines?.Add(y);
                    Place(c, new Rect(PadX, y + PadY, inner, h));
                    y += h + 2 * PadY;
                    justClosed = false;
                    break;
                case Kind.Title:
                    {
                        if (inCard) Close();
                        if (justClosed) y += TitleGap;
                        double marginTop = (c as FrameworkElement)?.Margin.Top ?? 0;
                        (top, inCard, afterTitle, justClosed) = (y, true, true, false);
                        Place(c, new Rect(PadX, y + PadY - marginTop, inner, h));
                        y += PadY + h - marginTop;
                        break;
                    }
                default:
                    if (inCard) Close();
                    Place(c, new Rect(0, y, width, h));
                    y += h;
                    justClosed = false;
                    break;
            }
        }
        if (inCard) Close();
        return y;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var stroke = StrokeBrush is { } s ? new Pen(s, 1) : null;
        foreach (var card in _cards)
            dc.DrawRoundedRectangle(CardBrush, stroke, new Rect(card.X + 0.5, card.Y + 0.5, Math.Max(0, card.Width - 1), Math.Max(0, card.Height - 1)), Radius, Radius);
        if (stroke is null) return;
        foreach (double y in _lines) dc.DrawLine(stroke, new Point(PadX, y + 0.5), new Point(RenderSize.Width - PadX, y + 0.5));
    }
}
