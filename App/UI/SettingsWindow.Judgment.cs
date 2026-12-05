using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>내 오버레이 → 기타 → 단심 (user, 2026-10-13): on per 직업각인, how it is shown. Read from 심판's icon only.</summary>
public partial class SettingsWindow
{
    void FillJudgment()
    {
        var j = Target.Judgment;   // per 직업각인 entry, its on-switch too
        var p = Refill(_secOther, "단심", "단죄·심판 룬의 심판이 켜져 있는 6초와, 다시 터질 수 있을 때까지 남은 24초를 보여 줍니다. 내 화면에만 보이고 파티원에게는 보내지 않습니다.");
        // 편집 중's 직업각인, not the character's (user, 2026-11-13): 설정 opens on the character's, so it is that one until another is picked.
        if (BoxKey is not { } key)
        {
            p.Children.Add(Note("편집할 직업각인을 고르세요. 단심은 직업각인마다 따로 켭니다."));
            return;
        }
        // The section's main switch, in its header; the rows grey while it is off (copy-merge.plan.md B).
        _secOther.SetHeaderSwitch(Check($"{key}에서 쓰기", j.On(key), v => j.Set(key, v), () => { Changed(); Dispatcher.BeginInvoke(FillJudgment); },
            "직업각인마다 따로 켭니다. 끄면 단심을 읽지 않습니다."), () => j.On(key));
        p.Children.Add(HelpRow("단심 창 표시", "표시 안 함: 창만 숨기고 단심은 계속 읽습니다. 다시 켜면 바로 맞는 시간이 보입니다.",
            EnumCombo([(ThreeWay.켜기, "켜기"), (ThreeWay.표시안함, "표시 안 함")], j.Shown(key) ? ThreeWay.켜기 : ThreeWay.표시안함,
                v => { j.SetShown(key, v == ThreeWay.켜기); Changed(); })));   // per 직업각인, kept with 단심 in the profile (user, 2026-12-02)
        p.Children.Add(Defaulted(Row("표시", Check(RaidOnlyText, j.RaidOnly, v => j.RaidOnly = v, Changed,
            "켜면 단심 창을 전분이나 보스 체력바가 보일 때(컷신 중에도)만 보여 주고, 그때만 단심을 읽습니다. 위치 조정에서는 레이드 안처럼 보입니다.")),
            s => s.Judgment.RaidOnly, (s, v) => s.Judgment.RaidOnly = v, Target));

        p.Children.Add(Defaulted(Row("표시 방식", EnumCombo([(JudgmentDisplay.Bar, "막대"), (JudgmentDisplay.ReadyIcon, "아이콘")], j.Display,
            v => { j.Display = v; Dispatcher.BeginInvoke(FillJudgment); })), s => s.Judgment.Display, (s, v) => s.Judgment.Display = v, Target));
        if (j.Display == JudgmentDisplay.ReadyIcon)
            p.Children.Add(Note("심판이 켜진 6초 동안 심판 아이콘에 남은 초, 24초 대기 동안 흑백 심판 아이콘에 다시 터질 때까지 남은 초를 보여 줍니다. 다시 터질 수 있으면 한 번 번쩍인 뒤 단죄 아이콘이 남습니다."));
        if (j.Display == JudgmentDisplay.Bar)
        {
            p.Children.Add(Defaulted(Row("막대", Check("세로", j.Side, v => j.Side = v, () => { Changed(); Dispatcher.BeginInvoke(FillJudgment); },
                "켜면 막대를 세워 위에서 아래로 줄어듭니다. 끄면 눕혀서 오른쪽에서 왼쪽으로 줄어듭니다. 심판이 켜진 6초 동안 한 번 줄어들고, 다시 가득 차서 24초 대기 동안 또 줄어듭니다."),
                Check("심판 아닐 때 숨김", j.HideWhenEmpty, v => j.HideWhenEmpty = v, Changed, "심판이 준비된 동안 막대를 숨깁니다. 끄면 준비된 동안 막대가 심판 색으로 가득 차 깜빡입니다. 편집 모드와 미리보기에서는 옮길 수 있게 흐리게 보입니다.")),
                s => (s.Judgment.Side, s.Judgment.HideWhenEmpty), (s, v) => (s.Judgment.Side, s.Judgment.HideWhenEmpty) = v, Target));
            p.Children.Add(Defaulted(ColorRow(Label("심판 색 (6초)"), j.Color, v => j.Color = v, swatch: false),
                s => s.Judgment.Color, (s, v) => s.Judgment.Color = v, Target));
            p.Children.Add(DefaultedCheck(Check("한 색으로", j.OneColor, v => j.OneColor = v, () => { Changed(); Dispatcher.BeginInvoke(FillJudgment); },
                "대기 시간(24초)을 심판 색을 어둡게 해서 그립니다."), s => s.Judgment.OneColor, (s, v) => s.Judgment.OneColor = v, Target));
            if (!j.OneColor) p.Children.Add(Defaulted(ColorRow(Label("대기 색 (24초)"), j.CooldownColor, v => j.CooldownColor = v, swatch: false),
                s => s.Judgment.CooldownColor, (s, v) => s.Judgment.CooldownColor = v, Target));
            p.Children.Add(DefaultedCheck(Check("남은 초", j.ShowLabel, v => j.ShowLabel = v, Changed,
                "심판이 켜져 있는 동안은 심판의 남은 시간, 그 뒤로는 다시 터질 수 있을 때까지의 시간입니다. 막대가 너무 얇으면 숫자가 보이지 않습니다."), s => s.Judgment.ShowLabel, (s, v) => s.Judgment.ShowLabel = v, Target));
        }
        p.Children.Add(Defaulted(SliderRow("불투명도", JudgmentSettings.MinOpacity, 1, j.Opacity, 0.05, v => $"{v * 100:0}%", v => j.Opacity = v, Changed),
            s => s.Judgment.Opacity, (s, v) => s.Judgment.Opacity = v, Target));
        p.Children.Add(Note("크기는 내 오버레이 화면에서 단심 창을 눌러 윤곽의 흰 점을 끌어 바꿉니다. 모서리는 비율을 지키고, 막대 모양에서는 오른쪽·아래 점이 너비·높이(길이·두께)를 따로 바꿉니다. Ctrl+화살표로 1px씩 바꿀 수도 있습니다."));
    }
}
