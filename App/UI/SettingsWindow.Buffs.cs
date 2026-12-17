using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>설정 → 버프 줄: its sections 버프 (the bars) and 디버프 (the debuff window, settings-redesign.plan.md).</summary>
public partial class SettingsWindow
{
    readonly CardStack _secDebuffs = new();

    /// <summary>버프 and 디버프 (two sections of 버프 줄): the buff bars, then the raid debuffs.</summary>
    void FillBuffs()
    {
        var b = _s.Buffs;
        var p = Refill(_secBuffs, "버프 막대", "내 버프 줄에서 공증, 아덴피증, 초각스 피증, 초각성기 뎀증을 찾아 남은 시간을 막대로 보여 줍니다. 낙인은 보스 체력바 아래 디버프 줄에서 찾고, 보이는 동안 막대를 가득 채웁니다. 파티원에게는 보내지 않습니다. 모두 끄면 버프 줄을 읽지 않습니다. 낙인만은 DPS 미터기를 켜 두면 계속 읽고, 낙인의 표시에서 읽지 않음을 고르면 멈춥니다.");
        _buffHeads.Clear();
        _debuffHeads.Clear();
        p.Children.Add(Defaulted(HelpRow("모든 버프", "버프 막대 모두에 적용됩니다. 막대마다는 아래에서 켜기 / 끄기만 고릅니다.", BuffAutoCheck()),
            s => s.Buffs.RaidOnly, (s, v) => s.Buffs.RaidOnly = v));
        p.Children.Add(Note("버프 크기는 인게임 설정 → 게임 설정 값에서 맞춥니다."));
        p.Children.Add(Defaulted(SliderRow("버프 읽을 칸 수", Core.Vision.Geometry.MinBuffBoxCount, Core.Vision.Geometry.MaxIconsAny, b.Count, 1, v => $"{v:0}칸",
            v => b.Count = (int)Math.Round(v), Changed,
            "버프 줄 오른쪽 끝에서부터 몇 칸을 읽을지 정합니다. 이보다 왼쪽에 뜬 버프는 못 읽습니다. 버프가 많이 뜨면 늘리세요. 칸이 늘수록 CPU를 조금 더 씁니다. " +
            "게임은 한 줄에 버프 표시만큼만 그리고 나머지는 '+숫자' 아이콘으로 접습니다 (버프 크기 120%에서 최대 12칸, 100%에서 14칸, 80%에서 17칸이며, 칸 수는 게임 설정의 버프 표시입니다). 그보다 많이 읽어도 더 찾지 못합니다."),
            s => s.Buffs.Count, (s, v) => s.Buffs.Count = v));
        p.Children.Add(BuffRateRow(Changed));   // also on 시스템 성능 (user, 2026-12-06)
        p.Children.Add(ApartRow());
        p.Children.Add(DirectionRow(DockGroup.Buffs, "세로는 막대를 세워 옆으로 나란히 두고, 남은 초는 표시하지 않습니다. 가로는 눕혀서 위아래로 쌓습니다.",
            s => s.Buffs.Side, (s, v) => s.Buffs.Side = v));
        p.Children.Add(Defaulted(Row("움직임", Check("유지시간 비례 감소", b.Drain, v => b.Drain = v, Changed, "끄면 버프가 있는 동안 막대가 가득 찬 채로 있습니다.")), s => s.Buffs.Drain, (s, v) => s.Buffs.Drain = v));
        p.Children.Add(Defaulted(Row("비었을 때", Check("끊긴 버프 막대 숨김", b.HideWhenEmpty, v => b.HideWhenEmpty = v, Changed,
            "버프가 없는 동안 그 막대를 숨깁니다. 다른 막대는 움직이지 않습니다. 편집 모드와 미리보기에서는 옮길 수 있게 흐리게 보입니다.")), s => s.Buffs.HideWhenEmpty, (s, v) => s.Buffs.HideWhenEmpty = v));
        p.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, b.Opacity, 0.05, v => $"{v * 100:0}%", v => b.Opacity = v, Changed,
            "모든 버프 막대에 적용됩니다."), s => s.Buffs.Opacity, (s, v) => s.Buffs.Opacity = v));
        foreach (var k in BuffOrder.Shown)
        {
            var i = b.Of(k);
            bool timed = k != BuffKind.낙인;   // 낙인 is read by its icon alone: no time to show or flash
            string name = k switch { BuffKind.아덴피증 => "아덴 피증", BuffKind.초각스피증 => "초각스 피증", BuffKind.뎀증 => "초각성기 뎀증", _ => k.ToString() };
            var label = Check("남은 초", i.ShowLabel, v => b.Edit(k).ShowLabel = v, Changed);
            var flash = Check("끊기기 1초 전 깜빡임", b.EndFlash(k), v => b.Edit(k).EndFlash = v, Changed);
            flash.ToolTip = "남은 시간이 1초 아래로 내려가면 막대가 줄어드는 방향으로 빛이 지나갑니다.";
            var more = Stack([Defaulted(ColorRow(Label("색"), i.Color, v => b.Edit(k).Color = v, swatch: false), s => s.Buffs.Of(k).Color, (s, v) => s.Buffs.Edit(k).Color = v),
                .. BuffSizeSliders(k)]);
            void Show(bool on) => (label.Visibility, flash.Visibility, more.Visibility) = (Shown(on && timed), Shown(on && timed), Shown(on));
            Show(b.Shows(k));
            p.Children.Add(_buffHeads[k] = SubHeading(name));
            // One ↺ for 표시 · 남은 초 · 깜빡임; 이 캐릭터에서 숨김 is the character's, not a default to put back.
            p.Children.Add(Defaulted(BuffShowRow(k, Show, BuffHideHere(k), label, flash),
                s => (s.Buffs.Of(k).Visible, s.Buffs.Of(k).ShowLabel, s.Buffs.EndFlash(k), k == BuffKind.낙인 && s.Buffs.BrandOff),
                (s, v) =>
                {
                    var e = s.Buffs.Edit(k);
                    bool f, off;
                    (e.Visible, e.ShowLabel, f, off) = v;
                    e.EndFlash = f == new BuffSettings().EndFlash(k) ? null : f;
                    if (k == BuffKind.낙인) s.Buffs.BrandOff = off;
                }));
            p.Children.Add(more);
        }

        var d = Refill(_secDebuffs, "디버프 창", "디버프 창에 내 색, 교체 때 데려갈 인원(빨강과 파랑이 반반이 되도록), 번개(남은 초, 깜빡임)를 보여 줍니다. " + "레이드의 디버프 창 자동을 켜거나 트레이에서 디버프 창을 켜면 MP 바 위 디버프 줄(버프 줄 반대편)과 보스 체력바 아래 빨강·파랑 숫자를 읽습니다. 번개 칸에는 결투자도 보입니다. 4에서 0까지 카운트다운한 뒤 아이콘이 나오고 처음 보인 뒤 30초 유지됩니다. 편집 모드에서 창을 옮기고 크기를 바꿉니다. " + "보스 숫자는 아직 0, 1, 4, 6, 8만 읽습니다. 둘 다 확실히 읽히지 않으면 데려갈 인원 칸에 ?를 띄웁니다.");
        // The box sizes only while a gate's 디버프 창 is on (레이드): otherwise there is no debuff window to size.
        var sizes = new CardStack { Visibility = Shown(_s.Raids.DebuffShown(_s.Debuffs)) };
        var toRaid = new Button { Content = "레이드 열기", Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair) };
        toRaid.Click += (_, _) => Go(AreaRaid);
        string debuffState = _s.Debuffs.Raid != Raid.없음 ? "켜짐 (트레이에서 켬: 레이드 안에서 늘)" : _s.Raids.DebuffsAuto ? "자동 (보스를 알아본 레이드에서)" : "꺼짐 (레이드에서 자동을 켭니다)";
        d.Children.Add(Row("디버프 창", Value(debuffState), toRaid));
        d.Children.Add(Note("타겟 UI 버프 크기(보스)는 인게임 설정 → 게임 설정 값에서 맞춥니다."));
        sizes.Children.Add(Defaulted(Row("비었을 때", Check("디버프 없을 때 숨김", _s.Debuffs.HideWhenEmpty, v => _s.Debuffs.HideWhenEmpty = v, Changed,
            "디버프가 없는 칸(색을 아직 모를 때, 교체·번개·결투자가 없을 때)을 숨깁니다. 다른 칸은 움직이지 않습니다. 편집 모드와 미리보기에서는 옮길 수 있게 흐리게 보입니다.")), s => s.Debuffs.HideWhenEmpty, (s, v) => s.Debuffs.HideWhenEmpty = v));
        sizes.Children.Add(Defaulted(SliderRow("불투명도", Settings.MinOpacity, 1, _s.Debuffs.Opacity, 0.05, v => $"{v * 100:0}%", v => _s.Debuffs.Opacity = v, Changed),
            s => s.Debuffs.Opacity, (s, v) => s.Debuffs.Opacity = v));
        sizes.Children.Add(SubHeading("칸 크기", "칸마다 너비와 높이를 바꿉니다 (100% = 창 크기에 맞춘 칸). 창은 칸에 맞춰 커집니다. " + "화면에서 칸의 오른쪽 아래 모서리를 끌어도 됩니다."));
        for (int i = 0; i < DebuffSettings.BoxCount; i++)
            foreach (var row in DebuffSizeSliders(i, DebuffNames[i] + " ")) { sizes.Children.Add(row); _debuffHeads.TryAdd(i, row); }
        d.Children.Add(sizes);
    }
}
