using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>아덴 게이지 and 막대: shown once the gauge is clicked, under the 오버레이 tab's preview or on the 레이아웃
/// 편집기's left. 막대 is per 클래스·직업각인: the class shown's only.</summary>
public partial class SettingsWindow
{
    /// <summary>The gauge's options; shown while the gauge is the part picked (<see cref="ShowBox"/>).</summary>
    internal CardStack GaugeBox { get; } = new() { Margin = new(Tokens.Space.Card, 0, Tokens.Space.Card, Tokens.Space.Block), Visibility = Visibility.Collapsed };

    /// <summary>The 막대 section: the page's second section, and the inspector's second panel under <see cref="GaugeBox"/>.</summary>
    internal CardStack GaugeBarBox { get; } = new();

    void FillGauge()
    {
        GaugeBox.ClearHeaderSwitch();
        Collect(GaugeBox);
        GaugeBox.Children.Clear();
        GaugeBox.Children.Add(GaugePanel(out bool gaugeOn));
        Collect(GaugeBarBox);
        ForgetRowMarks(GaugeBarBox);
        GaugeBarBox.Children.Clear();
        BarRows(GaugeBarBox);
        if (!gaugeOn) foreach (UIElement row in GaugeBarBox.Children) row.IsEnabled = false;   // a rebuild turns them back on
    }

    /// <summary>Where 합쳐서 / 따로 is set, in one line (user, 2026-11-24): 스킬창 › 창 구성 is its home.</summary>
    UIElement ApartLink()
    {
        var link = new Hyperlink(new Run("스킬창 › 창 구성에서 바꾸기"));
        link.Click += (_, _) => Go(AreaSkills, "창 구성");
        link.FontWeight = FontWeights.Normal;
        link.SetResourceReference(TextElement.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        var line = Muted(new TextBlock { Margin = new(0, 0, 0, Tokens.Space.Block), TextWrapping = TextWrapping.Wrap });
        line.Inlines.Add(new Run($"창 구성: {(_s.Apart ? "따로" : "합쳐서")} · "));
        line.Inlines.Add(link);
        CardStack.SetBreak(line, true);
        return line;
    }

    UIElement GaugePanel(out bool gaugeOn)
    {
        var g = Target.Gauge;   // 편집 중's look; 게이지 읽기 is global (_s)
        var p = new CardStack();
        p.Children.Add(ApartLink());   // 합쳐서 / 따로 is one per profile, set in 스킬창 › 창 구성; the page's header carries the scope mark
        // 편집 중's show switch, as 스킬창 → 내 스킬's group switches: 표시 and the tray change only the character played
        // (user, 2026-11-15: 수라의길's gauge was off with no switch for it here).
        gaugeOn = ClassProfiles.Of(_s, ShownClass).Mine.Gauge;
        // The section's main switch, in its header (copy-merge.plan.md B); the greying below stays this panel's, as 전투자원 창 has its own switch.
        GaugeBox.SetHeaderSwitch(Check("아덴 게이지 표시", gaugeOn, v => ClassProfiles.EditShown(_s, BoxKey).Mine.Gauge = v,
                () => { Changed(); Dispatcher.BeginInvoke(BuildAll); }, "고른 직업각인의 아덴 게이지입니다. 기본을 따르는 직업각인이면 기본이 바뀝니다." + (EditedHasRing() ? " 전투자원 창은 아래에서 따로 켭니다." : "")), null);
        int gated = p.Children.Count;   // from here to 전투자원 창: greyed while the gauge is off (user, 2026-11-23)
        p.Children.Add(Defaulted(Row("표시", GaugeAutoCheck()), s => s.Gauge.RaidOnly, (s, v) => s.Gauge.RaidOnly = v));
        // 편집 중's 직업각인 (ShownSubclass), not the character's.
        // 기본 has no 직업각인 to read for: BarRows says so.
        if (ShownClass != ClassProfiles.Template && !(ShownSubclass is { } shown && shown.Class.Subclasses.GetValueOrDefault(shown.Sub) is not null))
            p.Children.Add(Note("이 직업각인은 아덴 게이지를 읽지 않습니다."));
        else if (ShownClass == ActiveOrTemplate && _chars.Gauge is null)
            p.Children.Add(Note("게이지 정의 없음: 이 직업각인의 게이지 파일(Profiles/aden)이 아직 없어서 읽지 않습니다."));
        p.Children.Add(DirectionRow(DockGroup.Gauge, "세로는 막대를 세워 아래에서 위로 채우고, 구분선도 가로로 눕힙니다.",
            s => s.Gauge.Upright, (s, v) => s.Gauge.Upright = v, Target));
        if (_s.Apart) p.Children.Add(Note("길이와 두께: 화면에서 테두리를 끌거나 Ctrl+화살표로 바꿉니다."));
        p.Children.Add(ColorRow(Label("찬 색"), g.Fill, v => g.Fill = v, swatch: false));
        p.Children.Add(ColorRow(Label("빈 색"), g.Empty, v => g.Empty = v, swatch: false));
        p.Children.Add(SliderRow("두께", 2, 16, g.Thickness, 1, v => $"{v:0} px", v => g.Thickness = v, Changed, "두꺼워지면 위쪽으로 늘어나고, 아래 칸의 위치는 그대로입니다."));
        p.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, g.Opacity, 0.05, v => $"{v * 100:0}%", v => g.Opacity = v, Changed),
            s => s.Gauge.Opacity, (s, v) => s.Gauge.Opacity = v, Target));
        p.Children.Add(HelpRow("게이지 읽기", "기본: 같은 값이 5번 연속 읽혀야 바뀝니다. 작은 상승: 조금 오른 값은 2번만 같아도 바뀝니다. 스킬별 예측 (베타): " + "스킬마다 게이지가 얼마나 차는지 배웁니다. 배운 만큼 오른 값은 2번만 같아도 바로 바뀝니다. 스킬마다 10번쯤 쓰면 작동합니다. 아덴스킬로 쓰는 양은 클래스 규칙대로 바로 바뀝니다. 스킬창의 스킬을 바꿨으면 배운 값을 지우세요. 지우지 않아도 30번쯤 쓰면 맞춰집니다.", EnumCombo([(GaugeReadMode.Agreed, "기본 (5번 연속 일치하면 반영)"), (GaugeReadMode.SteadyRise, "작은 상승은 2번 일치하면 반영"),
            (GaugeReadMode.Predicted, "스킬별 예측으로 빠르게 반영 (베타)")], _s.Gauge.ReadMode, v => _s.Gauge.ReadMode = v)));
        // Shown for every reading: gains learned under 스킬별 예측 stay saved after switching to another reading, and are used again on
        // switching back.
        var forget = Danger(new Button
        {
            Content = "이 캐릭터의 배운 값 지우기", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, Tokens.Space.Gap),
            ToolTip = "스킬별 예측에서 배운 게이지 값을 지웁니다. 캐릭터마다 따로 배우므로 이 캐릭터의 값만 지워집니다. 스킬창의 스킬을 바꿨을 때 쓰세요."
        });
        forget.Click += (_, _) => GainsResetRequested?.Invoke();
        p.Children.Add(forget);
        if (!gaugeOn) for (int i = gated; i < p.Children.Count; i++) p.Children[i].IsEnabled = false;   // a rebuild turns them back on
        if (EditedHasRing()) RingRows(p);
        return p;
    }

    /// <summary>Whether 편집 중 is a class with a ring (브레이커): its 전투자원 창 rows show only then. The edited class's
    /// name (ShownClass is the entry key), not the one read.</summary>
    bool EditedHasRing() => ShownSubclass is { } edited && _chars.HasRing(edited.Class.Name);

    /// <summary>전투자원 창 (브레이커's 기력·충격, user 2026-11-18: one name for any class's resource): its own switch, colours
    /// and 불투명도, shown while 편집 중 is a class with a ring.</summary>
    void RingRows(Panel p)
    {
        var r = _s.Ring;
        // Its own fold in the section (user, 2026-12-13): folded while off, unless opened this window session.
        var group = new FoldGroup(p, _groupFolded, "전투자원 창", "전투자원 창", r.On ? "켜짐" : "꺼짐", startFolded: !r.On) { Lit = r.On };
        var rows = new List<UIElement>();
        group.Add(Check("전투자원 창 켜기", r.On, v => { r.On = v; group.Lit = v; group.Summary = v ? "켜짐" : "꺼짐"; foreach (var row in rows) row.IsEnabled = v; }, Changed, "링의 기력(왼쪽)과 충격(오른쪽)을 막대 하나로 보여 줍니다. 아덴 게이지를 꺼도 따로 켜집니다."));
        int from = p.Children.Count;
        p.Children.Add(Row("표시", RingAutoCheck()));
        p.Children.Add(HelpRow("빛나는 테두리", "수라의길: 다음에 쓸 쪽(기력 또는 충격)을 테두리로 보여 줍니다. Z를 쓰면 다음 스킬까지 굵게 깜빡입니다.",
            EnumCombo([(RingGlow.항상, "항상"), (RingGlow.Z후, "Z 쓴 동안과 뒤에만"), (RingGlow.끄기, "끄기")], r.Glow, v => r.Glow = v)));
        p.Children.Add(ColorRow(Label("기력 색"), r.LeftFill, v => r.LeftFill = v, swatch: false));
        p.Children.Add(ColorRow(Label("충격 색"), r.RightFill, v => r.RightFill = v, swatch: false));
        p.Children.Add(ColorRow(Label("빈 색"), r.Empty, v => r.Empty = v, swatch: false));
        p.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, r.Opacity, 0.05, v => $"{v * 100:0}%", v => r.Opacity = v, Changed),
            s => s.Ring.Opacity, (s, v) => s.Ring.Opacity = v));
        p.Children.Add(Note("위치와 크기는 편집 모드에서 창을 끌어 바꿉니다."));
        var added = p.Children.Cast<UIElement>().Skip(from).ToList();
        foreach (var row in added)
        {
            p.Children.Remove(row);
            group.Add(row);
            rows.Add(row);
            row.IsEnabled = r.On;
        }
    }

    /// <summary>막대: the class shown's split marks, segment colours and glow (GaugeBar), over its classes.json default.
    /// Only for a class picked: 기본 has no 직업각인, so it has no 막대.</summary>
    void BarRows(Panel p)
    {
        if (ShownSubclass is not { } picked)
        {
            p.Children.Add(Note("막대 설정은 편집할 직업각인을 고르면 나옵니다."));
            return;
        }
        var shown = (Class: picked.Class.Name, picked.Sub, Rule: picked.Class.Subclasses[picked.Sub]);
        p.Children.Add(Heading($"막대 ({shown.Class} · {shown.Sub})", help: shown.Rule is null
            ? "이 직업각인은 아직 게이지 기본값이 없습니다. 구분선과 색은 지금 정할 수 있고, 빛나는 조건은 클래스 정보가 추가되면 정해집니다."
            : "구분선은 게이지를 나누는 위치(%)입니다. 언제 빛나는지는 클래스마다 정해져 있고, 여기서는 켜고 끄기와 방식만 바꿉니다."));
        var bar = GaugeBar.Resolve(_s, shown.Class, shown.Sub, shown.Rule);
        string key = GaugeBar.Key(shown.Class, shown.Sub);
        var set = _s.GaugeBars.GetValueOrDefault(key) ?? new GaugeBarSettings();
        GaugeBarSettings Edit() => GaugeBar.Edit(_s, shown.Class, shown.Sub);
        void Rebuild() { Changed(); Dispatcher.BeginInvoke(FillGauge); }
        void SetSplits(IEnumerable<double> splits) { GaugeBar.SetSplits(_s, shown.Class, shown.Sub, shown.Rule, splits); Rebuild(); }

        var splits = new WrapPanel();
        foreach (double split in bar.Splits)
        {
            var box = new TextBox { Text = $"{split * 100:0.#}", Width = 44, Margin = new(0, 0, Tokens.Space.Hair, 0) };
            box.LostKeyboardFocus += (_, _) =>
            {
                if ((double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var pct)
                     || double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pct)) && pct is > 0 and < 100 && Math.Abs(pct / 100 - split) > 1e-9)
                    SetSplits(bar.Splits.Where(x => x != split).Append(pct / 100));
                else box.Text = $"{split * 100:0.#}";
            };
            var remove = new Button { Content = "✕", ToolTip = "이 구분선 삭제", Margin = new(0, 0, Tokens.Space.Gap, 0) };
            System.Windows.Automation.AutomationProperties.SetName(remove, "이 구분선 삭제");   // read aloud instead of "✕"
            remove.Click += (_, _) => SetSplits(bar.Splits.Where(x => x != split));
            splits.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { box, new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Tight, 0) }, remove } });
        }
        var add = new Button { Content = "구분선 추가", ToolTip = "가장 넓은 구간의 가운데에 구분선을 넣습니다." };
        add.Click += (_, _) => { var (from, to) = bar.Segments.MaxBy(s => s.To - s.From); SetSplits(bar.Splits.Append(Math.Round((from + to) / 2, 3))); };
        splits.Children.Add(add);
        p.Children.Add(Row(Label("칸 구분선"), splits));
        p.Children.Add(SliderRow("구분선 두께", 0, 6, bar.SplitThickness, 0.5, v => v == 0 ? "끔" : $"{v:0.#} px", v => Edit().SplitThickness = v, Changed));
        p.Children.Add(ColorRow(Label("구분선 색"), bar.SplitColor, v => Edit().SplitColor = v, swatch: false));

        p.Children.Add(Check("구간 색 통일", set.UnifiedColor, v => { Edit().UnifiedColor = v; Rebuild(); }, () => { }));
        if (!set.UnifiedColor)
            for (int i = 0; i < bar.SegmentColors.Count; i++)
            {
                int n = i;
                p.Children.Add(ColorRow(Label($"{n + 1}번째 구간"), bar.SegmentColors[n], v =>
                {
                    var colors = Edit().SegmentColors;
                    while (colors.Count <= n) colors.Add(bar.Fill);
                    colors[n] = v;
                }, swatch: false));
            }
        if (shown.Rule?.Colors is not null)
        {
            // 바드: gold while a section fills, blue once full (the game's colours by default).
            p.Children.Add(ColorRow(Label("완충 구간"), bar.Fill, v => { Edit().FullColor = v; Rebuild(); }, swatch: false));   // the rows below default from it
            p.Children.Add(ColorRow(Label("충전 중 구간"), bar.FillingColor ?? bar.Fill, v => Edit().FillingColor = v, swatch: false));
        }

        if (shown.Rule is { Ramp.Count: > 0 } rule)
        {
            // 색 단계: one row per level the class uses, labelled with how many full sections turn it on.
            var ramp = Stack([.. rule.Ramp.Distinct().Select(level =>
            {
                int from = rule.Ramp.ToList().IndexOf(level) + 1;
                string when = level == rule.Ramp[^1] ? $"{from}칸 이상" : $"{from}칸";
                return ColorRow(Label($"{"약중강"[level - 1]} ({when} 참)"), bar.RampColors[level - 1], v =>
                {
                    var b = Edit();
                    var defs = GaugeBar.Resolve(_s, shown.Class, shown.Sub, shown.Rule).RampColors;   // from the class's full colour
                    b.RampColors ??= [];
                    while (b.RampColors.Count < defs.Count) b.RampColors.Add(defs[b.RampColors.Count]);
                    b.RampColors[level - 1] = v;
                }, swatch: false);
            })]);
            ramp.IsEnabled = set.Ramp;
            p.Children.Add(Check("충전량 따라 진해짐", set.Ramp, v => { Edit().Ramp = v; ramp.IsEnabled = v; }, Changed));
            p.Children.Add(ramp);
        }

        var glow = Stack(
            Row("빛남 방식", EnumCombo([(GlowStyle.Pulse, "밝아졌다 어두워짐"), (GlowStyle.Shine, "빛이 지나감"), (GlowStyle.Outline, "테두리")],
                set.GlowStyle, v => Edit().GlowStyle = v)),
            SliderRow("빛남 주기", 0.4, 3, set.GlowPeriod, 0.1, v => $"{v:0.0}초", v => Edit().GlowPeriod = v, Changed));
        glow.IsEnabled = set.GlowEnabled;
        p.Children.Add(Check("완충 빛남", set.GlowEnabled, v => { Edit().GlowEnabled = v; glow.IsEnabled = v; }, Changed));
        p.Children.Add(glow);
        var reset = new Button
        {
            Content = "기본값으로", IsEnabled = _s.GaugeBars.ContainsKey(key),
            ToolTip = "이 직업각인의 막대 설정을 지우고 기본값(classes.json)으로 되돌립니다."
        };
        reset.Click += (_, _) => { _s.GaugeBars.Remove(key); Rebuild(); };
        p.Children.Add(Row("", reset));
    }
}
