using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>전투 캔버스 → 암흑수류탄 (amsu.design.md): the switch (any boss), the look, colours, 투명도, 크기 and the warning.</summary>
public partial class SettingsWindow
{
    /// <summary>폭탄 찾기 (user, 2026-12-07): looks a second while no bomb is found, on 암수 and on 시스템 성능; one for all.</summary>
    System.Windows.UIElement AmsuSearchRow(string label, string help, Action changed) =>
        CappedRow(label, AmsuPace.MinSearches, AmsuPace.MaxSearches, AmsuPace.DefaultSearches, () => _s.Amsu.SearchesPerSecond, v => $"{v:0}회",
            v => (Target.Amsu.SearchesPerSecond, _s.Amsu.SearchesPerSecond) = ((int)Math.Round(v), (int)Math.Round(v)), changed, help,
            s => s.Amsu.SearchesPerSecond, (s, v) => (s.Amsu.SearchesPerSecond, _s.Amsu.SearchesPerSecond) = (v, v), Target);

    /// <summary>암수 읽기 빈도 as a slider, 1–10 reads a second (user, 2026-12-06: a bar like the other rates), on 암수 and on
    /// 시스템 성능. One for all (user, 2026-12-02): the live value and the 편집 중 copy.</summary>
    System.Windows.UIElement AmsuRateRow(string label, string help, Action changed) =>
        CappedRow(label, AmsuPace.MinReads, AmsuPace.MaxReads, AmsuPace.DefaultReads, () => _s.Amsu.ReadsPerSecond, v => $"{v:0}회",
            v => (Target.Amsu.ReadsPerSecond, _s.Amsu.ReadsPerSecond) = ((int)Math.Round(v), (int)Math.Round(v)), changed, help,
            s => s.Amsu.ReadsPerSecond, (s, v) => (s.Amsu.ReadsPerSecond, _s.Amsu.ReadsPerSecond) = (v, v), Target);

    void FillAmsu()
    {
        var a = Target.Amsu;   // per 직업각인 entry; its switch and 읽기 빈도 are one for all
        var p = Refill(_secAmsu, "암흑수류탄", "보스에 걸린 암흑수류탄(20초)과 빛나는 암흑수류탄(25초) 중 오래 남은 쪽의 시간을 보여 줍니다. 내 화면에만 보입니다.");
        // The section's main switch, in its header; the rows grey while it is off (copy-merge.plan.md B).
        // 암흑수류탄 읽기 is one for all (scope-list.plan.md 2b): the live value, the 편집 중 copy too (an older version reads the entry's).
        _secAmsu.SetHeaderSwitch(Check("암흑수류탄 읽기", _s.Amsu.On, v => (a.On, _s.Amsu.On) = (v, v), () => { Changed(); Dispatcher.BeginInvoke(FillAmsu); },
            "보스 체력바 아래 디버프 줄에서 읽습니다."), () => _s.Amsu.On);
        // The in-game sizes live in 인게임 설정 → 게임 설정 값 (user, 2026-11-12).
        p.Children.Add(Note("타겟 UI 버프 크기(보스)는 인게임 설정 → 게임 설정 값에서 게임과 같게 맞추세요. 읽을 칸 수도 그곳에 있습니다.\n폭탄과 남은 시간을 읽습니다. '+N'으로 밀려나면 마지막에 읽은 시간부터 계속 셉니다.\n1080p는 90%, 1080p 21:9 강제는 110%, 1440p 이상은 80%부터 읽습니다. HUD 크기가 80%면 한 단계 크게 맞추세요."));

        p.Children.Add(Defaulted(HelpRow("암수 창 표시", "표시 안 함: 창만 숨기고 암흑수류탄은 계속 읽어 타임라인의 암수 줄에 씁니다.",
            EnumCombo([(ThreeWay.켜기, "켜기"), (ThreeWay.표시안함, "표시 안 함")], a.Show ? ThreeWay.켜기 : ThreeWay.표시안함, v => a.Show = v == ThreeWay.켜기)),
            s => s.Amsu.Show, (s, v) => s.Amsu.Show = v, Target));   // per 직업각인 in each profile with the rest of 암수 (user, 2026-12-02)
        p.Children.Add(AmsuRateRow("읽기 빈도", "폭탄이 보이는 동안 1초에 몇 번 읽을지 정합니다. 5보다 낮추면 시간이 넉넉할 때 덜 읽어서 CPU를 덜 씁니다. 폭탄을 막 찾았을 때, 다시 던져졌을 때, 3초 남았을 때는 1초에 5번 이상 읽습니다. 시간을 못 읽는 크기에서는 낮춰도 5번 이상 읽습니다. 흰 선이 기본값입니다. 설정 → 시스템 성능에도 있습니다.", Changed));
        p.Children.Add(AmsuSearchRow("폭탄 찾기", "폭탄이 없을 때 1초에 몇 번 찾을지 정합니다. 높이면 새 폭탄이 빨리 보이고 CPU를 조금 더 씁니다. 흰 선이 기본값입니다. 설정 → 시스템 성능에도 있습니다.", Changed));
        p.Children.Add(Defaulted(Row("표시 방식", EnumCombo([(AmsuLook.막대, "막대"), (AmsuLook.원, "원"), (AmsuLook.숫자, "숫자"), (AmsuLook.세로막대, "세로 막대 (버프 모양)")], a.Look,
            v => { a.Look = v; Dispatcher.BeginInvoke(FillAmsu); })), s => s.Amsu.Look, (s, v) => s.Amsu.Look = v, Target));
        if (a.Look == AmsuLook.세로막대)
            p.Children.Add(DefaultedCheck(Check("남은 초 표시", a.ShowSeconds, v => a.ShowSeconds = v, Changed, "아이콘 없이 버프 막대처럼 위에서 아래로 줄어듭니다. 켜면 막대 위쪽에 남은 초를 씁니다."), s => s.Amsu.ShowSeconds, (s, v) => s.Amsu.ShowSeconds = v, Target));
        if (a.Look == AmsuLook.막대)
            p.Children.Add(Defaulted(Row("줄어드는 쪽", EnumCombo([(BarDirection.오른쪽, "오른쪽"), (BarDirection.왼쪽, "왼쪽"), (BarDirection.위, "위"), (BarDirection.아래, "아래")],
                a.Direction, v => a.Direction = v)), s => s.Amsu.Direction, (s, v) => s.Amsu.Direction = v, Target));
        if (a.Look == AmsuLook.숫자)
            p.Children.Add(DefaultedCheck(Check("아이콘 옆에", a.NumberBeside, v => a.NumberBeside = v, Changed, "끄면 아이콘 위에 숫자를 씁니다."), s => s.Amsu.NumberBeside, (s, v) => s.Amsu.NumberBeside = v, Target));
        p.Children.Add(Defaulted(ColorRow(Label(a.Look == AmsuLook.숫자 ? "색 (옆 숫자)" : "색"), a.Color, v => a.Color = v, swatch: false),
            s => s.Amsu.Color, (s, v) => s.Amsu.Color = v, Target));
        p.Children.Add(Defaulted(SliderRow("경고", 0, AmsuSettings.MaxWarnSeconds, a.WarnSeconds, 1, v => v < 1 ? "끔" : $"{v:0}초 미만",
            v => a.WarnSeconds = (int)Math.Round(v), Changed), s => s.Amsu.WarnSeconds, (s, v) => s.Amsu.WarnSeconds = v, Target));
        if (a.WarnSeconds > 0) p.Children.Add(Defaulted(ColorRow(Label("경고 색"), a.WarnColor, v => a.WarnColor = v, swatch: false),
            s => s.Amsu.WarnColor, (s, v) => s.Amsu.WarnColor = v, Target));
        p.Children.Add(Defaulted(SliderRow("불투명도", AmsuSettings.MinOpacity, 1, a.Opacity, 0.05, v => $"{v * 100:0}%", v => a.Opacity = v, Changed),
            s => s.Amsu.Opacity, (s, v) => s.Amsu.Opacity = v, Target));
        p.Children.Add(Note("크기는 전투 캔버스에서 암수 창을 눌러 윤곽의 흰 점을 끌어 바꿉니다. 모서리는 비율을 지키고, 막대 모양에서는 오른쪽·아래 점이 너비·높이를 따로 바꿉니다. Ctrl+화살표로 1px씩 바꿀 수도 있습니다."));
    }
}
