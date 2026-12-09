using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The one-line summaries of the pages after 스킬창 and 아덴 게이지 (settings-redesign.plan.md), read from the live
/// settings as <see cref="SettingsWindow.RegisterSummaries"/> does for those two. A section shows its summary while it is folded
/// (a lone section never is; 파티 공유 has four).</summary>
public partial class SettingsWindow
{
    void RegisterOtherSummaries()
    {
        AddSummary(AreaJudgment, AreaJudgment, () =>
        {
            if (BoxKey is not { } key) return "편집할 직업각인을 고르세요";
            var j = Target.Judgment;
            return !j.On(key) ? "꺼짐" : !j.Shown(key) ? "표시 안 함 (읽기는 함)" : $"{(j.RaidOnly ? "자동" : "항상")} · {(j.Display == JudgmentDisplay.Bar ? "막대" : "아이콘")}";
        });
        AddSummary(AreaBuffs, "디버프 창", () =>
            _s.Debuffs.Raid != Raid.없음 ? "켜짐 (트레이)" : _s.Raids.DebuffsAuto ? "자동 (보스를 알아본 레이드에서)" : "꺼짐");
        AddSummary(AreaBuffs, "버프 막대", () =>
        {
            int on = BuffOrder.Shown.Count(k => _s.Buffs.Of(k).Visible);
            return on == 0 ? "모두 꺼짐" : $"막대 {on}개 · {(_s.Buffs.RaidOnly ? "자동" : "항상")} · {_s.Buffs.Count}칸 읽기";
        });
        AddSummary(AreaAmsu, AreaAmsu, () =>
        {
            var a = Target.Amsu;
            return !a.On ? "꺼짐" : !a.Show ? "표시 안 함 (읽기는 함)" : $"{a.Look} · 경고 {(a.WarnSeconds > 0 ? $"{a.WarnSeconds}초 미만" : "끔")}";
        });
        AddSummary(AreaDurability, AreaDurability, () =>
        {
            var d = Target.Durability;
            if (!d.On) return "꺼짐";
            string y = d.YellowMode switch { DurabilityYellowMode.OutOfCombat => "노랑 비전투", DurabilityYellowMode.Always => "노랑 항상", _ => "노랑 끔" };
            return $"{y} · 빨강 {(d.RedEnabled ? "항상" : "끔")} · {d.Width * 100:0}%";
        });
        AddSummary(AreaMeter, "미터기 읽기", () =>
        {
            var m = _s.Meter;
            return m.On ? $"켜짐 · {m.Scope} · {m.Value}" : "꺼짐";
        });
        AddSummary(AreaMeter, "미터기 창", () => !_s.Meter.On ? "미터기 꺼짐" : !Target.Meter.Show ? "표시 안 함 (기록만)" : $"{_s.Meter.Scope} · {_s.Meter.Value} · {Target.Meter.Look}");
        AddSummary(AreaRaid, "보스 인식", () => $"{(_s.Raids.Auto ? "자동 인식" : "관문 직접 고름")} · 보스 체력 읽기 {(_s.Raids.BossHpRead ? "켬" : "끔")}");
        AddSummary(AreaRaid, "관문별 창", () => $"줄 수 창 {(_s.Raids.CountShown() ? "켜짐" : _s.Raids.CountRead ? "표시 안 함" : "꺼짐")} · 디버프 창 {(_s.Raids.DebuffsAuto ? "자동" : "끔")}");
        AddSummary(AreaSupportHp, "체력 창", () =>
        {
            string? key = ShownSubclass is { } shown ? Settings.CharacterKey(shown.Class.Name, shown.Sub) : null;
            bool support = ShownSubclass is { } sh && sh.Class.RoleOf(sh.Sub) == Role.서포터;
            var mode = _s.SupportHp.ModeOf(key, support);
            return mode == SupportHpMode.끄기 ? "꺼짐" : $"{mode} · {_s.SupportHp.View}";
        });
        AddSummary(AreaSupportHp, "막대·상자 모양", () =>
        {
            var h = _s.SupportHp;
            string? key = ShownSubclass is { } shown ? Settings.CharacterKey(shown.Class.Name, shown.Sub) : null;
            bool support = ShownSubclass is { } sh && sh.Class.RoleOf(sh.Sub) == Role.서포터;
            return h.ModeOf(key, support) == SupportHpMode.끄기 ? "체력 창 꺼짐" : $"{h.View} · 노랑 {h.Yellow}% · 빨강 {h.Red}%";
        });
        AddSummary(AreaParty, "연결", () => _partyStatus ?? "연결 안 됨");
        AddSummary(AreaParty, SecMembers, () => $"{ClassName(ShownClass)} · 아이콘 {Target.PeerLook.IconScale * 100:0}%");
        AddSummary(AreaParty, "순서", () => $"내 번호 {_s.Party.MyNumber}번 · 서폿 {(_s.Party.SupportFixed ? $"{_s.Party.SupportNumber}번 고정" : "고정 안 함")}");
        AddSummary(AreaParty, "보내기·받기", () =>
            $"{Enum.GetValues<SlotGroup>().Count(g => _s.Party.Send.GetValueOrDefault(g, true))}개 그룹 보냄 · 크기 받기 {(_s.Party.ReceiveSize ? "켬" : "끔")}");
    }
}
