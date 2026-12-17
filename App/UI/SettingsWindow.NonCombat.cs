using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>캐릭 정보 오버레이 (was 비전투 오버레이; noncombat-overlay.plan.md, phase 3): its switch, when it shows (the seconds after a
/// loading screen, 변경점이 있을 때만), the values, the kinds of skill shown (일반 스킬, 초각성 스킬, 각성기; user, 2026-12-06: the
/// picker drawn as the bar is gone, the keys couldn't be matched) and its size. Every row is one for
/// all (_s.NonCombat; user, 2026-12-06: 정보 캔버스 is global); the page preview draws the panel alone.</summary>
public partial class SettingsWindow
{
    void FillNonCombat()
    {
        var n = _s.NonCombat;
        var p = Refill(_secNonCombat, AreaNonCombat, "전투력과 변경점, 스킬의 트라이포드·재사용·무력화·소모를 한 창에 보여 줍니다. 값은 로아 API에서 받습니다.");
        // 자동 표시 greys only 변경점이 있을 때만: the rest also applies to the panel opened from the tray (user, 2026-12-06)
        _secNonCombat.SetHeaderSwitch(Check("캐릭 정보 오버레이 자동 표시", n.On, v => n.On = v, () => { Changed(); Dispatcher.BeginInvoke(FillNonCombat); },
            "켜면 로딩 화면이 끝난 뒤 보이는 시간 동안 보입니다. 던전 안과 전투 중에는 숨깁니다. 꺼도 트레이 메뉴의 스킬 정보로 열 수 있습니다."), () => _s.NonCombat.On);

        p.Children.Add(Heading("언제 보일지"));
        p.Children.Add(DefaultedCheck(Check("변경점이 있을 때만", n.OnlyChanged, v => n.OnlyChanged = v, Changed,
            "켜면 로딩 화면만으로는 보이지 않습니다. 로아 API에서 받은 스킬·전투력이 지난번과 다를 때 보입니다."),
            s => s.NonCombat.OnlyChanged, (s, v) => s.NonCombat.OnlyChanged = v, _s));
        _secNonCombat.EndSwitchScope();
        p.Children.Add(Defaulted(SliderRow("보이는 시간", NonCombatSettings.MinSeconds, NonCombatSettings.MaxSeconds, n.AfterLoadingSeconds, 1, v => $"{v:0}초",
            v => n.AfterLoadingSeconds = (int)Math.Round(v), Changed, "자동으로 보일 때와 트레이 메뉴의 스킬 정보로 열 때 모두 이 시간 뒤에 숨깁니다. 스킬 정보를 다시 눌러도 숨깁니다."),
            s => s.NonCombat.AfterLoadingSeconds, (s, v) => s.NonCombat.AfterLoadingSeconds = v, _s));

        p.Children.Add(Heading("보여 줄 값"));
        p.Children.Add(DefaultedCheck(Check("트라이포드", n.Tripods, v => n.Tripods = v, Changed), s => s.NonCombat.Tripods, (s, v) => s.NonCombat.Tripods = v, _s));
        p.Children.Add(DefaultedCheck(Check("재사용", n.Cooldown, v => n.Cooldown = v, Changed), s => s.NonCombat.Cooldown, (s, v) => s.NonCombat.Cooldown = v, _s));
        p.Children.Add(DefaultedCheck(Check("무력화", n.Stagger, v => n.Stagger = v, Changed), s => s.NonCombat.Stagger, (s, v) => s.NonCombat.Stagger = v, _s));
        p.Children.Add(DefaultedCheck(Check("소모", n.Cost, v => n.Cost = v, Changed, "마나와, 툴팁에 적힌 기력·충격 같은 소모값입니다."),
            s => s.NonCombat.Cost, (s, v) => s.NonCombat.Cost = v, _s));

        p.Children.Add(Heading("표시할 스킬", help: "끈 종류는 창에 나오지 않습니다. 스킬 포인트를 뺀 일반 스킬도 빠집니다."));
        p.Children.Add(DefaultedCheck(Check("일반 스킬", n.Normal, v => n.Normal = v, Changed), s => s.NonCombat.Normal, (s, v) => s.NonCombat.Normal = v, _s));
        p.Children.Add(DefaultedCheck(Check("초각성 스킬", n.Hyper, v => n.Hyper = v, Changed), s => s.NonCombat.Hyper, (s, v) => s.NonCombat.Hyper = v, _s));
        p.Children.Add(DefaultedCheck(Check("각성기", n.Awakening, v => n.Awakening = v, Changed), s => s.NonCombat.Awakening, (s, v) => s.NonCombat.Awakening = v, _s));

        p.Children.Add(Heading("크기"));
        p.Children.Add(Defaulted(SliderRow("크기", NonCombatSettings.MinScale, NonCombatSettings.MaxScale, n.Width, 0.05, v => $"{v * 100:0}%",
            v => (n.Width, n.Height) = (v, v), Changed), s => s.NonCombat.Width, (s, v) => (s.NonCombat.Width, s.NonCombat.Height) = (v, v), _s));
        p.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, n.Opacity, 0.05, v => $"{v * 100:0}%", v => n.Opacity = v, Changed),
            s => s.NonCombat.Opacity, (s, v) => s.NonCombat.Opacity = v, _s));
        p.Children.Add(Note("자리는 미리보기나 정보 캔버스에서 창을 끌어 옮깁니다."));
    }
}
