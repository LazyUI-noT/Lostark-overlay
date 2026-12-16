using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>구간 비교 (phase-timeline.plan.md, phase-lines.plan.md): its switch on the timeline's top bar, a line circle's press, the
/// clock row, the button to the gate's line bar and the 설정 rows (the switch, the one look of the split lines, the clock).</summary>
public partial class SettingsWindow
{
    PhaseScene? _phaseScene;
    RaidGate? _phaseGate;   // the opened fight's gate, whose lines the circles change
    bool _phasesHooked;
    RaidSettings? _lineRaids;   // the saved lines with the moved ones applied: what the chart on the page is split by
    readonly Dictionary<string, int> _movedLines = [];   // lines dragged on the opened fight's timeline, never saved (user, 2026-12-15)
    string? _movedOf;   // the fight they were moved on

    /// <summary>The gate a record belongs to: by its label, else by the boss HP it showed.</summary>
    RaidGate? GateOf(FightRecord f) =>
        RaidGates.FirstOrDefault(g => RaidData.Label(g) == f.Gate) ?? RaidData.ByHp(RaidGates, BossBook.FightHp(f.Boss))?.Gate;

    /// <summary>The scene for the fights on the chart, and the hooks that make its marks work (once).</summary>
    PhaseScene MakePhaseScene(FightRecord whole, IReadOnlyList<FightRecord> compared)
    {
        if (!_phasesHooked)
        {
            _phasesHooked = true;
            _timeline.MarkClicked += ToggleLine;
            _timeline.LineMoved += MoveLine;
        }
        _phaseGate = GateOf(whole);
        _timeline.PhaseGate = _phaseGate;
        _timeline.LineMemos = _phaseGate is { } shown ? GateLines.Of(shown, _s.Raids).Where(l => l.Memo is not null).ToDictionary(l => l.Key, l => l.Memo!) : null;
        var skill = ClassProfiles.WindowsOf(_s, RecordCharacter.ClassOf(whole)).TimelineSkill;
        _lineRaids = _phaseGate is { } moving ? LineTrial.With(_s.Raids, moving, _movedLines) : _s.Raids;
        var scene = PhaseScene.Of(whole, compared, _phaseGate, _lineRaids, _s.Phases, skill is { } s ? [s] : []);
        FightRecord[] fights = [whole, .. compared];
        if (_phaseGate is { } gate && _lineRaids is { } now)
        {
            scene = LineTrial.Tell(scene, fights, gate, _s.Raids, _s.Phases, _movedLines);
            _timeline.LineStops = line => LineTrial.Stops(scene, line, fights, gate, now, _s.Phases);
        }
        else _timeline.LineStops = null;
        return _phaseScene = scene;
    }

    /// <summary>The moved lines stay until the fight is left (user, 2026-12-15): another one opened, ← 목록, another page.</summary>
    void KeepMovedLines()
    {
        if (_movedOf == _opened) return;
        _movedLines.Clear();
        _movedOf = _opened;
    }

    void MoveLine(PhaseLine line, int number)
    {
        if (_phaseGate is not { } gate) return;
        LineTrial.Put(_movedLines, _s.Raids, gate, line.Key, number);
        FillRecords();
    }

    /// <summary>On the top bar while a line is moved: that it isn't saved, and the way back.</summary>
    void AddMovedLines(Panel actions)
    {
        if (_movedLines.Count == 0) return;
        var note = Muted(BarText($"옮긴 줄 {_movedLines.Count}개는 저장하지 않습니다."));
        note.Margin = new(0, 0, Tokens.Space.Gap, 0);
        var back = new Button { Content = "옮긴 줄 되돌리기", Margin = new(0, 0, Tokens.Space.Block, 0), ToolTip = "옮긴 줄을 저장된 자리로 되돌립니다. 줄을 계속 바꿔 두려면 줄 수 창 설정에서 옮기세요." };
        back.Click += (_, _) =>
        {
            _movedLines.Clear();
            FillRecords();
            _timeline.Focus();
        };
        actions.Children.Add(note);
        actions.Children.Add(back);
    }

    /// <summary>The 구간 비교 switch on the top bar: the same setting as the 설정 row and the 기능 맵 box.</summary>
    UIElement PhasesToggle()
    {
        var toggle = RaisedToggle.Of("구간 비교", _s.Phases.On, "켜면 보스 체력 줄과 지역이 바뀐 곳에서 전투를 구간으로 나눠 번호를 붙이고, 컷신을 깃발로 보여 줍니다. 구간마다 DPS와 고른 스킬 사용도 나옵니다.");
        toggle.Margin = new(0, 0, Tokens.Space.Gap, 0);
        toggle.Click += (_, _) =>
        {
            _s.Phases.On = toggle.IsChecked == true;
            Changed();
            FillRecords();
        };
        return toggle;
    }

    string? _levelFocus;   // the timeline control pressed last: the page is filled again, and it keeps the keyboard

    /// <summary>The timeline's 구간마다 0:00부터 box: the same setting as 설정's.</summary>
    UIElement PhaseClockRow()
    {
        var clock = new CheckBox
        {
            Content = "구간마다 0:00부터", IsChecked = _s.Phases.ClockPerPhase, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new(0, 0, 0, Tokens.Space.Tight), ToolTip = ClockHelp,
        };
        clock.Click += (_, _) =>
        {
            _s.Phases.ClockPerPhase = clock.IsChecked == true;
            _levelFocus = "clock";
            Changed();
            FillRecords();
        };
        if (_levelFocus == "clock")
        {
            _levelFocus = null;
            Dispatcher.BeginInvoke(() => clock.Focus(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        return clock;
    }

    const string ClockHelp = "켜면 구간이 바뀔 때마다 시계를 0:00부터 다시 셉니다. 끄면 전투를 시작한 때부터 셉니다.";

    // A circle on the timeline pressed: the line starts or stops splitting, the same value as its 타임라인 switch in 설정 → 레이드
    // (a fact about the raid, one for all).
    void ToggleLine(PhaseLine line)
    {
        if (_phaseGate is not { } gate) return;
        GateLines.SetTimeline(_s.Raids, gate, line.Key, PhaseView.SplitAfterPress(gate, _s.Raids, line));
        Changed();
        FillRecords();
    }

    /// <summary>줄 수 창 설정: 설정 → 레이드 at the gate's line bar; its top where the gate is unknown.</summary>
    Button LinesButton(RaidGate? gate)
    {
        var button = new Button
        {
            Content = "줄 수 창 설정",
            ToolTip = gate is null ? "설정 → 레이드를 엽니다. 관문마다 줄, 알림, 타임라인을 바꿉니다." : "설정 → 레이드에서 이 관문의 줄, 알림, 타임라인을 바꿉니다.",
        };
        button.Click += (_, _) => OpenLines(gate);
        return button;
    }

    void OpenLines(RaidGate? gate)
    {
        if (gate is not null)
        {
            _raidTab = gate.TabName;
            (_raidOpen ??= []).Add(gate.Raid);
        }
        GoTo(new(AreaRaid, "관문별 창", null));
        FillRaid();
        Dispatcher.BeginInvoke(() =>
        {
            if (_raidBars.FirstOrDefault(b => b.GateId == gate?.Id) is { } bar) ScrollTo(bar);
            else Body.ScrollToTop();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    static readonly (PhaseDash Dash, string Name)[] DashNames = [(PhaseDash.Solid, "실선"), (PhaseDash.Dashed, "파선"), (PhaseDash.Dotted, "점선")];

    /// <summary>구간 비교's rows in 타임라인's 설정 box: the switch, the look of the split lines and the clock (all 프로필마다),
    /// then the button to 설정 → 레이드, where each line says whether it splits (모든 프로필 · 캐릭터).</summary>
    void PhaseSettings(StackPanel settings)
    {
        settings.Children.Add(new TextBlock { Text = "구간 비교", FontWeight = FontWeights.SemiBold, Margin = new(0, Tokens.Space.Block, 0, Tokens.Space.Hair) });
        settings.Children.Add(Check("구간 비교", _s.Phases.On, v => _s.Phases.On = v, Changed,
            "전투를 연 타임라인에서 보스 체력 줄과 지역이 바뀐 곳으로 구간을 나눕니다. 타임라인 맨 위의 구간 비교 버튼과 같은 설정입니다."));
        var look = _s.Phases.LineLook;
        settings.Children.Add(ColorRow(Label("선 색"), look.Colour, v => look.Colour = v, swatch: false));
        var dash = Combo();
        dash.ItemsSource = DashNames.Select(d => d.Name).ToList();
        dash.SelectedIndex = Array.FindIndex(DashNames, d => d.Dash == look.Dash);
        dash.SelectionChanged += (_, _) => { if (dash.SelectedIndex >= 0) { look.Dash = DashNames[dash.SelectedIndex].Dash; Changed(); } };
        settings.Children.Add(Row("선 모양", dash));
        settings.Children.Add(SliderRow("선 두께", PhaseLook.MinWidth, PhaseLook.MaxWidth, look.Width, 0.1, v => $"{v:0.0}", v => look.Width = Math.Round(v, 1), Changed));
        settings.Children.Add(Check("구간마다 0:00부터", _s.Phases.ClockPerPhase, v => _s.Phases.ClockPerPhase = v, Changed, ClockHelp));
        var lines = LinesButton(null);
        lines.HorizontalAlignment = HorizontalAlignment.Left;
        lines.Margin = new(0, Tokens.Space.Gap, 0, 0);
        settings.Children.Add(lines);
    }

    const string LineHelp = "표식을 끌어 옮기고, 막대의 빈 곳을 눌러 추가합니다. 두 번 누르면 메모를 쓰고, 오른쪽 클릭하면 알림과 타임라인을 바꿉니다. 타임라인을 켠 줄에서 전투를 구간으로 나눕니다. 노란 표식은 알림이 켜진 줄, 점선 표식은 타임라인에서 뺀 줄입니다.";

    /// <summary>A gate's line bar under its name, the full width of the form; 설정 검색 finds it by the name and the help.</summary>
    static UIElement LineRow(RaidGate gate, GateLineBar bar)
    {
        string label = gate.Hidden ? "HP % · 알림" : "줄 · 알림";
        var row = Stack(HelpLabel(label, LineHelp), bar);
        Report?.Invoke(label, LineHelp, row, null);
        return row;
    }
}
