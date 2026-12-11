using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The fights under the 원정대 cards (timeline-list.plan.md, roster-timeline.plan.md): 정렬, the raid filter, 모든 캐릭터 and
/// 가져오기; 최근 and 보관 side by side (stacked on a narrow window) with one tick per fight across both; compact rows with icon buttons
/// (★ 보관, 비교, 편집, 내보내기 lit on a ticked row, 삭제); the character line with pins and 다른 캐릭터; the 메모 box on an opened
/// fight and its icon in the list.</summary>
public partial class SettingsWindow
{
    enum RecordColumn { Recent, Kept, Imported }

    /// <summary>The page width from which 최근 and 보관 sit side by side; under it they stack.</summary>
    const double TwoColumnsMin = 1000;
    const string PinGlyph = "\uE718", NoteGlyph = "\uE70B", EditGlyph = "\uE70F", ExportGlyph = "\uE896", DeleteGlyph = "\uE74D",
        SaveGlyph = "\uE74E";
    bool _editorPlaced;   // a fight in both columns opens its 편집 once, in the first

    RecordOrder _order = RecordOrder.Date;
    bool _supportFirst, _allChars;
    string? _raidFilter;

    /// <summary>정렬 (날짜순 and three two-state buttons, user 2026-12-07), 모든 캐릭터 and 가져오기 at the right; the raid filter's chips
    /// (모든 레이드 and each raid with fights, its logo and count); the short share line.</summary>
    UIElement SortRow(IReadOnlyList<RaidChip> raidChips, IReadOnlyList<(string File, FightRecord Record)> pool)
    {
        var import = new Button { Content = "가져오기…", VerticalAlignment = VerticalAlignment.Center, ToolTip = "다른 사람이 보낸 전투 기록 파일을 엽니다." };
        import.Click += (_, _) =>
        {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = ShareFilter, Multiselect = true };
            if (pick.ShowDialog(this) == true) ImportFiles(pick.FileNames);
        };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children = { AllCharactersToggle(), import } };
        DockPanel.SetDock(right, Dock.Right);
        var left = new WrapPanel();
        left.Children.Add(Muted(new TextBlock { Text = "정렬", Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap), VerticalAlignment = VerticalAlignment.Center }));
        left.Children.Add(SortButton(RecordOrder.Date, "날짜순", null, null, "최근 것부터 보여 줍니다."));
        left.Children.Add(SortButton(RecordOrder.Dps, "순서", ("DPS", Role.딜러), ("찬조", Role.서포터),
            "누를 때마다 바뀝니다. 딜러 먼저: 딜러 전투를 DPS순, 그다음 서포터 전투를 조력 몫순. 서포터 먼저: 그 반대."));
        left.Children.Add(SortButton(RecordOrder.Share, "기여도 %", (null, Role.딜러), (null, Role.서포터),
            "파티 피해 중 내 몫이 큰 순서입니다. 누를 때마다 딜러 먼저와 서포터 먼저가 바뀝니다."));
        left.Children.Add(SortButton(RecordOrder.Power, "전투력", (null, Role.딜러), (null, Role.서포터),
            "전투를 시작할 때의 전투력이 높은 순서입니다. 누를 때마다 딜러 먼저와 서포터 먼저가 바뀝니다."));
        var dock = new DockPanel { LastChildFill = true, Children = { right, left } };
        var panel = new StackPanel { Margin = new(0, 0, 0, Tokens.Space.Gap), Children = { dock } };
        if (raidChips.Count > 0) panel.Children.Add(RaidChips(raidChips, pool.Count));
        panel.Children.Add(Muted(new TextBlock
        {
            Text = "체크한 기록을 내보내면 캐릭터 · 파티원 이름과 메모를 뺀 파일로 저장합니다. 받은 파일은 가져오기를 누르거나 이 창에 끌어다 놓으세요.",
            FontSize = Tokens.Font.Hint, TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Tight, 0, 0),
        }));
        HookDrop();
        return panel;
    }

    /// <summary>Compact strip above 최근 · 보관 showing the currently picked character: class emblem, name, class/subclass, item level and 전투력.</summary>
    UIElement SelectedCharacterBar(string picked, IReadOnlyList<(string File, FightRecord Record)> fights)
    {
        var c = _s.Homework.Find(picked);
        var latest = fights.FirstOrDefault().Record;
        string? className = c?.ClassName ?? (latest is not null ? _chars.Classes.FirstOrDefault(x => x.Id == latest.MyClass)?.Name : null);
        string? build = c?.Subclass ?? c?.ClassName ?? latest?.MySubclass ?? className;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (Emblems.For(className) is { } emblem)
            row.Children.Add(new System.Windows.Controls.Image { Source = emblem, Width = 20, Height = 20, Margin = new(0, 0, Tokens.Space.Gap, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = picked, FontWeight = FontWeights.SemiBold, FontSize = Tokens.Font.Body, VerticalAlignment = VerticalAlignment.Center });
        if (!string.IsNullOrWhiteSpace(build))
            row.Children.Add(Muted(new TextBlock { Text = build, FontSize = Tokens.Font.Body, Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }));
        if (c?.ItemLevel is { } lv)
            row.Children.Add(Muted(new TextBlock { Text = $"Lv.{lv}", FontSize = Tokens.Font.Body, Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }));
        if (CombatPowerBook.Shown(_s.CombatPower, picked, k => MenuPower.RoleIn(_chars.Classes, k)) is { } power)
        {
            var powerLine = PowerLine(power.Value, power.Role, compact: false);
            powerLine.Margin = new(Tokens.Space.Gap, 0, 0, 0);
            row.Children.Add(powerLine);
        }
        var strip = new Border
        {
            Child = row, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(Tokens.Radius.Control),
            Padding = new(Tokens.Space.Block, Tokens.Space.Tight, Tokens.Space.Block, Tokens.Space.Tight),
            Margin = new(0, 0, 0, Tokens.Space.Gap), BorderThickness = new(1),
        };
        strip.SetResourceReference(Border.BackgroundProperty, Themes.CardBrushKey);
        strip.SetResourceReference(Border.BorderBrushProperty, Themes.StrokeBrushKey);
        System.Windows.Automation.AutomationProperties.SetName(strip, $"선택한 캐릭터 {picked}");
        return strip;
    }

    /// <summary>A 정렬 button. With two parts (a word or, null, the role's mark) it is two-state: the first click puts 딜러 first, the
    /// part lit in the role's colour and the other greyed; each click after flips it. Picking another button starts at 딜러.</summary>
    Button SortButton(RecordOrder order, string label, (string? Text, Role Role)? first, (string? Text, Role Role)? second, string tip)
    {
        bool on = _order == order;
        var face = new StackPanel { Orientation = Orientation.Horizontal };
        face.Children.Add(new TextBlock { Text = first is null ? label : $"{label}: ", VerticalAlignment = VerticalAlignment.Center });
        UIElement Part((string? Text, Role Role) part, bool lit)
        {
            var ink = on && lit ? HomeworkWindow.RoleBrush(part.Role) : null;
            FrameworkElement e = part.Text is { } word
                ? new TextBlock { Text = word, VerticalAlignment = VerticalAlignment.Center, FontWeight = on && lit ? FontWeights.Bold : FontWeights.Normal }
                : RoleIcon.Of(part.Role, ink, 14);
            if (ink is not null && e is TextBlock t) t.Foreground = ink;
            if (on && !lit) e.Opacity = 0.4;
            return e;
        }
        string state = "";
        if (first is { } a && second is { } b)
        {
            face.Children.Add(Part(a, !_supportFirst));
            face.Children.Add(new TextBlock { Text = "/", Margin = new(Tokens.Space.Hair, 0, Tokens.Space.Hair, 0), VerticalAlignment = VerticalAlignment.Center });
            face.Children.Add(Part(b, _supportFirst));
            state = on ? (_supportFirst ? " 서포터 먼저" : " 딜러 먼저") : "";
        }
        var button = new Button { Content = face, Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap), Padding = new(Tokens.Space.Block, Tokens.Space.Gap - 2, Tokens.Space.Block, Tokens.Space.Gap - 2), ToolTip = tip };
        if (on)
        {
            button.BorderThickness = new(2);
            button.SetResourceReference(BorderBrushProperty, "AccentFillColorDefaultBrush");
        }
        System.Windows.Automation.AutomationProperties.SetName(button, $"정렬 {label}{state}");
        System.Windows.Automation.AutomationProperties.SetItemStatus(button, on ? "고름" : "");
        button.Click += (_, _) =>
        {
            if (on && first is not null) _supportFirst = !_supportFirst;
            else (_order, _supportFirst) = (order, false);
            FillRecords();
        };
        return button;
    }

    /// <summary>모든 캐릭터 (user, 2026-12-07): every character's fights instead of the picked one's, each row naming its character. A
    /// raised button when off, pressed in (gold) when on.</summary>
    System.Windows.Controls.Primitives.ToggleButton AllCharactersToggle()
    {
        var toggle = new System.Windows.Controls.Primitives.ToggleButton
        {
            Content = "모든 캐릭터", IsChecked = _allChars, Margin = new(0, 0, Tokens.Space.Gap, 0), VerticalAlignment = VerticalAlignment.Center,
            Padding = new(Tokens.Space.Block, Tokens.Space.Gap - 2, Tokens.Space.Block, Tokens.Space.Gap - 2), Style = TryFindResource(typeof(System.Windows.Controls.Primitives.ToggleButton)) as Style,
            ToolTip = _allChars ? "고른 캐릭터의 전투만 봅니다." : "모든 캐릭터의 전투를 함께 봅니다. 줄마다 캐릭터 이름이 나옵니다.",
        };
        toggle.Effect = _allChars
            ? new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 6, Opacity = 0.6, Color = Colors.Black, Direction = 90 }   // pressed in
            : new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 2, BlurRadius = 4, Opacity = 0.55, Color = Colors.Black, Direction = 270 };   // raised
        if (_allChars) toggle.RenderTransform = new TranslateTransform(0, 1);
        toggle.Click += (_, _) => { _allChars = !_allChars; _selected.Clear(); FillRecords(); };
        return toggle;
    }

    /// <summary>The raid filter (user, 2026-12-07; replaces 레이드순 and 관문 · 난이도): 모든 레이드, then each raid with fights, its logo,
    /// name and count. A raid shows all its fights, any difficulty and gate.</summary>
    UIElement RaidChips(IReadOnlyList<RaidChip> chips, int total)
    {
        var row = new WrapPanel { Margin = new(0, Tokens.Space.Tight, 0, 0) };
        row.Children.Add(Muted(new TextBlock { Text = "레이드", Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap), VerticalAlignment = VerticalAlignment.Center }));
        void Add(string? key, string name, int count, bool logo)
        {
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            if (logo)
            {
                var badge = RaidBadgeView.Of(name, null);
                badge.Margin = new(0, 0, Tokens.Space.Tight, 0);
                face.Children.Add(badge);
            }
            face.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            face.Children.Add(new TextBlock { Text = $" {count}", FontSize = Tokens.Font.Hint, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center });
            var chip = Toggle("", "recordRaid", _raidFilter == key);
            chip.Content = face;
            chip.Padding = new(Tokens.Space.Block, Tokens.Space.Tight, Tokens.Space.Block, Tokens.Space.Tight);
            System.Windows.Automation.AutomationProperties.SetName(chip, $"{name} {count}");
            chip.Checked += (_, _) => { _raidFilter = key; FillRecords(); };
            row.Children.Add(chip);
        }
        Add(null, "모든 레이드", total, false);
        foreach (var c in chips) Add(c.Key, c.Name, c.Count, c.Key != RecordFilter.Other);
        return row;
    }

    /// <summary>최근 and 보관 side by side from <see cref="TwoColumnsMin"/>, stacked under it (re-laid on resize, not rebuilt).</summary>
    static Grid TwoColumns(FrameworkElement left, FrameworkElement right, double width)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Tokens.Space.Block) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(left);
        grid.Children.Add(right);
        void Lay(double w)
        {
            bool two = w >= TwoColumnsMin;
            Grid.SetColumn(right, two ? 2 : 0);
            Grid.SetRow(right, two ? 0 : 1);
            Grid.SetColumnSpan(left, two ? 1 : 3);
            Grid.SetColumnSpan(right, two ? 1 : 3);
            right.Margin = two ? new(0) : new(0, Tokens.Space.Block, 0, 0);
        }
        Lay(width);
        grid.SizeChanged += (_, e) => { if (e.WidthChanged) Lay(e.NewSize.Width); };
        return grid;
    }

    /// <summary>One column: its title row, then its fights.</summary>
    FrameworkElement Column(RecordColumn kind, string title, IReadOnlyList<(string File, FightRecord Record)> rows, IReadOnlyList<(string File, FightRecord Record)> all)
    {
        var col = new StackPanel();
        Grid.SetIsSharedSizeScope(col, true);   // the rows' date · raid · difficulty · time line up (CompactText)
        col.Children.Add(ColumnHeader(kind, title, rows));
        if (rows.Count == 0)
        {
            col.Children.Add(Note(kind == RecordColumn.Kept ? "보관한 기록이 없습니다." : kind == RecordColumn.Recent ? "최근 기록이 없습니다." : "기록이 없습니다."));
            return col;
        }
        foreach (var (file, r) in rows)
        {
            (UIElement Panel, UIElement[] Buttons)? editor = file == _editing && !_editorPlaced ? RecordEditor(file, r, all) : null;
            if (editor is not null) _editorPlaced = true;
            col.Children.Add(CompactRow(kind, file, r, editor?.Buttons));
            if (editor is { } e) col.Children.Add(e.Panel);
        }
        return col;
    }

    bool Ticked((string File, FightRecord Record) x) => _selected.Contains(x.File);

    /// <summary>A column's title row: 전체 선택 (its fights), the title, then 선택 보관 (최근 only) and 선택 삭제 at the right.</summary>
    UIElement ColumnHeader(RecordColumn kind, string title, IReadOnlyList<(string File, FightRecord Record)> rows)
    {
        bool allPicked = rows.Count > 0 && rows.All(Ticked);
        var all = new CheckBox { IsChecked = allPicked, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center, IsEnabled = rows.Count > 0, ToolTip = "이 열의 기록을 모두 체크합니다." };
        System.Windows.Automation.AutomationProperties.SetName(all, $"{title} 전체 선택");
        all.Click += (_, _) =>
        {
            if (allPicked) _selected.ExceptWith(rows.Select(x => x.File));
            else _selected.UnionWith(rows.Select(x => x.File));
            FillRecords();
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(buttons, Dock.Right);
        Thickness gap = new(Tokens.Space.Gap, 0, 0, 0);
        if (kind == RecordColumn.Recent)
        {
            int toKeep = RecordTicks.ToKeep(rows, Ticked, x => x.Record.Kept);
            var keep = new Button { Content = toKeep > 0 ? $"선택 보관 ({toKeep})" : "선택 보관", Margin = gap, IsEnabled = toKeep > 0 };
            WhyTip(keep, rows.Any(Ticked) ? "체크한 기록은 모두 보관 중입니다." : "보관할 기록을 체크하세요.");
            if (toKeep > 0) keep.ToolTip = "체크한 기록을 보관합니다.";
            keep.Click += (_, _) => KeepTicked(rows);
            buttons.Children.Add(keep);
        }
        int toDelete = kind == RecordColumn.Recent ? RecordTicks.ToDelete(rows, Ticked, x => x.Record.Kept) : rows.Count(Ticked);
        var delete = DeleteButton(gap, kind == RecordColumn.Kept ? "체크한 기록을 보관에서 뺍니다. 최근 기록에는 남습니다." : "체크한 기록을 휴지통으로 옮깁니다. 휴지통에서 복원을 누르면 돌아옵니다.",
            toDelete > 0 ? $"선택 삭제 ({toDelete})" : "선택 삭제");
        delete.IsEnabled = toDelete > 0;
        if (toDelete == 0)
        {
            delete.Opacity = 0.45;
            WhyTip(delete, kind == RecordColumn.Recent && rows.Any(Ticked) ? "체크한 기록은 보관 중입니다. 보관 열에서 먼저 빼세요." : "지울 기록을 체크하세요.");
        }
        delete.Click += (_, _) =>
        {
            var picked = rows.Where(Ticked).ToList();
            if (kind == RecordColumn.Kept) { TakeOutOfKept(picked); return; }
            var gone = picked.Where(x => kind != RecordColumn.Recent || RecordTicks.CanDeleteInRecent(x.Record.Kept)).Select(x => x.File).ToList();
            _selected.ExceptWith(gone);
            RecordAction(() => { foreach (var f in gone) if (StoreOf(f) is ({ } store, var name)) store.Delete(name); });
        };
        buttons.Children.Add(delete);
        var name = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Gap, 0, 0, 0) };
        return new DockPanel { LastChildFill = true, Margin = new(0, Tokens.Space.Gap, 0, Tokens.Space.Tight), Children = { buttons, all, name } };
    }

    /// <summary>선택 보관: the ticked fights in 최근 not kept yet are kept; the ticks stay.</summary>
    void KeepTicked(IReadOnlyList<(string File, FightRecord Record)> rows)
    {
        var change = rows.Where(x => Ticked(x) && !x.Record.Kept).Select(x => StoreOf(x.File)).Where(x => x.Store is not null).ToList();
        RecordAction(() => { foreach (var (store, name) in change) store!.SetKept(name, true, _s.RecordKeep); });
    }

    /// <summary>삭제 in 보관 (user, 2026-12-07): out of 보관 only, so a fight among the newest stays in 최근; one past them goes to the
    /// 휴지통, after one warning.</summary>
    void TakeOutOfKept(IReadOnlyList<(string File, FightRecord Record)> picked)
    {
        var change = picked.Select(x => StoreOf(x.File)).Where(x => x.Store is not null).ToList();
        int toBin = change.Count(x => x.Store!.UnkeepWouldBin(x.File, _s.RecordKeep));
        if (toBin > 0 && !Warn(WarningKind.UnkeepToBin, $"최근 기록 수 밖의 기록 {toBin}개는 보관에서 빼면 바로 휴지통으로 갑니다. 휴지통에서 복원을 누르면 돌아옵니다."))
        {
            FillRecords();
            return;
        }
        RecordAction(() => { foreach (var (store, name) in change) store!.SetKept(name, false, _s.RecordKeep); });
    }

    static TextBlock Glyph(string glyph) => new()
    {
        Text = glyph, FontFamily = IconFont, FontSize = Tokens.Font.Body, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>실시간 비교's icon: two lines crossing over a chart's axes, each ending in an arrow, drawn in the button's text
    /// colour (gold button: dark lines), at the glyphs' size.</summary>
    static System.Windows.Shapes.Path CompareIcon()
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = CompareShape, Width = Tokens.Font.Body + 2, Height = Tokens.Font.Body + 2, Stretch = Stretch.Uniform, StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
            new System.Windows.Data.Binding { Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty), RelativeSource = System.Windows.Data.RelativeSource.Self });
        return path;
    }

    static readonly Geometry CompareShape = FrozenShape(Geometry.Parse(
        "M3,2.5 V21 H21.5 M6,6.5 h1.5 c4,0 5.5,10 9.5,10 h3 M18,14.3 l2.2,2.2 -2.2,2.2 M6,16.5 h1.5 c4,0 5.5,-10 9.5,-10 h3 M18,4.3 l2.2,2.2 -2.2,2.2"));

    /// <summary>A small square button with an icon; its name for screen readers (its tooltip says more).</summary>
    static T IconButton<T>(T b, string glyph, string name) where T : ButtonBase
    {
        b.Content = Glyph(glyph);
        b.MinWidth = 28;   // smaller boxes (user, 2026-12-08)
        b.MinHeight = 0;
        b.Padding = new(Tokens.Space.Tight, Tokens.Space.Hair, Tokens.Space.Tight, Tokens.Space.Hair);
        b.Margin = new(Tokens.Space.Tight, 0, 0, 0);
        b.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    /// <summary>A fight in a column: its tick, its two short lines (a click opens it), then its buttons at the right.</summary>
    UIElement CompactRow(RecordColumn kind, string file, FightRecord r, UIElement[]? editing)
    {
        var (store, name) = StoreOf(file);
        bool imported = IsImported(file);
        var select = new CheckBox { IsChecked = _selected.Contains(file), MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(select, "체크");
        select.Click += (_, _) => { if (!_selected.Remove(file)) _selected.Add(file); FillRecords(); };
        var text = CompactText(file, r);
        text.Cursor = Cursors.Hand;
        text.Focusable = true;
        text.MouseLeftButtonUp += (_, _) => OpenRecord(file);
        text.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) OpenRecord(file); };

        var buttons = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        if (kind == RecordColumn.Recent && !imported) buttons.Children.Add(KeepIcon(file, r.Kept));
        // 실시간 비교: the DPS 미터기's pick for this raid (user, 2026-12-08: the meter only; timeline 비교 is on the timeline page).
        // Not an imported fight, nor the held one.
        bool canPick = store is not null && !imported && !RecordStore.IsHeld(name) && MeterCompare.CanChoose(r);
        bool picked = canPick && MeterCompare.IsChosen(_s.MeterCompare, r, name);
        // An icon like 보관's (user, 2026-12-10: two lines crossing over a chart's axes, gold while picked), not a ticked box.
        var compare = IconButton(new ToggleButton { IsChecked = picked, Style = TryFindResource(typeof(ToggleButton)) as Style }, "", "실시간 비교");
        compare.Content = CompareIcon();
        (compare.IsEnabled, compare.Opacity) = (canPick, canPick ? 1 : 0.4);
        compare.ToolTip = picked ? "실시간 비교 중: DPS 미터기가 이 레이드 · 관문 · 난이도에서 이 전투와 비교합니다. 누르면 풉니다."
            : "실시간 비교: 누르면 DPS 미터기가 이 레이드 · 관문 · 난이도에서 이 전투와 비교합니다.";
        compare.Click += (_, _) => MeterPickClicked(r, name);
        buttons.Children.Add(compare);
        if (!imported)
        {
            if (editing is not null) foreach (var b in editing) buttons.Children.Add(b);
            else
            {
                var edit = IconButton(new Button(), EditGlyph, "편집");
                edit.ToolTip = "콘텐츠 · 난이도 · 결과 · 클래스를 고칩니다.";
                edit.Click += (_, _) => { _editing = file; FillRecords(); };   // another row's open editor closes unapplied: 취소
                buttons.Children.Add(edit);
            }
        }
        buttons.Children.Add(ExportIcon(file));
        buttons.Children.Add(DeleteIcon(kind, file, r, store, name));
        NameButtons(buttons, r);

        var grid = new Grid { Margin = new(0, Tokens.Space.Tight, 0, Tokens.Space.Tight) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 1);
        Grid.SetColumn(buttons, 2);
        grid.Children.Add(select);
        grid.Children.Add(text);
        grid.Children.Add(buttons);
        return grid;
    }

    /// <summary>보관 in 최근, a save icon (user, 2026-12-08): gold while kept; off on a fight past the newest N sends it to the 휴지통, after a warning.</summary>
    ToggleButton KeepIcon(string file, bool kept)
    {
        var keep = IconButton(new ToggleButton { IsChecked = kept, Style = TryFindResource(typeof(ToggleButton)) as Style }, SaveGlyph, "보관");
        keep.ToolTip = kept ? "보관 중입니다. 누르면 보관을 풉니다." : "보관하면 최근 기록에서 밀려나도 보관 열에 남습니다.";
        HookKeep(keep, file);
        return keep;
    }

    /// <summary>내보내기 on a row (user, 2026-12-07): lit on a ticked row, dimmed otherwise; with 2+ ticked it saves them all.</summary>
    Button ExportIcon(string file)
    {
        var (lit, count) = RecordTicks.Export(_selected.Count, _selected.Contains(file));
        var export = IconButton(new Button { IsEnabled = lit }, ExportGlyph, count > 1 ? "모두 내보내기" : "내보내기");
        if (count > 1)
            export.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { Glyph(ExportGlyph), new TextBlock { Text = $" 모두 {count}", VerticalAlignment = VerticalAlignment.Center } },
            };
        if (!lit) export.Opacity = 0.45;
        WhyTip(export, "내보낼 기록을 체크하세요.");
        if (lit) export.ToolTip = count > 1 ? $"체크한 기록 {count}개를 모두 내보냅니다." : "이 기록을 다른 사람에게 보낼 파일로 저장합니다.";
        export.Click += (_, _) => ExportFights([.. _allRows.Where(x => _selected.Contains(x.File)).OrderBy(x => x.Record.StartedAt).Select(x => x.Record)]);
        return export;
    }

    /// <summary>삭제 on a row: in 최근 to the 휴지통 (not a kept fight: dimmed, user 2026-12-07), in 보관 out of 보관 only.</summary>
    Button DeleteIcon(RecordColumn kind, string file, FightRecord r, RecordStore? store, string name)
    {
        var delete = IconButton(new Button(), DeleteGlyph, kind == RecordColumn.Kept ? "보관에서 빼기" : "삭제");
        Fill(delete, DeleteRed.Color, Brushes.White);
        if (kind == RecordColumn.Kept)
        {
            delete.ToolTip = "보관에서 뺍니다. 최근 기록에는 남습니다.";
            delete.Click += (_, _) => TakeOutOfKept([(file, r)]);
            return delete;
        }
        delete.IsEnabled = kind != RecordColumn.Recent || RecordTicks.CanDeleteInRecent(r.Kept);
        if (!delete.IsEnabled) delete.Opacity = 0.45;
        WhyTip(delete, "보관한 기록입니다. 보관 열에서 먼저 빼세요.");
        if (delete.IsEnabled) delete.ToolTip = "휴지통으로 옮깁니다. 휴지통에서 복원을 누르면 돌아옵니다.";
        delete.Click += (_, _) => { _selected.Remove(file); RecordAction(() => store?.Delete(name)); };   // to the 휴지통: no question (user, 2026-11-10)
        return delete;
    }

    /// <summary>A fight's two short lines for a column: what (result, when, raid, difficulty, length, 메모 icon), then my numbers and
    /// 전투력 (with its role mark); under 모든 캐릭터 the character first. 직업각인 · 코어 sit in the tooltip.</summary>
    StackPanel CompactText(string file, FightRecord r)
    {
        var (store, name) = StoreOf(file);
        bool imported = IsImported(file);
        string held = (store == TestRecords ? "[테스트] " : "") + (imported ? $"[{RecordCharacter.ClassOf(r)}] " : "")
            + (RecordStore.IsHeld(name) ? "[저장 안 됨] " : "") + (r.Cleared switch { true => "클리어 ", false => "실패 ", _ => "" });
        // One grid per row, its columns shared across the column (user, 2026-12-08: date, raid, difficulty and time line up).
        var top = new Grid();
        void Cell(UIElement e, string? group)
        {
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = group });
            Grid.SetColumn(e, top.ColumnDefinitions.Count - 1);
            top.Children.Add(e);
        }
        var mark = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        if (_goesNext.Contains(file))   // warn before the next save deletes it
        {
            (mark.Text, mark.FontWeight, mark.Margin) = ("!", FontWeights.Bold, new(0, 0, Tokens.Space.Gap, 0));
            mark.ToolTip = "다음 전투가 저장되면 휴지통으로 갑니다. 남기려면 보관을 누르세요.";
            mark.SetResourceReference(TextBlock.ForegroundProperty, GoesNextBrushKey);
        }
        Cell(mark, "rMark");
        Cell(new TextBlock { Text = $"{held}{r.StartedAt:MM-dd HH:mm}", VerticalAlignment = VerticalAlignment.Center }, "rDate");
        var logo = RaidBadgeView.Of(r.Gate, null);
        logo.Margin = new(Tokens.Space.Gap, 0, 0, 0);
        Cell(logo, "rLogo");
        Cell(new TextBlock { Text = r.Gate ?? "알 수 없음", VerticalAlignment = VerticalAlignment.Center }, "rGate");
        var difficulty = RaidBadgeView.Of(null, r.Difficulty);
        difficulty.Margin = new(Tokens.Space.Gap, 0, Tokens.Space.Gap, 0);
        difficulty.HorizontalAlignment = HorizontalAlignment.Left;
        Cell(difficulty, "rDiff");
        Cell(new TextBlock { Text = $"{(int)r.Duration / 60}:{(int)r.Duration % 60:00}", VerticalAlignment = VerticalAlignment.Center }, "rTime");
        if (r.Note is { } note) Cell(NoteIcon(note), null);

        var who = new WrapPanel { Margin = new(0, Tokens.Space.Hair, 0, 0) };   // wraps in a narrow column: 전투력 is never cut
        if (Emblems.For(r.MyClassName) is { } emblem)
            who.Children.Add(new System.Windows.Controls.Image { Source = emblem, Width = 16, Height = 16, Margin = new(0, 0, Tokens.Space.Tight, 0), VerticalAlignment = VerticalAlignment.Center });
        if (_allChars)   // 모든 캐릭터: whose fight it is (user, 2026-12-07)
            who.Children.Add(new TextBlock { Text = RecordCharacter.Of(r), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) });
        var share = (FrameworkElement)ShareLine(r, ShareText(r));
        share.Margin = new(0);
        who.Children.Add(share);
        if (r.CombatPower is { } power)   // 전투력 with the role's mark, as on the cards (user, 2026-12-07)
        {
            var line = PowerLine(power, IsSupport(r) ? Role.서포터 : Role.딜러);
            line.Margin = new(Tokens.Space.Gap, 0, 0, 0);
            who.Children.Add(line);
        }
        return new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Gap, 0, Tokens.Space.Gap, 0), Background = Brushes.Transparent,
            ToolTip = $"{RecordCharacter.Of(r)} · {RecordCharacter.ClassOf(r)}   {RecordCore.Line(r)}",
            Children = { top, who },
        };
    }

    /// <summary>The 메모 icon: the note on hover (user, 2026-12-07).</summary>
    static TextBlock NoteIcon(string note)
    {
        var icon = Glyph(NoteGlyph);
        icon.Margin = new(Tokens.Space.Gap, 0, 0, 0);
        icon.Cursor = Cursors.Help;
        icon.Focusable = true;
        icon.ToolTip = new ToolTip { Content = new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 } };
        ToolTipService.SetInitialShowDelay(icon, 150);
        System.Windows.Automation.AutomationProperties.SetName(icon, "메모: " + note);
        return icon;
    }

    /// <summary>The 메모 box under an opened fight's bar (user, 2026-12-07): saved a moment after typing stops, when it loses focus
    /// and when the page is left; never redraws the page (an IME 자모 in progress stays).</summary>
    UIElement NoteBox(RecordStore store, string name, string? note)
    {
        var box = new TextBox
        {
            Text = note ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = RecordNote.Max, MinHeight = 34,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "메모");
        var count = Muted(new TextBlock { FontSize = Tokens.Font.Hint, VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Gap, 0, 0, 0) });
        string saved = note ?? "";
        void Save()
        {
            if (box.Text == saved) return;
            try { if (store.SetNote(name, box.Text) is not null) saved = box.Text; }   // not marked saved on a failure: the next stop tries again
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] note: {ex.Message}"); }
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => { timer.Stop(); Save(); };
        void Count() => count.Text = $"{box.Text.Length} / {RecordNote.Max}";
        Count();
        box.TextChanged += (_, _) => { Count(); timer.Stop(); timer.Start(); };
        box.LostKeyboardFocus += (_, _) => { timer.Stop(); Save(); };
        box.Unloaded += (_, _) => { timer.Stop(); Save(); };
        var label = Muted(new TextBlock { Text = "메모", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) });
        var row = new DockPanel { LastChildFill = true, Margin = new(0, Tokens.Space.Tight, 0, Tokens.Space.Hair), Children = { Docked(label, Dock.Left), Docked(count, Dock.Right), box } };
        var hint = Muted(new TextBlock { Text = "이 PC에만 저장합니다. 내보내기에는 들어가지 않습니다.", FontSize = Tokens.Font.Hint, Margin = new(0, 0, 0, Tokens.Space.Tight) });
        return new StackPanel { MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left, Width = 900, Children = { row, hint } };
    }

    /// <summary>고정 / 고정 풀기 of a character's chip (at most <see cref="RecordBar.MaxPins"/>).</summary>
    void TogglePin(string name)
    {
        var pins = RecordBar.Toggle(_s.RecordPins, name, out bool ok);
        if (!ok) return;
        _s.RecordPins = pins;
        Changed();
        FillRecords();
    }

    /// <summary>Demo `--records-tick=N`: the first N fights of the picked character ticked, for shot.ps1.</summary>
    internal void DemoTick(int n) => Dispatcher.BeginInvoke(() =>
    {
        _selected.UnionWith(AllRecords().Where(x => ChipOf(x) == _recordChar).Take(n).Select(x => x.File));
        FillRecords();
    }, DispatcherPriority.ApplicationIdle);

    static T Docked<T>(T e, Dock dock) where T : UIElement
    {
        DockPanel.SetDock(e, dock);
        return e;
    }
}
