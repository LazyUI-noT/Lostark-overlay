using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Net;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>DPS 미터기 (spec § C): on, 내 피해량 보내기 (also in 파티 → 보내기·받기), 범위 / 수치 / 표시 방식 and add-ons, colours,
/// the window, and the 전분 panel's spot for this game-area size (set by hand until 전분 위치 찾기 has footage to work from).
/// Also 파티 → 순서's 1·2파티 picks for the host.</summary>
public partial class SettingsWindow
{
    const string AreaMeter = "DPS 미터기";
    readonly CardStack _secMeter = new();
    IReadOnlyList<PartyMember> _partyMembers = [];
    bool _partyHost;

    /// <summary>The game-area size key ("W×H") the 전분 spot is saved for; null before a fit.</summary>
    public Func<string?>? GameArea { get; set; }

    /// <summary>The HUD of the fit in use (Engine.FitHud): 스킬창 맞추기's 테스트 row.</summary>
    public Func<double?>? FitHud { get; set; }

    /// <summary>The host puts a member in 1파티 or 2파티 (id, party); false: refused (that party is full).</summary>
    public Func<ulong, int, bool>? PartyMove { get; set; }

    /// <summary>The session's members and whether I host (파티 → 순서's 1·2파티 picks).</summary>
    public void SetPartyMembers(IReadOnlyList<PartyMember> members, bool host)
    {
        if (host == _partyHost && members.SequenceEqual(_partyMembers)) return;
        (_partyMembers, _partyHost) = ([.. members], host);
        FillOrder();
    }

    IReadOnlyList<PlacedMember> _partyPlaced = [];

    /// <summary>Who the game's panel placed (게임 순서 따르기), for 파티 → 순서: those members are shown as read, not movable.</summary>
    public void SetPartyPlaced(IReadOnlyList<PlacedMember> placed)
    {
        if (placed.Where(p => p.ByGame).SequenceEqual(_partyPlaced.Where(p => p.ByGame))) return;
        _partyPlaced = [.. placed];
        if (_partyHost) FillOrder();
    }

    readonly CardStack _secMeterLook = new();

    void FillMeter()
    {
        var m = _s.Meter;
        var look = Target.Meter;   // 편집 중's look (MeterLooks, 막대 불투명도); the rest is global (m)
        void Again() => Dispatcher.BeginInvoke(FillMeter);
        var p = Refill(_secMeter, "미터기 읽기", "보스가 받은 피해 중 각자의 몫(딜러 딜지분, 서포터 찬조)을 전분(전투 분석기)이 기록을 시작한 때부터 보여 줍니다. " +
            "파티원 몫은 나와 그 파티원이 모두 '내 피해량 보내기'를 켜야 보입니다. 같은 보스 수치로 나누기 때문에 누구 화면에서나 숫자가 같습니다.");
        var q = Refill(_secMeterLook, "미터기 창");
        // Two header switches (user, 2026-12-02): 미터기 읽기 is one for all and greys this section and 미터기 창 while 끄기
        // (copy-merge.plan.md B); 미터기 창's 표시 is 편집 중's, per 직업각인 in the profile (MeterLooks.Show).
        var read = EnumCombo([(ThreeWay.끄기, "끄기"), (ThreeWay.켜기, "켜기")], m.On ? ThreeWay.켜기 : ThreeWay.끄기,
            v => { m.On = v == ThreeWay.켜기; Changed(); Again(); });
        const string readHelp = "끄면 모든 프로필에서 전분을 읽지 않습니다. 미터기 창, 전투 기록, 보내기가 모두 멈춥니다.";
        read.ToolTip = readHelp;
        Report?.Invoke("미터기 읽기", readHelp, read, null);   // not in a row: 설정 검색 and ★ find it all the same
        System.Windows.Automation.AutomationProperties.SetName(read, "미터기 읽기");
        _secMeter.SetHeaderSwitch(read, () => m.On);
        var show = EnumCombo([(ThreeWay.켜기, "켜기"), (ThreeWay.표시안함, "표시 안 함")], look.Show ? ThreeWay.켜기 : ThreeWay.표시안함,
            v => { look.Show = v == ThreeWay.켜기; Changed(); Again(); });
        const string showHelp = "표시 안 함: 이 프로필의 편집할 직업각인에서 창만 숨깁니다. 전투 기록과 보내기는 계속합니다.";
        show.ToolTip = showHelp;
        show.IsEnabled = m.On;   // dimmed while 미터기 읽기 is 끄기, as the 기능 맵 dims 단심's 표시
        Report?.Invoke("미터기 창 표시", showHelp, show, null);
        System.Windows.Automation.AutomationProperties.SetName(show, "미터기 창 표시");
        _secMeterLook.SetHeaderSwitch(show, () => m.On);
        // 계산 and 표시 apart (user, 2026-12-02), both one for all; the show choice keeps while 계산 is off.
        p.Children.Add(HelpRow("버프 적용률", "버프가 켜진 동안 내 피해의 몇 %를 넣었는지 보여 줍니다(전분의 유효율과는 다른 값). 버프 줄을 읽어야 나오고, 끄면 미터기 창과 타임라인에서 빠집니다. " +
            "서포터로 8인 레이드를 할 때 피해량을 보내는 딜러가 둘보다 적으면, 버프가 켜져 있던 시간의 비율을 '시간 50%'처럼 보여 줍니다. 전분이 도는 동안만 세고 보스 체력바가 안 보인 시간은 뺍니다.",
            EnumCombo([(ThreeWay.끄기, "끄기"), (ThreeWay.켜기, "켜기")], m.BuffShareOff ? ThreeWay.끄기 : ThreeWay.켜기, v => { m.BuffShareOff = v == ThreeWay.끄기; Changed(); Again(); })));
        var buffShow = EnumCombo([(ThreeWay.켜기, "켜기"), (ThreeWay.표시안함, "표시 안 함")], m.BuffBars ? ThreeWay.켜기 : ThreeWay.표시안함,
            v => { m.BuffBars = v == ThreeWay.켜기; Changed(); Again(); });
        buffShow.IsEnabled = !m.BuffShareOff && look.Show;   // nothing to show without 계산, or with the 미터기 창 hidden
        p.Children.Add(HelpRow("버프 적용률 표시", "표시 안 함: 미터기 창에는 없고 타임라인에만 나옵니다. 미터기 창을 표시 안 함으로 두면 고를 수 없습니다.", buffShow));
        p.Children.Add(MeterRowChecks(m, Again));
        if (Services.BuffUnlock.Locked) p.Children.Add(Note(BuffRowsLocked));
        if (m.BuffShare() == ThreeWay.켜기)   // the bars show only then (OverlayRenderer.BuffBarsShown)
            p.Children.Add(Defaulted(SliderRow("막대 불투명도", MeterSettings.MinOpacity, 1, look.BarOpacity ?? look.Opacity, 0.05, v => $"{v * 100:0}%", v => look.BarOpacity = v, Changed,
                $"버프 적용률 막대 세 개의 불투명도입니다. 미터기 창의 불투명도와 따로 정합니다."),
                s => s.Meter.BarOpacity, (s, v) => s.Meter.BarOpacity = v, Target));
        p.Children.Add(DefaultedCheck(
            Check("전투 기록", m.Record, v => m.Record = v, Changed, "전투를 기록해 설정 → 타임라인에 남깁니다. 개수는 그곳에서 정합니다."), s => s.Meter.Record, (s, v) => s.Meter.Record = v));
        p.Children.Add(DefaultedCheck(Check("내 피해량 보내기", m.Send, v => m.Send = v, () => { Changed(); FillSend(); Again(); },
            "켜면 1초마다 내 피해량(서포터는 조력 피해량)과 DPS를 파티원에게 보냅니다. 보내는 사람만 파티원의 수치를 받습니다. 파티 공유 → 보내기·받기에도 같은 스위치가 있습니다."), s => s.Meter.Send, (s, v) => s.Meter.Send = v));
        if (m.Send) p.Children.Add(DefaultedCheck(Check("파티원 피해량 받기", m.Receive, v => m.Receive = v, () => { Changed(); Again(); },
            "끄면 파티원의 수치를 미터기와 타임라인에 쓰지 않고, 내 수치는 계속 보냅니다. 받으려면 내 피해량 보내기도 켜져 있어야 합니다."), s => s.Meter.Receive, (s, v) => s.Meter.Receive = v));
        var gateFilter = EnumCombo([(ThreeWay.켜기, "자동 제외"), (ThreeWay.끄기, "항상 표시")], m.FilterByGate ? ThreeWay.켜기 : ThreeWay.끄기, v => m.FilterByGate = v == ThreeWay.켜기);
        gateFilter.IsEnabled = m.TakesParty;
        p.Children.Add(Defaulted(HelpRow("다른 관문 파티원",
            "자동 제외: 같은 파티 세션에 있더라도 다른 관문·난이도·보스의 파티원은 미터기와 전투 기록에서 빼고 헤더에 표시합니다. 항상 표시: 제외하지 않고 헤더에 경고만 띄웁니다.",
            gateFilter), s => s.Meter.FilterByGate, (s, v) => s.Meter.FilterByGate = v));
        if (!m.On) q.Children.Add(Note("미터기 읽기가 끄기라 이 설정은 쓰이지 않습니다."));

        q.Children.Add(Defaulted(Row("범위", EnumCombo([(MeterScope.나, "나"), (MeterScope.파티, "파티 (4)"), (MeterScope.공대, "공대 (8)"), (MeterScope.파티별, "1·2파티")], m.Scope,
            v => { m.Scope = v; Again(); })), s => s.Meter.Scope, (s, v) => s.Meter.Scope = v));
        q.Children.Add(Defaulted(Row("수치", EnumCombo([(MeterValue.지분, "딜지분 · 찬조 %"), (MeterValue.피해량, "피해량 (억)"), (MeterValue.DPS, "DPS (억)")], m.Value, v => m.Value = v)),
            s => s.Meter.Value, (s, v) => s.Meter.Value = v));
        q.Children.Add(Defaulted(Row("표시 방식", EnumCombo([(MeterLook.행, "행"), (MeterLook.세로막대, "세로 막대"), (MeterLook.선그래프, "선 그래프"), (MeterLook.한줄막대, "한 줄 막대"),
            (MeterLook.파티비교, "파티 비교 (공대 · 1·2파티)")], look.Look, v => { look.Look = v; Again(); })), s => s.Meter.Look, (s, v) => s.Meter.Look = v, Target));
        // The slider's last stop is 전체 (MeterSettings.SetRange(0)).
        const int whole = MeterSettings.MaxRangeMinutes + 1;
        q.Children.Add(Defaulted(SliderRow("그래프 범위", 1, whole, m.GraphSpan is { } span ? span.TotalMinutes : whole, 1, v => v >= whole ? "전체" : $"{v:0}분",
            v => m.SetRange(v >= whole ? 0 : (int)Math.Round(v)), Changed,
            $"전분 시간으로 마지막 몇 분을 그릴지 정합니다(1~{MeterSettings.MaxRangeMinutes}분). 끝까지 밀면 전체: 전분이 기록을 시작한 때부터 그립니다. 그래프만 바뀌고 행의 숫자는 그대로입니다."),
            s => s.Meter.GraphSpan, (s, v) => s.Meter.SetRange(v is { } t ? (int)t.TotalMinutes : 0)));
        // DPS 그래프 is a look (편집 중's), 서포터 · 기타 are global: two rows, each with its own ↺.
        q.Children.Add(DefaultedCheck(Check("DPS 그래프", look.Graph, v => look.Graph = v, Changed, "행 아래에 시간에 따른 DPS를 그립니다. 혼자여도 내 선이 그려집니다."),
            s => s.Meter.Graph, (s, v) => s.Meter.Graph = v, Target));
        q.Children.Add(Defaulted(Row("",
            Check("서포터 · 찬조", m.Support, v => m.Support = v, Changed),
            Check("기타", m.Other, v => m.Other = v, Changed, "보스가 받은 피해 중 보이는 딜러 몫이 아닌 나머지입니다.")),
            s => (s.Meter.Support, s.Meter.Other), (s, v) => (s.Meter.Support, s.Meter.Other) = v));
        if (look.Look == MeterLook.파티비교 && m.Scope is not (MeterScope.나 or MeterScope.파티))   // MeterSettings.ShownLook over both
            q.Children.Add(DefaultedCheck(Check("% 로 비교", m.CompareAsShare, v => m.CompareAsShare = v, Changed, "끄면 피해량으로 비교합니다."), s => s.Meter.CompareAsShare, (s, v) => s.Meter.CompareAsShare = v));

        MeterSkillRows(p, m, Again);

        q.Children.Add(SubHeading("색과 창"));
        // A null colour is the default (the fallback shown here): ↺ puts the null back.
        q.Children.Add(Defaulted(ColorRow(Label("내 막대"), look.MyColor ?? "#FFC83C", v => look.MyColor = v, swatch: false), s => s.Meter.MyColor, (s, v) => s.Meter.MyColor = v, Target));
        q.Children.Add(Defaulted(ColorRow(Label("딜러"), look.DealerColor ?? "#5B8DEF", v => look.DealerColor = v, swatch: false), s => s.Meter.DealerColor, (s, v) => s.Meter.DealerColor = v, Target));
        q.Children.Add(Defaulted(ColorRow(Label("서포터"), look.SupportColor ?? "#5BD18B", v => look.SupportColor = v, swatch: false), s => s.Meter.SupportColor, (s, v) => s.Meter.SupportColor = v, Target));
        q.Children.Add(Defaulted(ColorRow(Label("기타"), look.OtherColor ?? "#6B7280", v => look.OtherColor = v, swatch: false), s => s.Meter.OtherColor, (s, v) => s.Meter.OtherColor = v, Target));
        q.Children.Add(Defaulted(ColorRow(Label("배경"), look.Background, v => look.Background = v, swatch: false), s => s.Meter.Background, (s, v) => s.Meter.Background = v, Target));
        q.Children.Add(Defaulted(SliderRow("불투명도", 0.1, 1, look.Opacity, 0.05, v => $"{v * 100:0}%", v => look.Opacity = v, Changed), s => s.Meter.Opacity, (s, v) => s.Meter.Opacity = v, Target));
        q.Children.Add(Note("크기는 편집 모드에서 미터기 창의 오른쪽 아래 모서리를 끌어 바꿉니다."));
        MeterFontRows(q, m);

        _secMeter.EndSwitchScope();   // 보스 체력 읽기 and 전분 위치 serve more than the meter (raid reads, fight records): never greyed by it
        p.Children.Add(SubHeading("읽기"));
        p.Children.Add(BossHpRow("보스 체력을 1초에 몇 번 읽을지 정합니다. 많을수록 보스 체력바가 사라지거나 보스가 처치된 순간을 빨리 알아채지만 CPU를 조금 더 씁니다. 전분은 그대로 1초에 1번 읽습니다. 대난투도 이 빈도로 읽습니다. 기본 2(흰 선). 설정 → 시스템 성능에도 있습니다.", Changed));

        p.Children.Add(SubHeading("전분 위치", "미터기가 켜져 있으면 전투 중에 전분 창을 알아서 찾아 게임 화면 크기마다 저장합니다. 창을 옮기면 다시 찾습니다. 수동 위치 조정에서 끌어 옮기거나 직접 넣을 수도 있습니다. 전분 창을 닫으면 미터기에 '전분 없음'이 보입니다."));
        if (GameArea?.Invoke() is not { } key)
        {
            p.Children.Add(Note("스킬창을 먼저 맞추세요. 전분 위치는 게임 화면 크기마다 저장됩니다."));
            return;
        }
        var r = m.Panels.TryGetValue(key, out var saved) ? saved : new PixelRect(0, 0, 0, 0);
        TextBox Box(int v) => new() { Text = v.ToString(), Width = 60, Margin = new(0, 0, Tokens.Space.Gap, 0) };
        var (x, y, w, h) = (Box(r.X), Box(r.Y), Box(r.Width), Box(r.Height));
        var save = new Button { Content = "저장" };
        save.Click += (_, _) =>
        {
            if (int.TryParse(x.Text, out int a) && int.TryParse(y.Text, out int b) && int.TryParse(w.Text, out int c) && int.TryParse(h.Text, out int d) && c > 0 && d > 0)
                m.Panels[key] = new(a, b, c, d);
            else m.Panels.Remove(key);
            Changed();
            Again();
        };
        p.Children.Add(Row($"{key} 화면", Label("x"), x, Label("y"), y, Label("너비"), w, Label("높이"), h, save));
    }

    const string BuffRowsLocked = "아덴 피증 · 초각스 피증은 버프 잠금 중이라 고를 수 없습니다. 서포터 확인 전에는 공증과 낙인만 보입니다.";

    /// <summary>표시할 버프: which of 버프 적용률's rows the meter draws, per profile (user, 2026-12-13). The tick only shows or
    /// hides a row: 낙인 is read unless 읽지 않음 is chosen (<see cref="MeterSettings.BrandRead"/>). Under the buff lock the two rows it never shows are greyed.</summary>
    UIElement MeterRowChecks(MeterSettings m, Action again)
    {
        CheckBox Box(BuffKind kind, string name)
        {
            bool held = Services.BuffUnlock.Locked && !BuffLock.PercentShown(kind, locked: true);
            var box = Check(name, m.RowTicked(kind), v => m.SetRow(kind, v), () => { Changed(); again(); });
            box.IsEnabled = !m.BuffShareOff && !held;
            if (held) box.ToolTip = BuffRowsLocked;
            ToolTipService.SetShowOnDisabled(box, true);
            return box;
        }
        var row = HelpRow("표시할 버프", "고른 버프만 미터기 창에 보입니다. 낙인을 읽을지는 버프 줄 → 낙인 → 표시에서 정합니다.",
            Box(BuffKind.공증, "공증"), Box(BuffKind.낙인, "낙인"), Box(BuffKind.아덴피증, "아덴 피증"), Box(BuffKind.초각스피증, "초각스 피증"));
        return Defaulted(row, s => (s.Meter.RowTicked(BuffKind.공증), s.Meter.RowTicked(BuffKind.낙인), s.Meter.RowTicked(BuffKind.아덴피증), s.Meter.RowTicked(BuffKind.초각스피증)),
            (s, v) =>
            {
                s.Meter.SetRow(BuffKind.공증, v.Item1);
                s.Meter.SetRow(BuffKind.낙인, v.Item2);
                s.Meter.SetRow(BuffKind.아덴피증, v.Item3);
                s.Meter.SetRow(BuffKind.초각스피증, v.Item4);
            });
    }

    /// <summary>글자 크기, folded at first: one slider per part of the window (MeterFonts); the text grows inside the window's size.</summary>
    void MeterFontRows(Panel p, MeterSettings m)
    {
        var f = m.Fonts;
        bool same = f == new MeterFonts();
        var fold = new FoldGroup(p, _groupFolded, "미터기 글자 크기", "글자 크기", same ? "모두 100%" : "따로 정함", startFolded: true);
        UIElement Size(string label, int value, Func<MeterFonts, int, MeterFonts> with, Func<MeterFonts, int> of, string? help = null) =>
            Defaulted(SliderRow(label, MeterFonts.Min, MeterFonts.Max, value, MeterFonts.Step, v => $"{v:0}%", v => m.Fonts = with(m.Fonts, MeterFonts.Clamp((int)Math.Round(v))), Changed, help),
                s => of(s.Meter.Fonts), (s, v) => s.Meter.Fonts = with(s.Meter.Fonts, v));
        fold.Add(Size("헤더", f.Header, (x, v) => x with { Header = v }, x => x.Header, "맨 위의 전분 시간과 보스 · 내 지분입니다."));
        fold.Add(Size("행", f.Rows, (x, v) => x with { Rows = v }, x => x.Rows, "파티원의 수치, DPS, 클래스, 서포터 · 기타 줄, 막대의 숫자입니다."));
        fold.Add(Size("그래프", f.Graph, (x, v) => x with { Graph = v }, x => x.Graph, "DPS 그래프의 축 숫자와 선 이름입니다."));
        fold.Add(Size("버프 적용률", f.Buff, (x, v) => x with { Buff = v }, x => x.Buff));
        fold.Add(Size("전투 대기", f.Prep, (x, v) => x with { Prep = v }, x => x.Prep, "전분이 --:--일 때 보이는 레이드 · 난이도와 클래스 · 직업각인입니다."));
        fold.Add(Note("글자만 커지고 창 크기는 그대로입니다. 넘치는 글자는 …로 줄입니다."));
    }

    /// <summary>스킬 사용 횟수 for the 편집 중 pick: the skill by its key, its name on the meter (empty: the key), what it counts over.</summary>
    void MeterSkillRows(Panel p, MeterSettings m, Action again)
    {
        var who = BoxKey;
        var w = ClassProfiles.WindowsOf(_s, who);
        p.Children.Add(SubHeading("스킬 사용 횟수", "고른 스킬을 1분에 몇 번 썼는지 미터기 창에 보여 줍니다. 클래스 · 직업각인마다 따로 고릅니다(위의 편집할 직업각인). 타임라인은 이 스킬에 금색 테두리를 두르고 평균을 보여 줍니다. 내 것만 셉니다."));
        var skill = Combo();
        skill.MinWidth = 120;
        skill.ItemsSource = SkillChoices(SlotKeyName, aden: BoxAdenSlots);   // 아덴 skills too, for a class that has them (수라의길's Z / C)
        skill.SelectedItem = skill.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (SlotId?)i.Tag == w.MeterSkill) ?? skill.Items[0];   // a hand edit can name a slot not offered
        skill.SelectionChanged += (_, _) =>
        {
            if (skill.SelectedItem is not ComboBoxItem item) return;
            ClassProfiles.EditWindows(_s, who).SetMeterSkill((SlotId?)item.Tag);
            Changed();
            again();
        };
        p.Children.Add(Row("스킬", skill));
        if (w.MeterSkill is null) return;
        var name = new TextBox { Text = w.MeterSkillName ?? "", Width = 140, MaxLength = MeterSkillNameMax, ToolTip = "비워 두면 키 이름으로 보입니다." };
        name.LostFocus += (_, _) =>
        {
            string? text = string.IsNullOrWhiteSpace(name.Text) ? null : name.Text.Trim();
            if (text == ClassProfiles.WindowsOf(_s, who).MeterSkillName) return;
            ClassProfiles.EditWindows(_s, who).MeterSkillName = text;
            Changed();
        };
        p.Children.Add(Row("표시 이름", name));
        // Per 직업각인 in the profile, with the skill (user, 2026-12-02); unset: today's one for all.
        p.Children.Add(DefaultedCheck(Check("그래프 범위 따라 세기", ClassProfiles.SkillFollowsRange(_s, who), v => ClassProfiles.EditWindows(_s, who).SkillFollowsRange = v, Changed,
            "켜면 그래프 범위가 몇 분일 때 그 몇 분 동안 쓴 횟수를 보여 줍니다. 끄면 항상 전투 전체 평균입니다."),
            s => ClassProfiles.SkillFollowsRange(s, who), (s, v) => ClassProfiles.EditWindows(s, who).SkillFollowsRange = v));
        if (!_s.Overlay.SkillRead) p.Children.Add(Note("스킬창 읽기가 꺼져 있어 횟수를 셀 수 없습니다. 미터기 창에는 '—'로 보입니다."));
    }

    const int MeterSkillNameMax = 12;

    /// <summary>없음 and each skill slot, named by <paramref name="name"/>: 일반, 초각스, 각성기, and the 아덴 slots in
    /// <paramref name="aden"/> (the class's 아덴 skills; an 아덴 slot without one holds no skill).</summary>
    static List<ComboBoxItem> SkillChoices(Func<SlotId, string> name, IEnumerable<SlotId>? only = null, IReadOnlyCollection<SlotId>? aden = null) =>
        [new() { Content = "없음", Tag = null }, .. (only ?? SlotInfo.All).Where(s => FightSkills.KindOf(s) is not null || aden?.Contains(s) == true)
            .Select(s => new ComboBoxItem { Content = name(s), Tag = s })];

    /// <summary>파티 → 순서, host only: each member's party.</summary>
    void PartyAssign(StackPanel p)
    {
        if (!_partyHost || _partyMembers.Count < 2) return;
        p.Children.Add(SubHeading("1·2파티", "공대(8명)에서 파티원 창에는 내 파티만 보이고, DPS 미터기는 1·2파티를 나눠 보여 줍니다. 한 파티는 4명까지입니다."));
        bool anyRead = false;
        foreach (var member in _partyMembers)
        {
            if (_partyPlaced.FirstOrDefault(x => x.Id == member.Id) is { ByGame: true, Slot: { } slot } read)
            {
                anyRead = true;
                p.Children.Add(Row(member.Name, Value($"{read.Party}파티 · {slot}번 (게임에서 읽음)")));
                continue;
            }
            var c = Combo();
            c.MinWidth = 90;
            c.ItemsSource = new[] { 1, 2 }.Select(n => new ComboBoxItem { Content = $"{n}파티", Tag = n }).ToList();
            c.SelectedItem = c.Items.Cast<ComboBoxItem>().First(i => (int)i.Tag == member.Party);
            c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: int n } && n != member.Party && PartyMove?.Invoke(member.Id, n) == false) Dispatcher.BeginInvoke(FillOrder); };
            p.Children.Add(Row(member.Name, c));
        }
        if (anyRead) p.Children.Add(Note("게임에서 읽은 파티원은 게임의 순서를 따릅니다. 직접 옮기려면 연결 → 게임 순서 따르기를 끄세요."));
    }
}
