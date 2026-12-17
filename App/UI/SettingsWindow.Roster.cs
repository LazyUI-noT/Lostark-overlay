using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The 원정대 page (roster-timeline.plan.md; its own page since 2026-12-15, user): the characters as cards in two foldable
/// sections, 🔒 고정 (<see cref="Settings.RecordPins"/>, up to 6) and 캐릭터 (the rest in the 원정대 order, two rows at a time,
/// scrolling). A card opens 타임라인 on its character; a capsule click sets that raid's week
/// (<see cref="Core.Domain.Homework.Clicked"/>). In ✎ 원정대 편집 a card picks the character whose editor shows below.</summary>
public partial class SettingsWindow
{
    const int RosterColumns = 3, RosterRows = 2;
    const double RosterCardHeight = 88;
    const string RosterLead = "원정대 캐릭터의 이번 주 숙제를 봅니다. 카드를 누르면 타임라인에서 그 캐릭터의 전투를 봅니다. " +
        "숙제 캡슐을 누르면 미완과 클리어가 바뀌고, 앱이 판단하지 못한 ?는 클리어가 됩니다. 핀을 누르면 위쪽 고정 칸에 둡니다(최대 6명).";
    readonly CardStack _secRoster = new();
    bool _rosterEdit;
    string? _rosterChar;   // the character ✎ 원정대 편집 shows; null: the one being played
    /// <summary>The areas whose 설정 box is open, and what opens each one as built: a 설정 검색 or ★ jump (GoTo) lands on a shown row.</summary>
    readonly HashSet<string> _settingsBoxes = [];
    readonly Dictionary<string, Action> _openSettingsBox = [];

    /// <summary>The 원정대 page: the cards, the picked character's editor in ✎ 원정대 편집, then its 설정 folded at the bottom.</summary>
    void FillRoster()
    {
        var p = Refill(_secRoster, AreaHomework, RosterLead);
        p.Children.Add(RosterArea());
        if (_rosterEdit) RosterEditor(p, _rosterChar);
        var settings = SettingsBox(p, AreaHomework, "다른 캐릭터 접속 창에 숙제 표시 · 난이도 색");
        settings.Children.Add(Row("", Check("다른 캐릭터 접속 창에 숙제 표시", _s.Homework.ShowOnGrid, v => _s.Homework.ShowOnGrid = v, Changed,
            "다른 캐릭터 바로 접속 창의 캐릭터 칸 아래에 고른 레이드를 작게 보여 줍니다. 클리어한 것은 줄을 긋습니다.")));
        settings.Children.Add(HomeworkTagOpacityRow());
        settings.Children.Add(Note(HomeworkLead));
        settings.Children.Add(CapsulePalette());
    }

    /// <summary>The 원정대's characters as both pages list them: pinned, the rest, then the names only <paramref name="fights"/> know.</summary>
    RosterSplit RosterOrder(IReadOnlyDictionary<string, int> fights) => RosterSections.Of(
        CardOrder.TabOrder(_s.Homework.Characters, _s.Homework.Order, _s.Homework.FollowGameOrder), _s.RecordPins, _rosterShowHidden, fights);

    /// <summary>The cards (or a note when there are none), the 편집 button and the line under them.</summary>
    UIElement RosterArea()
    {
        var hw = Homework;
        var clears = hw?.Clears() ?? [];
        var split = RosterOrder(new Dictionary<string, int>());
        var shown = split.Pinned.Concat(split.Rest).Select(c => c.Name).ToList();
        if (_rosterChar is null || !shown.Contains(_rosterChar)) _rosterChar = shown.Contains(hw?.Current ?? "") ? hw!.Current : shown.FirstOrDefault();
        string? picked = _rosterEdit ? _rosterChar : null;   // outside 편집 a card is a link: none is the picked one
        var box = new StackPanel { Margin = new(0, 0, 0, Tokens.Space.Block) };
        if (NameAskBox(hw) is { } ask) box.Children.Add(ask);   // the game menu's name couldn't be read (name-ask.plan.md)
        box.Children.Add(RosterOptions(_s.Homework.Characters.Count(c => c.Hidden)));
        var pinned = split.Pinned.Select(c => RosterCard(hw, c, clears, c.Name == picked, true)).ToList();
        box.Children.Add(RosterSection($"고정 {split.Pinned.Count}/{RecordBar.MaxPins}", true, _s.RosterPinsFolded, v => _s.RosterPinsFolded = v,
            split.Pinned.Select(c => c.Name).ToList(), picked, pinned, scroll: false,
            empty: "핀을 누른 캐릭터가 여기에 고정됩니다."));
        var rest = split.Rest.Select(c => RosterCard(hw, c, clears, c.Name == picked, false)).ToList();
        box.Children.Add(RosterSection($"캐릭터 {split.Rest.Count}명", false, _s.RosterRestFolded, v => _s.RosterRestFolded = v,
            split.Rest.Select(c => c.Name).ToList(), picked, rest, scroll: true,
            empty: _s.HomeworkOn(CredentialVault.Saved) ? "아직 캐릭터가 없습니다. 로아 API에 키를 넣으면 원정대를 불러옵니다. 원정대 편집에서 직접 넣어도 됩니다."
                : "로아 오픈 API 키를 넣으면 원정대를 불러옵니다(앱 › 로아 API)."));
        var edit = new ToggleButton
        {
            Content = _rosterEdit ? "✓ 편집 끝내기" : "✎ 원정대 편집", IsChecked = _rosterEdit, HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new(Tokens.Space.Block, Tokens.Space.Tight, Tokens.Space.Block, Tokens.Space.Tight), Margin = new(0, Tokens.Space.Gap, 0, 0),
            Style = TryFindResource(typeof(ToggleButton)) as Style,
            ToolTip = "고른 캐릭터의 이름 · 레벨 · 숙제 레이드 · 전투력 기록을 고치고, 순서를 바꾸고, 캐릭터를 추가합니다.",
        };
        edit.Click += (_, _) => { _rosterEdit = !_rosterEdit; FillRecords(); };
        box.Children.Add(edit);
        box.Children.Add(Muted(new TextBlock
        {
            Text = "숙제는 수요일 오전 6시에 초기화됩니다. ?는 앱이 판단하지 못한 것입니다(누르면 클리어).", FontSize = Tokens.Font.Hint,
            TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Tight, 0, 0),
        }));
        return box;
    }

    bool _rosterShowHidden;

    /// <summary>Demo (shot.ps1): <c>--roster=edit,all,settings,support,dps|share|power</c> opens the page in that state.</summary>
    internal void DemoRoster(string state) => Dispatcher.BeginInvoke(() =>
    {
        var parts = state.Split(',');
        _rosterEdit = parts.Contains("edit");
        _allChars = parts.Contains("all");
        if (parts.Contains("settings")) _settingsBoxes.UnionWith([AreaRecords, AreaHomework]);
        _supportFirst = parts.Contains("support");
        _order = parts.Contains("dps") ? RecordOrder.Dps : parts.Contains("share") ? RecordOrder.Share : parts.Contains("power") ? RecordOrder.Power : RecordOrder.Date;
        FillRecords();
    }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    /// <summary>레이드 자동 적용 (the one switch, <see cref="HomeworkSettings.FollowLevel"/>), 게임 순서 따르기 and 숨긴 캐릭터 보기.</summary>
    UIElement RosterOptions(int hidden)
    {
        var row = new WrapPanel { Margin = new(0, 0, 0, Tokens.Space.Gap) };
        row.Children.Add(Check("레이드 자동 적용 (모든 캐릭터)", _s.Homework.FollowLevel, v => _s.Homework.FollowLevel = v, () => { Changed(); FillRecords(); },
            "켜면 캐릭터마다 아이템 레벨에 맞춰 입장 레벨이 높은 레이드 3개를 고릅니다. 레이드를 직접 고친 캐릭터는 그 캐릭터만 직접 고름이 되고, 원정대 편집에서 자동으로 되돌릴 수 있습니다."));
        row.Children.Add(Check("게임 순서 따르기", _s.Homework.FollowGameOrder, v => _s.Homework.FollowGameOrder = v, () => { Changed(); FillRecords(); },
            "켜면 카드를 다른 캐릭터 바로 접속 창의 순서대로 놓습니다. 원정대 편집에서 순서를 바꾸면 꺼집니다."));
        if (hidden > 0)
        {
            var show = new CheckBox { Content = $"숨긴 캐릭터 보기 ({hidden})", IsChecked = _rosterShowHidden, Margin = new(Tokens.Space.Block, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            show.Click += (_, _) => { _rosterShowHidden = show.IsChecked == true; FillRecords(); };
            row.Children.Add(show);
        }
        foreach (var c in row.Children.OfType<FrameworkElement>()) c.Margin = new(0, 0, Tokens.Space.Card, 0);
        return row;
    }

    /// <summary>One section: ▾ its title, then its cards (three a row; 캐릭터 scrolls past two rows), or, folded, a line of name chips
    /// that still pick. The fold is remembered (🌐).</summary>
    UIElement RosterSection(string title, bool pins, bool folded, Action<bool> fold, IReadOnlyList<string> names, string? picked,
        IReadOnlyList<UIElement> cards, bool scroll, string empty)
    {
        var panel = new StackPanel { Margin = new(0, Tokens.Space.Tight, 0, Tokens.Space.Gap) };
        var face = new StackPanel { Orientation = Orientation.Horizontal };
        face.Children.Add(Muted(new TextBlock { Text = folded ? "▸" : "▾", Width = 14, VerticalAlignment = VerticalAlignment.Center }));
        if (pins) face.Children.Add(new TextBlock { Text = PinGlyph, FontFamily = IconFont, FontSize = Tokens.Font.Hint, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Tight, 0) });
        face.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var header = new Button
        {
            Content = face, HorizontalAlignment = HorizontalAlignment.Left, Padding = new(Tokens.Space.Hair), Margin = new(0, 0, 0, Tokens.Space.Tight),
            Background = Brushes.Transparent, BorderThickness = new(0), Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = folded ? "펼칩니다." : "접습니다. 접어도 이름을 누를 수 있습니다.",
        };
        System.Windows.Automation.AutomationProperties.SetName(header, title);
        System.Windows.Automation.AutomationProperties.SetItemStatus(header, folded ? "접힘" : "펼침");
        header.Click += (_, _) => { fold(!folded); Changed(); FillRecords(); };
        panel.Children.Add(header);
        if (cards.Count == 0) { panel.Children.Add(Note(empty)); return panel; }
        if (folded)
        {
            var chips = new WrapPanel();
            foreach (var name in names)
            {
                var chip = Toggle(name, "rosterChip", name == picked);
                chip.Checked += (_, _) => PressCharacter(name);
                chips.Children.Add(chip);
            }
            panel.Children.Add(chips);
            return panel;
        }
        var grid = new UniformGrid { Columns = RosterColumns };
        foreach (var card in cards) grid.Children.Add(card);
        if (!scroll || cards.Count <= RosterColumns * RosterRows) { panel.Children.Add(grid); return panel; }
        var view = new ScrollViewer
        {
            Focusable = false, Content = grid, MaxHeight = RosterRows * (RosterCardHeight + Tokens.Space.Gap), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly,
        };
        // A wheel step moves one row; at an end, a continuous gesture stays held until a 0.2 s pause, then a new scroll chains to the page.
        ChainScrollWheel(view, RosterCardHeight + Tokens.Space.Gap);
        panel.Children.Add(view);
        int pickedAt = names.ToList().IndexOf(picked ?? "");
        if (pickedAt >= RosterColumns * RosterRows)   // the picked card in view
            view.Loaded += (_, _) => view.ScrollToVerticalOffset(pickedAt / RosterColumns * (RosterCardHeight + Tokens.Space.Gap));
        KeepScroll(view, "roster-" + title);   // after the picked card's: a place kept from before wins
        return panel;
    }

    const long ScrollChainPauseMs = 200;

    /// <summary>Chains wheel scrolling from a nested <see cref="ScrollViewer"/> to its parent page once at top/bottom end,
    /// with a <see cref="ScrollChainPauseMs"/> idle-gap guard so a continuous scroll inside the box never overscrolls the page.</summary>
    internal static void ChainScrollWheel(ScrollViewer view, double? rowStep = null)
    {
        int lockedDir = 0;
        long lastWheelAt = 0;
        view.PreviewMouseWheel += (_, e) =>
        {
            if (e.Delta == 0) return;
            int dir = e.Delta > 0 ? -1 : 1;   // -1: up, +1: down
            bool atEnd = dir < 0 ? view.VerticalOffset <= 0.5 : view.VerticalOffset >= view.ScrollableHeight - 0.5;
            long now = Environment.TickCount64;
            if (!atEnd)
            {
                lockedDir = dir;
                lastWheelAt = now;
                if (rowStep is { } row)
                {
                    double to = Math.Clamp(Math.Round(view.VerticalOffset / row) * row + dir * row, 0, view.ScrollableHeight);
                    view.ScrollToVerticalOffset(to);
                    e.Handled = true;
                }
                return;
            }
            e.Handled = true;
            if (lockedDir == dir && now - lastWheelAt < ScrollChainPauseMs)
            {
                lastWheelAt = now;
                return;
            }
            lockedDir = 0;
            if (view.Parent is UIElement parent)
                parent.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = view });
        };
    }

    /// <summary>A card or a folded section's name: 타임라인 on that character (user, 2026-12-15); in ✎ 원정대 편집 the one to edit.</summary>
    void PressCharacter(string name)
    {
        if (_rosterEdit) { _rosterChar = name; FillRecords(); return; }
        _recordWanted = name;
        Go(AreaRecords);
    }

    /// <summary>A character's card: class emblem, name (접속 중), 직업각인 · item level alongside 전투력, and the 숙제 capsules; the lock pins it.</summary>
    UIElement RosterCard(HomeworkService? hw, HomeworkCharacter c, IReadOnlyList<HomeworkClear> clears, bool picked, bool pinned)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        var name = new DockPanel { LastChildFill = true };
        name.Children.Add(Docked(PinButton(c.Name, pinned), Dock.Right));
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = c.Name, FontWeight = FontWeights.SemiBold, FontSize = Tokens.Font.Body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        if (c.Name == hw?.Current) title.Children.Add(StatusTag("접속 중", Color.FromRgb(0x2E, 0xA0, 0x43)));
        if (c.Hidden) title.Children.Add(StatusTag("숨김", Color.FromRgb(0x6B, 0x6F, 0x76)));
        name.Children.Add(title);
        text.Children.Add(name);
        string build = c.Subclass ?? c.ClassName ?? "직업 모름";
        var meta = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Hair, 0, 0) };
        meta.ColumnDefinitions.Add(new ColumnDefinition { Width = new(1, GridUnitType.Star) });
        meta.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        meta.Children.Add(Muted(new TextBlock { Text = c.ItemLevel is { } lv ? $"{build} · {lv}" : build, FontSize = Tokens.Font.Hint, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }));
        if (CombatPowerBook.Shown(_s.CombatPower, c.Name, k => MenuPower.RoleIn(_chars.Classes, k)) is { } power)
        {
            var powerLine = PowerLine(power.Value, power.Role, compact: true);
            Grid.SetColumn(powerLine, 1);
            meta.Children.Add(powerLine);
        }
        text.Children.Add(meta);
        var capsules = new WrapPanel { Margin = new(0, Tokens.Space.Tight, 0, 0) };
        if (hw is not null)
            foreach (var pick in c.Picks)
                if (hw.TagOf(c, pick, clears) is { } tag)
                    capsules.Children.Add(Capsule(hw, c, pick, tag));
        text.Children.Add(capsules);
        return CardFace(c.Name, c.ClassName, text, picked);
    }

    /// <summary>The card's frame: emblem at the left, a click presses the character (Tab and Space too).</summary>
    UIElement CardFace(string name, string? className, UIElement text, bool picked)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        if (Emblems.For(className) is { } emblem)
            grid.Children.Add(new System.Windows.Controls.Image { Source = emblem, Width = 26, Height = 26, Margin = new(0, 2, Tokens.Space.Gap, 0), VerticalAlignment = VerticalAlignment.Top });
        Grid.SetColumn((UIElement)text, 1);
        grid.Children.Add(text);
        var border = new Border
        {
            Child = grid, CornerRadius = new(Tokens.Radius.Card), Padding = new(Tokens.Space.Gap), Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap),
            Height = RosterCardHeight, BorderThickness = new(picked ? 2 : 1),
        };
        border.SetResourceReference(Border.BackgroundProperty, Themes.CardBrushKey);
        border.SetResourceReference(Border.BorderBrushProperty, picked ? "AccentFillColorDefaultBrush" : Themes.StrokeBrushKey);
        var button = Bare<Button>(border, picked ? $"{name}, 고름" : name, $"roster:{name}");
        (button.HorizontalAlignment, button.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);   // the card fills its third
        button.ToolTip = _rosterEdit ? "아래에서 이 캐릭터를 고칩니다." : "타임라인에서 이 캐릭터의 전투를 봅니다.";
        button.Click += (_, _) => PressCharacter(name);
        return button;
    }

    static Border StatusTag(string text, Color back) => new()
    {
        Background = new SolidColorBrush(back), CornerRadius = new(Tokens.Radius.Control), Padding = new(Tokens.Space.Tight, 0, Tokens.Space.Tight, 0),
        Margin = new(Tokens.Space.Tight, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = Tokens.Font.Hint, Foreground = Brushes.White },
    };

    /// <summary>전투력 as the game shows it: the role's mark and the number in the role's colour (orange 딜러, green 서포터).</summary>
    static StackPanel PowerLine(double value, Role role, bool compact = false)
    {
        var ink = HomeworkWindow.RoleBrush(role);
        var icon = RoleIcon.Of(role, ink, compact ? 11 : 12);
        icon.Margin = new(0, 0, compact ? Tokens.Space.Hair : Tokens.Space.Tight, 0);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = compact ? new(Tokens.Space.Gap, 0, 0, 0) : new(0, Tokens.Space.Hair, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, ToolTip = role == Role.서포터 ? "전투력 (서포터)" : "전투력 (딜러)",
            Children =
            {
                icon,
                new TextBlock
                {
                    Text = MenuPower.Text(value), Foreground = ink, FontWeight = FontWeights.SemiBold,
                    FontSize = compact ? Tokens.Font.Hint : Tokens.Font.Body, VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };
    }

    /// <summary>🔒: 고정 / 고정 풀기 (at most <see cref="RecordBar.MaxPins"/>).</summary>
    UIElement PinButton(string name, bool pinned)
    {
        bool room = pinned || _s.RecordPins.Count < RecordBar.MaxPins;
        var glyph = new TextBlock { Text = PinGlyph, FontFamily = IconFont, FontSize = Tokens.Font.Body, Opacity = pinned ? 1 : 0.35, Padding = new(Tokens.Space.Tight, 0, 0, 0) };
        if (pinned) glyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentFillColorDefaultBrush");
        var pin = Bare<Button>(glyph, pinned ? $"{name} 고정 풀기" : $"{name} 고정", $"roster-pin:{name}");
        pin.VerticalAlignment = VerticalAlignment.Top;
        pin.IsEnabled = room;
        pin.ToolTip = pinned ? "고정을 풉니다." : room ? "위쪽 고정 칸에 둡니다." : $"최대 {RecordBar.MaxPins}명까지 고정합니다.";
        ToolTipService.SetShowOnDisabled(pin, true);
        pin.Click += (_, e) => { e.Handled = true; TogglePin(name); };
        return pin;
    }

    /// <summary>A 숙제 capsule as the grid shows it; a click: 미완 ↔ 클리어, 확인필요 → 클리어 (an added raid crosses out for the week).</summary>
    UIElement Capsule(HomeworkService hw, HomeworkCharacter c, HomeworkPick pick, HomeworkTag tag)
    {
        var part = Core.Domain.Homework.PartOf(tag);
        string state = part switch { HomeworkPart.클리어 => "클리어", HomeworkPart.확인필요 => "확인필요", _ => "미완" };
        var chip = Bare<Button>(TagChip(tag), $"{c.Name} {tag.Text} {state}", $"roster-cap:{c.Name}:{pick.Raid}:{pick.Difficulty}");
        chip.Margin = new(0, 0, 0, Tokens.Space.Hair);
        chip.ToolTip = part switch
        {
            HomeworkPart.클리어 => "클리어했습니다. 누르면 미완으로 바꿉니다.",
            HomeworkPart.확인필요 => "앱이 판단하지 못했습니다. 누르면 클리어로 바꿉니다.",
            _ => "이번 주 아직입니다. 누르면 클리어로 바꿉니다.",
        };
        chip.Click += (_, e) =>
        {
            e.Handled = true;
            if (Core.Domain.Homework.IsAdded(pick)) hw.ToggleClear(c, pick);
            else hw.SetState(c, pick, Core.Domain.Homework.Clicked(part));
        };
        return chip;
    }

    /// <summary>✎ 원정대 편집: the picked character's own rows (name, level, 숨기기, 삭제, 숙제 레이드 with 자동 / 직접 고름, 전투력 기록), then the
    /// order of all, 캐릭터 추가, the hidden ones, the added raids and the tags' names.</summary>
    void RosterEditor(StackPanel p, string? picked)
    {
        if (Homework is not { } hw) { p.Children.Add(Note("원정대는 앱을 게임과 함께 켜면 고칠 수 있습니다.")); return; }
        var clears = hw.Clears();
        if (_s.Homework.Find(picked) is { } c)
        {
            p.Children.Add(CharacterCard(hw, c, clears));
            p.Children.Add(AutoRow(hw, c));
            p.Children.Add(PowerRows(c));
        }
        else p.Children.Add(Note("위에서 캐릭터를 고르세요."));
        p.Children.Add(OrderRows());
        p.Children.Add(AddCharacterRow(hw));
        if (_s.Homework.Characters.Where(x => x.Hidden).ToList() is { Count: > 0 } hidden) p.Children.Add(HiddenRow(hidden));
        p.Children.Add(CustomRaids(hw));
        p.Children.Add(TagNames(hw));
    }

    /// <summary>자동 (follows 레이드 자동 적용) or 직접 고름 with 자동으로 되돌리기.</summary>
    UIElement AutoRow(HomeworkService hw, HomeworkCharacter c)
    {
        if (!c.Manual)
            return Row("숙제 레이드", Muted(new TextBlock
            {
                Text = _s.Homework.FollowLevel ? "자동: 아이템 레벨에 맞춰 고릅니다. 레이드를 고치면 이 캐릭터만 직접 고름이 됩니다." : "레이드 자동 적용이 꺼져 있어 고른 그대로 둡니다.",
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
            }));
        var back = new Button { Content = "자동으로 되돌리기", Margin = new(Tokens.Space.Gap, 0, 0, 0), ToolTip = "아이템 레벨에 맞춰 레이드 3개를 다시 고르고, 레벨이 바뀌면 따라갑니다." };
        back.Click += (_, _) => hw.BackToAuto(c);
        return Row("숙제 레이드", Muted(new TextBlock { Text = "직접 고름", VerticalAlignment = VerticalAlignment.Center }), back);
    }

    /// <summary>전투력 최고 기록 per 직업각인, each with 삭제 (<see cref="CombatPowerBook.Delete"/>): a wrong lookup can be taken out.</summary>
    UIElement PowerRows(HomeworkCharacter c)
    {
        var panel = new StackPanel { Margin = new(0, Tokens.Space.Gap, 0, 0) };
        if (!_s.CombatPower.TryGetValue(c.Name, out var subs) || subs.Count == 0)
        {
            panel.Children.Add(Row("전투력 기록", Muted(new TextBlock { Text = "아직 없습니다(로아 API로 조회하면 남습니다).", VerticalAlignment = VerticalAlignment.Center })));
            return panel;
        }
        foreach (var (key, value) in subs.OrderByDescending(s => s.Value))
        {
            var delete = Danger(new Button { Content = "삭제", Margin = new(Tokens.Space.Gap, 0, 0, 0), ToolTip = "이 직업각인의 최고 기록을 지웁니다. 다음 조회 값이 새 기록이 됩니다." });
            delete.Click += (_, _) =>
            {
                _s.CombatPower = CombatPowerBook.Delete(_s.CombatPower, c.Name, key);
                Changed();
                FillRecords();
            };
            panel.Children.Add(Row(panel.Children.Count == 0 ? "전투력 기록" : "", new TextBlock { Text = key.Length > 0 ? key : "직업각인 모름", Width = 110, VerticalAlignment = VerticalAlignment.Center },
                PowerLine(value, MenuPower.RoleIn(_chars.Classes, key)), delete));
        }
        return panel;
    }

    /// <summary>순서: every listed character with ≡ to drag (or ↑/↓); a move turns 게임 순서 따르기 off.</summary>
    UIElement OrderRows()
    {
        var panel = new StackPanel { Margin = new(0, Tokens.Space.Block, 0, 0) };
        panel.Children.Add(new TextBlock { Text = "순서", FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, Tokens.Space.Tight) });
        var listed = CardOrder.TabOrder(_s.Homework.Characters, _s.Homework.Order, _s.Homework.FollowGameOrder).Where(c => !c.Hidden).ToList();
        var grid = new UniformGrid { Columns = RosterColumns };
        foreach (var c in listed)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, AllowDrop = true, Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Hair) };
            row.Children.Add(DragHandle(row, c));
            row.Children.Add(new TextBlock { Text = c.Name, VerticalAlignment = VerticalAlignment.Center });
            grid.Children.Add(row);
        }
        panel.Children.Add(grid);
        panel.Children.Add(Note(_s.Homework.FollowGameOrder ? "게임 순서를 따르는 중입니다. ≡를 끌어 바꾸면 게임 순서 따르기가 꺼집니다." : "직접 정한 순서입니다."));
        return panel;
    }

    /// <summary>설정 at the bottom of 타임라인 and of 원정대, folded, with <paramref name="rows"/> naming what is inside. Built folded
    /// too (hidden), so 설정 검색 and ★ still find the rows; a search jump opens it.</summary>
    StackPanel SettingsBox(StackPanel p, string area, string rows)
    {
        bool isOpen = _settingsBoxes.Contains(area);
        var body = new StackPanel { Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed, Margin = new(Tokens.Space.Card, Tokens.Space.Tight, 0, 0) };
        var face = new StackPanel { Orientation = Orientation.Horizontal };
        face.Children.Add(Muted(new TextBlock { Text = isOpen ? "▾" : "▸", Width = 14, VerticalAlignment = VerticalAlignment.Center }));
        face.Children.Add(new TextBlock { Text = "설정", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) });
        face.Children.Add(Muted(new TextBlock { Text = rows, FontSize = Tokens.Font.Hint, VerticalAlignment = VerticalAlignment.Center }));
        var header = new Button
        {
            Content = face, HorizontalAlignment = HorizontalAlignment.Left, Padding = new(Tokens.Space.Hair), Margin = new(0, Tokens.Space.Block, 0, 0),
            Background = Brushes.Transparent, BorderThickness = new(0), Cursor = System.Windows.Input.Cursors.Hand,
        };
        System.Windows.Automation.AutomationProperties.SetName(header, "설정");
        System.Windows.Automation.AutomationProperties.SetItemStatus(header, isOpen ? "펼침" : "접힘");
        var arrow = (TextBlock)face.Children[0];
        void Set(bool open)
        {
            isOpen = open;
            if (open) _settingsBoxes.Add(area); else _settingsBoxes.Remove(area);
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            arrow.Text = open ? "▾" : "▸";
            System.Windows.Automation.AutomationProperties.SetItemStatus(header, open ? "펼침" : "접힘");
        }
        // Opened in place (no refill), so the rows 설정 검색 and ★ hold stay the ones on screen.
        header.Click += (_, _) => Set(!isOpen);
        _openSettingsBox[area] = () => Set(true);
        p.Children.Add(header);
        p.Children.Add(body);
        return body;
    }
}
