namespace GaugeOverlay.Core.Domain;

/// <summary>Who a quick menu row reads and writes (canvas-quick-menu.plan.md 1): the live settings, 편집 중's
/// (<see cref="Target"/>: a 복사 target or the live ones), the 직업각인 being edited, and the box right-clicked.</summary>
public sealed record QuickContext(Settings Live, Settings Target, string? ClassKey, bool Support = false, SlotId? Slot = null, BuffKind? Buff = null);

/// <summary>One quick menu row: a switch (<see cref="Options"/> null, values 0 and 1) or one of a few choices. No sliders,
/// numbers or colours (user, 2026-12-08); a choice built on a set value names it, read-only ("정한 시간 동안 (5초)").
/// <see cref="Scope"/> is its 설정 row in <see cref="ScopeList"/> (area, section, row).</summary>
public sealed record QuickRow(string Label, Func<QuickContext, IReadOnlyList<string>>? Options, Func<QuickContext, int> Get,
    Action<QuickContext, int> Set, (string Area, string Section, string Row) Scope)
{
    public bool IsSwitch => Options is null;
}

/// <summary>A right-click menu: the box's rows (one 스킬 칸, one 버프 막대) and then the window's.</summary>
public sealed record QuickMenuRows(string Window, IReadOnlyList<QuickRow> Box, IReadOnlyList<QuickRow> WindowRows);

/// <summary>The right-click quick menus of the canvas, the previews and 편집 모드 (canvas-quick-menu.plan.md 1): only what is
/// shown (app → user), never a read or what the party sends; each row writes where its 설정 row does. Rows the 설정 page shows only
/// under a condition (남은 초 표시 for 세로 막대) are listed under the same condition.</summary>
public static class QuickMenu
{
    const string RaidOnly = "자동 (레이드 안에서만 표시)";
    static readonly string[] OnHidden = ["켜기", "표시 안 함"];

    /// <summary>The menu for a canvas box kind (<c>CanvasBox.Kind</c>); null for a kind with no quick options.</summary>
    public static QuickMenuRows? For(string? kind, QuickContext c) => kind switch
    {
        "Skills" => new("스킬창", c.Slot is { } slot ? SlotRows(c, slot) : [], PlateRows(c)),
        "Plate" => new("스킬창", [], PlateRows(c)),
        "Gauge" => new("아덴 게이지", [], GaugeRows(c)),
        "BuffBar" => new("버프 막대", c.Buff is { } k ? BuffRows(c, k) : [], BuffBarRows(c)),
        "Debuff" => new("디버프 창", [], [Sw("디버프 없을 때 숨김", x => x.Live.Debuffs.HideWhenEmpty, (x, v) => x.Live.Debuffs.HideWhenEmpty = v, ("버프 줄", "디버프 창", "디버프 없을 때 숨김"))]),
        "Raid" => new("줄 수 창", [], RaidRows(c)),
        "Judgment" => c.ClassKey is null ? null : new("단심", [], JudgmentRows(c)),
        "Amsu" => new("암수", [], AmsuRows(c)),
        "Support" => new("체력 창", [], SupportRows(c)),
        "Party" => new("파티원 창", [], [Choice("칸 왼쪽", [(PeerLabel.IconAndName, "클래스 아이콘 + 이름"), (PeerLabel.Name, "이름"), (PeerLabel.Icon, "클래스 아이콘")],
            x => x.Target.PeerLook.Label, (x, v) => x.Target.PeerLook.Label = v, ("파티 공유", "파티원 모양", "칸 왼쪽"))]),
        _ => null,
    };

    /// <summary>The options of a choice row, with any set value in them, for <paramref name="c"/>.</summary>
    public static IReadOnlyList<string> OptionsOf(QuickRow row, QuickContext c) => row.Options?.Invoke(c) ?? [];

    static List<QuickRow> SlotRows(QuickContext c, SlotId slot)
    {
        var group = SlotInfo.GroupOf(slot, ClassProfiles.AdenSlots);
        return
        [
            Sw("이 칸 숨기기", x => ClassProfiles.Of(x.Live, x.ClassKey).Mine.HiddenSlots.Contains(slot), (x, v) =>
            {
                var hidden = ClassProfiles.Edit(x.Live, x.ClassKey).Mine.HiddenSlots;
                if (v) hidden.Add(slot); else hidden.Remove(slot);
            }, ("전투 캔버스", "스킬 칸", "숨길 칸")),
            Sw($"{group} 표시", x => ClassProfiles.Of(x.Live, x.ClassKey).Mine.Groups.GetValueOrDefault(group, true),
                (x, v) => ClassProfiles.Edit(x.Live, x.ClassKey).Mine.Groups[group] = v, ("전투 캔버스", "스킬 칸", group.ToString())),
        ];
    }

    static List<QuickRow> PlateRows(QuickContext c)
    {
        var mine = ClassProfiles.Of(c.Live, c.ClassKey).Mine;
        var rows = new List<QuickRow>
        {
            Choice("합쳐서 / 따로", [(false, "합쳐서"), (true, "따로")], x => x.Live.Apart, (x, v) => x.Live.Apart = v, ("스킬창", "창 구성", "합쳐서 / 따로")),
            Sw("빈 칸 줄이기", x => x.Target.Overlay.CloseGaps, (x, v) => x.Target.Overlay.CloseGaps = v, ("스킬창", "창 구성", "빈 칸 줄이기")),
            Choice("색", [(ColorSource.Default, "기본"), (ColorSource.Personal, "개인 설정")], x => ClassProfiles.Of(x.Live, x.ClassKey).Mine.Color,
                (x, v) => ClassProfiles.Edit(x.Live, x.ClassKey).Mine.Color = v, ("전투 캔버스", "스킬 칸", "색")),
        };
        if (mine.Color == ColorSource.Personal)
            rows.Add(Sw("쿨 중 색 자동 (어둡게)", x => ClassProfiles.Of(x.Live, x.ClassKey).Mine.AutoDim,
                (x, v) => ClassProfiles.Edit(x.Live, x.ClassKey).Mine.AutoDim = v, ("전투 캔버스", "스킬 칸", "쿨 중 색 자동 (어둡게)")));
        rows.Add(Sw("일반스킬 색 통일", x => ClassProfiles.Of(x.Live, x.ClassKey).Mine.SkillsOneColor,
            (x, v) => ClassProfiles.Edit(x.Live, x.ClassKey).Mine.SkillsUnified = v, ("전투 캔버스", "스킬 칸", "일반스킬 색 통일")));
        return rows;
    }

    static List<QuickRow> GaugeRows(QuickContext c) =>
    [
        Sw("아덴 게이지 표시", x => ClassProfiles.Of(x.Live, x.ClassKey).Mine.Gauge, (x, v) => ClassProfiles.EditShown(x.Live, x.ClassKey).Mine.Gauge = v,
            ("아덴 게이지", "아덴 게이지", "아덴 게이지 표시")),
        Sw(RaidOnly, x => x.Live.Gauge.RaidOnly, (x, v) => x.Live.Gauge.RaidOnly = v, ("아덴 게이지", "아덴 게이지", RaidOnly)),
    ];

    static List<QuickRow> BuffRows(QuickContext c, BuffKind k)
    {
        var rows = new List<QuickRow>
        {
            k == BuffKind.낙인   // shown and read in one row (BuffSettings.BrandMode)
                ? Choice("표시", [(ThreeWay.켜기, "표시"), (ThreeWay.표시안함, "표시 안 함 (읽기만)"), (ThreeWay.끄기, "읽지 않음")],
                    x => x.Live.Buffs.BrandMode(), (x, v) => x.Live.Buffs.SetBrandMode(v), ("버프 줄", "버프 막대", "표시"))
                : Choice("표시", [(false, "끄기"), (true, "켜기")], x => x.Live.Buffs.Of(k).Visible, (x, v) => x.Live.Buffs.Edit(k).Visible = v, ("버프 줄", "버프 막대", "표시")),
        };
        if (c.Live.Buffs.Of(k).Visible && k != BuffKind.낙인)   // 낙인 is read by its icon alone: no time to show or flash
        {
            rows.Add(Sw("남은 초", x => x.Live.Buffs.Of(k).ShowLabel, (x, v) => x.Live.Buffs.Edit(k).ShowLabel = v, ("버프 줄", "버프 막대", "남은 초")));
            rows.Add(Sw("끊기기 1초 전 깜빡임", x => x.Live.Buffs.EndFlash(k), (x, v) => x.Live.Buffs.Edit(k).EndFlash = v, ("버프 줄", "버프 막대", "끊기기 1초 전 깜빡임")));
        }
        return rows;
    }

    static List<QuickRow> BuffBarRows(QuickContext c)
    {
        var rows = new List<QuickRow> { Sw(RaidOnly, x => x.Live.Buffs.RaidOnly, (x, v) => x.Live.Buffs.RaidOnly = v, ("버프 줄", "버프 막대", RaidOnly)) };
        var direction = ("버프 줄", "버프 막대", "방향");
        if (!c.Live.Apart)
            rows.Add(Choice("방향", [(Direction.Auto, "자동"), (Direction.Flat, "가로"), (Direction.Upright, "세로")],
                x => DockOrder.DirectionOf(DockOrder.Of(x.Live.Overlay.DockOrder), DockGroup.Buffs),
                (x, v) => x.Live.Overlay.DockOrder = DockOrder.Format(DockOrder.WithDirection(DockOrder.Of(x.Live.Overlay.DockOrder), DockGroup.Buffs, v)), direction));
        else if (ClassProfiles.BuffCells(c.Live) is null)   // moved bars in 자유 배치 are drawn where they were put: 설정 greys 방향 then
            rows.Add(Choice("방향", [(false, "가로"), (true, "세로")], x => x.Live.Buffs.Side, (x, v) => x.Live.Buffs.Side = v, direction));
        rows.Add(Sw("유지시간 비례 감소", x => x.Live.Buffs.Drain, (x, v) => x.Live.Buffs.Drain = v, ("버프 줄", "버프 막대", "유지시간 비례 감소")));
        rows.Add(Sw("끊긴 버프 막대 숨김", x => x.Live.Buffs.HideWhenEmpty, (x, v) => x.Live.Buffs.HideWhenEmpty = v, ("버프 줄", "버프 막대", "끊긴 버프 막대 숨김")));
        return rows;
    }

    static List<QuickRow> RaidRows(QuickContext c)
    {
        var area = "전투 캔버스";
        var rows = new List<QuickRow>
        {
            Choice("줄 수 창 표시", [(true, OnHidden[0]), (false, OnHidden[1])], x => x.Live.Raids.CountEnabled, (x, v) => x.Live.Raids.CountEnabled = v, (area, "줄 수 창", "줄 수 창 표시")),
            Sw("빛나기", x => x.Live.Raids.Glow, (x, v) => x.Live.Raids.Glow = v, (area, "줄 수 창", "빛나기")),
        };
        if (c.Live.Raids.Glow)
        {
            rows.Add(Sw("빛날 때만 표시", x => x.Live.Raids.OnlyWhenGlowing, (x, v) => x.Live.Raids.OnlyWhenGlowing = v, (area, "줄 수 창", "빛날 때만 표시")));
            rows.Add(new QuickRow("빛나는 동안", x => [GlowSecondsText(x.Live.Raids.GlowSeconds), GlowBarsText(x.Live.Raids.GlowBars)],
                x => (int)x.Live.Raids.GlowUntil, (x, v) => x.Live.Raids.GlowUntil = (GlowUntil)v, (area, "줄 수 창", "빛나는 동안")));
        }
        return rows;
    }

    /// <summary>빛나는 동안's choices with the value set (user, 2026-12-08), the same text as the 설정 row.</summary>
    public static string GlowSecondsText(int seconds) => $"정한 시간 동안 ({seconds}초)";

    public static string GlowBarsText(int bars) => $"정한 줄만큼 지날 때까지 ({bars}줄)";

    static List<QuickRow> JudgmentRows(QuickContext c)
    {
        var key = c.ClassKey!;
        var j = c.Target.Judgment;
        var rows = new List<QuickRow>
        {
            Choice("단심 창 표시", [(true, OnHidden[0]), (false, OnHidden[1])], x => x.Target.Judgment.Shown(key), (x, v) => x.Target.Judgment.SetShown(key, v), ("단심", "단심", "단심 창 표시")),
            Sw(RaidOnly, x => x.Target.Judgment.RaidOnly, (x, v) => x.Target.Judgment.RaidOnly = v, ("단심", "단심", RaidOnly)),
            Choice("표시 방식", [(JudgmentDisplay.Bar, "막대"), (JudgmentDisplay.ReadyIcon, "아이콘")], x => x.Target.Judgment.Display, (x, v) => x.Target.Judgment.Display = v, ("단심", "단심", "표시 방식")),
        };
        if (j.Display == JudgmentDisplay.Bar)
        {
            rows.Add(Sw("막대 세로", x => x.Target.Judgment.Side, (x, v) => x.Target.Judgment.Side = v, ("단심", "단심", "세로")));
            rows.Add(Sw("심판 아닐 때 숨김", x => x.Target.Judgment.HideWhenEmpty, (x, v) => x.Target.Judgment.HideWhenEmpty = v, ("단심", "단심", "심판 아닐 때 숨김")));
            rows.Add(Sw("한 색으로", x => x.Target.Judgment.OneColor, (x, v) => x.Target.Judgment.OneColor = v, ("단심", "단심", "한 색으로")));
            rows.Add(Sw("남은 초", x => x.Target.Judgment.ShowLabel, (x, v) => x.Target.Judgment.ShowLabel = v, ("단심", "단심", "남은 초")));
        }
        return rows;
    }

    static List<QuickRow> AmsuRows(QuickContext c)
    {
        var a = c.Target.Amsu;
        var rows = new List<QuickRow>
        {
            Choice("암수 창 표시", [(true, OnHidden[0]), (false, OnHidden[1])], x => x.Target.Amsu.Show, (x, v) => x.Target.Amsu.Show = v, ("암수", "암수", "암수 창 표시")),
            Choice("표시 방식", [(AmsuLook.막대, "막대"), (AmsuLook.원, "원"), (AmsuLook.숫자, "숫자"), (AmsuLook.세로막대, "세로 막대 (버프 모양)")],
                x => x.Target.Amsu.Look, (x, v) => x.Target.Amsu.Look = v, ("암수", "암수", "표시 방식")),
        };
        if (a.Look == AmsuLook.세로막대)
            rows.Add(Sw("남은 초 표시", x => x.Target.Amsu.ShowSeconds, (x, v) => x.Target.Amsu.ShowSeconds = v, ("암수", "암수", "남은 초 표시")));
        if (a.Look == AmsuLook.막대)
            rows.Add(Choice("줄어드는 쪽", [(BarDirection.오른쪽, "오른쪽"), (BarDirection.왼쪽, "왼쪽"), (BarDirection.위, "위"), (BarDirection.아래, "아래")],
                x => x.Target.Amsu.Direction, (x, v) => x.Target.Amsu.Direction = v, ("암수", "암수", "줄어드는 쪽")));
        if (a.Look == AmsuLook.숫자)
            rows.Add(Sw("아이콘 옆에", x => x.Target.Amsu.NumberBeside, (x, v) => x.Target.Amsu.NumberBeside = v, ("암수", "암수", "아이콘 옆에")));
        return rows;
    }

    static List<QuickRow> SupportRows(QuickContext c)
    {
        var h = c.Live.SupportHp;
        var look = "막대·상자 모양";
        var rows = new List<QuickRow>
        {
            Choice("표시", [(SupportHpMode.끄기, "끄기"), (SupportHpMode.켜기, "켜기"), (SupportHpMode.자동, "자동 (레이드에서만)")],
                x => x.Live.SupportHp.ModeOf(x.ClassKey, x.Support), (x, v) => x.Live.SupportHp.SetMode(x.ClassKey, v), ("서포터 보조", "체력 창", "표시")),
            Choice("표시 방식", [(SupportView.막대, "막대"), (SupportView.상자, "상자")], x => x.Live.SupportHp.View, (x, v) => x.Live.SupportHp.View = v, ("서포터 보조", look, "표시 방식")),
        };
        if (h.View == SupportView.막대)
            rows.Add(Choice("막대 방향", [(SupportFill.가로, "가로 →"), (SupportFill.세로, "세로 ↑")], x => x.Live.SupportHp.Fill, (x, v) => x.Live.SupportHp.Fill = v, ("서포터 보조", look, "막대 방향")));
        rows.Add(Choice("배치", [(SupportPlacement.위아래, "위아래"), (SupportPlacement.나란히, "나란히")], x => x.Live.SupportHp.Placement, (x, v) => x.Live.SupportHp.Placement = v, ("서포터 보조", look, "배치")));
        rows.Add(Sw("직업 아이콘", x => x.Live.SupportHp.Icon, (x, v) => x.Live.SupportHp.Icon = v, ("서포터 보조", look, "직업 아이콘")));
        if (h.Icon)
            rows.Add(Choice("아이콘 위치", [(IconSide.왼쪽, "왼쪽"), (IconSide.오른쪽, "오른쪽"), (IconSide.위, "위"), (IconSide.아래, "아래")],
                x => x.Live.SupportHp.IconSide, (x, v) => x.Live.SupportHp.IconSide = v, ("서포터 보조", look, "아이콘 위치")));
        rows.Add(Sw("파티 번호", x => x.Live.SupportHp.Number, (x, v) => x.Live.SupportHp.Number = v, ("서포터 보조", look, "파티 번호")));
        rows.Add(Choice("체력 숫자", [(HpNumber.끄기, "끄기"), (HpNumber.백, "0–100"), (HpNumber.십, "0–10 (82% → 9)")], x => x.Live.SupportHp.HpNumberNow, (x, v) =>
        {
            if (x.Live.SupportHp.View == SupportView.상자) x.Live.SupportHp.HpNumberBox = v; else x.Live.SupportHp.HpNumberBar = v;
        }, ("서포터 보조", look, "체력 숫자")));
        return rows;
    }

    static QuickRow Sw(string label, Func<QuickContext, bool> get, Action<QuickContext, bool> set, (string, string, string) scope) =>
        new(label, null, x => get(x) ? 1 : 0, (x, v) => set(x, v != 0), scope);

    static QuickRow Choice<T>(string label, (T Value, string Text)[] options, Func<QuickContext, T> get, Action<QuickContext, T> set, (string, string, string) scope)
    {
        var texts = options.Select(o => o.Text).ToArray();
        return new(label, _ => texts, x => Math.Max(0, Array.FindIndex(options, o => EqualityComparer<T>.Default.Equals(o.Value, get(x)))),
            (x, i) => set(x, options[Math.Clamp(i, 0, options.Length - 1)].Value), scope);
    }
}
