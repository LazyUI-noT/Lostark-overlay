using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>서포터 (support-hp.plan.md, part 7; look: support-hp-display.plan.md): when the window shows, how it draws each
/// member (막대 / 상자, direction, placement, icon, number, HP number), the colour thresholds and colours, and how often the
/// bars are read. 표시 is per 직업각인 (편집할 직업각인, SupportHpSettings.Modes); the rest is one for all.</summary>
public partial class SettingsWindow
{
    readonly CardStack _secSupportLook = new();

    void FillSupportHp()
    {
        var h = _s.SupportHp;
        void Again() => Dispatcher.BeginInvoke(FillSupportHp);
        var p = Refill(_secSupportHp, "체력 창", "내 파티의 다른 세 명 체력을 게임 파티 창에서 읽어 보여 줍니다. 내 화면에만 보입니다.");
        var q = Refill(_secSupportLook, "막대·상자 모양");
        // 편집할 직업각인's, as 코어 빌드: a support starts on 자동, a dealer on 끄기 (user, 2026-11-23); 기본 (null) has its own, off.
        string? key = ShownSubclass is { } shown ? Settings.CharacterKey(shown.Class.Name, shown.Sub) : null;
        bool support = ShownSubclass is { } sh && sh.Class.RoleOf(sh.Sub) == Role.서포터;
        var mode = h.ModeOf(key, support);
        string help = key is null
            ? "기본의 설정입니다. 직업각인을 모를 때 따릅니다. 끄기로 시작합니다. 자동은 레이드 안에서만 보입니다."
            : $"{key}의 설정입니다. 직업각인마다 따로 정하고, 서포터는 자동, 딜러는 끄기로 시작합니다. 자동은 레이드 안에서만 보입니다.";
        // The section's main switch, in its header; this section's rows and 막대·상자 모양's grey while it is 끄기 (copy-merge.plan.md B).
        var show = EnumCombo([(SupportHpMode.끄기, "끄기"), (SupportHpMode.켜기, "켜기"), (SupportHpMode.자동, "자동 (레이드에서만)")], mode, v => { h.SetMode(key, v); Again(); });
        show.ToolTip = help;
        Report?.Invoke("표시", help, show, null);   // not in a row: 설정 검색 and ★ find it all the same
        System.Windows.Automation.AutomationProperties.SetName(show, "체력 창 표시");
        bool on = mode != SupportHpMode.끄기;
        _secSupportHp.SetHeaderSwitch(show, () => on);
        _secSupportLook.SetHeaderSwitch(null, () => on);
        if (!on) q.Children.Add(Note("체력 창이 끄기라 이 설정은 쓰이지 않습니다."));
        p.Children.Add(Note("게임의 내 파티 창이 보여야 읽습니다. HUD를 숨기면 흐려지고 마지막 값에 멈춥니다."));

        FillSupportLook(q, h, Again);
        FillSupportBands(q, h);
        FillSupportColors(q, h, Again);

        p.Children.Add(SupportRateRow("읽기 빈도", v => $"초당 {v:0}번", "높을수록 체력이 빨리 바뀌지만 CPU를 더 씁니다. 프레임이 떨어지면 낮추세요. 흰 선이 기본값입니다. 설정 → 시스템 성능에도 있습니다.", Changed));
        // 길이 · 두께 (user, 2026-11-26): sliders beside the corner drag, the same 10–200% range.
        p.Children.Add(Defaulted(SliderRow("길이", SupportHpSettings.MinScale, ClassProfiles.MaxScale, h.Width, 0.05, Percent100,
            v => h.Width = Math.Round(v, 2), Changed, "모서리를 끌어도 바뀝니다. 아주 작게 줄이면 번호와 체력 숫자를 숨기고 색만 보여 줍니다."),
            s => s.SupportHp.Width, (s, v) => s.SupportHp.Width = v));
        p.Children.Add(Defaulted(SliderRow("두께", SupportHpSettings.MinScale, ClassProfiles.MaxScale, h.Height, 0.05, Percent100,
            v => h.Height = Math.Round(v, 2), Changed), s => s.SupportHp.Height, (s, v) => s.SupportHp.Height = v));
        p.Children.Add(Note("위치는 편집 모드나 전투 캔버스에서 체력 창을 끌어 바꿉니다. 편집 중에는 예시 파티원이 보입니다."));
    }

    /// <summary>표시 방식, 막대 방향, 배치, 직업 아이콘, 파티 번호 and its place, 체력 숫자.</summary>
    void FillSupportLook(StackPanel p, SupportHpSettings h, Action again)
    {
        p.Children.Add(Defaulted(HelpRow("표시 방식", "상자는 막대처럼 아래에서부터 채웁니다.",
            EnumCombo([(SupportView.막대, "막대"), (SupportView.상자, "상자")], h.View, v => { h.View = v; again(); })),
            s => s.SupportHp.View, (s, v) => s.SupportHp.View = v));
        if (h.View == SupportView.막대)
            p.Children.Add(Defaulted(Row("막대 방향", EnumCombo([(SupportFill.가로, "가로 →"), (SupportFill.세로, "세로 ↑")], h.Fill, v => h.Fill = v)),
                s => s.SupportHp.Fill, (s, v) => s.SupportHp.Fill = v));
        p.Children.Add(Defaulted(Row("배치", EnumCombo([(SupportPlacement.위아래, "위아래"), (SupportPlacement.나란히, "나란히")], h.Placement, v => h.Placement = v)),
            s => s.SupportHp.Placement, (s, v) => s.SupportHp.Placement = v));
        p.Children.Add(Defaulted(SliderRow("간격", 0, SupportHpSettings.MaxGap, h.SafeGap, 1, v => $"{v:0}px",
            v => h.Gap = (int)Math.Round(v), Changed, "파티원 사이를 띄웁니다. 0px면 막대나 상자를 붙입니다."),
            s => s.SupportHp.Gap, (s, v) => s.SupportHp.Gap = v));

        p.Children.Add(DefaultedCheck(Check("직업 아이콘", h.Icon, v => { h.Icon = v; again(); }, Changed),
            s => s.SupportHp.Icon, (s, v) => s.SupportHp.Icon = v));
        if (h.Icon)
            p.Children.Add(Defaulted(Row("아이콘 위치", EnumCombo([(IconSide.왼쪽, "왼쪽"), (IconSide.오른쪽, "오른쪽"), (IconSide.위, "위"), (IconSide.아래, "아래")],
                h.IconSide, v => h.IconSide = v)), s => s.SupportHp.IconSide, (s, v) => s.SupportHp.IconSide = v));
        if (h.Icon)
            p.Children.Add(Defaulted(SliderRow("아이콘 크기", SupportHpSettings.MinIconScale * 100, SupportHpSettings.MaxIconScale * 100,
                Math.Round(h.SafeIconScale * 100), 10, v => $"{v:0}%", v => h.IconScale = Math.Round(v) / 100, Changed,
                "100%가 막대 두께와 같은 크기입니다. 100%보다 커도 막대 사이 간격은 넓히지 않습니다."),
                s => s.SupportHp.IconScale, (s, v) => s.SupportHp.IconScale = v));

        p.Children.Add(DefaultedCheck(Check("파티 번호", h.Number, v => { h.Number = v; again(); }, Changed, "게임 파티 창의 번호를 가장자리에 씁니다."),
            s => s.SupportHp.Number, (s, v) => s.SupportHp.Number = v));
        if (h.Number)
            p.Children.Add(Defaulted(Row("번호 위치", SpotGrid(h.SlotPos, v => { h.SlotPos = v; Changed(); again(); })),
                s => s.SupportHp.SlotPos, (s, v) => s.SupportHp.SlotPos = v));

        bool box = h.View == SupportView.상자;
        p.Children.Add(Defaulted(HelpRow("체력 숫자", "광기로 막힌 부분은 빼고 셉니다. 올림하므로 살아 있으면 1 이상입니다.",
            EnumCombo([(HpNumber.끄기, "끄기"), (HpNumber.백, "0–100"), (HpNumber.십, "0–10 (82% → 9)")], h.HpNumberNow,
                v => { if (box) h.HpNumberBox = v; else h.HpNumberBar = v; })),
            s => s.SupportHp.HpNumberNow, (s, v) => { if (box) s.SupportHp.HpNumberBox = v; else s.SupportHp.HpNumberBar = v; }));
        p.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, h.Opacity, 0.05, v => $"{v * 100:0}%", v => h.Opacity = v, Changed),
            s => s.SupportHp.Opacity, (s, v) => s.SupportHp.Opacity = v));
    }

    /// <summary>The 8 spots round a middle square, as arrows.</summary>
    static UniformGrid SpotGrid(SlotSpot value, Action<SlotSpot> set)
    {
        var grid = new UniformGrid { Rows = 3, Columns = 3, HorizontalAlignment = HorizontalAlignment.Left };
        (SlotSpot? Spot, string Arrow, string Name)[] cells =
        [
            (SlotSpot.왼쪽위, "↖", "왼쪽 위"), (SlotSpot.위, "↑", "위"), (SlotSpot.오른쪽위, "↗", "오른쪽 위"),
            (SlotSpot.왼쪽, "←", "왼쪽"), (null, "", ""), (SlotSpot.오른쪽, "→", "오른쪽"),
            (SlotSpot.왼쪽아래, "↙", "왼쪽 아래"), (SlotSpot.아래, "↓", "아래"), (SlotSpot.오른쪽아래, "↘", "오른쪽 아래"),
        ];
        foreach (var (spot, arrow, name) in cells)
        {
            if (spot is not { } s) { grid.Children.Add(new Border()); continue; }
            var b = new ToggleButton { Content = arrow, IsChecked = s == value, Width = 36, Height = 32, Margin = new(1), ToolTip = name };
            System.Windows.Automation.AutomationProperties.SetName(b, "번호 위치: " + name);
            b.Click += (_, _) => set(s);
            grid.Children.Add(b);
        }
        return grid;
    }

    /// <summary>노랑, 빨강, 깜빡임: moving one pushes the others so they stay in order; the pushed sliders move in place, so
    /// the drag goes on.</summary>
    void FillSupportBands(StackPanel p, SupportHpSettings h)
    {
        var sliders = new Dictionary<HpBand, Slider>();
        void Follow()
        {
            foreach (var (band, value) in new[] { (HpBand.Yellow, h.Yellow), (HpBand.Red, h.Red), (HpBand.Flash, h.Flash) })
                if (sliders.TryGetValue(band, out var s) && (int)Math.Round(s.Value) != value) s.Value = value;   // its handler sets the same value: no push
        }
        UIElement Band(string label, HpBand band, int value, Func<Settings, int> get, Action<Settings, int> put, string? help = null)
        {
            var row = SliderRow(label, 0, 100, value, 5, Percent, v => { h.SetThreshold(band, (int)Math.Round(v)); Follow(); }, Changed, help);
            if (Descendants((DependencyObject)row).OfType<Slider>().FirstOrDefault() is { } slider)
                sliders[band] = slider;
            return Defaulted(row, get, put);
        }
        p.Children.Add(Band("노랑", HpBand.Yellow, h.Yellow, s => s.SupportHp.Yellow, (s, v) => s.SupportHp.Yellow = v,
            "체력이 이 값 이하면 노랗게 됩니다. 보호막은 빼고 셉니다. 하나를 옮기면 다른 값도 순서에 맞게 따라갑니다."));
        p.Children.Add(Band("빨강", HpBand.Red, h.Red, s => s.SupportHp.Red, (s, v) => s.SupportHp.Red = v));
        p.Children.Add(Band("깜빡임", HpBand.Flash, h.Flash, s => s.SupportHp.Flash, (s, v) => s.SupportHp.Flash = v,
            "이 값 이하면 채운 부분이 0.5초마다 깜빡입니다. 0%면 깜빡이지 않습니다."));
    }

    static IEnumerable<DependencyObject> Descendants(DependencyObject d) =>
        LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(Descendants).Prepend(d);

    /// <summary>The 4 band colours, 빈 칸 and 글자, with a warning when two are hard to tell apart.</summary>
    void FillSupportColors(StackPanel p, SupportHpSettings h, Action again)
    {
        var warn = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair) };
        warn.SetResourceReference(TextBlock.ForegroundProperty, CautionBrushKey);
        (string Prop, string Label)[] names =
            [(nameof(h.GreenColor), "초록"), (nameof(h.YellowColor), "노랑"), (nameof(h.RedColor), "빨강"), (nameof(h.FlashColor), "깜빡임"), (nameof(h.EmptyColor), "빈 칸")];
        void Check()
        {
            var weak = h.WeakColors();
            var labels = names.Where(n => weak.Contains(n.Prop)).Select(n => n.Label).ToList();
            warn.Text = labels.Count == 0 ? "" : $"비슷한 색: {string.Join(", ", labels)}. 한눈에 구분하기 어렵습니다.";
            warn.Visibility = Shown(labels.Count > 0);
        }
        UIElement Color(string label, string value, Action<string> set, Func<Settings, string> get, Action<Settings, string> put) =>
            Defaulted(ColorRow(Label(label), value, v => { set(v); Check(); }, swatch: false), get, put);
        p.Children.Add(Color("초록 색", h.GreenColor, v => h.GreenColor = v, s => s.SupportHp.GreenColor, (s, v) => s.SupportHp.GreenColor = v));
        p.Children.Add(Color("노랑 색", h.YellowColor, v => h.YellowColor = v, s => s.SupportHp.YellowColor, (s, v) => s.SupportHp.YellowColor = v));
        p.Children.Add(Color("빨강 색", h.RedColor, v => h.RedColor = v, s => s.SupportHp.RedColor, (s, v) => s.SupportHp.RedColor = v));
        p.Children.Add(Color("깜빡임 색", h.FlashColor, v => h.FlashColor = v, s => s.SupportHp.FlashColor, (s, v) => s.SupportHp.FlashColor = v));
        p.Children.Add(Color("빈 칸 색", h.EmptyColor, v => h.EmptyColor = v, s => s.SupportHp.EmptyColor, (s, v) => s.SupportHp.EmptyColor = v));
        p.Children.Add(Color("글자 색", h.TextColor, v => h.TextColor = v, s => s.SupportHp.TextColor, (s, v) => s.SupportHp.TextColor = v));
        p.Children.Add(warn);
        var reset = new Button { Content = "기본 색으로", HorizontalAlignment = HorizontalAlignment.Left };
        reset.Click += (_, _) => { h.ResetColors(); Changed(); again(); };
        p.Children.Add(reset);
        Check();
    }

    static string Percent(double v) => $"{v:0}%";
    static string Percent100(double v) => $"{v * 100:0}%";
}
