namespace GaugeOverlay.Core.Domain;

/// <summary>What tray → 표시 turns on and off.</summary>
/// <remarks><see cref="Support"/> (서포터 창) has no tray entry: it is listed for the 설정 page's preview and the 기능 맵.</remarks>
public enum OverlayPart { Skills, Buffs, Gauge, Judgment, Debuffs, Meter, BarCount, Party, Amsu, Support, NonCombat, Durability }

/// <summary>Tray → 표시 and 설정 → 표시: each part through the same setting as its own show switch in 설정 (the character's
/// class for skills and gauge, every buff bar, 단심 for the character, the gates' 디버프 창, the DPS 미터기's window, the main
/// 줄 수 switch, the party windows).</summary>
public static class TrayToggles
{
    public static bool IsShown(Settings s, OverlayPart part) => part switch
    {
        OverlayPart.Skills => s.Overlay.SkillRead && Mine(s).Groups.Values.Any(on => on),
        OverlayPart.Buffs => Enum.GetValues<BuffKind>().Any(k => ClassProfiles.BuffShown(s, k)),
        OverlayPart.Gauge => Mine(s).Gauge,
        OverlayPart.Judgment => s.Judgment.On(s.ActiveCharacter) && s.Judgment.Shown(s.ActiveCharacter),
        OverlayPart.Meter => ClassProfiles.MeterShown(s),
        OverlayPart.BarCount => s.Raids.CountShown(),
        OverlayPart.Party => s.Party.ShowMembers,
        OverlayPart.Amsu => s.Amsu.On && s.Amsu.Show,
        OverlayPart.Support => s.SupportHp.Wanted(s.ActiveCharacter, support: false),   // the played one's, stored when first played (Seed)
        OverlayPart.NonCombat => s.NonCombat.On,   // one for all (user, 2026-12-06)
        OverlayPart.Durability => s.Durability.On,
        _ => s.Debuffs.Raid != Raid.없음,   // the raid picked by hand; 디버프 창 자동 is 설정 → 레이드's
    };

    public static void Show(Settings s, OverlayPart part, bool on)
    {
        switch (part)
        {
            case OverlayPart.Skills:   // on also turns 스킬창 읽기 back on: boxes without reads would stay as last read
                if (on) s.Overlay.SkillRead = true;
                var groups = EditMine(s).Groups;
                string? shownKey = ClassProfiles.ActiveKey(s);
                if (!on) s.TrayHiddenGroups = (shownKey, [.. Enum.GetValues<SlotGroup>().Where(g => groups.GetValueOrDefault(g, true))]);
                var back = on && s.TrayHiddenGroups is (var k0, { Length: > 0 } hid) && k0 == shownKey ? hid : null;   // what off hid, else all
                foreach (var g in Enum.GetValues<SlotGroup>()) groups[g] = on && (back?.Contains(g) ?? true);
                if (on) s.TrayHiddenGroups = null;
                break;
            case OverlayPart.Buffs:   // the character played: the row goes on being read for the others and the meter
                var hidden = ClassProfiles.EditWindows(s, ClassProfiles.ActiveKey(s)).Buffs;
                if (!on) { hidden.UnionWith(Enum.GetValues<BuffKind>()); break; }
                hidden.Clear();
                if (!Enum.GetValues<BuffKind>().Any(s.Buffs.Shows))   // off for everyone: on comes back with every bar
                    foreach (var k in Enum.GetValues<BuffKind>()) s.Buffs.Edit(k).Visible = true;
                break;
            case OverlayPart.Gauge:
                EditMine(s).Gauge = on;
                break;
            case OverlayPart.Judgment:   // 표시 안 함 for the character played: 단심 goes on being read (user, 2026-12-02)
                if (s.ActiveCharacter is not { } key) break;
                if (on) s.Judgment.Set(key, true);
                s.Judgment.SetShown(key, on);
                break;
            case OverlayPart.Meter:   // 표시 안 함 for the 직업각인 played in this profile: the meter keeps reading for 전투 기록
                if (on) (s.Meter.On, s.Meter.Show) = (true, true);
                else s.Meter.Show = false;
                break;
            case OverlayPart.BarCount:   // 표시 안 함 for this profile: the count goes on being read (scope-list.plan.md 2d)
                if (on) (s.Raids.CountRead, s.Raids.CountEnabled) = (true, true);
                else s.Raids.CountEnabled = false;
                break;
            case OverlayPart.Party:
                s.Party.ShowMembers = on;
                break;
            case OverlayPart.Amsu:   // 표시 안 함: the read goes on for the timeline's 암수 줄 (user, 2026-12-02)
                if (on) (s.Amsu.On, s.Amsu.Show) = (true, true);
                else s.Amsu.Show = false;
                break;
            case OverlayPart.Support:   // the played 직업각인's 표시; on keeps 자동 when it was already on
                if (on != s.SupportHp.Wanted(s.ActiveCharacter, support: false)) s.SupportHp.SetMode(s.ActiveCharacter, on ? SupportHpMode.켜기 : SupportHpMode.끄기);
                break;
            case OverlayPart.NonCombat:   // nothing is read for it: its data is the 스킬 정보 API answer
                s.NonCombat.On = on;
                break;
            case OverlayPart.Durability:
                s.Durability.On = on;
                break;
            default:
                // The raid shown by hand in any dungeon. ponytail: 모르둠 is the only raid with debuffs; a second one gets its
                // own tray entry (a raid per entry) instead of this one switch.
                s.Debuffs.Raid = on ? Raid.모르둠 : Raid.없음;
                break;
        }
    }

    /// <summary>On, 표시 안 함 (hidden, still read), or off (not read): what the 전투 캔버스 canvas names a window that isn't shown.</summary>
    public static BoxState State(Settings s, OverlayPart part) =>
        IsShown(s, part) ? BoxState.On : Reads(s, part) ? BoxState.Hidden : BoxState.Off;

    /// <summary>The window's read runs whether or not it is shown.</summary>
    public static bool Reads(Settings s, OverlayPart part) => part switch
    {
        OverlayPart.Skills or OverlayPart.Gauge => s.Overlay.SkillRead,
        OverlayPart.Buffs => Enum.GetValues<BuffKind>().Any(s.Buffs.Shows) || MeterSettings.BrandRead(s),   // the row is read for 낙인 too
        OverlayPart.Judgment => s.Judgment.On(s.ActiveCharacter),
        OverlayPart.Meter => s.Meter.On,
        OverlayPart.Amsu => s.Amsu.On,
        OverlayPart.BarCount => s.Raids.CountRead,
        OverlayPart.Durability => s.Durability.On,
        _ => false,
    };

    static MineProfile Mine(Settings s) => ClassProfiles.Of(s, ClassProfiles.ActiveKey(s)).Mine;
    static MineProfile EditMine(Settings s) => ClassProfiles.Edit(s, ClassProfiles.ActiveKey(s)).Mine;
}
