using System.Windows;
using System.Windows.Controls;

namespace GaugeOverlay.App.UI;

/// <summary>An area with several sections as one page of stacked headers (settings-redesign.plan.md): one section open, the
/// others folded, dimmed, each with a one-line summary. A click on a header opens it and folds the rest, a click on the open
/// one folds it too (all folded; user, 2026-11-25); the page's own
/// panels stay the sections' persistent ones, only moved into a host here (<see cref="Release"/> gives them back).</summary>
internal sealed class SectionFold
{
    /// <summary>One section: its panel, the scope mark of its header (null: none), and the summary shown while folded.</summary>
    internal sealed record Entry(string Name, StackPanel Panel, ScopeMarkView? Mark, Func<string>? Summary);

    readonly List<(Entry Entry, FoldHeader Header, Border Body)> _parts = [];
    readonly Action<string?> _opened;
    readonly List<Action> _unhook = [];
    int _slide, _pending;

    /// <summary>A click starts bodies sliding (before the first moves): what is drawn over them, such as the NEW dots, goes.</summary>
    public event Action? Moving;

    /// <summary>Every body is at its end state again, after a click (at once when nothing slides).</summary>
    public event Action? Settled;

    /// <summary>The tallest body on screen now (the motion recording's number for a frame).</summary>
    public double BodyHeight => _parts.Max(p => p.Body.Visibility == Visibility.Visible ? p.Body.ActualHeight : 0);

    /// <summary>Bodies are sliding.</summary>
    public bool Sliding => _pending > 0;

    /// <summary>The headers and bodies, in order, under a hairline each.</summary>
    public StackPanel Root { get; } = new();

    /// <param name="open">The section open at first; null: all folded.</param>
    /// <param name="opened">Called after a header was clicked: the section it opened, or null when it folded the open one.</param>
    public SectionFold(IEnumerable<Entry> entries, string? open, Action<string?> opened)
    {
        _opened = opened;
        foreach (var entry in entries)
        {
            var header = new FoldHeader(entry.Name, section: true) { Help = (entry.Panel as CardStack)?.LeadHelp };
            if (entry.Mark is { } mark) header.AddMark(mark);
            var body = new Border { ClipToBounds = true, Padding = new(Tokens.Space.Page - Tokens.Space.Gap, 0, Tokens.Space.Tight, Tokens.Space.Section), Child = entry.Panel };
            if (entry.Panel is CardStack cards)
            {
                cards.HidesLeadHeading = true;   // the header names the section, and shows its main switch
                void Take() { header.SetSwitch(cards.HeaderSwitch); header.Lit = cards.IsOn; }
                Take();
                cards.HeaderSwitchChanged += Take;
                void Help() => header.Help = cards.LeadHelp;   // a refill puts the heading back after this header was built
                cards.ChildrenChanged += Help;
                _unhook.Add(() => { cards.HeaderSwitchChanged -= Take; cards.ChildrenChanged -= Help; header.SetSwitch(null); });
            }
            var name = entry.Name;
            header.Click += (_, _) =>
            {
                string? next = header.Open ? null : name;
                Open(next, animate: true);
                _opened(next);
            };
            header.Lit ??= true;
            var host = new Border { BorderThickness = new(0, 1, 0, 0), Child = new StackPanel { Children = { header, body } } };
            host.SetResourceReference(Border.BorderBrushProperty, Themes.StrokeBrushKey);
            Root.Children.Add(host);
            _parts.Add((entry, header, body));
        }
        var last = new Border { Height = 1 };
        last.SetResourceReference(Border.BackgroundProperty, Themes.StrokeBrushKey);
        Root.Children.Add(last);
        Open(open);
    }

    /// <summary>Opens <paramref name="name"/> (null: none) and folds the others; the folded headers read their summaries again.</summary>
    public void Open(string? name, bool animate = false)
    {
        int slide = ++_slide;
        _pending = _parts.Count;
        if (animate) Moving?.Invoke();
        foreach (var (entry, header, body) in _parts)
        {
            bool open = entry.Name == name;
            header.Summary = open ? "" : entry.Summary?.Invoke() ?? "";
            header.Turns = animate;
            header.Open = open;
            void Done()
            {
                if (slide != _slide || --_pending > 0) return;
                _pending = 0;
                if (animate) Settled?.Invoke();
            }
            if (animate) UiMotion.Slide(body, open, Done);
            else { body.Visibility = open ? Visibility.Visible : Visibility.Collapsed; Done(); }
        }
    }

    /// <summary>The headers' colour and folded summaries again, after an edit or another 편집 중 pick.</summary>
    public void RefreshLit()
    {
        foreach (var (entry, header, _) in _parts)
        {
            header.Lit = (entry.Panel as CardStack)?.IsOn ?? true;
            header.Summary = header.Open ? "" : entry.Summary?.Invoke() ?? "";
        }
    }

    /// <summary>The panels leave their hosts and show their lead heading again, to be shown elsewhere (the inspector, a rebuilt page).</summary>
    public void Release()
    {
        foreach (var unhook in _unhook) unhook();   // the switches leave the headers first, so the panels can take them back
        _unhook.Clear();
        foreach (var (entry, _, body) in _parts)
        {
            body.Child = null;
            if (entry.Panel is CardStack cards) cards.HidesLeadHeading = false;
        }
    }
}
