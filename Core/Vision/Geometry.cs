using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The one place that converts reference coordinates to screen pixels. Capture regions, vision
/// and the overlay preview all use this; nothing else does its own maths.
///
/// Reference space: 1920×1080 viewport, HUD 110%, origin at the viewport's bottom centre (960, 1080).
/// Measured from reference/No cd.png and checked against the 80–110% screenshots.</summary>
public static class Geometry
{
    public const double ReferenceHud = 110;
    public const double ReferenceHeight = 1080;
    private const int RefCenterX = 960, RefBottom = 1080;

    /// <summary>Slot icon rects in reference screen pixels (x, y, w, h), icon only, no frame.</summary>
    private static readonly Dictionary<SlotId, PixelRect> RefSlots = new()
    {
        [SlotId.각성기] = new(514, 991, 56, 55),
        [SlotId.초각스] = new(592, 992, 54, 54),
        [SlotId.일반1] = new(654, 969, 51, 49),
        [SlotId.일반2] = new(706, 969, 51, 49),
        [SlotId.일반3] = new(758, 969, 51, 49),
        [SlotId.일반4] = new(810, 969, 50, 49),
        [SlotId.일반5] = new(681, 1021, 50, 49),
        [SlotId.일반6] = new(732, 1021, 50, 49),
        [SlotId.일반7] = new(783, 1021, 50, 49),
        [SlotId.일반8] = new(834, 1021, 49, 49),
        [SlotId.아덴1] = new(865, 964, 46, 55),
        [SlotId.아덴2] = new(1009, 964, 46, 55),
    };

    /// <summary>Other fixed regions in reference pixels.</summary>
    public static readonly PixelRect RefAwakeningFrame = new(505, 982, 75, 73);   // gold frame around 각성기 (fit anchor)
    // "✳ key" 초각기 표시 banner above 각성기 (505, 955, 77×21, measured on 각성기변화2.png) with 3 px around it for the search.
    public static readonly PixelRect RefAwakeningLabel = new(502, 952, 83, 27);
    public static readonly PixelRect RefEmblem = new(912, 962, 96, 108);          // class emblem without the top ornament (differs between shots)

    public static PixelRect RefSlot(SlotId slot) => RefSlots[slot];

    public static double Scale(Viewport vp, Fit fit) => fit.Hud / ReferenceHud * (vp.Height / ReferenceHeight);

    /// <summary>Maps a reference rect to screen pixels for this viewport and fit.</summary>
    public static PixelRect ToScreen(PixelRect r, Viewport vp, Fit fit)
    {
        double k = Scale(vp, fit);
        double cx = vp.X + vp.Width / 2.0, bottom = vp.Y + vp.Height;
        double x = cx + (r.X - RefCenterX + fit.NudgeX) * k;
        double y = bottom + (r.Y - RefBottom + fit.NudgeY) * k;
        return new((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(r.Width * k), (int)Math.Round(r.Height * k));
    }

    /// <summary>The slot's screen rect. <paramref name="own"/>: reference rects a class draws elsewhere (classes.json
    /// "adenRects", e.g. 발키리's round Z and C under the orb).</summary>
    public static PixelRect Slot(SlotId slot, Viewport vp, Fit fit, IReadOnlyDictionary<SlotId, PixelRect>? own = null) =>
        ToScreen(own?.GetValueOrDefault(slot) is { Width: > 0 } r ? r : RefSlots[slot], vp, fit);

    public static string ViewportKey(Viewport vp) => $"{vp.Width}×{vp.Height}";

    const double RefPanelFromRight = 472, RefPanelY = 848;   // the 전분 panel's usual spot, 1920×1080 sample

    /// <summary>Where 전분 usually sits, for placing it by hand before any spot is known: the bottom right of the game area. Follows the
    /// resolution and the ratio (kept to the right edge; its size by the screen's height, as the panel's), not the HUD or the in-game
    /// sizes, which don't move it. Measured at 1080p only: the player drags it from here.</summary>
    public static PixelRect UsualPanel(Viewport vp)
    {
        double s = vp.Height / 1080.0;
        return new(vp.X + vp.Width - (int)Math.Round(RefPanelFromRight * s), vp.Y + (int)Math.Round(RefPanelY * s),
            (int)Math.Round(JeonbunReader.RefW * s), (int)Math.Round(JeonbunReader.RefH * s));
    }

    /// <summary>The 전분 panel's scale at <paramref name="spot"/>: its height over the 1080p panel's, as the panel keeps its height
    /// whatever its columns (status/decisions.md, "전분 with any column choice"). A spot the finder cut short at the game area's
    /// bottom (shorter there than the panel at the screen's height) or one with no height gives the screen's height instead; a
    /// whole panel touching the bottom (a zoomed video in 테스트 모드) keeps its own.</summary>
    public static double PanelScale(PixelRect spot, Viewport vp)
    {
        double screen = vp.Height / ReferenceHeight;
        bool cut = spot.Bottom >= vp.Y + vp.Height && spot.Height < JeonbunReader.RefH * screen;
        return spot.Height <= 0 || cut ? screen : spot.Height / JeonbunReader.RefH;
    }

    /// <summary>The game's forced 21:9: 64:27 in fact (1920×810, 3840×1620).</summary>
    public const double ForcedWide = 64.0 / 27;

    /// <summary>직접 입력: the game area for the typed 해상도, stretched to the game window's client area <paramref name="client"/>. The
    /// forced 21:9 bars the top and bottom of a screen narrower than it; on one as wide or wider the game follows the screen.</summary>
    public static Viewport ManualViewport(PixelRect client, ManualScreen screen)
    {
        double height = screen.Wide && (double)screen.Width / screen.Height < ForcedWide ? screen.Width / ForcedWide : screen.Height;
        int h = (int)Math.Round(height * client.Height / screen.Height);
        return new(client.X, client.Y + (client.Height - h) / 2, client.Width, h);
    }

    /// <summary>What a fit found, for 직접 입력 to start from: the window's size, and 21:9 when the game area is 64:27 with bars above
    /// and below (a cutscene's bars are another ratio).</summary>
    public static ManualScreen Detected(Viewport vp, PixelRect client) =>
        new(client.Width, client.Height, vp.Height < client.Height && Math.Abs((double)vp.Width / vp.Height - ForcedWide) < 0.02);

    // ── Buff row (PLAN §4 버프) ─────────────────────────────────────────────────────────────────────────────────
    // The row's right edge is fixed and new buffs push in from the left. The row is attached to the HUD at its right
    // edge and at a baseline just under the timer text (reference px at HUD 110); the icons scale with the game's own
    // buff size setting × viewport height and not with the HUD. Measured on buff_80_to_110.mp4 (sizes 80–110 at 1080,
    // HUD 110) and buff_gameplay.mp4 (120): the pitch is 22.25, 25.5, 28.75, 32, 35 — linear in the size but not
    // proportional to it — and the icon bottom rises 15 buff px above the baseline (930 at 80 to 924 at 120).
    public const int BuffBoxCount = 7, DebuffBoxCount = 5;
    /// <summary>How many buff boxes 설정 lets the row read (<see cref="BuffSettings.Count"/>; <see cref="BuffBoxCount"/> by default).
    /// The game draws as many as fit and folds the rest into a "+N" icon: 10 at 1080p, buff 120% (mordum.png), 14 at buff 100%
    /// in an 810-high game area (4k_down.mp4).</summary>
    public const int MinBuffBoxCount = 1;
    /// <summary>심판's icon can sit further along the row than the party buffs (user, 2026-10-13).</summary>
    public const int JudgmentBoxCount = 10;
    const double RefBuffRight = 845, BuffBottomAboveBaseline = 15;
    // The baseline sits RefBuffBaseline (HUD-scaled) plus BuffBaselineFixed (viewport-scaled only) from the bottom: 941.6 at HUD
    // 110, and 1.32 px per HUD % (HUD{80..105}_buff120.png: box 0's bottom 964, 950, 937, 931; 924 at 110), not the 1.26 a fully
    // HUD-scaled 941.6 gives.
    const double RefBuffBaseline = 934.2, BuffBaselineFixed = 941.6 - RefBuffBaseline;
    // Pitch at a 1080-high viewport = BuffPitchPerSize × size/100 + BuffPitchOffset; the gold frame is BuffIconShare of it.
    // ponytail: the pitch is measured at 1080p only. The native 4K stills (buff 100%) match the icon size and right edge within
    // 1 px but show one buff, so no pitch; 4k_down (the 21:9 one scaled to 810 high, ~2 px blur) reads 21.86 against this
    // 21.56, which would put box 13 ~3 px off. A native 4K shot with 10+ buffs settles it.
    const double BuffPitchPerSize = 32.5, BuffPitchOffset = -3.75, BuffIconShare = 0.885;
    // The timer text's band below the frame, per unit of buff scale.
    const double BuffTimerTop = 4.5, BuffTimerBottom = 15.5;
    // Below HUD 100 the game packs the row tighter while the icons keep their size: the pitch × this, by HUD, straight
    // between the points (HUD{80,90,100,105}_buff120.png: 32.43, 33.9, 34.75, 35 against 35.25; 100 counts as full, as
    // 4k_down's HUD 100 buff 100 pitch is no shorter).
    // ponytail: measured at buff 120% only; if smaller buff sizes drift at a small HUD, measure them and key this by size too.
    static readonly (double Hud, double Share)[] BuffPacking = [(80, 0.920), (90, 0.9617), (100, 1)];

    /// <summary>The share of the full pitch the buff row keeps at HUD <paramref name="hud"/> (<see cref="BuffPacking"/>).</summary>
    static double PackingAt(double hud)
    {
        if (hud <= BuffPacking[0].Hud) return BuffPacking[0].Share;
        for (int i = 1; i < BuffPacking.Length; i++)
            if (hud <= BuffPacking[i].Hud)
            {
                var (h0, s0) = BuffPacking[i - 1];
                var (h1, s1) = BuffPacking[i];
                return s0 + (s1 - s0) * (hud - h0) / (h1 - h0);
            }
        return BuffPacking[^1].Share;
    }

    /// <summary>One buff box: its icon (gold frame included) and the timer text under it.</summary>
    public readonly record struct BuffBox(PixelRect Icon, PixelRect Timer);

    /// <summary>Screen pixels per buff-reference pixel for the game's buff size setting (80–120%).</summary>
    public static double BuffScale(Viewport vp, int buffSize) => buffSize / 100.0 * vp.Height / ReferenceHeight;

    /// <summary>The buff row's full pitch (no packing) in screen pixels at the game's buff size.</summary>
    static double FullPitch(Viewport vp, int buffSize) => (BuffPitchPerSize * buffSize / 100.0 + BuffPitchOffset) * vp.Height / ReferenceHeight;

    /// <summary>The <paramref name="count"/> rightmost buff boxes, box 0 rightmost, in screen pixels.</summary>
    public static BuffBox[] BuffBoxes(Viewport vp, Fit fit, int buffSize, int count = BuffBoxCount)
    {
        double k = Scale(vp, fit), s = BuffScale(vp, buffSize);
        double full = FullPitch(vp, buffSize), icon = BuffIconShare * full;
        double pitch = full * PackingAt(fit.Hud);
        double right = vp.X + vp.Width / 2.0 + (RefBuffRight - RefCenterX + fit.NudgeX) * k + fit.BuffShift.X;
        double bottom = vp.Y + vp.Height + (RefBuffBaseline - RefBottom + fit.NudgeY) * k + BuffBaselineFixed * vp.Height / ReferenceHeight
            - BuffBottomAboveBaseline * s + fit.BuffShift.Y;
        int size = (int)Math.Round(icon), top = (int)Math.Round(bottom - icon);
        int timerTop = (int)Math.Round(bottom + BuffTimerTop * s), timerBottom = (int)Math.Round(bottom + BuffTimerBottom * s);
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            double r = right - i * pitch;
            int x = (int)Math.Round(r - icon), tx = (int)Math.Round(r - (icon + pitch) / 2);
            return new BuffBox(new(x, top, size, size), new(tx, timerTop, (int)Math.Round(pitch), timerBottom - timerTop));
        })];
    }


    /// <summary>The one rect to capture for the buff row: every box and timer, of the first <paramref name="count"/> boxes.</summary>
    public static PixelRect BuffArea(Viewport vp, Fit fit, int buffSize, int count = BuffBoxCount)
    {
        var b = BuffBoxes(vp, fit, buffSize, count);
        int x = b.Min(r => r.Timer.X), y = b.Min(r => r.Icon.Y);
        return new(x, y, b.Max(r => r.Timer.Right) - x, b.Max(r => r.Timer.Bottom) - y);
    }

    // ── Debuff row and boss counts (PLAN §4 디버프) ───────────────────────────────────────────────────────────────────
    // The debuff row mirrors the buff row about the HUD's centre: its left edge is fixed and new debuffs are added on the
    // right, at the buff row's size and height (mordum.png: frames from 1074, pitch 35, at buff 120%).

    /// <summary>The <see cref="DebuffBoxCount"/> leftmost debuff boxes, box 0 leftmost, in screen pixels.</summary>
    public static BuffBox[] DebuffBoxes(Viewport vp, Fit fit, int buffSize)
    {
        double axis = 2 * (vp.X + vp.Width / 2.0 + fit.NudgeX * Scale(vp, fit));
        var (dx, dy) = (fit.DebuffShift.X, fit.DebuffShift.Y);   // its own shift, not the buff row's
        PixelRect Mirror(PixelRect r) => r with { X = (int)Math.Round(axis - r.X - r.Width) + dx, Y = r.Y + dy };
        return [.. BuffBoxes(vp, fit with { BuffShift = default }, buffSize, DebuffBoxCount).Select(b => new BuffBox(Mirror(b.Icon), Mirror(b.Timer)))];
    }

    /// <summary>The one rect to capture for the debuff row.</summary>
    public static PixelRect DebuffArea(Viewport vp, Fit fit, int buffSize, int count = DebuffBoxCount)
    {
        var b = DebuffBoxes(vp, fit, buffSize)[..Math.Clamp(count, 1, DebuffBoxCount)];
        int x = b.Min(r => r.Timer.X), y = b.Min(r => r.Icon.Y);
        return new(x, y, b.Max(r => r.Timer.Right) - x, b.Max(r => r.Timer.Bottom) - y);
    }

    /// <summary>The strip under the boss's HP bar holding its debuff icons and their "X n" counts, reference pixels
    /// from the top of the viewport (mordum.png: the sigils at 845 and 880, y 169, the counts 14 px above them).</summary>
    public static readonly PixelRect RefBossRow = new(700, 140, 540, 70);

    /// <summary>The game's boss effect size every boss shot was taken at (mordum.png, bossHP_hud80/100.png): the size
    /// <see cref="RefBossRow"/> is measured at. The boss row has its own size in the game, apart from 버프 크기 (user, 2026-10-23).</summary>
    public const int RefBossSize = 120;

    /// <summary>Screen pixels per reference pixel for the boss's effect icons and their counts. Like the buff row's icons they
    /// don't shrink with the HUD (31.7 px at HUD 110, 29.4 at 80): the viewport height and the same packing as the buff row,
    /// times the game's boss size (<paramref name="bossSize"/>, <see cref="BossSizeShare"/>). A 수동 조정 boss size
    /// (<see cref="Fit.BossSize"/>, % of it) scales it. Both grow the icons about the slash (<see cref="BossRow"/>): it is the
    /// middle of the "모든 면역 / 관통 면역" text, which an icon size doesn't move.</summary>
    public static double BossScale(Viewport vp, Fit fit, int bossSize = RefBossSize) =>
        GameBossScale(vp, fit) * BossSizeShare(bossSize) * (fit.BossSize ?? 100) / 100.0;

    static double GameBossScale(Viewport vp, Fit fit) => vp.Height / ReferenceHeight * PackingAt(fit.Hud);

    /// <summary>The boss icons' size at the game's boss size <paramref name="bossSize"/> against <see cref="RefBossSize"/>, by the buff
    /// row's measured pitch law (linear in the size, not proportional to it): the boss icon at 120% is the buff icon's size there
    /// (31.7 px against 31.2 at 1080p). The boss row's own spacing (<see cref="BossPitch"/>) runs up to 3% wider below 120%.</summary>
    public static double BossSizeShare(int bossSize) =>
        (BuffPitchPerSize * bossSize / 100.0 + BuffPitchOffset) / (BuffPitchPerSize * RefBossSize / 100.0 + BuffPitchOffset);

    /// <summary>The boss row's icon spacing in screen px at 1080p and HUD 100 or more, measured on 빛암 80_90 / 120_110_100: the
    /// debuffs and the green boss buffs both 22, 25, 28, 31, 34 px apart at 80–120% (frames 2 px apart).</summary>
    public static double BossPitch(Viewport vp, Fit fit, int bossSize) =>
        (0.3 * bossSize - 2) * GameBossScale(vp, fit) * (fit.BossSize ?? 100) / 100.0;

    /// <summary>Where in <see cref="RefBossRow"/> (reference px from its left) the boss's buffs and debuffs mirror: the slash in
    /// "모든 면역 / 관통 면역" at x 919. A 수동 조정 icon size keeps it in place.</summary>
    public const double BossAxis = 919 - 700;

    /// <summary><see cref="RefBossRow"/> on screen: placed by the HUD from the top centre (the boss bar and the top of its effect
    /// row follow the HUD: bossHP_hud80/100.png, HUD80_buff120.png), and as big as <see cref="BossScale"/> makes the icons, with
    /// the sigils' row where it was at HUD 110 and the slash (<see cref="BossAxis"/>) where the game's size puts it.</summary>
    public static PixelRect BossRow(Viewport vp, Fit fit, int bossSize = RefBossSize)
    {
        double k = Scale(vp, fit), s0 = GameBossScale(vp, fit), s = BossScale(vp, fit, bossSize), cx = vp.X + vp.Width / 2.0;
        var r = RefBossRow;
        double iconTop = vp.Y + (r.Y + DebuffReader.BossIconTop) * k;
        double left = cx + (r.X - RefCenterX) * k + BossAxis * (s0 - s);
        return new((int)Math.Round(left) + fit.BossShift.X, (int)Math.Round(iconTop - DebuffReader.BossIconTop * s) + fit.BossShift.Y,
            (int)Math.Round(r.Width * s), (int)Math.Round(r.Height * s));
    }

    /// <summary>The buff sizes the grid's columns are for (버프 크기, 타겟 UI 버프 크기).</summary>
    static readonly int[] IconSizes = [80, 90, 100, 110, 120];

    /// <summary>The most icons a row shows before folding the rest into "+N", by the game's HUD 크기 (rows, smaller HUD first)
    /// and buff size (<see cref="IconSizes"/> columns). User, 2026-11-19: the HUD 120 column is 12/12/14/15/17 at HUD 110/105/100/90/80,
    /// and HUD 100's other sizes are the buff-only values as of 2026-11-19 (17/17/15/13). The 120 cell is above the 110 one on
    /// purpose (user's table, 2026-11-19). HUD 110 is 17/15/14/13/12 (user, 2026-11-19).</summary>
    static readonly (int Hud, int[] Most)[] IconGrid =
    [
        (80, [17, 17, 17, 17, 17]),
        (90, [17, 17, 17, 16, 15]),
        (100, [17, 17, 15, 13, 14]),
        (105, [17, 16, 14, 13, 12]),
        (110, [17, 15, 14, 13, 12]),
    ];

    /// <summary>How far a measured HUD may sit above a preset and still count as that preset.</summary>
    const double HudTolerance = 0.5;

    /// <summary>The most icons a row shows at buff size <paramref name="size"/> and HUD <paramref name="hud"/>. A size between presets
    /// takes the next one up on each axis (bigger icons or a bigger HUD fit fewer); under 80 the most, over 120 the least.</summary>
    public static int MaxIcons(int size, double hud)
    {
        // A HUD read off the bar is a little off the preset: within half a percent of one, it is that preset (not the next up).
        var row = IconGrid.FirstOrDefault(r => hud <= r.Hud + HudTolerance, IconGrid[^1]);
        for (int i = 0; i < IconSizes.Length; i++)
            if (size <= IconSizes[i]) return row.Most[i];
        return row.Most[^1];
    }

    /// <summary>The most icons at any size and HUD: 감지 개수's top, which caps nothing.</summary>
    public const int MaxIconsAny = 17;

    /// <summary>The game's fewest 버프 표시 / 타겟 UI 버프 표시.</summary>
    public const int MinShown = 10;

    /// <summary>The icons a row holds: the game's 표시 count <paramref name="chosen"/> (null: the size's most), never over what the size and HUD fit.</summary>
    public static int Shown(int size, int? chosen, double hud)
    {
        int most = MaxIcons(size, hud);
        return Math.Min(chosen ?? most, most);
    }

    /// <summary>The boss debuff zone's first icon, reference px at HUD 110 from the left: it stays put at every 타겟 UI 버프 크기
    /// (x 927–929 at 1080p on the 빛암 clips, which are HUD 110; x 1250 on the 21:9 clip at HUD 100) while the boss's buffs grow
    /// to its left.</summary>
    const int RefFirstBossDebuffX = 928;

    /// <summary>The boss debuff zone inside <see cref="BossDebuffStrip"/>: where its first slot starts, and how many it reads: what the
    /// size shows, or fewer with <paramref name="count"/> (감지 개수). The strip is cut the same either way.</summary>
    public static BossSlots BossSlotsIn(Viewport vp, Fit fit, int bossSize, int? shown = null, int count = MaxIconsAny)
    {
        int most = Shown(bossSize, shown, fit.Hud);
        return new(FirstBossDebuffX(vp, fit) - BossDebuffStrip(vp, fit, bossSize).X, most, Identify: Math.Clamp(count, 1, most));
    }

    /// <summary>The boss debuff zone's first icon's left edge on screen (<see cref="RefFirstBossDebuffX"/>): the 암수 walk starts there.</summary>
    public static int FirstBossDebuffX(Viewport vp, Fit fit) =>
        (int)Math.Round(vp.X + vp.Width / 2.0 + (RefFirstBossDebuffX - RefCenterX) * Scale(vp, fit) + fit.BossShift.X);

    /// <summary>The 암수 strip: the boss debuff row and the "N초" under it, no taller. The row's top is set by the HUD and the
    /// resolution only (its icons grow downward with 타겟 UI 버프 크기; 21:9 the same: the clips, 2026-11-03), so it is placed, not
    /// searched for: <see cref="BossDebuffLine"/> px from the top, with <see cref="BossLineSnap"/> px either side for a snap.
    /// Across: <see cref="RefBossRow"/> at <see cref="BossScale"/> about <see cref="BossSlashX"/> (not <see cref="BossRow"/>'s slash,
    /// which drifts off HUD 110), out to the last debuff slot the size shows at the row's measured spacing.</summary>
    public static PixelRect BossDebuffStrip(Viewport vp, Fit fit, int bossSize = RefBossSize)
    {
        double s = BossScale(vp, fit, bossSize), pitch = Math.Max(BossPitch(vp, fit, bossSize), DebuffReader.BossSlotPitch * s);
        double slash = BossSlashX(vp, fit);
        int left = (int)Math.Round(slash - BossAxis * s), rowRight = (int)Math.Round(slash + (RefBossRow.Width - BossAxis) * s);
        int right = Math.Max(rowRight, (int)Math.Ceiling(FirstBossDebuffX(vp, fit) + MaxIcons(bossSize, fit.Hud) * pitch + SlotPad * s));
        int top = BossIconTopY(vp, fit) - BossDebuffLine;
        double icon = DebuffReader.BossIconSize * s, text = BossTimerBelow * BuffScale(vp, bossSize);
        int bottom = (int)Math.Ceiling(BossIconTopY(vp, fit) + icon + text) + BossLineSnap + 1;
        return new(left, top, right - left, bottom - top);
    }

    /// <summary>The boss debuff zone's slots the size shows, each icon (<see cref="DebuffReader.BossIconSize"/> at
    /// <see cref="BossScale"/>, from <see cref="FirstBossDebuffX"/> at the strip's spacing) and its timer box under it. Follows the
    /// resolution and ratio (centre), HUD 크기 and 타겟 UI 버프 크기, as <see cref="BossDebuffStrip"/> does.</summary>
    public static IReadOnlyList<(PixelRect Icon, PixelRect Timer)> BossDebuffSlots(Viewport vp, Fit fit, int bossSize)
    {
        double s = BossScale(vp, fit, bossSize), pitch = Math.Max(BossPitch(vp, fit, bossSize), DebuffReader.BossSlotPitch * s);
        int first = FirstBossDebuffX(vp, fit), top = BossIconTopY(vp, fit), side = (int)Math.Round(DebuffReader.BossIconSize * s);
        int text = (int)Math.Round(BossTimerBelow * BuffScale(vp, bossSize));
        return [.. Enumerable.Range(0, MaxIcons(bossSize, fit.Hud)).Select(i => (int)Math.Round(first + i * pitch))
            .Select(x => (new PixelRect(x, top, side, side), new PixelRect(x, top + side, side, text)))];
    }

    /// <summary>The boss size whose mirrored first debuff starts where the last buff does at every size.</summary>
    const int RefBossBuffSize = 110;

    /// <summary>The boss's own buffs' slots: <see cref="BossDebuffSlots"/> (icon and the timer box under it) mirrored about the slash,
    /// as the game grows them left from it, as many as <see cref="BossDebuffStrip"/> holds. The slash is <see cref="BossSlashX"/>.
    /// Only drawn (위치 조정 and the page's grid), not read: the 모르둠 count reads the boss buff zone itself; the timer row is
    /// there for a later read (user, 2026-11-18). Follows what the debuff slots follow.</summary>
    public static IReadOnlyList<(PixelRect Icon, PixelRect Timer)> BossBuffSlots(Viewport vp, Fit fit, int bossSize)
    {
        var strip = BossDebuffStrip(vp, fit, bossSize);
        // The last buff's left edge stays put at every size (x 881 at 80–120% on the 빛암 clips), where the 110% icon's mirror starts.
        double first = 2 * BossSlashX(vp, fit) - FirstBossDebuffX(vp, fit) - DebuffReader.BossIconSize * BossScale(vp, fit, RefBossBuffSize);
        double pitch = Math.Max(BossPitch(vp, fit, bossSize), DebuffReader.BossSlotPitch * BossScale(vp, fit, bossSize));
        return [.. BossDebuffSlots(vp, fit, bossSize)
            .Select((s, i) => (X: (int)Math.Round(first - i * pitch), Slot: s))
            .TakeWhile(m => m.X >= strip.X)
            .Select(m => (m.Slot.Icon with { X = m.X }, m.Slot.Timer with { X = m.X }))];
    }

    /// <summary>Reference px from the slash to the first debuff's left edge at HUD 110 (<see cref="RefFirstBossDebuffX"/> against
    /// <see cref="RefBossRow"/>'s slash at x 919).</summary>
    const double SlashToFirstDebuff = RefFirstBossDebuffX - 919;

    /// <summary>The slash on screen, <see cref="SlashToFirstDebuff"/> left of <see cref="FirstBossDebuffX"/>: both stay put at any
    /// 타겟 UI 버프 크기, so the gap is the game's boss scale, not the size's. Follows the resolution and ratio, HUD 크기 and the shift.</summary>
    public static double BossSlashX(Viewport vp, Fit fit) => FirstBossDebuffX(vp, fit) - SlashToFirstDebuff * GameBossScale(vp, fit);

    /// <summary>Reference px past the last debuff slot.</summary>
    const int SlotPad = 12;

    // ── 대난투 (그림자 레이드) ─────────────────────────────────────────────────────────────────────────────────────────────
    // The boss bar gives way to the gimmick's fill bar and the boss debuff row moves under it: centred on the screen (its start
    // moves with the icon count), its icons the 100% size, 36 px apart (26 px frames, a 10 px gap), their top at 207. Measured
    // on serka-shadow (1080p, HUD 110, 타겟 UI 버프 크기 120: the usual row there has 33 px frames). Follows the HUD and the
    // resolution from the top centre. Not HUD 크기, unlike the boss row: 대난 hud100.mp4 (HUD 100) has the number, bar and row on
    // the same pixels as HUD 110, so every 대난투 area takes DaenantuFit.
    // Not 타겟 UI 버프 크기 either: the row is the 100% size at 120 (serka-shadow) and at 100 (대난 hud100.mp4, user 2026-11-22).
    // ponytail: 21:9 is unchecked (HANDOFF).

    /// <summary>The boss debuff size 대난투's row shows at, whatever 타겟 UI 버프 크기 says (serka-shadow).</summary>
    public const int DaenantuBossSize = 100;
    /// <summary>The 대난투 row's slots: fixed at 14, not the 버프 크기 table (which gives 100% 15).</summary>
    const int DaenantuSlots = 14;
    const double RefDaenantuIconTop = 207, RefDaenantuCentreX = 958.5, RefDaenantuPitch = 36;

    /// <summary>The fit 대난투's areas use: HUD 크기 pinned to the reference, since its UI ignores it (대난 hud100.mp4).</summary>
    public static Fit DaenantuFit(Fit fit) => fit with { Hud = ReferenceHud };
    /// <summary>The 대난투 number's glyph scale for <see cref="BossDigits.ReadNumber"/>: the resolution's alone.</summary>
    public static double ShadowScale(Viewport vp, Fit fit) => Scale(vp, DaenantuFit(fit));

    static double DaenantuCentreX(Viewport vp, Fit fit) => vp.X + vp.Width / 2.0 + (RefDaenantuCentreX - RefCenterX) * Scale(vp, fit);

    /// <summary>대난투's boss debuff row and the timer text under it, <see cref="BossDebuffLine"/> px under the strip's top as
    /// <see cref="BossDebuffStrip"/>, as wide as the most slots centred on the screen.</summary>
    public static PixelRect DaenantuDebuffStrip(Viewport vp, Fit fit)
    {
        fit = DaenantuFit(fit);
        double k = Scale(vp, fit), s = BossScale(vp, fit, DaenantuBossSize), cx = DaenantuCentreX(vp, fit);
        double half = DaenantuSlots / 2.0 * RefDaenantuPitch * k + SlotPad * s;
        int iconTop = (int)Math.Round(vp.Y + RefDaenantuIconTop * k) + fit.BossShift.Y;
        int top = iconTop - BossDebuffLine, left = (int)Math.Floor(cx - half) + fit.BossShift.X;
        double icon = DebuffReader.BossIconSize * s, text = BossTimerBelow * BuffScale(vp, DaenantuBossSize);
        int bottom = (int)Math.Ceiling(iconTop + icon + text) + BossLineSnap + 1;
        return new(left, top, (int)Math.Ceiling(2 * half), bottom - top);
    }

    /// <summary>대난투's slots in <see cref="DaenantuDebuffStrip"/>: centred (the walk starts at the first debuff left of the
    /// centre), the frames' gap in reference px.</summary>
    public static BossSlots DaenantuSlotsIn(Viewport vp, Fit fit)
    {
        fit = DaenantuFit(fit);
        double s = BossScale(vp, fit, DaenantuBossSize);
        int centre = (int)Math.Round(DaenantuCentreX(vp, fit)) + fit.BossShift.X - DaenantuDebuffStrip(vp, fit).X;
        int gap = (int)Math.Round(RefDaenantuPitch * Scale(vp, fit) / s) - DebuffReader.BossIconSize;
        return new(centre, DaenantuSlots, gap, Centred: true);
    }

    /// <summary>The row's line (the icons' top) in <see cref="BossDebuffStrip"/>, strip px: room for the walk's row above it
    /// and the snap.</summary>
    public const int BossDebuffLine = BossLineSnap + 2;

    /// <summary>Strip px the line may be off its placed spot (rounding at odd resolutions): it is snapped once, to the frames.</summary>
    public const int BossLineSnap = 2;

    /// <summary>Reference px under the icons for the "N초" (AmsuReader's timer box, 14 high, and a margin).</summary>
    const double BossTimerBelow = 18;

    /// <summary>The boss debuff icons' top on screen: <see cref="RefBossRow"/>'s icon line at the HUD's scale from the top
    /// (169 at 1080p, HUD 110), as <see cref="BossRow"/> places it.</summary>
    public static int BossIconTopY(Viewport vp, Fit fit) =>
        (int)Math.Round(vp.Y + (RefBossRow.Y + DebuffReader.BossIconTop) * Scale(vp, fit)) + fit.BossShift.Y;

    // ── Boss HP bar (project B) ─────────────────────────────────────────────────────────────────────────────────────
    // Reference px at HUD 110 from the viewport's top, measured on mordum.png and Mordum_layout(_21_9).png; the bar follows the
    // HUD about the top centre (bossHP_hud100/80.png: exactly 100/110 and 80/110 of it). A raid bar's fill spans x 576–1299,
    // y 69–94; a portrait (21:9) or a field boss (the dummy: 640–1232) starts or ends it sooner, but "X n" sits at its right end.

    public static readonly PixelRect RefBossBar = new(576, 69, 724, 26);
    /// <summary>"X n" at the bar's right end ("X 494": x 1257–1294, y 76–87), with room for two more digits.</summary>
    public static readonly PixelRect RefBossCount = new(1236, 72, 63, 20);
    /// <summary>"current/max" HP, centred near x 917 (mordum: 765–1068), between "Lv.60" and "X n".</summary>
    public static readonly PixelRect RefBossHpText = new(650, 72, 580, 20);
    /// <summary>The boss's name above the bar ("심연의 징벌자, 모르둠": x 833–999, y 39–54; 40–57 in the layout shots), wide enough for a longer name.</summary>
    public static readonly PixelRect RefBossName = new(720, 32, 400, 30);

    /// <summary>The bar's whole text row ("Lv.60", "current/max", "X n"), from left of the 16:9 HP text to right of its "X n" and
    /// a little above and below: a 21:9 game at 2560×1080 draws a shorter bar further left and its text ~10 px higher (bosstop_2560),
    /// so the fixed areas above miss there. BossDigits.ReadBar finds the words in it.</summary>
    public static readonly PixelRect RefBossTextRow = new(590, 60, 730, 36);

    public static PixelRect BossTextRow(Viewport vp, Fit fit) => FromTop(RefBossTextRow, vp, fit);

    /// <summary>The 그림자 레이드 gimmick's number above its fill bar, where the boss bar was ("134,046,661,186": x 882–1035,
    /// y 62–82 at 1080p HUD 110, Lost Ark 2026.11.03 - 21.46.27.02.mp4 9:03). As it jumps it pops bigger about (960, 91): glyphs
    /// 16 px at y 64–80, 21 px at y 56–77 (ShadowNumberSweep, the whole 대난투), so a 1.5× pop reaches y 51; the top at 46 keeps
    /// 5 px over that (the old 56 cut it). Follows the HUD and the resolution from the top centre like the boss bar; 21:9 and
    /// other HUD sizes untested on footage (ShadowGimmickTests draws the clip's frames there). Its right edge stops short of the
    /// damage label (<see cref="RefShadowDealt"/>, x 1115): the app's own label, captured with 캡처 제외 off, failed every read in the
    /// area (2026-11-12, 체력 in ~3.5 s steps). 15 characters popped 1.5× end near x 1080.</summary>
    public static readonly PixelRect RefShadowNumber = new(760, 46, 352, 40);
    public static PixelRect ShadowNumber(Viewport vp, Fit fit) => FromTop(RefShadowNumber, vp, DaenantuFit(fit));
    /// <summary>The gimmick's fill bar under its number, inside its frame (x 638–1282, y 101–121 at 1080p HUD 110, the same video at
    /// 9:05 empty and 9:30 filling): OverlayTextWindow draws the boss's HP and lines in it (user, 2026-11-05). Follows the HUD and the
    /// resolution from the top centre like the number; 21:9 and other HUD sizes untested on footage.</summary>
    public static readonly PixelRect RefShadowBar = new(638, 101, 645, 21);
    public static PixelRect ShadowBar(Viewport vp, Fit fit) => FromTop(RefShadowBar, vp, DaenantuFit(fit));
    /// <summary>대난투's damage, easy to read ("[2,942억]"), at a fixed spot right of its number (user, 2026-11-05: fixed, never over it):
    /// past "10,000,000,000,000" popped 1.5× (18 characters ×10.7 px ×1.5 from x 960: x 1104 at 1080p HUD 110), on the number's
    /// line (y 56–86). Follows the HUD and the resolution from the top centre like the number.</summary>
    public static readonly PixelRect RefShadowDealt = new(1115, 56, 320, 30);
    public static PixelRect ShadowDealt(Viewport vp, Fit fit) => FromTop(RefShadowDealt, vp, DaenantuFit(fit));
    /// <summary>The boss's HP, easy to read ("[1조 5,392억] +(1,200억)"), at a fixed spot right of its name (user, 2026-11-05): past the
    /// longest name raids.json has ("광신의 인도자, 아르세노스", 14 characters ×13.8 px centred on x 916: x 1013 at 1080p HUD 110), on
    /// the name's line (RefBossName's rows). Follows the HUD and the resolution from the top centre like the name.</summary>
    public static readonly PixelRect RefBossHpLabel = new(1025, 32, 320, 30);
    public static PixelRect BossHpLabel(Viewport vp, Fit fit) => FromTop(RefBossHpLabel, vp, fit);
    /// <summary>About a character between the name's end and the HP label (user, 2026-11-12), in reference px.</summary>
    const double BossHpLabelGap = 12;
    /// <summary>The HP label placed after the name's red text (<paramref name="nameRight"/>, screen px; BossName.TextEnd), on the name's
    /// line: outside the name's read, wherever the name ends (boss-label-name.plan.md). Kept inside the viewport for a long name.
    /// Follows the HUD and the resolution like the name.</summary>
    public static PixelRect BossHpLabelAfter(Viewport vp, Fit fit, int nameRight)
    {
        var r = BossHpLabel(vp, fit);
        int x = nameRight + (int)Math.Round(BossHpLabelGap * Scale(vp, fit));
        return r with { X = Math.Min(x, vp.X + vp.Width - r.Width) };
    }
    public static PixelRect BossBar(Viewport vp, Fit fit) => FromTop(RefBossBar, vp, fit);
    public static PixelRect BossCount(Viewport vp, Fit fit) => FromTop(RefBossCount, vp, fit);
    public static PixelRect BossHpText(Viewport vp, Fit fit) => FromTop(RefBossHpText, vp, fit);
    public static PixelRect BossName(Viewport vp, Fit fit) => FromTop(RefBossName, vp, fit);

    /// <summary>A reference rect placed from the viewport's top centre by the HUD, moved by the 수동 조정 boss shift.</summary>
    static PixelRect FromTop(PixelRect r, Viewport vp, Fit fit)
    {
        double k = Scale(vp, fit), cx = vp.X + vp.Width / 2.0;
        return new((int)Math.Round(cx + (r.X - RefCenterX) * k) + fit.BossShift.X, (int)Math.Round(vp.Y + r.Y * k) + fit.BossShift.Y,
            (int)Math.Round(r.Width * k), (int)Math.Round(r.Height * k));
    }

    // ── 수동 조정 ─────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The skill bar as one box in reference pixels: every slot and the 초각기 banner.</summary>
    public static readonly PixelRect RefBar = new(502, 952, 1055 - 502, 1070 - 952);

    public static PixelRect BarRect(Viewport vp, Fit fit) => ToScreen(RefBar, vp, fit);

    /// <summary><paramref name="fit"/> at HUD <paramref name="hud"/>, scaled about the HUD's anchor (the game area's bottom centre):
    /// its nudge changed so the move in screen pixels (nudge × scale) stays the same.</summary>
    public static Fit Rescale(Viewport vp, Fit fit, double hud)
    {
        double ratio = Scale(vp, fit) / Scale(vp, fit with { Hud = hud });
        return fit with { Hud = hud, NudgeX = fit.NudgeX * ratio, NudgeY = fit.NudgeY * ratio };
    }

    /// <summary>The HUD % that puts the bar's left edge on screen x <paramref name="left"/>, its move in screen pixels kept.</summary>
    public static double HudForLeft(Viewport vp, Fit fit, double left)
    {
        double k = (vp.X + vp.Width / 2.0 + fit.NudgeX * Scale(vp, fit) - left) / (RefCenterX - RefBar.X);
        return k / (vp.Height / ReferenceHeight) * ReferenceHud;
    }

    // ── Loading screen ──────────────────────────────────────────────────────────────────────────────────────────────
    /// <summary>The loading screen's bar and a band of black above and below it, at 1080p in the 16:9 frame: the track runs
    /// x 55–1855, y 1030–1037 (v4, 지옥 and the 21:9 clips).</summary>
    public static readonly PixelRect RefLoadingBar = new(45, 1018, 1820, 32);

    /// <summary>The 채널 box's corner (channel-cue.plan.md): the game area's top-right 110×40 at 1080 scale, holding the box's
    /// arrow. It follows the game area and its height only: HUD 크기, the minimap size and the other in-game sizes don't move
    /// it (user, 2026-11-14).</summary>
    public static PixelRect ChannelCorner(Viewport vp)
    {
        double s = vp.Height / ReferenceHeight;
        int w = (int)Math.Round(110 * s);
        return new(vp.X + vp.Width - w, vp.Y, w, (int)Math.Round(40 * s));
    }

    /// <summary>The strip at the game area's left edge that holds the two tabs (blue and orange, <see cref="OutsideTabs"/>): 40×280
    /// at 1080 scale, 100 px down. The tabs sit at 138–259 in town and field and 99 px lower in 영지, so the strip covers both.
    /// It follows the game area and its height only: HUD 크기 and the other in-game sizes don't move it (the 100 % shots at 1080 to
    /// 4K and the forced 21:9 shot agree).</summary>
    public static PixelRect OutsideTabs(Viewport vp)
    {
        double s = vp.Height / ReferenceHeight;
        return new(vp.X, vp.Y + (int)Math.Round(100 * s), (int)Math.Round(40 * s), (int)Math.Round(280 * s));
    }

    /// <summary>The place name left of the channel box, top right (location-read.plan.md): 0.19×H wide and 0.032×H tall, its right
    /// edge 0.342×H left of the game area's right edge, 0.003×H down. Measured on the 1080, 1440 and 720 frames of
    /// locations-2026-12-11 (16:9 and 21:9 alike: the label is right-anchored and sized by the height, as <see cref="ChannelCorner"/>).
    /// It follows the game area and its height only: HUD 크기 and the other in-game sizes don't move it.</summary>
    public static PixelRect PlaceLabel(Viewport vp)
    {
        int w = (int)Math.Round(0.19 * vp.Height);
        return new(vp.X + vp.Width - (int)Math.Round(0.342 * vp.Height), vp.Y + (int)Math.Round(0.003 * vp.Height), w, (int)Math.Round(0.032 * vp.Height));
    }

    // ── Weapon durability icon (top-right, left of the minimap) ────────────────────────────────────────────────────
    // Measured on broken_hud80/100/110.png, 카던.png, 지옥and고장.png (3440×1440) and Other/무기 broken.jpg (1920×1080 HUD 110):
    // Sword center X sits 467.7 * (hud/100) * (H/1080) from the viewport's right edge; blade top is (0.4125*hud - 31.5)*(H/1080)
    // and height 39.2*(hud/100)*(H/1080). The pickaxe sits 15–27 px below this rect so reading this rect ignores the pickaxe.
    const double DurabilitySwordFromRight = 467.7;
    const double DurabilitySwordWidth = 18.0, DurabilitySwordHeight = 39.2;

    /// <summary>The weapon (sword) durability icon's blade area at the top right (left of the minimap), excluding the
    /// pickaxe below it. Follows the game area's resolution, aspect ratio (anchored to the right edge), and HUD 크기;
    /// buff / target UI sizes do not move it.</summary>
    public static PixelRect DurabilitySword(Viewport vp, Fit fit)
    {
        double hScale = vp.Height / ReferenceHeight;
        double s = hScale * (fit.Hud / 100.0);
        int bw = Math.Max(10, (int)Math.Round(DurabilitySwordWidth * s));
        int bh = Math.Max(12, (int)Math.Round(DurabilitySwordHeight * s));
        double cx = vp.X + vp.Width - DurabilitySwordFromRight * s;
        int x0 = Math.Max(vp.X, (int)Math.Round(cx - bw / 2.0));
        int y0 = vp.Y + Math.Max(0, (int)Math.Round((0.4125 * fit.Hud - 31.5) * hScale));
        int w = Math.Max(0, Math.Min(vp.X + vp.Width, x0 + bw) - x0);
        int h = Math.Max(0, Math.Min(vp.Y + vp.Height, y0 + bh) - y0);
        return new(x0, y0, w, h);
    }

    /// <summary>Where the loading bar is read. The loading art is 16:9 in the game area's middle (a forced 21:9 game shows it
    /// centred), so the strip follows the game area's height and centre only: not the HUD 크기 or the other in-game sizes.</summary>
    public static PixelRect LoadingBar(Viewport vp)
    {
        double s = vp.Height / ReferenceHeight, left = vp.X + vp.Width / 2.0 - ReferenceHeight * 16 / 9 / 2 * s;
        return new((int)Math.Round(left + RefLoadingBar.X * s), (int)Math.Round(vp.Y + RefLoadingBar.Y * s),
            (int)Math.Round(RefLoadingBar.Width * s), (int)Math.Round(RefLoadingBar.Height * s));
    }

    /// <summary>던전 알아보기's panel ("N막 : name", [난이도], the gates, 재시작) at 1080p from the game area's top-left.</summary>
    public static readonly PixelRect RefDungeonPanel = new(0, 25, 450, 230);

    /// <summary>The 던전 panel on screen: held to the game area's left edge, so a wider screen doesn't move it; sized by the HUD.</summary>
    public static PixelRect DungeonPanel(Viewport vp, Fit fit)
    {
        double s = Scale(vp, fit);
        return new(vp.X, vp.Y + (int)(RefDungeonPanel.Y * s), (int)(RefDungeonPanel.Width * s), (int)(RefDungeonPanel.Height * s));
    }

    // ── Game menu (ESC) ─────────────────────────────────────────────────────────────────────────────────────────────
    /// <summary>"게임 메뉴" at the top of the ESC menu, at 1080p in the 16:9 frame (reference/homework_project/goal.png: the words
    /// at x 1040–1125, y 262–280).</summary>
    public static readonly PixelRect RefMenuTitle = new(960, 250, 240, 40);

    /// <summary>The ESC menu from its title down past the portrait's "Lv.70 name" (y 676) and across the 다른 캐릭터 접속 grid and
    /// the right panel's header (x 1790), at 1080p in the 16:9 frame.</summary>
    public static readonly PixelRect RefMenuPanel = new(250, 250, 1540, 540);

    /// <summary>The portrait's item level digits ("1791.66" at x 376–432, y 704–714 on goal-tags.png), at 1080p in the 16:9 frame:
    /// centred under the portrait, so its place doesn't move with the name's length.</summary>
    public static readonly PixelRect RefMenuPortraitLevel = new(376, 704, 57, 11);

    /// <summary>A menu area on screen. The menu is drawn centred at the game area's height (like the loading screen), so it
    /// follows the game area's height and centre only: not the HUD 크기 or the other in-game sizes.</summary>
    public static PixelRect MenuArea(Viewport vp, PixelRect reference)
    {
        double s = vp.Height / ReferenceHeight, left = vp.X + vp.Width / 2.0 - ReferenceHeight * 16 / 9 / 2 * s;
        return new((int)Math.Round(left + reference.X * s), (int)Math.Round(vp.Y + reference.Y * s),
            (int)Math.Round(reference.Width * s), (int)Math.Round(reference.Height * s));
    }

    /// <summary>"잠시만 기다려주세요." with its spinner at the game area's bottom right (x 1640–1800, y 1000–1025 at 1080p):
    /// placed from that corner and the game area's height.</summary>
    public static PixelRect MenuWaiting(Viewport vp)
    {
        double s = vp.Height / ReferenceHeight;
        return new((int)Math.Round(vp.X + vp.Width - 300 * s), (int)Math.Round(vp.Y + vp.Height - 95 * s), (int)Math.Round(240 * s), (int)Math.Round(55 * s));
    }

    /// <summary>The HUD % that makes the bar <paramref name="width"/> screen pixels wide.</summary>
    public static double HudForWidth(Viewport vp, double width) => width / RefBar.Width / (vp.Height / ReferenceHeight) * ReferenceHud;
}
