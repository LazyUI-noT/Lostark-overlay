using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>앱 설정 오버레이 (was 세팅 정보, settings-card.plan.md; its own page under 비전투 오버레이, user 2026-12-06): the card's automatic
/// switch, also in the tray, when it shows on its own, its size, and a button that shows it now. Every row is one for all.</summary>
public partial class SettingsWindow
{
    readonly CardStack _secAppCard = new();

    /// <summary>App: 앱 설정 오버레이 보기 (the tray's and the hotkey's action).</summary>
    public Action? ShowAppCard { get; set; }

    void FillAppCard()
    {
        var p = Refill(_secAppCard, AreaAppCard, "게임 위에 지금 캐릭터와 게임 설정 값을 띄우고 기능마다 읽고 있는지도 표시합니다. 전투 중이나 전분이 보일 때는 나오지 않습니다.");
        _secAppCard.SetHeaderSwitch(Check("앱 설정 오버레이 자동 표시", _s.StatusCard, v => _s.StatusCard = v, Changed,
            "켜면 아래에서 고른 때에 보여 줍니다. 트레이 메뉴에서도 켜고 끕니다."), () => _s.StatusCard);

        // 언제 보일지 (user, 2026-12-06): StatusCard.Wants reads these
        p.Children.Add(Heading("언제 보일지"));
        p.Children.Add(DefaultedCheck(Check("로딩 화면 동안", _s.CardOnLoading, v => _s.CardOnLoading = v, Changed),
            s => s.CardOnLoading, (s, v) => s.CardOnLoading = v, _s));
        p.Children.Add(DefaultedCheck(Check("스킬창을 맞춘 뒤", _s.CardOnFit, v => _s.CardOnFit = v, Changed),
            s => s.CardOnFit, (s, v) => s.CardOnFit = v, _s));
        p.Children.Add(DefaultedCheck(Check("게임 설정 값이 다르거나 바뀌었을 때", _s.CardOnWrong, v => _s.CardOnWrong = v, Changed,
            "HUD 크기, 버프 크기, 타겟 UI 버프 크기가 앱에 맞춘 값과 다르거나 앱이 값을 바꿨을 때입니다."),
            s => s.CardOnWrong, (s, v) => s.CardOnWrong = v, _s));
        p.Children.Add(DefaultedCheck(Check("모두 정상이면 보이지 않기", _s.CardQuietWhenFine, v => _s.CardQuietWhenFine = v, Changed,
            "읽기가 모두 초록 R이고 게임 설정 값이 모두 맞으면 로딩 화면 동안과 스킬창을 맞춘 뒤에 보여 주지 않습니다."),
            s => s.CardQuietWhenFine, (s, v) => s.CardQuietWhenFine = v, _s));

        _secAppCard.EndSwitchScope();   // 보이는 시간 and 크기 also apply to the card asked from the tray (user, 2026-12-06)
        p.Children.Add(Defaulted(SliderRow("보이는 시간", Settings.CardMinSeconds, Settings.CardMaxSeconds, _s.CardSeconds, 1, v => $"{v:0}초",
            v => _s.CardSeconds = (int)Math.Round(v), Changed, "맞춘 뒤, 값이 다를 때, 트레이·단축키·지금 보기로 열 때 이 시간 동안 보입니다. 로딩 화면 동안은 로딩이 끝날 때까지 보입니다."),
            s => s.CardSeconds, (s, v) => s.CardSeconds = v, _s));

        p.Children.Add(Heading("크기"));
        p.Children.Add(Defaulted(SliderRow("크기", Settings.CardMinScale, Settings.CardMaxScale, _s.CardScale, 0.05, v => $"{v * 100:0}%",
            v => _s.CardScale = v, () => { Changed(); DrawCardOnCanvas(); }), s => s.CardScale, (s, v) => s.CardScale = v, _s));
        p.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, _s.CardOpacity, 0.05, v => $"{v * 100:0}%",
            v => _s.CardOpacity = v, () => { Changed(); DrawCardOnCanvas(); }), s => s.CardOpacity, (s, v) => s.CardOpacity = v, _s));

        p.Children.Add(Row("", SmallButton("지금 보기", () => ShowAppCard?.Invoke())));
        p.Children.Add(Note("단축키는 키·단축키 → 앱 단축키 → 앱 설정 오버레이 보기에서 정합니다. 자리는 정보 캔버스에서 끌어 옮깁니다."));
    }
}
