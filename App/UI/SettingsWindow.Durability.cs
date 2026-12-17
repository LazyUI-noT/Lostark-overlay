using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>정보 오버레이 → 내구도: weapon durability warning over the character (pickaxe ignored).</summary>
public partial class SettingsWindow
{
    UIElement DurabilityRateRow(string label, string help, Action changed) =>
        CappedRow(label, DurabilitySettings.MinRate, DurabilitySettings.MaxRate, DurabilitySettings.DefaultRate,
            () => _s.Durability.ReadsPerSecond, v => $"{v:0}회",
            v => _s.Durability.ReadsPerSecond = (int)Math.Round(v),
            changed, help, s => s.Durability.ReadsPerSecond,
            (s, v) => s.Durability.ReadsPerSecond = v);

    void FillDurability()
    {
        var d = _s.Durability;
        var p = Refill(_secDurability, "내구도", "우측 상단 미니맵 왼쪽의 무기(칼) 내구도 아이콘을 읽어 캐릭터 위에 경고합니다. 생활 도구(곡괭이)는 무시합니다.");
        _secDurability.SetHeaderSwitch(Check("내구도 표시", d.On, v => d.On = v, () => { Changed(); Dispatcher.BeginInvoke(FillDurability); },
            "무기가 노랑(손상) 또는 빨강(파손)일 때 캐릭터 위에 아이콘을 띄웁니다. 수리하면 즉시 사라집니다."), () => d.On);

        p.Children.Add(Defaulted(HelpRow("노랑 (손상)", "비전투 시: 전투 분석기(전분) 카운트가 멈춰 있을 때만 표시합니다. 수리하면 사라집니다.",
            EnumCombo([
                (DurabilityYellowMode.OutOfCombat, "비전투 시 (전분 X)"),
                (DurabilityYellowMode.Always, "항상 표시"),
                (DurabilityYellowMode.Off, "끄기"),
            ], d.YellowMode, v => d.YellowMode = v)),
            s => s.Durability.YellowMode, (s, v) => s.Durability.YellowMode = v));

        p.Children.Add(DefaultedCheck(Check("빨강 (파손) 항상 표시", d.RedEnabled, v => d.RedEnabled = v, Changed,
            "빨강은 전투 중에도 피해량이 90% 감소하므로 전투 여부와 상관없이 즉시 깜빡이며 표시합니다."),
            s => s.Durability.RedEnabled, (s, v) => s.Durability.RedEnabled = v));

        p.Children.Add(Defaulted(SliderRow("크기", DurabilitySettings.MinScale, DurabilitySettings.MaxScale, d.Width, 0.05,
            v => $"{v * 100:0}%", v => (d.Width, d.Height) = (v, v), Changed,
            "내구도 아이콘의 크기를 조절합니다. 정보 캔버스나 편집 모드에서 끌어서 위치를 바꿀 수 있습니다."),
            s => s.Durability.Width, (s, v) => (s.Durability.Width, s.Durability.Height) = (v, v)));

        p.Children.Add(Defaulted(SliderRow("불투명도", DurabilitySettings.MinOpacity, 1.0, d.Opacity, 0.05,
            v => $"{v * 100:0}%", v => _s.Durability.Opacity = v, Changed,   // _s's own: a profile apply replaces the object d is
            "아이콘의 투명도를 조절합니다."),
            s => s.Durability.Opacity, (s, v) => s.Durability.Opacity = v));

        p.Children.Add(DurabilityRateRow("내구도 인식",
            "우측 상단 무기 내구도 아이콘을 1초에 몇 번 읽을지 정합니다. 기본 1회로 CPU 사용량이 거의 없습니다. 설정 → 시스템 성능에도 있습니다.", Changed));

        var reset = new Button { Content = Strings.T("위치 초기화 (캐릭터 위)"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Tight, 0, 0) };
        reset.Click += (_, _) =>
        {
            (d.Left, d.Top, d.At) = (double.NaN, double.NaN, null);
            Changed();
        };
        p.Children.Add(reset);
        p.Children.Add(Note("위치는 정보 캔버스나 인게임 편집 모드에서 내구도 아이콘을 끌어 옮길 수 있습니다."));
    }
}
