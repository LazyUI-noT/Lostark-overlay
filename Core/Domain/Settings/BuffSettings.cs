namespace GaugeOverlay.Core.Domain;

/// <summary>The party buff indicators (PLAN §4 버프). Local only: never sent to the party.</summary>
public sealed class BuffSettings : IWindowPlace
{
    /// <summary>버프 막대 따로 두기: the bars leave the plate for a window of their own, placed and sized on its own
    /// (<see cref="Left"/> … <see cref="Height"/>; NaN = next to the overlay, until first placed).</summary>
    public bool Detached { get; set; } = true;
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    public double Width { get; set; } = 1.13;
    public double Height { get; set; } = 0.72;
    /// <summary>The game's 버프 크기 setting (%), usually one of <see cref="Settings.BuffSizes"/> (위치 조정's ± sets any whole %): where the buff and debuff rows sit and
    /// how big their icons are. 스킬창 맞추기 doesn't detect it; 120 is the size the reads are measured best at.</summary>
    public int Size { get; set; } = 120;
    /// <summary>버프 읽을 칸 수: how many boxes of the buff row are read, counted from its fixed right end
    /// (<see cref="Vision.Geometry.MinBuffBoxCount"/>–<see cref="Vision.Geometry.MaxIconsAny"/>). A buff further left than this is
    /// not seen; more boxes cost a little more reading, and boxes past the game's own "+N" icon read nothing.</summary>
    public int Count { get; set; } = Vision.Geometry.BuffBoxCount;
    /// <summary>The game's 버프 표시 (10–17); null = the size's most (<see cref="Vision.Geometry.Shown"/>).</summary>
    public int? Shown { get; set; }
    /// <summary>The boxes read: <see cref="Count"/> within what the row shows.</summary>
    public int ReadCount(double hud) => Math.Min(Count, Vision.Geometry.Shown(Size, Shown, hud));
    /// <summary>The buff row's (<see cref="ReadCount"/>, shown) at a HUD, from a copy of the settings now: the engine calls it with its live fit.</summary>
    public Func<double, (int Count, int Shown)> RowAt()
    {
        var (size, shown, count) = (Size, Shown, Count);
        return hud =>
        {
            int row = Vision.Geometry.Shown(size, shown, hud);
            return (Math.Min(count, row), row);
        };
    }
    /// <summary>세로: the bars stand upright side by side instead of lying flat one under another. In the fixed grid they stand
    /// left of the plate, outside it (flat: under the grid, two to a row); in their own window they fill it (flat: one to a
    /// row). A free layout keeps them where they were put.</summary>
    public bool Side { get; set; } = true;
    /// <summary>버프 막대 줄어듦: the bar drains as the buff runs out; off, it stays full while the buff is on.</summary>
    public bool Drain { get; set; } = true;
    /// <summary>비었을 때 숨기기 (user, 2026-10-13): a bar disappears while its buff isn't on; the others keep their place.</summary>
    public bool HideWhenEmpty { get; set; }
    /// <summary>버프 막대 불투명도 (user, 2026-12-17): one for all five bars, on the plate or in their own window, apart from the skill
    /// boxes' <see cref="OverlaySettings.BoxOpacity"/>; one per profile (<see cref="BuffLooks"/>). 1 in an older file.</summary>
    public double Opacity { get; set; } = 1.0;
    /// <summary>길이 in 칸 맞춤 (slot-layout.plan.md §4): one share (<see cref="BarSizes.MinLength"/>–1) of the length for every
    /// bar, on the plate and in the 따로 window. Each bar's own <see cref="BuffIndicator.Length"/> is the 자유 배치 one; both are
    /// kept, so switching brings each back.</summary>
    public double SharedLength { get; set; } = 1;
    /// <summary>The 따로 window's 자유 배치 (slot-layout.plan.md §5): each bar's cell, as <see cref="ClassProfile.Layout"/>; null
    /// until a bar is moved. Drawn only while 배치 is 자유 배치 (<see cref="ClassProfiles.BuffCells"/>); 칸 맞춤 keeps it.</summary>
    public Dictionary<Part, Cell>? Layout { get; set; }
    /// <summary>Only the indicators changed from <see cref="Default"/>; read through <see cref="Of"/>.</summary>
    public Dictionary<BuffKind, BuffIndicator> Indicators { get; set; } = [];

    /// <summary>Whether the bars stand upright: <see cref="Side"/> only counts under 따로 (<paramref name="apart"/>); on the plate
    /// (합쳐서) they lie flat and the value is kept.</summary>
    public bool Upright(bool apart) => Side && apart;

    public BuffIndicator Of(BuffKind kind) => Indicators.GetValueOrDefault(kind) ?? Default(kind);

    /// <summary>낙인 읽지 않음 (user, 2026-12-15): one for all, over 낙인's bar in every profile; the bar's 표시 is kept for the way
    /// back. False in an older file: read (<see cref="MeterSettings.BrandRead"/>).</summary>
    public bool BrandOff { get; set; }

    /// <summary>Whether <paramref name="kind"/>'s bar is one to show: 표시 on, and for 낙인 read at all.</summary>
    public bool Shows(BuffKind kind) => Of(kind).Visible && !(kind == BuffKind.낙인 && BrandOff);

    /// <summary>낙인's three choices: 켜기 = 표시, 표시 안 함 = 읽기만, 끄기 = 읽지 않음.</summary>
    public ThreeWay BrandMode() => BrandOff ? ThreeWay.끄기 : Of(BuffKind.낙인).Visible ? ThreeWay.켜기 : ThreeWay.표시안함;

    public void SetBrandMode(ThreeWay mode)
    {
        BrandOff = mode == ThreeWay.끄기;
        if (!BrandOff) Edit(BuffKind.낙인).Visible = mode == ThreeWay.켜기;
    }

    /// <summary>마지막 1초 깜빡임: whether the bar flashes in its drain direction through its last second; unset, on for
    /// 공증 and 아덴 피증.</summary>
    public bool EndFlash(BuffKind kind) => Of(kind).EndFlash ?? kind is BuffKind.공증 or BuffKind.아덴피증;

    /// <summary>자동 (user, 2026-11-12): every shown bar only in a raid; off (자동 끄기), always. One switch for all bars; the
    /// buff row is then read only in a raid too (user, 2026-11-18, Engine.StepRaidOnlyReads: 버프 적용률 counts fights only).</summary>
    public bool RaidOnly { get; set; }

    /// <summary>A bar while 자동 is on and the player isn't in a raid (RaidPresence: the in-game meter or a boss bar seen): not
    /// drawn, its place kept.</summary>
    public bool OutOfRaid(bool inDungeon) => RaidOnly && !inDungeon;

    /// <summary>자동 with a bar shown: the engine must watch where the player is, even with the overlay's meter off.</summary>
    public bool AnyInRaidOnly => RaidOnly && Enum.GetValues<BuffKind>().Any(Shows);

    /// <summary>The indicator to change, added from the default the first time.</summary>
    public BuffIndicator Edit(BuffKind kind) =>
        Indicators.TryGetValue(kind, out var i) ? i : Indicators[kind] = Default(kind);

    static BuffIndicator Default(BuffKind kind) => new()
    {
        Color = kind switch { BuffKind.공증 => "#E8262B", BuffKind.아덴피증 => "#FFE600", BuffKind.초각스피증 => "#1BA8E0", BuffKind.낙인 => "#E6E6E6", _ => DemColor },
    };

    /// <summary>뎀증's default: lavender, apart from 암수's violet (user, 2026-11-20); <see cref="OldDemColor"/> before 0.26.</summary>
    public const string DemColor = "#C8A8F0", OldDemColor = "#A04FB0";

    /// <summary>A file from before 0.26: 뎀증 still on the old default turns lavender, here and in <paramref name="looks"/>
    /// (each profile entry's); a colour the user picked stays.</summary>
    [SettingsMigration("0.26", "old damage-buff default colour to lavender", Pivot = "0.31")]
    public void MoveDemColor(IEnumerable<BuffLooks?> looks)
    {
        if (Indicators.GetValueOrDefault(BuffKind.뎀증) is { Color: OldDemColor } bar) bar.Color = DemColor;
        foreach (var look in looks)
            if (look?.Bars?.GetValueOrDefault(BuffKind.뎀증) is { Color: OldDemColor } old) look.Bars[BuffKind.뎀증] = old with { Color = DemColor };
    }
}


public sealed class BuffIndicator
{
    /// <summary>표시: 켜기 or 끄기 (자동 is <see cref="BuffSettings.RaidOnly"/>, for every bar). With every indicator off the buff
    /// row isn't read at all.</summary>
    public bool Visible { get; set; } = true;
    /// <summary>The per-bar 자동 of files before 2026-11-12, kept so an older version still finds it (its move expired at 0.29; nothing reads it).</summary>
    public bool InRaidOnly { get; set; }
    /// <summary>시간 표시: the "6s" label on the bar.</summary>
    public bool ShowLabel { get; set; } = true;
    public string Color { get; set; } = "";   // BuffSettings.Default sets it
    /// <summary>길이: share (0.1–1) of the bar's length in the layout, along which it drains (upright: its height, from
    /// the bottom; flat: its width, from the left). In a free layout, of its cell (BarSizes.Sized).</summary>
    public double Length { get; set; } = 1;
    /// <summary>두께: the layout's bar thickness × this (0.25–3).</summary>
    public double Thickness { get; set; } = 1;
    /// <summary>마지막 1초 깜빡임; null = the kind's default (<see cref="BuffSettings.EndFlash"/>).</summary>
    public bool? EndFlash { get; set; }
}
