namespace GaugeOverlay.Core.Domain;

public sealed class OverlaySettings : IWindowPlace
{
    public double Left { get; set; } = double.NaN;   // NaN = default position (centred above the skill bar)
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    // Box width and height, each 0.3 – 2.0. A party member's window has its own (PeerDisplay).
    public double Width { get; set; } = 0.53;
    public double Height { get; set; } = 0.5;
    public double Opacity { get; set; } = 0.9;        // plate
    /// <summary>배경 판 표시: the plate behind your boxes and party members'; off, only the boxes, gauge and names are drawn.
    /// The detached buff window never has one.</summary>
    public bool ShowPlate { get; set; } = true;
    /// <summary>The plate's colour (#RRGGBB) behind your boxes; <see cref="Opacity"/> sets how see-through.</summary>
    public string PlateColor { get; set; } = DefaultPlate;
    public const string DefaultPlate = "#0C0D10";
    public double BoxOpacity { get; set; } = 1.0;     // boxes (and their timers)
    /// <summary>스킬 자동 (user, 2026-11-15): your skill boxes only in a raid, as the buff bars' <see cref="BuffSettings.RaidOnly"/>.
    /// Party members' boxes always show; the skills are still read.</summary>
    public bool SkillsRaidOnly { get; set; }

    /// <summary>Your skill boxes while 자동 is on and the player isn't in a raid: not drawn, their places kept.</summary>
    public bool SkillsOutOfRaid(bool inDungeon) => SkillsRaidOnly && !inDungeon;
    /// <summary>남은 쿨 (초) with <see cref="CooldownStyle"/> and <see cref="FillFrom"/>, before they went per class
    /// (<see cref="MineProfile.Cooldown"/>): read only to move an older file's once
    /// (the 0.21 migration, since removed), and kept so an older version opening the file finds them.</summary>
    public bool ShowTimer { get; set; } = true;
    /// <summary>쿨 숫자 크기 (DIP), per 직업각인 in each profile (BoxLooks, scope-list.plan.md 2f); drawn capped at what fits the box
    /// (OverlayRenderer.MaxTimerFont).</summary>
    public double TimerFont { get; set; } = 14;
    /// <summary>쿨 돈 뒤 지난 시간's number colour (#RRGGBB), outlined in white, or black for a light colour.</summary>
    public string ReadyCountColor { get; set; } = "#000000";
    public CooldownStyle CooldownStyle { get; set; } = CooldownStyle.Sweep;
    public FillFrom FillFrom { get; set; } = FillFrom.Bottom;
    /// <summary>Border drawn on a box while the game shows its gold frame on that skill (#RRGGBB), and its width in
    /// DIP, growing inward from the box edge; 0 = not drawn.</summary>
    public string GoldColor { get; set; } = "#FFD24A";
    public double GoldThickness { get; set; } = 2;

    public string AwakeningChangedColor { get; set; } = "#FF4D4D";   // red, as in the game

    /// <summary>빈 칸 줄이기 (slot-layout.plan.md §1): in 칸 맞춤 a box turned off in 표시 gives its spot to the others and an
    /// empty row or column closes up (<see cref="SlotGrid"/>, <see cref="BarRows"/>); off, today's empty spots. Per profile
    /// (<see cref="BoxLooks"/>).</summary>
    public bool CloseGaps { get; set; } = true;

    /// <summary>칸 맞춤's arrangements as text (<see cref="SlotArrangement"/>, <see cref="BarArrangement"/>), set by dragging
    /// blocks; null = the default order. Per profile (<see cref="BoxLooks"/>).</summary>
    public string? SlotOrder { get; set; }
    public string? BarOrder { get; set; }

    /// <summary>합쳐서's dock order and 방향 per group as text (<see cref="Domain.DockOrder"/>), set by dragging a group or
    /// the 방향 row; null = the default (게이지 on top, 버프 under the skills). Per profile (<see cref="BoxLooks"/>).</summary>
    public string? DockOrder { get; set; }

    /// <summary>배치 (slot-layout.plan.md §5): true = 자유 배치 (each box where it was dragged, the class's saved cells), false =
    /// 칸 맞춤 (the arrangements above; the saved cells are kept for switching back). Null, as set before the switch: 자유 배치
    /// for a class with saved cells, so nothing moves on update (<see cref="ClassProfiles.IsFree(Settings, string?)"/>). Per
    /// profile (<see cref="BoxLooks"/>).</summary>
    public bool? FreePlacement { get; set; }

    /// <summary>While placing boxes: snap to the other boxes (Shift turns it off for a drag), and resize a set of boxes
    /// together (FreeLayout.Linked).</summary>
    public bool LayoutSnap { get; set; } = true;
    public bool LayoutLinkSizes { get; set; } = true;

    /// <summary>크기 조절 on 전투 캔버스's canvas (user, 2026-12-06): on, the pick shows white squares, the only things a mouse drag
    /// resizes by; off, none show, so a drag only moves. Ctrl+arrow still sizes.</summary>
    public bool LayoutResize { get; set; } = true;

    /// <summary>The canvas card's tool switches (자석, 크기 연동, 크기 조절): how an edit behaves, not what is shown, so they make no
    /// 되돌리기 step and an undo never puts them back (user, 2026-12-11; <see cref="CanvasHistory"/>).</summary>
    public static readonly string[] CanvasTools = [nameof(LayoutSnap), nameof(LayoutLinkSizes), nameof(LayoutResize)];

    /// <summary>Hide the overlay from screen capture (needed when it overlaps the skill bar; also hides it from OBS/Discord).</summary>
    public bool ExcludeFromCapture { get; set; } = true;

    /// <summary>스킬창 읽기: off reads no skill slot (no cooldowns, no 사용 기록, nothing sent to the party); the window's
    /// 표시 is the groups' switches apart from it (<see cref="ClassProfiles.Reads"/>).</summary>
    public bool SkillRead { get; set; } = true;

    /// <summary>오버레이 표시: off hides your overlay and the party windows (set also by the hotkey and the tray).</summary>
    public bool Visible { get; set; } = true;
    /// <summary>오버레이 표시 항상: on (with <see cref="Visible"/>), shown over any app, not only the game or 설정. Kept apart
    /// from <see cref="Visible"/> so the hotkey's on/off comes back to it, and older versions read Visible as before.</summary>
    public bool Always { get; set; }
    /// <summary>스킬창이 안 보이면 숨기기: with the game in front, hide while the skill bar isn't seen (cutscene, loading).</summary>
    public bool HideWithoutHud { get; set; }

    /// <summary>자동's choice; null until one is picked: files from before it keep what they did (<see cref="Auto"/>).</summary>
    public OverlayAuto? AutoWhen { get; set; }

    public OverlayAuto Auto() => AutoWhen ?? (HideWithoutHud ? OverlayAuto.스킬창 : OverlayAuto.게임앞);

    /// <summary>Also sets <see cref="HideWithoutHud"/>, which older versions read.</summary>
    public void SetAuto(OverlayAuto auto) => (AutoWhen, HideWithoutHud) = (auto, auto == OverlayAuto.스킬창);

    public OverlayShow Mode() => !Visible ? OverlayShow.끄기 : Always ? OverlayShow.항상 : OverlayShow.자동;

    public void SetMode(OverlayShow mode)
    {
        Visible = mode != OverlayShow.끄기;
        if (Visible) Always = mode == OverlayShow.항상;   // 끄기 keeps the on-mode for the hotkey's way back
    }
}
