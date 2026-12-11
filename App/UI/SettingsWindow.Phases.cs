using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>구간 비교 (phase-timeline.plan.md, job 4): its switch on the timeline's top bar, the click and right click on a line mark,
/// the table under the timeline, and the 설정 rows (the switch, T1–T3's look, each gate line's 단계 and 알림).</summary>
public partial class SettingsWindow
{
    PhaseScene? _phaseScene;
    RaidGate? _phaseGate;   // the opened fight's gate, which the marks' menu and flash change
    bool _phasesHooked;
    string? _lineListGate;   // the gate the 설정 line list shows (RaidGate.Id)

    /// <summary>The gate a record belongs to: by its label, else by the boss HP it showed.</summary>
    RaidGate? GateOf(FightRecord f) =>
        RaidGates.FirstOrDefault(g => RaidData.Label(g) == f.Gate) ?? RaidData.ByHp(RaidGates, BossBook.FightHp(f.Boss))?.Gate;

    /// <summary>The scene for the fights on the chart, and the hooks that make its marks work (once).</summary>
    PhaseScene MakePhaseScene(FightRecord whole, IReadOnlyList<FightRecord> compared)
    {
        if (!_phasesHooked)
        {
            _phasesHooked = true;
            _timeline.MarkClicked += ShowTierMenu;
            _timeline.MarkFlashed += ToggleFlash;
        }
        _phaseGate = GateOf(whole);
        var skill = ClassProfiles.WindowsOf(_s, RecordCharacter.ClassOf(whole)).TimelineSkill;
        return _phaseScene = PhaseScene.Of(whole, compared, _phaseGate, _s.Raids, _s.Phases, skill is { } s ? [s] : []);
    }

    /// <summary>The 구간 비교 switch on the top bar: the same setting as the 설정 row and the 기능 맵 box.</summary>
    UIElement PhasesToggle()
    {
        var toggle = RaisedToggle.Of("구간 비교", _s.Phases.On, "켜면 보스 체력 줄과 지역이 바뀐 곳에서 전투를 구간으로 나눠 번호를 붙이고, 컷신을 깃발로 보여 줍니다. 구간별 표도 같이 나옵니다.");
        toggle.Margin = new(0, 0, Tokens.Space.Gap, 0);
        toggle.Click += (_, _) =>
        {
            _s.Phases.On = toggle.IsChecked == true;
            Changed();
            FillRecords();
        };
        return toggle;
    }

    static readonly (string Name, string What)[] TierNames = [("T1", "형태가 바뀝니다"), ("T2", "패턴이 강해지거나 지형이 바뀝니다"), ("T3", "달라지는 것이 없습니다"), ("T4", "이벤트 표시입니다")];

    // A click on a line's mark: which tier it is. The change is for everyone (the line is a fact about the raid) and splits at once.
    void ShowTierMenu(PhaseLine line)
    {
        if (_phaseGate is not { } gate || GateLines.Of(gate, _s.Raids).FirstOrDefault(l => l.Key == line.Key) is not { } now) return;
        var menu = new ContextMenu { PlacementTarget = _timeline, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        for (int tier = 1; tier <= PhaseLook.Tiers; tier++)
        {
            int t = tier;
            var item = new MenuItem { Header = $"{TierNames[t - 1].Name} · {TierNames[t - 1].What}", IsCheckable = true, IsChecked = now.Tier == t, StaysOpenOnClick = false };
            item.Click += (_, _) => SetLineTier(gate, line.Key, t);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var reset = new MenuItem { Header = $"기본값 (T{now.ShippedTier})", IsEnabled = now.TierEdited };
        reset.Click += (_, _) => SetLineTier(gate, line.Key, now.ShippedTier);
        menu.Items.Add(reset);
        menu.IsOpen = true;
    }

    void SetLineTier(RaidGate gate, string key, int tier)
    {
        GateLines.SetTier(_s.Raids, gate, key, tier);
        Changed();
        FillRecords();
    }

    // A right click on a mark: the 줄 수 창 alert at this line, on or off; the same list as 설정 → 레이드's.
    void ToggleFlash(PhaseLine line)
    {
        if (_phaseGate is not { } gate || line.Line is not { } n) return;
        GateLines.ToggleFlash(_s.Raids, gate, n);
        Changed();
        FillRecords();
    }

    /// <summary>The table under the timeline (null while 구간 비교 is off).</summary>
    UIElement? PhaseTable((string File, FightRecord Record) opened) =>
        _phaseScene is { On: true } scene
            ? PhaseTablePanel.Of(scene, s => SkillNameOf(_timelineWhole ?? opened.Record, s), share => BuffLock.Figure(share, BuffLock.CapOf(BuffKind.공증, _timeline.BuffCap)))
            : null;

    static readonly (PhaseDash Dash, string Name)[] DashNames = [(PhaseDash.Solid, "실선"), (PhaseDash.Dashed, "파선"), (PhaseDash.Dotted, "점선")];

    /// <summary>구간 비교's rows in 원정대 · 타임라인's 설정 box: the switch, one block of look rows per tier T1–T3 (프로필마다), then
    /// the gate line list (단계 and 줄 수 창 알림 of each line, 모든 프로필 · 캐릭터).</summary>
    void PhaseSettings(StackPanel settings)
    {
        settings.Children.Add(new TextBlock { Text = "구간 비교", FontWeight = FontWeights.SemiBold, Margin = new(0, Tokens.Space.Block, 0, Tokens.Space.Hair) });
        settings.Children.Add(Check("구간 비교", _s.Phases.On, v => _s.Phases.On = v, Changed,
            "전투를 연 타임라인에서 보스 체력 줄과 지역이 바뀐 곳으로 구간을 나눕니다. 타임라인 맨 위의 구간 비교 버튼과 같은 설정입니다."));
        for (int tier = 1; tier <= PhaseLook.Tiers; tier++)
        {
            int n = tier;
            var look = _s.Phases.Looks[n - 1];
            settings.Children.Add(ColorRow(Label($"T{n} 색"), look.Colour, v => look.Colour = v, swatch: false));
            var dash = Combo();
            dash.ItemsSource = DashNames.Select(d => d.Name).ToList();
            dash.SelectedIndex = Array.FindIndex(DashNames, d => d.Dash == look.Dash);
            dash.SelectionChanged += (_, _) => { if (dash.SelectedIndex >= 0) { look.Dash = DashNames[dash.SelectedIndex].Dash; Changed(); } };
            settings.Children.Add(Row($"T{n} 선 모양", dash));
            settings.Children.Add(SliderRow($"T{n} 두께", PhaseLook.MinWidth, PhaseLook.MaxWidth, look.Width, 0.1, v => $"{v:0.0}", v => look.Width = Math.Round(v, 1), Changed));
            settings.Children.Add(Row("",
                Check($"T{n} 표시", look.Shown, v => look.Shown = v, Changed, "끄면 이 단계의 선을 그리지 않습니다. 구간은 계속 나눕니다."),
                Check($"T{n} 구간 계산", look.Cuts, v => look.Cuts = v, Changed, "끄면 이 단계의 선이 구간을 나누지 않습니다. 선은 그대로 보이고, 선 양쪽 구간이 하나로 합쳐집니다.")));
        }
        settings.Children.Add(GateLineList());
    }

    /// <summary>The lines of one gate: its 단계 and whether the 줄 수 창 glows there. Both are facts about the raid, so one for all.</summary>
    UIElement GateLineList()
    {
        var panel = new StackPanel { Margin = new(0, Tokens.Space.Gap, 0, 0) };
        var gates = RaidGates.Where(g => g.Phases.Count > 0).ToList();
        if (gates.Count == 0) return panel;
        if (_lineListGate is null || gates.All(g => g.Id != _lineListGate)) _lineListGate = (_timelineWhole is { } w ? GateOf(w) : null) is { } own && gates.Any(g => g.Id == own.Id) ? own.Id : gates[0].Id;
        var pick = Combo();
        pick.MinWidth = 220;
        pick.ItemsSource = gates.Select(RaidData.Label).ToList();
        pick.SelectedIndex = gates.FindIndex(g => g.Id == _lineListGate);
        pick.SelectionChanged += (_, _) =>
        {
            if (pick.SelectedIndex < 0 || gates[pick.SelectedIndex].Id == _lineListGate) return;
            _lineListGate = gates[pick.SelectedIndex].Id;
            FillRecords();
        };
        panel.Children.Add(Row("관문", pick));
        var gate = gates.First(g => g.Id == _lineListGate);
        foreach (var line in GateLines.Of(gate, _s.Raids))
        {
            string name = line.Line is { } n ? $"{n}줄" : $"지역 {line.Place}";
            var tier = Combo();
            tier.Width = 130;
            tier.ItemsSource = Enumerable.Range(GateLines.MinTier, GateLines.MaxTier).Select(t => $"T{t}{(t == line.ShippedTier ? " (기본)" : "")}").ToList();
            tier.SelectedIndex = line.Tier - GateLines.MinTier;
            string key = line.Key;
            tier.SelectionChanged += (_, _) => { if (tier.SelectedIndex >= 0) { GateLines.SetTier(_s.Raids, gate, key, tier.SelectedIndex + GateLines.MinTier); Changed(); } };
            // Fixed columns, so every row's dropdown, 알림 box and 종류 word line up whatever the line's name is.
            var cells = new Grid { HorizontalAlignment = HorizontalAlignment.Right };
            cells.ColumnDefinitions.Add(new() { Width = new(138) });
            cells.ColumnDefinitions.Add(new() { Width = new(130) });
            cells.ColumnDefinitions.Add(new() { Width = new(76) });
            Grid.SetColumn(tier, 0);
            cells.Children.Add(tier);
            if (line.Line is { } number)
                Put(Check($"{name} 알림", line.Flash, _ => GateLines.ToggleFlash(_s.Raids, gate, number), Changed, "켜면 보스 체력이 이 줄에 닿을 때 줄 수 창이 빛납니다. 설정 → 레이드의 알림 목록과 같은 설정입니다."), 1);
            if (KindText(line.Kind) is { Length: > 0 } kind) Put(Muted(new TextBlock { Text = kind, VerticalAlignment = VerticalAlignment.Center }), 2);
            panel.Children.Add(Row($"{name} 단계", cells));
            void Put(UIElement e, int col)
            {
                Grid.SetColumn(e, col);
                cells.Children.Add(e);
            }
        }
        return panel;
    }

    static string KindText(LineKind kind) => kind switch { LineKind.A => "맵 변화", LineKind.B => "컷신", LineKind.C => "기믹", _ => "" };
}
