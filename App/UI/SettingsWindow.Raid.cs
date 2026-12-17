using System.Globalization;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>레이드 (spec § B): 자동 인식 or a gate picked by hand, one block per gate (줄 수 창 and 자동, its lines on an HP bar,
///, ± 줄 when per gate, 디버프 창 and 자동 with 예시 보기) and the alert offset. The 줄 수 창's switch, glow and look are on
/// 전투 캔버스 → 줄 수 (<c>SettingsWindow.RaidCount.cs</c>), linked from the top row.</summary>
public partial class SettingsWindow
{
    const string AreaRaid = "레이드";
    readonly CardStack _secRaid = new(), _secRaidRead = new();   // 관문 (줄 수 창, 디버프 창, each gate) and 인식
    static readonly IReadOnlyList<RaidGate> RaidGates = RaidData.Load(CharacterService.DefaultProfilesDir);
    static readonly BuffCapRules BuffCaps = RaidData.LoadBuffCaps(CharacterService.DefaultProfilesDir);
    string? _raidSeen;
    string? _raidSeenDifficulty;   // the dungeon panel's difficulty when the gate was recognised (지금 인식's capsule)
    string? _raidTab;   // the tab shown (카제로스 레이드 …); null: the recognised gate's, else the first
    HashSet<string>? _raidOpen;   // the raid boxes open; null until first shown (then the recognised, else last recognised, raid)
    string? _raidLast;   // the gate recognised last (kept after the fight ends)
    readonly List<GateLineBar> _raidBars = [];   // the open boxes' line bars, for the demo's menu and memo shots

    /// <summary>--demo --raid-open=name[,name] [--raid-scroll=px]: 레이드 with those raid boxes open, on the first one's tab, scrolled (for
    /// shot.ps1; with --fold=관문별 창 the boxes show).</summary>
    internal void DemoRaidOpen(string raids, string? scroll)
    {
        var open = raids.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        _raidOpen = [.. open];
        DemoLines(open);
        _raidTab = open.Select(r => RaidGates.FirstOrDefault(g => g.Raid == r)?.TabName).FirstOrDefault(t => t is not null);
        FillRaid();
        if (!double.TryParse(scroll, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)) return;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            Body.ScrollToVerticalOffset(y);
        });
    }

    /// <summary>--raid-open's extra items for the line bar's shots (--demo saves nothing): <c>lines</c> puts close lines and a
    /// 30-character memo on the open raids' gates, <c>menu=240</c> and <c>edit=240</c> open that marker's menu or memo box, and
    /// <c>records</c> opens 타임라인's 설정 box.</summary>
    void DemoLines(string[] items)
    {
        if (items.Contains("lines"))
            foreach (var g in RaidGates.Where(g => items.Contains(g.Raid)))
            {
                if (g.Phases.FirstOrDefault(p => p.Line is not null) is not { Line: { } first }) continue;
                GateLines.SetMemo(_s.Raids, g, first.ToString(CultureInfo.InvariantCulture), "전멸기 · 무력화 준비하고 가운데로 모두 모이기");
                GateLines.Add(_s.Raids, g, first - 3, out _);
                GateLines.Add(_s.Raids, g, first - 6, out var off);
                if (off is not null) GateLines.SetTimeline(_s.Raids, g, off, false);
            }
        if (items.Contains("records")) _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1.5));   // once the page is up
            _openSettingsBox.GetValueOrDefault(AreaRecords)?.Invoke();
        });
        foreach (var item in items)
        {
            if (item.Split('=') is not [("menu" or "edit") and var what, var at] || !int.TryParse(at, out int number)) continue;
            _ = Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2.2));   // after the scroll, before shot.ps1's capture at 6 s
                foreach (var bar in _raidBars)
                    if (what == "menu") bar.DemoMenu(number); else bar.DemoEdit(number);
            });
        }
    }

    /// <summary>--demo --tab=… --scroll=px: the page scrolled down, for shot.ps1 on a page longer than the window.</summary>
    internal void DemoScroll(string scroll)
    {
        if (!double.TryParse(scroll, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)) return;
        // ponytail: set again every half second, because a page shown again scrolls to the top (Go); demo only
        _ = Dispatcher.InvokeAsync(async () =>
        {
            for (int i = 0; i < DemoScrollTries; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(0.5));
                Body.ScrollToVerticalOffset(y);
            }
        });
    }

    /// <summary>--demo --tab=… --fold=all|<section>: every folding page opens with every section folded, or only that one open (for shot.ps1).</summary>
    internal void DemoFold(string fold) => _demoFold = fold;

    string? _demoFold;

    const int DemoScrollTries = 20;   // 10 s, past shot.ps1's capture at 6 s

    DungeonInfo? _dungeonSeen;   // the dungeon panel's raid and difficulty: 지금 인식 names them while no gate is recognised (before the boss bar shows)

    /// <summary>The dungeon panel read changed (called with every snapshot; cheap when equal).</summary>
    public void SetDungeonSeen(DungeonInfo? dungeon)
    {
        if (Equals(_dungeonSeen, dungeon)) return;
        _dungeonSeen = dungeon;
        if (_raidSeen is null && IsVisible) FillRaid();   // hidden: the next show fills the page
    }

    /// <summary>What 자동 인식 recognises now (a gate id, null: none), shown under 보스 인식.</summary>
    public void SetRaidSeen(string? id, string? difficulty = null)
    {
        (_raidSeen, _raidSeenDifficulty) = (id, difficulty);
        if (RaidData.Find(RaidGates, id) is { } seen && _raidLast != id)
        {
            _raidLast = id;
            _raidOpen?.Add(seen.Raid);   // a newly recognised raid opens; the others stay as the user left them
        }
        FillRaid();
    }

    /// <summary>The raid box a click just opened: its gates move in on the FillRaid that follows, once.</summary>
    string? _raidJustOpened;

    /// <summary>One raid as a box: a header (chevron, name, what's on) that opens or closes it, and when open its gates inside.</summary>
    UIElement RaidBox(string name, IReadOnlyList<RaidGate> gates, Action again)
    {
        var r = _s.Raids;
        bool open = _raidOpen!.Contains(name);
        string summary = r.CountShown() ? "줄 수 창 켜짐" : r.CountRead ? "줄 수 창 표시 안 함" : "줄 수 읽기 꺼짐";

        var icons = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        var chevron = new TextBlock { Text = open ? "" : "", FontFamily = icons, FontSize = Tokens.Font.Hint, Margin = new(0, 0, Tokens.Space.Block, 0), VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = name, FontSize = Tokens.Font.Section, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var info = Muted(new TextBlock { Text = summary, Margin = new(Tokens.Space.Block, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var head = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(info, Dock.Right);
        head.Children.Add(info);
        head.Children.Add(chevron);
        head.Children.Add(title);
        var toggle = new Button
        {
            Content = head, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(Tokens.Space.Card, Tokens.Space.Block, Tokens.Space.Card, Tokens.Space.Block), Cursor = Cursors.Hand,
            Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new(0), ToolTip = open ? "접기" : "펼치기",
        };
        System.Windows.Automation.AutomationProperties.SetName(toggle, $"{name} {(open ? "접기" : "펼치기")}");
        toggle.Click += (_, _) =>
        {
            if (!_raidOpen.Remove(name))
            {
                _raidOpen.Add(name);
                _raidJustOpened = name;
            }
            again();
            // After that FillRaid (Normal runs before Background): a box it didn't draw must not move on a later refill.
            Dispatcher.BeginInvoke(() => _raidJustOpened = null, System.Windows.Threading.DispatcherPriority.Background);
        };

        var inside = new StackPanel { Children = { toggle } };
        if (open)
        {
            inside.Children.Add(Divider(0, 0));
            var body = new CardStack { Margin = new(Tokens.Space.Block, Tokens.Space.Tight, Tokens.Space.Block, Tokens.Space.Gap) };
            foreach (var g in gates) GateRows(body, g);
            inside.Children.Add(body);
            if (name == _raidJustOpened)
            {
                _raidJustOpened = null;   // the next FillRaid is a refill
                UiMotion.Arrive(body, -UiMotion.OpenDrop, UiMotion.OpenTime);
            }
        }
        var box = new Border { Child = inside, CornerRadius = new(Tokens.Radius.Card), BorderThickness = new(1), Margin = new(0, 0, 0, Tokens.Space.Gap) };
        box.SetResourceReference(Border.BorderBrushProperty, StrokeBrushKey);
        box.SetResourceReference(Border.BackgroundProperty, CardBrushKey);   // reads as a box even when closed
        CardStack.SetBreak(box, true);   // its own box, not a row in the page's cards
        return box;
    }

    /// <summary>The 줄 수 창 row's state line, after a profile mark (the switch is one per profile, user 2026-11-14); the table has no
    /// row for it, as every gate below has a 줄 수 창 row of its own, which is global.</summary>
    UIElement CountState(RaidSettings r)
    {
        var state = Label(r.CountShown() ? "켜짐 (빛나기와 모양은 전투 캔버스 → 줄 수)"
            : r.CountRead ? "표시 안 함: 줄 수는 계속 읽습니다"
            : "읽기 꺼짐: 아래 관문 설정은 남고 흐리게 보입니다", 0.7);
        var mark = NewScopeMark(Scope.Profile, small: true);
        mark.Margin = new(0, 0, Tokens.Space.Gap, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, state } };
    }

    void FillRaid()
    {
        var r = _s.Raids;
        void Again() => Dispatcher.BeginInvoke(FillRaid);
        _raidBars.Clear();
        var q = Refill(_secRaidRead, "보스 인식");
        var p = Refill(_secRaid, "관문별 창", "보스 체력바 위의 이름으로 레이드·관문을 인식하고, 체력바 오른쪽 끝의 줄 수(예: X 494)를 줄 수 창에 따로 보여 줍니다. " +
            "정한 줄 수가 되면 창이 빛납니다. 인식하지 못한 보스에는 아무것도 띄우지 않습니다.");

        // The main 줄 수 switch gates every gate's own 줄 수 창 below; it lives with the window on 전투 캔버스 (one per profile since
        // 2026-11-14), shown here with a way there, as 버프/디버프 shows the 디버프 창's state.
        var toCount = new Button { Content = "줄 수 창 열기", Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair) };
        toCount.Click += (_, _) => ShowRaidCount();
        p.Children.Add(Row("줄 수 창", CountState(r), toCount));
        // One 디버프 창 switch for every raid (user, 2026-11-03); a raid turned on by hand is the tray's (표시할 창 → 디버프 창).
        p.Children.Add(DefaultedCheck(Check("디버프 창 자동 (모든 레이드)", r.DebuffsAuto, v => r.DebuffsAuto = v, () => { Changed(); Again(); FillBuffs(); },
            "켜면 디버프가 있는 레이드(3막 모르둠)에서 보스를 알아본 동안 디버프 창을 보여 줍니다. " +
            "보스를 못 알아봐도 보고 싶으면 트레이 메뉴 → 전투 → 표시할 창 → 디버프 창을 켜세요. 레이드 안에서는 늘 보입니다. 마을·지옥·필드에서는 어느 쪽이든 보이지 않습니다."), s => s.Raids.DebuffsAuto, (s, v) => s.Raids.DebuffsAuto = v));
        p.Children.Add(DebuffRateRow(Changed));   // also on 시스템 성능 (user, 2026-12-06)

        q.Children.Add(SubHeading("레이드·관문"));
        q.Children.Add(DefaultedCheck(Check("자동 인식", r.Auto, v => r.Auto = v, () => { Changed(); Again(); },
            "보스 이름으로 관문을 알아봅니다. 끄면 아래에서 고른 관문을 씁니다. 트레이 메뉴의 레이드와 같습니다."), s => s.Raids.Auto, (s, v) => s.Raids.Auto = v));
        if (r.Auto) q.Children.Add(RaidData.Find(RaidGates, _raidSeen) is { } seen
            ? Row("지금 인식", RaidBadgeView.Of(seen.Raid, _raidSeenDifficulty), Value(RaidData.Label(seen)))
            : _dungeonSeen is { Kind: DungeonKind.Raid } && (_dungeonSeen.Title is not null || _dungeonSeen.Difficulty is not null)
                ? Row("지금 인식", RaidBadgeView.Of(_dungeonSeen.Title, _dungeonSeen.Difficulty), Value($"{_dungeonSeen.Title} · 관문 인식 전"))   // entrance: the raid and difficulty from the panel, the gate once its boss shows
                : Row("지금 인식", Value("인식 안 됨")));
        else q.Children.Add(Row("관문", GateCombo()));

        // 보스 체력 (기타 인식 until 2026-11-24; user, 2026-11-08): the boss bar's own reads, and 대난투 체력 as one switch for every raid with 대난투.
        q.Children.Add(SubHeading("보스 체력"));
        q.Children.Add(DefaultedCheck(Check("보스 체력 읽기", r.BossHpRead, v => r.BossHpRead = v, Changed,
            "DPS 미터기가 꺼져 있어도 보스 체력바의 글자를 읽어 간소화와 대난투 체력에 씁니다. 끄면 미터기, 줄 수, 암수 중 하나가 켜져 있을 때만 읽습니다."), s => s.Raids.BossHpRead, (s, v) => s.Raids.BossHpRead = v));
        var easyExample = BossBarExample.EasyHp();
        BossBarExample.Fade(easyExample, r.BossHpOpacity);
        q.Children.Add(WithExample(easyExample, DefaultedCheck(Check("보스 체력 간소화", r.BossHpEasy, v => r.BossHpEasy = v, Changed,
            "보스 이름 옆에 남은 체력을 조 · 억으로 보여 줍니다 (예: [1조 5,392억]). 보호막이 있으면 +(1,200억)처럼 함께 보여 줍니다. " +
            "대난투 중에는 넣은 피해를 숫자 옆에 같은 방식으로 보여 줍니다."), s => s.Raids.BossHpEasy, (s, v) => s.Raids.BossHpEasy = v)));
        q.Children.Add(Defaulted(SliderRow("보스 체력 간소화 불투명도", Settings.MinOpacity, 1, r.BossHpOpacity, 0.05, v => $"{v * 100:0}%", v => { r.BossHpOpacity = v; BossBarExample.Fade(easyExample, v); }, Changed),
            s => s.Raids.BossHpOpacity, (s, v) => s.Raids.BossHpOpacity = v));
        string daenantu = string.Join(", ", RaidGates.Where(g => g.IsShadow).Select(g => g.Raid).Distinct());
        var shadowExample = BossBarExample.Daenantu();
        BossBarExample.Fade(shadowExample, r.ShadowHpOpacity);
        q.Children.Add(WithExample(shadowExample, DefaultedCheck(Check("대난투 체력 표시 (모든 대난투 레이드)", r.ShadowHpAll(RaidGates), v => r.SetShadowHp(v, RaidGates), Changed,
            "대난투(보스 체력바 대신 채우는 막대와 숫자가 나올 때) 동안 체력바 자리에 남은 줄과 체력을 보여 줍니다. 마지막 체력에서 대난투 중 넣은 피해를 뺀 값입니다. " +
            "대난투 중에 보스가 죽으면 전투 기록을 클리어로 끝냅니다 (DPS 미터기가 켜져 있을 때만). " +
            "끄면 체력바 자리의 표시만 사라집니다. 대난투 숫자는 계속 읽으므로 전투 기록의 클리어와 숙제(보스 체력바 읽기)는 그대로 동작합니다. " +
            $"대난투가 있는 레이드 모두에 한 번에 켜고 끕니다{(daenantu.Length > 0 ? $" (지금: {daenantu})" : "")}."),
            s => s.Raids.ShadowHpAll(RaidGates), (s, v) => s.Raids.SetShadowHp(v, RaidGates))));
        q.Children.Add(Defaulted(SliderRow("대난투 체력 불투명도", Settings.MinOpacity, 1, r.ShadowHpOpacity, 0.05, v => $"{v * 100:0}%", v => { r.ShadowHpOpacity = v; BossBarExample.Fade(shadowExample, v); }, Changed),
            s => s.Raids.ShadowHpOpacity, (s, v) => s.Raids.ShadowHpOpacity = v));

        // Tabs (카제로스 레이드, 그림자 레이드, 어비스 던전), then each raid as a heading with its gates, in raids.json order.
        var tabs = RaidGates.Select(g => g.TabName).Distinct().ToList();
        string tab = _raidTab is { } t && tabs.Contains(t) ? t : RaidData.Find(RaidGates, _raidSeen)?.TabName ?? tabs.FirstOrDefault() ?? "";
        var bar = new WrapPanel { Margin = new(0, Tokens.Space.Gap, 0, Tokens.Space.Tight) };
        foreach (var name in tabs)
        {
            var b = new System.Windows.Controls.Primitives.ToggleButton { Content = name, IsChecked = name == tab, Padding = new(Tokens.Space.Block, Tokens.Space.Tight, Tokens.Space.Block, Tokens.Space.Tight), Margin = new(0, 0, Tokens.Space.Gap, 0) };
            b.Click += (_, _) => { _raidTab = name; Again(); };
            bar.Children.Add(b);
        }
        CardStack.SetBreak(bar, true);   // between the cards, like a heading
        p.Children.Add(bar);
        // Opened at first: the raid recognised now, else the one recognised last.
        _raidOpen ??= RaidData.Find(RaidGates, _raidSeen ?? _raidLast) is { } open ? [open.Raid] : [];
        foreach (var raid in RaidGates.Where(g => g.TabName == tab).GroupBy(g => g.Raid))
            p.Children.Add(RaidBox(raid.Key, [.. raid], Again));
        HpChangeRows(p, Again);

        p.Children.Add(SubHeading("빛남 기준", "목표 줄 수에서 이만큼 더하거나 뺀 곳에서 빛납니다. 750에 +5면 755에서 빛납니다."));
        p.Children.Add(DefaultedCheck(Check("전 관문 공통", !r.OffsetPerGate, v => r.OffsetPerGate = !v, () => { Changed(); Again(); },
            "끄면 관문마다 ±줄을 따로 정합니다."), s => !s.Raids.OffsetPerGate, (s, v) => s.Raids.OffsetPerGate = !v));
        if (!r.OffsetPerGate) p.Children.Add(OffsetRow("± 줄", r.Offset, v => r.Offset = v));
    }

    /// <summary>One gate: its 줄 수 창, alerts, own ± 줄 (per gate) and 디버프 창. Its row is added to the settings only when changed.</summary>
    void GateRows(StackPanel p, RaidGate g)
    {
        var r = _s.Raids;
        var row = r.Gates.GetValueOrDefault(g.Id) ?? new GateSettings();
        string gate = string.IsNullOrWhiteSpace(g.Gate) ? g.Raid : g.Gate;   // the raid is the heading above
        p.Children.Add(SubHeading(g.Bosses.Count == 0 ? gate : $"{gate} · {string.Join(", ", g.Bosses)}",
            string.Join(" ", new[]
            {
                g.Hp.Count == 0 ? null : "보스 HP로 알아봅니다: " + string.Join(", ", g.Hp.Select(h => $"{h.Key} {h.Value:N0}")) + ".",
                g.Shields.Count == 0 ? null : "보호막 기믹: " + string.Join(", ", g.Shields.Select(x => x.AnyBar ? $"흰 막대가 뜨면 +{x.Lines}줄" : $"{x.At}줄에서 +{x.Lines}줄")) + ". HP 뒤 괄호 수치를 DPS에 넣고, 막대가 흰색이라 읽지 못하면 줄 수로 계산합니다.",
            }.OfType<string>()) is { Length: > 0 } help ? help : null));
        // Greyed, kept as set, while the main 줄 수 읽기 is off.
        var count = Row("줄 수 창",
            Check("자동", row.CountAuto, v => r.Gate(g.Id).CountAuto = v, Changed, "이 관문 보스를 알아본 동안만 보여 줍니다. 끄면 이 관문의 줄 수 창을 항상 보여 줍니다."));
        count.IsEnabled = r.CountRead;
        p.Children.Add(count);
        var bar = new GateLineBar(() => _s.Raids, g, "raid", Changed, r.CountRead ? null : "줄 수 읽기가 꺼져 있습니다.");
        _raidBars.Add(bar);
        p.Children.Add(LineRow(g, bar));
        if (r.OffsetPerGate) p.Children.Add(OffsetRow("± 줄 (이 관문)", row.Offset, v => r.Gate(g.Id).Offset = v));
        if (g.Hidden) p.Children.Add(HiddenNote());
    }

    /// <summary>A ??? gate (종막 2-3): how its HP is estimated (HiddenHp: my 2-2 share, 0.9 × 2-2's HP, the 70% target).</summary>
    static UIElement HiddenNote() => Note(
        $"HP ??? 구간: 2-2에서 잰 내 피해량 비율로 깎은 HP를 추정해 줄 수 창에 보여 줍니다 (최대 HP는 2-2의 {HiddenHp.HpOfBefore:0.#}배, 목표 {HiddenHp.Target * 100:0}%). " +
        "인게임 전분을 열어 두고, 딜러는 피해량 열 · 서포터는 조력 피해량 열로 두세요.");

    UIElement OffsetRow(string label, int value, Action<int> set) =>
        SliderRow(label, -20, 20, Math.Clamp(value, -20, 20), 1, v => v > 0 ? $"+{v:0}" : $"{v:0}", v => set((int)v), Changed,
            "목표 줄 수에 더합니다. 750에 +5면 755에서 빛납니다.");

    /// <summary>자동 인식 off: the gate the 줄 수 창 and 디버프 창 follow.</summary>
    ComboBox GateCombo()
    {
        var c = Combo();
        c.ItemsSource = RaidGates.Select(g => new ComboBoxItem { Content = RaidData.Label(g), Tag = g.Id }).ToList();
        c.SelectedItem = c.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _s.Raids.ManualGate);
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: string id }) { _s.Raids.ManualGate = id; Changed(); } };
        return c;
    }

    /// <summary>The debuff boxes, left to right.</summary>
    static readonly string[] DebuffNames = ["내 색", "교체", "번개"];

    /// <summary>Debuff box <paramref name="i"/>'s 너비 and 높이, 100% = the box at the window's size; in 버프/디버프 and in the
    /// 레이아웃 편집기's 칸 옵션.</summary>
    UIElement[] DebuffSizeSliders(int i, string prefix = "")
    {
        var t = Target;   // per 직업각인: 편집 중's sizes
        var box = t.Debuffs.Box(i);
        // Peek, not Box, in the getters: reading must not add an entry (Box adds one the first time).
        DebuffBox Peek(Settings s) => s.Debuffs.Boxes.ElementAtOrDefault(i) ?? new();
        return [Defaulted(SliderRow(prefix + "너비", BarSizes.MinDebuff, BarSizes.MaxDebuff, box.Width, 0.1, v => $"{v * 100:0}%", v => t.Debuffs.Box(i).Width = v, Changed),
                s => Peek(s).Width, (s, v) => s.Debuffs.Box(i).Width = v, on: t),
            Defaulted(SliderRow(prefix + "높이", BarSizes.MinDebuff, BarSizes.MaxDebuff, box.Height, 0.1, v => $"{v * 100:0}%", v => t.Debuffs.Box(i).Height = v, Changed),
                s => Peek(s).Height, (s, v) => s.Debuffs.Box(i).Height = v, on: t)];
    }

    /// <summary>A row with its example under it (BossBarExample), one child so the card's divider stays between rows, not inside one.</summary>
    static UIElement WithExample(FrameworkElement? example, UIElement row) => example is null ? row : Stack(row, example);
}
