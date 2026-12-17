using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>알림 오버레이 (notice-overlay.plan.md, user 2026-12-07): the app's notices over the game (no Windows 알림 any more). Every row is
/// one for all (<see cref="Settings.Notices"/>); its place is dragged on 정보 캔버스.</summary>
public partial class SettingsWindow
{
    readonly CardStack _secNotices = new();

    /// <summary>App: shows a sample line now (지금 보기).</summary>
    public Action? ShowNoticeSample { get; set; }

    void FillNotices()
    {
        var p = Refill(_secNotices, AreaNotices, "앱 알림을 게임 화면 위에 짧게 띄웁니다. 고른 알림만 보여 줍니다.");
        _secNotices.SetHeaderSwitch(Check("알림 오버레이 켜기", _s.Notices.On, v => _s.Notices.On = v, Changed,
            "끄면 앱 알림이 어디에도 나오지 않습니다. 트레이 메뉴에서도 켜고 끕니다."), () => _s.Notices.On);

        p.Children.Add(Defaulted(SliderRow("보이는 시간", NoticeOverlaySettings.MinSeconds, NoticeOverlaySettings.MaxSeconds, _s.Notices.Seconds, 1, v => $"{v:0}초",
            v => _s.Notices.Seconds = (int)Math.Round(v), Changed, "알림 한 줄이 화면에 보이는 시간입니다. 화면에 없던 시간은 세지 않습니다."),
            s => s.Notices.Seconds, (s, v) => s.Notices.Seconds = v, _s));
        p.Children.Add(DefaultedCheck(Check("전투 중에도 표시", _s.Notices.InFight, v => _s.Notices.InFight = v, Changed,
            "끄면 전투 중에는 게임 설정 값 다름 · 바꿈만 보여 줍니다. 전투와 관련된 알림과 문제 알림은 전투가 끝난 뒤 보여 주고, 나머지는 버립니다."),
            s => s.Notices.InFight, (s, v) => s.Notices.InFight = v, _s));
        p.Children.Add(DefaultedCheck(Check("게임 창이 앞에 없어도 표시", _s.Notices.Unfocused, v => _s.Notices.Unfocused = v, Changed,
            "켜면 다른 창이 앞에 있어도 알림을 보여 줍니다. 끄면 게임으로 돌아올 때 보여 줍니다. 게임이 꺼져 있으면 주 화면에 보여 줍니다."),
            s => s.Notices.Unfocused, (s, v) => s.Notices.Unfocused = v, _s));

        p.Children.Add(Heading("표시할 알림", help: "고르지 않은 알림은 어디에도 나오지 않습니다."));
        foreach (var group in NoticeTopics.All.GroupBy(t => t.Group))
        {
            p.Children.Add(SubHeading(group.Key));
            foreach (var t in group)
                p.Children.Add(DefaultedCheck(Check(t.Name, _s.Notices.Picked(t.Topic), v => _s.Notices.Pick(t.Topic, v), Changed),
                    s => s.Notices.Picked(t.Topic), (s, v) => s.Notices.Pick(t.Topic, v), _s));
        }

        p.Children.Add(Heading("크기"));
        p.Children.Add(Defaulted(SliderRow("크기", NoticeOverlaySettings.MinScale, NoticeOverlaySettings.MaxScale, _s.Notices.PanelScale, 0.05, v => $"{v * 100:0}%",
            v => _s.Notices.PanelScale = v, () => { Changed(); DrawCardOnCanvas(); }), s => s.Notices.PanelScale, (s, v) => s.Notices.PanelScale = v, _s));
        p.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, _s.Notices.Opacity, 0.05, v => $"{v * 100:0}%",
            v => _s.Notices.Opacity = v, () => { Changed(); DrawCardOnCanvas(); }), s => s.Notices.Opacity, (s, v) => s.Notices.Opacity = v, _s));

        p.Children.Add(Row("", SmallButton("지금 보기", () => ShowNoticeSample?.Invoke())));
        p.Children.Add(Note("처음 자리는 게임 화면 오른쪽 아래입니다. 정보 캔버스에서 끌어 옮깁니다."));
    }
}
