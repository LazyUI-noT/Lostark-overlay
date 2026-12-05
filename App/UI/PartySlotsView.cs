using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>A fight's 파티 자리 in 전투 기록 (party-mates.plan.md; sample reference/0.27/party-slots-sample.html): my party's
/// other 3 as emblems, dealer · dealer · support, each clicked to pick its 직업각인 from a search. The timeline puts my own
/// slot first, in a yellow border. Tooltip wording is the approved sample's.</summary>
static class PartySlotsView
{
    const double SlotSize = 24, EmblemSize = 20, PlusSize = 12, PopupWidth = 280, ListHeight = 240;
    static readonly Brush Green = Frozen(Color.FromRgb(0x3F, 0xBF, 0x5A));
    static readonly Brush Mine = Frozen(Color.FromRgb(0xE6, 0xB4, 0x22));
    static readonly Brush Edge = Frozen(Color.FromRgb(0x6A, 0x6A, 0x6A));
    static readonly Brush PlusText = Frozen(Color.FromRgb(0x0B, 0x2A, 0x12));


    /// <summary>The slots of <paramref name="r"/>; <paramref name="pick"/> saves a slot's new 직업각인 (null: not editable).
    /// <paramref name="withMe"/> puts my own slot first (the timeline).</summary>
    public static Panel Of(FightRecord r, IReadOnlyList<ClassInfo> classes, Action<int, RecordMate?>? pick, bool withMe = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (withMe && classes.FirstOrDefault(c => c.Name == r.MyClassName) is { } me)
        {
            var mine = Slot(Badge(me.Id, PartyMates.IsSupport(classes, me.Id, r.MySubclass)), Mine, dashed: false);
            mine.ToolTip = $"나 · {me.Name}" + (r.MySubclass is { } s ? $" · {s}" : "");
            mine.Margin = new(0, 0, Tokens.Space.Gap, 0);
            row.Children.Add(mine);
        }
        var mates = PartyMates.Of(r.Mates);
        for (int i = 0; i < PartyMates.Count; i++)
        {
            var slot = MateSlot(r, mates[i], i, classes);
            slot.Margin = new(i == 0 ? 0 : Tokens.Space.Tight + 2, 0, 0, 0);
            AutomationProperties.SetName(slot, slot.ToolTip as string);
            if (pick is not null) Clickable(slot, i, mates[i], classes, pick);
            row.Children.Add(slot);
        }
        if (r.Mates is not null && !PartyMates.SupportFound(r.Mates))
            row.Children.Add(UiBuild.Muted(new TextBlock { Text = "서포터: 확인 안 됨", FontSize = Tokens.Font.Hint, Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }));
        return row;
    }

    static FrameworkElement MateSlot(FightRecord r, RecordMate? m, int index, IReadOnlyList<ClassInfo> classes)
    {
        bool supportSlot = index == PartyMates.SupportSlot;
        if (m is null || classes.FirstOrDefault(c => c.Id == m.ClassId) is not { } cls)
        {
            bool unseen = supportSlot && r.Mates is not null;   // a new record that saw no support: ?, else an old record's empty slot: +
            var mark = new TextBlock
            {
                Text = unseen ? "?" : "+", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = supportSlot ? Green : Edge,
            };
            var empty = Slot(mark, supportSlot ? Green : Edge, dashed: true);
            empty.ToolTip = unseen ? "서포터: 확인 안 됨 · 눌러서 고르기" : supportSlot ? "서포터 자리 · 눌러서 고르기" : "눌러서 직업각인 고르기";
            return empty;
        }
        bool classOnly = m.Subclass is null;
        var badge = Badge(cls.Id, PartyMates.IsSupport(classes, cls.Id, m.Subclass));
        if (classOnly) badge.Opacity = 0.75;
        var slot = Slot(badge, Edge, dashed: classOnly);
        slot.ToolTip = $"{cls.Name} · {m.Subclass ?? "직업각인 미확인"} ({SourceText(m.Source)})";
        return slot;
    }

    static string SourceText(MateSource source) => source switch
    {
        MateSource.직접 => "직접 고름",
        MateSource.각성기 => "각성기로 확인",
        _ => "파티창",
    };

    /// <summary>A 24 px square with <paramref name="content"/> in it, its edge solid or dashed.</summary>
    static Grid Slot(UIElement content, Brush edge, bool dashed)
    {
        var grid = new Grid { Width = SlotSize, Height = SlotSize, Background = Brushes.Transparent };
        grid.Children.Add(new Rectangle
        {
            Stroke = edge, StrokeThickness = dashed ? 1.5 : 1, RadiusX = Tokens.Radius.Control, RadiusY = Tokens.Radius.Control,
            StrokeDashArray = dashed ? [3, 2] : null,
        });
        grid.Children.Add(content);
        return grid;
    }

    /// <summary>A class emblem, with a green + on a support 직업각인 (user, 2026-11-22: wherever a support's emblem is drawn).</summary>
    public static FrameworkElement Badge(int classId, bool support, double size = EmblemSize)
    {
        var grid = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (Emblems.For(classId) is { } emblem) grid.Children.Add(new System.Windows.Controls.Image { Source = emblem, Width = size, Height = size });
        else grid.Children.Add(new TextBlock { Text = Emblems.Class(classId)?.Name[..1] ?? "?", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        if (support)
            grid.Children.Add(new Border
            {
                Width = PlusSize, Height = PlusSize, CornerRadius = new(PlusSize / 2), Background = Green,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, -5, -5),
                Child = new TextBlock
                {
                    Text = "+", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = PlusText,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, -2, 0, 0),
                },
            });
        return grid;
    }

    /// <summary>A click (or Enter / Space) opens the slot's search; the click doesn't reach the row (which opens the fight).</summary>
    static void Clickable(FrameworkElement slot, int index, RecordMate? now, IReadOnlyList<ClassInfo> classes, Action<int, RecordMate?> pick)
    {
        slot.Cursor = Cursors.Hand;
        slot.Focusable = true;
        slot.MouseLeftButtonDown += (_, e) => e.Handled = true;
        slot.MouseLeftButtonUp += (_, e) => { e.Handled = true; Open(slot, index, now, classes, pick); };
        slot.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            Open(slot, index, now, classes, pick);
        };
    }

    sealed record Choice(int ClassId, string Subclass, string Text);

    /// <summary>The slot's search: its 직업각인 (PartyMates.Choices) filtered as typed, ↑/↓ and Enter or a click to pick,
    /// 비우기 to empty the slot, Esc or a click outside to close.</summary>
    static void Open(FrameworkElement slot, int index, RecordMate? now, IReadOnlyList<ClassInfo> classes, Action<int, RecordMate?> pick)
    {
        bool support = index == PartyMates.SupportSlot;
        var choices = PartyMates.Choices(classes, index)
            .Select(c => new Choice(c.ClassId, c.Subclass, $"{classes.First(x => x.Id == c.ClassId).Name} · {c.Subclass}")).ToList();
        var box = new TextBox { Margin = new(0, 0, 0, Tokens.Space.Tight) };
        AutomationProperties.SetName(box, "직업 검색");
        var list = new ListBox { MaxHeight = ListHeight, BorderThickness = new(0), Background = Brushes.Transparent };
        var clear = new Button { Content = "비우기", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Tight, 0, 0), IsEnabled = now is not null };
        var drop = new Border
        {
            Width = PopupWidth, BorderThickness = new(1), CornerRadius = new(Tokens.Radius.Card), Padding = new(Tokens.Space.Gap),
            Child = new StackPanel { Children = { box, list, clear } },
        };
        drop.SetResourceReference(Border.BackgroundProperty, "ComboBoxDropDownBackground");   // the theme's dropdown look, as TypeAhead
        drop.SetResourceReference(Border.BorderBrushProperty, "ComboBoxDropDownBorderBrush");
        var popup = new Popup { PlacementTarget = slot, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = drop };

        void Choose(RecordMate? mate) { popup.IsOpen = false; pick(index, mate); }
        RecordMate? Marked() => list.SelectedItem is ListBoxItem { Tag: Choice c } ? new RecordMate(c.ClassId, c.Subclass, MateSource.직접) : null;
        void Fill()
        {
            list.Items.Clear();
            foreach (var c in choices.Where(c => string.IsNullOrWhiteSpace(box.Text) || ClassPicker.Matches(c.Text, box.Text)))
                list.Items.Add(new ListBoxItem
                {
                    Tag = c, Padding = new(Tokens.Space.Tight),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children = { Badge(c.ClassId, support, 18), new TextBlock { Text = c.Text, Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } },
                    },
                });
            list.SelectedIndex = list.Items.Count > 0 ? 0 : -1;
        }
        box.TextChanged += (_, _) => Fill();
        box.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Down: list.SelectedIndex = Math.Min(list.SelectedIndex + 1, list.Items.Count - 1); break;
                case Key.Up: list.SelectedIndex = Math.Max(list.SelectedIndex - 1, 0); break;
                case Key.Enter when Marked() is { } m: Choose(m); break;
                default: return;
            }
            if (list.SelectedItem is { } item) list.ScrollIntoView(item);
            e.Handled = true;
        };
        drop.PreviewKeyDown += (_, e) =>   // Esc wherever focus is: the box, the list or 비우기
        {
            if (e.Key != Key.Escape) return;
            popup.IsOpen = false;
            e.Handled = true;
        };
        // Only a release on a row picks: not the scrollbar, the padding, or a press begun elsewhere.
        list.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject hit && ItemsControl.ContainerFromElement(list, hit) is ListBoxItem { Tag: Choice c })
                Choose(new RecordMate(c.ClassId, c.Subclass, MateSource.직접));
        };
        list.KeyDown += (_, e) => { if (e.Key == Key.Enter && Marked() is { } m) Choose(m); };
        clear.Click += (_, _) => Choose(null);
        Fill();
        drop.Loaded += (_, _) => Keyboard.Focus(box);   // the popup's window exists only now
        popup.IsOpen = true;
    }
}
