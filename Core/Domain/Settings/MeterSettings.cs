using System.Text.Json.Serialization;

namespace GaugeOverlay.Core.Domain;

/// <summary>What a row's number is: 딜지분/찬조 %, 피해량 (억), or DPS (억).</summary>
public enum MeterValue { 지분, 피해량, DPS }

/// <summary>설정 → DPS 미터기's 표시 방식 (spec § C Display).</summary>
public enum MeterLook { 행, 세로막대, 선그래프, 한줄막대, 파티비교 }

/// <summary>The DPS graph's span: the whole 전분 record, or its last minute with older points pushed out.</summary>
public enum MeterRange { 전체, 최근1분 }

/// <summary>미터기 and 버프 적용률's switch: off, worked out without a window, or shown.</summary>
public enum ThreeWay { 끄기, 표시안함, 켜기 }

/// <summary>설정 → DPS 미터기 (spec § C): on or off, 내 피해량 보내기 (also in 파티 → 보내기·받기), what is shown and how, colours
/// (null: the 파티원 colours), the window's place, and the 전분 panel's spot per game-area size (Geometry.ViewportKey).</summary>
public sealed class MeterSettings : IWindowPlace
{
    public bool On { get; set; }
    /// <summary>내 피해량 보내기: my figures go to the party once a second (off by default); off, the party's aren't shown
    /// either (only someone who shares sees the others).</summary>
    public bool Send { get; set; }
    /// <summary>파티원 피해량 받기 (the 표시 map's 끊기 on 파티 → DPS 미터기): off, the party's figures are dropped while mine are
    /// still sent; nothing in the party messages changes.</summary>
    public bool Receive { get; set; } = true;

    /// <summary>다른 관문 파티원 (user, 2026-12-16): on (자동 제외) excludes party members fighting a different gate/difficulty/boss
    /// from the meter and combat records; off (항상 표시) keeps them with a header warning.</summary>
    public bool FilterByGate { get; set; } = true;

    /// <summary>Whether the party's figures go into the meter and the record: only someone who shares sees the others.</summary>
    public bool TakesParty => Send && Receive;
    public MeterScope Scope { get; set; } = MeterScope.파티;
    public MeterValue Value { get; set; } = MeterValue.지분;
    public MeterLook Look { get; set; } = MeterLook.선그래프;
    /// <summary>The meter window (off: the meter still reads, for 전투 기록 and 내 피해량 보내기).</summary>
    public bool Show { get; set; } = true;
    /// <summary>전투 기록: fights the meter follows are recorded.</summary>
    public bool Record { get; set; } = true;
    /// <summary>The DPS graph under the rows.</summary>
    public bool Graph { get; set; } = true;
    /// <summary>그래프 범위 as older versions read it (최근1분 for any minutes); <see cref="RangeMinutes"/> is what applies.</summary>
    public MeterRange Range { get; set; } = MeterRange.전체;
    public const int MaxRangeMinutes = 10;
    /// <summary>그래프 범위 in minutes, 1 to <see cref="MaxRangeMinutes"/>; 0 = 전체. Null in a file from before it: read from
    /// <see cref="Range"/> (최근1분 = 1). Only the graph: the rows stay the 전분's figures.</summary>
    public int? RangeMinutes { get; set; }

    /// <summary>The minutes that apply: <see cref="RangeMinutes"/>, or a file from before it read from the old range.</summary>
    [SettingsMigration("0.29", "graph range minutes from the old two-value range", Pivot = "0.31")]
    static int MinutesOf(int? minutes, MeterRange range) => minutes ?? (range == MeterRange.최근1분 ? 1 : 0);

    /// <summary>The span the graph draws (and 스킬 사용 횟수 counts over, when it follows): null = the whole record.</summary>
    [JsonIgnore]
    public TimeSpan? GraphSpan => MinutesOf(RangeMinutes, Range) is > 0 and var n ? TimeSpan.FromMinutes(Math.Min(n, MaxRangeMinutes)) : null;

    /// <summary>Sets 그래프 범위 (0 or less = 전체), and <see cref="Range"/> for older versions.</summary>
    public void SetRange(int minutes)
    {
        RangeMinutes = Math.Clamp(minutes, 0, MaxRangeMinutes);
        Range = RangeMinutes == 0 ? MeterRange.전체 : MeterRange.최근1분;
    }

    /// <summary>글자 크기 per part of the window.</summary>
    public MeterFonts Fonts { get; set; } = new();
    /// <summary>스킬 사용 횟수 counts over <see cref="Range"/>; off, always the whole fight's average.</summary>
    public bool SkillFollowsRange { get; set; } = true;
    /// <summary>The timeline's skill average leaves out 보스 타격 불가's time (its casts stay).</summary>
    public bool SkillRateExcludes { get; set; }
    /// <summary>버프 적용률: how much of my damage was dealt under 공증 / 아덴 피증 / 초각스 피증, as three bars.</summary>
    public bool BuffBars { get; set; } = true;
    /// <summary>버프 적용률's rows that are ticked (user, 2026-12-13), per profile (<see cref="ProfileShows"/>); null in a file from
    /// before them: <see cref="SettleRows"/> fills it at load.</summary>
    public List<BuffKind>? BuffRows { get; set; }

    /// <summary>Whether <paramref name="kind"/>'s row is ticked (the default: all four).</summary>
    public bool RowTicked(BuffKind kind) => BuffRows?.Contains(kind) ?? true;

    public void SetRow(BuffKind kind, bool on) =>
        BuffRows = [.. BuffLock.MeterKinds(locked: false).Where(k => k == kind ? on : RowTicked(k))];

    /// <summary>A file from before the rows opens with what it showed: 낙인's only while its bar was on
    /// (<paramref name="brandBar"/>), since nothing read it otherwise. Once set it stays: the bar no longer decides.</summary>
    internal void SettleRows(bool brandBar) =>
        BuffRows ??= [.. BuffLock.MeterKinds(locked: false).Where(k => brandBar || k != BuffKind.낙인)];

    /// <summary>Whether 낙인 is read (user, 2026-12-15: reading and showing are two switches): not under 읽지 않음
    /// (<see cref="BuffSettings.BrandOff"/>), and only where something can use it, its bar or the running meter (a fight is
    /// recorded only while the meter runs). The meter's 낙인 tick only shows or hides its row.</summary>
    public static bool BrandRead(Settings s) => !s.Buffs.BrandOff && (s.Buffs.Of(BuffKind.낙인).Visible || s.Meter.On);

    /// <summary><paramref name="plan"/> with the buff row read for 낙인 even with every bar off: its state reaches the meter and
    /// the timeline on the buff row's list.</summary>
    public static ReadPlan WithBrandRow(ReadPlan plan, Settings s) =>
        plan.BuffSize is null && BrandRead(s) ? plan with { BuffSize = s.Buffs.Size } : plan;

    /// <summary>The 서포터 · 찬조 section.</summary>
    public bool Support { get; set; } = true;
    /// <summary>The 기타 row (boss damage no shown dealer covers).</summary>
    public bool Other { get; set; } = true;
    /// <summary>파티 비교 in % (else 피해량).</summary>
    public bool CompareAsShare { get; set; } = true;
    public string? MyColor { get; set; }
    public string? DealerColor { get; set; }
    public string? SupportColor { get; set; }
    public string? OtherColor { get; set; }
    public string Background { get; set; } = "#CC101418";
    public double Opacity { get; set; } = 1.0;
    /// <summary>버프 적용률 막대 투명도: the three bars', apart from <see cref="Opacity"/> (user, 2026-11-11); in 프로필.
    /// Null in an older file: filled with <see cref="Opacity"/> at load, so the bars look as before.</summary>
    public double? BarOpacity { get; set; }
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    public double Width { get; set; } = 1.54;
    public double Height { get; set; } = 1.24;
    /// <summary>The 전분 panel's spot on screen per game-area size ("W×H").</summary>
    public Dictionary<string, PixelRect> Panels { get; set; } = [];

    /// <summary>보스 체력 인식's highest reads a second (1 / MinHpEvery).</summary>
    public const int MaxHpReads = 20;

    public const double MinHpEvery = 0.05, MaxHpEvery = 1.0, DefaultHpEvery = 0.5;

    /// <summary>보스 체력 읽기 주기 (s, user 2026-11-11): how often the boss HP text is read while the meter is on. Shorter
    /// notices a hidden bar or a kill sooner and costs a little more; 전분 itself stays once a second.</summary>
    public double HpEvery { get; set; } = DefaultHpEvery;

    /// <summary>A usable interval from whatever the file or a caller holds: in range, to the millisecond (1/N s: 보스 체력 인식
    /// is set in reads a second since 2026-12-06; an older file's 0.3 s stays 0.3 s until the slider moves).</summary>
    public static double ClampHpEvery(double seconds) =>
        double.IsFinite(seconds) ? Math.Clamp(Math.Round(seconds, 3), MinHpEvery, MaxHpEvery) : DefaultHpEvery;

    /// <summary>보스 체력 인식 as shown (user, 2026-12-06): reads a second, 1–20 (user, 2026-12-10: was 1–10), the nearest to the interval.</summary>
    public static int HpReads(double seconds) =>
        Math.Clamp((int)Math.Round(1 / ClampHpEvery(seconds), MidpointRounding.AwayFromZero), 1, MaxHpReads);

    /// <summary>The interval for <paramref name="perSecond"/> reads a second.</summary>
    public static double HpEveryOf(int perSecond) => ClampHpEvery(1.0 / Math.Clamp(perSecond, 1, MaxHpReads));

    /// <summary>버프 적용률 끄기: not on the meter nor on the timeline. Apart from <see cref="BuffBars"/>, which older versions read.</summary>
    public bool BuffShareOff { get; set; }

    public ThreeWay Mode() => !On ? ThreeWay.끄기 : Show ? ThreeWay.켜기 : ThreeWay.표시안함;

    /// <summary>끄기 keeps <see cref="Show"/>, for the way back.</summary>
    public void SetMode(ThreeWay mode)
    {
        On = mode != ThreeWay.끄기;
        if (On) Show = mode == ThreeWay.켜기;
    }

    /// <summary>What the user picked for 버프 적용률; it comes back with the meter (<see cref="BuffShare"/> is what applies).</summary>
    public ThreeWay BuffWish() => BuffShareOff ? ThreeWay.끄기 : BuffBars ? ThreeWay.켜기 : ThreeWay.표시안함;

    public void SetBuffWish(ThreeWay wish)
    {
        BuffShareOff = wish == ThreeWay.끄기;
        if (!BuffShareOff) BuffBars = wish == ThreeWay.켜기;
    }

    /// <summary>The choices the meter leaves: none past 끄기 with it off, none past 표시 안 함 without its window.</summary>
    public IReadOnlyList<ThreeWay> BuffChoices() => Mode() switch
    {
        ThreeWay.끄기 => [ThreeWay.끄기],
        ThreeWay.표시안함 => [ThreeWay.끄기, ThreeWay.표시안함],
        _ => [ThreeWay.끄기, ThreeWay.표시안함, ThreeWay.켜기],
    };

    /// <summary>버프 적용률 as it applies: 켜기 on the meter's window and the timeline, 표시안함 on the timeline only.</summary>
    public ThreeWay BuffShare() => BuffWish() is var wish && BuffChoices().Contains(wish) ? wish : BuffChoices()[^1];

    /// <summary>The look drawn: 파티 비교 needs both parties, so with 나 or 파티 it is 행.</summary>
    [JsonIgnore]
    public MeterLook ShownLook => Look == MeterLook.파티비교 && Scope is MeterScope.나 or MeterScope.파티 ? MeterLook.행 : Look;

    public const double MinOpacity = 0.1;
    public static double ClampOpacity(double v) => double.IsFinite(v) ? Math.Clamp(v, MinOpacity, 1) : 1;

    /// <summary>Load-time repairs (SettingsStore.Normalize): hand edits.</summary>
    internal void Normalize()
    {
        Panels ??= [];
        foreach (var (key, r) in Panels.ToList())
            if (r.Width <= 0 || r.Height <= 0) Panels.Remove(key);
        Opacity = ClampOpacity(Opacity);
        BarOpacity = ClampOpacity(BarOpacity ?? Opacity);
        HpEvery = ClampHpEvery(HpEvery);
        SetRange(MinutesOf(RangeMinutes, Range));
        Fonts = (Fonts ?? new()).Clamped();
    }
}
