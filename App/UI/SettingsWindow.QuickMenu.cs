using GaugeOverlay.App.Platform;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The right-click quick menus (canvas-quick-menu.plan.md 3) on 전투 캔버스 and the page previews: the box's rows, then
/// the window's (<see cref="QuickMenu"/>), and "설정에서 더 보기 →". A pick keeps the menu open and is one canvas undo step; a
/// left-click on the canvas or Esc closes it; a right-click elsewhere opens that one's instead.</summary>
public partial class SettingsWindow
{
    const double QuickMenuWidth = 260;
    const double QuickMenuMaxHeight = 480;   // taller menus scroll; 더 보기 stays at the bottom
    const int ShortChoice = 6;   // characters: choices this short sit side by side

    Popup? _quickMenu;
    CanvasBox _quickBox;
    bool _quickOnCanvas;   // opened on the editor (더 보기: the inspector) or a page preview (더 보기: the page's section)
    bool _quickInGame;     // opened on a window in 편집 모드: edits the played character, 더 보기 opens 설정 at the page

    /// <summary>Right-clicks on <paramref name="canvas"/> open its boxes' quick menus.</summary>
    void WireQuickMenu(OverlayCanvas canvas, bool editor)
    {
        canvas.QuickMenuRequested += box => OpenQuickMenu(box, canvas, editor);
        canvas.PreviewMouseLeftButtonDown += (_, _) => CloseQuickMenu();
    }

    void BuildQuickMenuKeys()
    {
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || _quickMenu is not { IsOpen: true }) return;
            CloseQuickMenu();
            e.Handled = true;
        };
        Deactivated += (_, _) => CloseQuickMenu();
        IsVisibleChanged += (_, _) => CloseQuickMenu();
    }

    QuickContext QuickContextFor(CanvasBox box)
    {
        if (_quickInGame)
        {
            SlotId? gameSlot = box.Part is { } gp && gp < Part.변화 ? (SlotId)gp : null;
            BuffKind? gameBuff = box.Part is { } gb && gb >= FreeLayout.FirstBuff ? (BuffKind)(gb - FreeLayout.FirstBuff) : null;
            return new(_s, _s, ActiveOrTemplate, _chars.Role == Role.서포터, gameSlot, gameBuff);
        }
        bool support = ShownSubclass is { } sh && sh.Class.RoleOf(sh.Sub) == Role.서포터;
        SlotId? slot = box.Part is { } p && p < Part.변화 ? (SlotId)p : null;
        BuffKind? buff = box.Part is { } b && b >= FreeLayout.FirstBuff ? (BuffKind)(b - FreeLayout.FirstBuff) : null;
        return new(_s, Target, ShownClass, support, slot, buff);
    }

    /// <summary>편집 모드's right-click on an in-game window (App wires each <see cref="OverlayWindow.QuickMenuRequested"/>).</summary>
    internal void OpenGameQuickMenu(string kind, Part? part, UIElement over) => OpenQuickMenu(new(kind, part, null), over, editor: false, inGame: true);

    void OpenQuickMenu(CanvasBox box, UIElement over, bool editor, bool inGame = false)
    {
        CloseQuickMenu();   // a right-click elsewhere: that one's menu instead
        (_quickBox, _quickOnCanvas, _quickInGame) = (box, editor, inGame);
        if (QuickMenu.For(box.Kind, QuickContextFor(box)) is null) return;
        _quickMenu = new Popup
        {
            PlacementTarget = over, Placement = PlacementMode.MousePoint, StaysOpen = true, AllowsTransparency = true,
            Child = QuickMenuCard(),
        };
        WindowStyles.FollowCapturePopup(_quickMenu);   // over an in-game window it follows 방송·캡처에서 숨김; over 설정 it doesn't
        _quickMenu.IsOpen = true;
    }

    internal void CloseQuickMenu()
    {
        if (_quickMenu is null) return;
        _quickMenu.IsOpen = false;
        _quickMenu = null;
    }

    /// <summary>The rows as the settings now say (a pick can show or hide others: 남은 초 under 세로 막대).</summary>
    void RefreshQuickMenu()
    {
        if (_quickMenu is { IsOpen: true } popup) popup.Child = QuickMenuCard();
    }

    FrameworkElement QuickMenuCard()
    {
        var c = QuickContextFor(_quickBox);
        var menu = QuickMenu.For(_quickBox.Kind, c);
        var list = new StackPanel();
        var foot = new StackPanel();
        var body = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(foot, Dock.Bottom);
        body.Children.Add(foot);
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = QuickMenuMaxHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var card = new Border
        {
            Width = QuickMenuWidth, Padding = new(Tokens.Space.Gap), CornerRadius = new(Tokens.Radius.Card), BorderThickness = new(1),
            Margin = new(Tokens.Space.Gap),   // room for the shadow
            Effect = new DropShadowEffect { ShadowDepth = 2, BlurRadius = 12, Opacity = 0.35 },
            Child = body,
        };
        card.Background = TryFindResource(NavBrushKey) as Brush ?? SystemColors.WindowBrush;
        card.BorderBrush = TryFindResource(StrokeBrushKey) as Brush ?? Brushes.Gray;
        card.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, TryFindResource("TextFillColorPrimaryBrush") as Brush ?? Foreground);   // a popup inherits nothing from the window
        System.Windows.Automation.AutomationProperties.SetName(card, $"{menu?.Window} 빠른 설정");
        if (menu is null) return card;
        list.Children.Add(new TextBlock { Text = menu.Window, FontWeight = FontWeights.SemiBold, FontSize = Tokens.Font.Body + 1, Margin = new(Tokens.Space.Tight, 0, 0, Tokens.Space.Tight) });
        if (menu.Box.Count > 0)
        {
            AddPart(list, BoxCaption(_quickBox), menu.Box, c);
            AddPart(list, $"{menu.Window} 전체", menu.WindowRows, c);
        }
        else AddPart(list, null, menu.WindowRows, c);
        foot.Children.Add(Rule());
        var more = new Button { Content = "설정에서 더 보기 →", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Tight, 0, 0) };
        more.Click += (_, _) => QuickMore(menu);
        foot.Children.Add(more);
        return card;
    }

    static string BoxCaption(CanvasBox box) => box.Kind == "BuffBar" ? "이 막대" : "이 칸";

    Separator Rule() => new() { Margin = new(0, Tokens.Space.Tight, 0, Tokens.Space.Tight), Background = TryFindResource(StrokeBrushKey) as Brush };

    void AddPart(StackPanel list, string? caption, IReadOnlyList<QuickRow> rows, QuickContext c)
    {
        if (rows.Count == 0) return;
        if (caption is not null)
        {
            if (list.Children.Count > 1) list.Children.Add(Rule());
            list.Children.Add(Muted(new TextBlock { Text = caption, FontSize = Tokens.Font.Body - 1, Margin = new(Tokens.Space.Tight, 0, 0, Tokens.Space.Hair) }));
        }
        foreach (var row in rows) list.Children.Add(row.IsSwitch ? QuickSwitch(row, c) : QuickChoice(row, c));
    }

    FrameworkElement QuickSwitch(QuickRow row, QuickContext c)
    {
        var box = new CheckBox { Content = new TextBlock { Text = row.Label, TextWrapping = TextWrapping.Wrap }, IsChecked = row.Get(c) != 0, Margin = new(Tokens.Space.Tight, Tokens.Space.Hair, 0, Tokens.Space.Hair), MinWidth = 0 };
        if (TryFindResource(typeof(CheckBox)) is Style style) box.Style = style;
        box.Click += (_, _) => QuickPick(row, box.IsChecked == true ? 1 : 0);
        return box;
    }

    FrameworkElement QuickChoice(QuickRow row, QuickContext c)
    {
        var panel = new StackPanel { Margin = new(Tokens.Space.Tight, Tokens.Space.Tight, 0, Tokens.Space.Hair) };
        panel.Children.Add(new TextBlock { Text = row.Label, Margin = new(0, 0, 0, Tokens.Space.Hair) });
        var options = QuickMenu.OptionsOf(row, c);
        // Short choices side by side (합쳐서 · 따로); long ones (정한 시간 동안 (5초)) one per line.
        Panel choices = options.All(o => o.Length <= ShortChoice) ? new WrapPanel() : new StackPanel();
        panel.Children.Add(choices);
        int now = row.Get(c);
        string group = $"quick-{row.Label}-{Guid.NewGuid():N}";
        for (int i = 0; i < options.Count; i++)
        {
            int at = i;
            var radio = new RadioButton { Content = new TextBlock { Text = options[i], TextWrapping = TextWrapping.Wrap }, GroupName = group, IsChecked = i == now, Margin = new(Tokens.Space.Gap, 0, Tokens.Space.Card, Tokens.Space.Hair), MinWidth = 0 };
            if (TryFindResource(typeof(RadioButton)) is Style style) radio.Style = style;
            radio.Checked += (_, _) => { if (at != row.Get(QuickContextFor(_quickBox))) QuickPick(row, at); };
            choices.Children.Add(radio);
        }
        System.Windows.Automation.AutomationProperties.SetName(panel, row.Label);
        return panel;
    }

    /// <summary>A pick: written where its 설정 row writes, one canvas undo step; the menu stays open with the rows as they are now.</summary>
    void QuickPick(QuickRow row, int value)
    {
        CanvasEdit(() =>
        {
            row.Set(QuickContextFor(_quickBox), value);
            Changed();
        });
        LayoutChanged?.Invoke();   // a window shown or hidden, a direction changed
        Dispatcher.BeginInvoke(() =>
        {
            BuildAll();   // the 설정 rows and the inspector show the pick
            RefreshQuickMenu();
        });
    }

    /// <summary>The demo's --quick-menu=<kind>[,<Part>]: the menu's card drawn over the canvas's top left. A popup is a window of
    /// its own, which PrintWindow doesn't capture.</summary>
    internal void DemoQuickMenu(string spec)
    {
        var parts = spec.Split(',', StringSplitOptions.TrimEntries);
        Part? part = parts.Length > 1 && Enum.TryParse(parts[1], out Part p) ? p : parts[0] == "Gauge" ? Part.게이지 : null;
        (_quickBox, _quickOnCanvas, _quickInGame) = (new CanvasBox(parts[0], part, null), true, false);
        if (CanvasHost.Child is not UIElement shown) return;
        CanvasHost.Child = null;
        var card = QuickMenuCard();
        (card.HorizontalAlignment, card.VerticalAlignment, card.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new(Tokens.Space.Section));
        CanvasHost.Child = new Grid { Children = { shown, card } };
    }

    /// <summary>설정에서 더 보기: the window in the inspector (the editor), else its page in 설정.</summary>
    void QuickMore(QuickMenuRows menu)
    {
        var box = _quickBox;
        CloseQuickMenu();
        if (_quickOnCanvas && _canvas is not null) { Inspect(box); return; }
        if (_quickInGame) { Show(); Activate(); }
        var scope = menu.WindowRows.Concat(menu.Box).Select(r => r.Scope).FirstOrDefault();
        if (scope.Area is { } area) Go(area, scope.Section);
    }
}
