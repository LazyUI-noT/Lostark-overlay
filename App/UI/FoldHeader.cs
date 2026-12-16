using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GaugeOverlay.App.UI;

/// <summary>The title line of something that folds (settings-redesign.plan.md): a chevron, the title, marks, and a one-line
/// summary on the right while it is folded. A section's header (<c>section</c>: 16 px, the page's rail of sections) or a skill
/// group card's title. Enter and Space click it; screen readers get the ExpandCollapse pattern.</summary>
internal sealed class FoldHeader : Button
{
    static readonly ControlTemplate Flat = BuildTemplate();

    readonly Path _chevron = new()
    {
        Data = Geometry.Parse("M 4,2 L 9,7 L 4,12"), StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        Width = 14, Height = 14, Margin = new(0, 0, Tokens.Space.Gap, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform()
    };
    readonly TextBlock _title, _summary;
    readonly StackPanel _marks = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Gap, 0, 0, 0) };
    // The section's main switch (copy-merge.plan.md B): beside the title, shown folded or open; its clicks don't fold.
    // The section's ? (its lead heading's help, which the folded page hides): after the title, before the marks.
    readonly Border _help = new() { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    readonly Border _switch = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Card, 0, 0, 0), Visibility = Visibility.Collapsed };
    readonly string _name;
    bool _open;

    public FoldHeader(string title, bool section)
    {
        _name = title;
        _title = new TextBlock { Text = title, FontSize = section ? Tokens.Font.Section : Tokens.Font.Body, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _summary = UiBuild.Muted(new TextBlock
        {
            FontSize = Tokens.Font.Hint, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new(Tokens.Space.Card, 0, 0, 0), Visibility = Visibility.Collapsed
        });
        _chevron.SetResourceReference(Shape.StrokeProperty, UiBuild.MutedKey);
        var line = new Grid();
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_help, 2);
        Grid.SetColumn(_marks, 3);
        Grid.SetColumn(_switch, 4);
        Grid.SetColumn(_summary, 5);
        line.Children.Add(_chevron);
        line.Children.Add(_title);
        line.Children.Add(_help);
        line.Children.Add(_marks);
        line.Children.Add(_switch);
        line.Children.Add(_summary);
        Content = line;
        Template = Flat;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Padding = new(Tokens.Space.Tight, section ? Tokens.Space.Block : Tokens.Space.Gap, Tokens.Space.Tight, section ? Tokens.Space.Block : Tokens.Space.Gap);
        MinHeight = section ? 48 : 0;
        KeyboardNavigation.SetAcceptsReturn(this, true);   // Enter, as Space, clicks it
        AutomationProperties.SetName(this, title);
        Open = false;
    }

    /// <summary>Adds a scope mark after the title.</summary>
    public void AddMark(UIElement mark) => _marks.Children.Add(mark);

    /// <summary>The section's main switch in the title line (null: none). The element is the section's own (<see cref="CardStack.HeaderSwitch"/>).</summary>
    public void SetSwitch(UIElement? element)
    {
        if (_switch.Child == element) return;
        _switch.Child = element;   // a Border lets go of it at once, so the section can take it back
        _switch.Visibility = element is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The ? text of what the header stands for (the section's lead): a ? after the title, and read by screen readers; null: none.</summary>
    public string? Help
    {
        set
        {
            if (value == _helpText) return;
            _helpText = value;
            AutomationProperties.SetHelpText(this, value ?? "");
            _help.Child = value is null ? null : UiBuild.HelpMark(value);
            _help.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
    string? _helpText;

    /// <summary>Whether the feature behind the header is on: the title reads in full colour or clearly dimmed, open or folded
    /// (user, 2026-12-13). Null (a group card with nothing to turn off): full colour while open.</summary>
    public bool? Lit
    {
        get => _lit;
        set
        {
            if (_lit == value) return;
            _lit = value;
            Paint();
        }
    }
    bool? _lit;

    void Paint()
    {
        if (_lit ?? _open) _title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush"); else UiBuild.Muted(_title);   // not cleared: the Button's own foreground reads near-black on the dark themes
        _title.Opacity = _chevron.Opacity = _lit == false ? OffOpacity : 1;
        _marks.Opacity = _lit == false ? OffOpacity : _open || _lit == true ? 1 : 0.7;
    }
    const double OffOpacity = 0.5;

    /// <summary>Open: the chevron points down; folded: the summary shows (<see cref="Lit"/> says the title's colour).</summary>
    public bool Open
    {
        get => _open;
        set
        {
            _open = value;
            var turn = (RotateTransform)_chevron.RenderTransform;
            double from = turn.Angle, to = value ? 90 : 0;
            turn.Angle = to;
            if (Turns && IsLoaded && from != to && UiMotion.Moves) turn.BeginAnimation(RotateTransform.AngleProperty, UiMotion.Eased(from, to, UiMotion.OpenTime));   // turns with the slide
            Paint();
            _summary.Visibility = !value && _summary.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Rename();
            if (Peer is { } peer) peer.Raise(value);
        }
    }

    /// <summary>The next <see cref="Open"/> turns the chevron (set while the body slides).</summary>
    public bool Turns { get; set; }

    /// <summary>The one line shown on the right while folded; empty: none.</summary>
    public string Summary
    {
        get => _summary.Text;
        set
        {
            _summary.Text = value;
            _summary.Visibility = !_open && value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Rename();
        }
    }

    /// <summary>Read with the name, so a folded header says what it holds.</summary>
    void Rename() => AutomationProperties.SetName(this, _summary.Text.Length > 0 && !_open ? $"{_name}, {_summary.Text}" : _name);

    FoldHeaderPeer? Peer => UIElementAutomationPeer.FromElement(this) as FoldHeaderPeer;

    protected override AutomationPeer OnCreateAutomationPeer() => new FoldHeaderPeer(this);

    static ControlTemplate BuildTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "frame");
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(Tokens.Radius.Control));
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding(nameof(Padding)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(FoldHeader)) { VisualTree = border };
        template.Triggers.Add(new Trigger { Property = IsMouseOverProperty, Value = true, Setters = { new Setter(Border.BackgroundProperty, new DynamicResourceExtension("SubtleFillColorSecondaryBrush"), "frame") } });
        return template;
    }

    /// <summary>Button's pattern plus ExpandCollapse: the state is the header's <see cref="Open"/>; a click toggles it.</summary>
    sealed class FoldHeaderPeer(FoldHeader owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public ExpandCollapseState ExpandCollapseState => owner.Open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand() { if (!owner.Open) owner.RaiseEvent(new RoutedEventArgs(ClickEvent)); }

        public void Collapse() { if (owner.Open) owner.RaiseEvent(new RoutedEventArgs(ClickEvent)); }

        public override object GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPattern(patternInterface);

        public void Raise(bool open) => RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
            open ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded, open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);
    }
}
