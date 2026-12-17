using System.Text.Json.Serialization;

namespace GaugeOverlay.Core.Domain;

/// <summary>서포터 window's 표시 방식 (support-hp-display.plan.md).</summary>
public enum SupportView : byte { 막대, 상자 }
/// <summary>Which way a bar fills: → or ↑.</summary>
public enum SupportFill : byte { 가로, 세로 }
/// <summary>Members one under another, or side by side.</summary>
public enum SupportPlacement : byte { 위아래, 나란히 }
/// <summary>The class icon's side of the gauge.</summary>
public enum IconSide : byte { 왼쪽, 오른쪽, 위, 아래 }
/// <summary>Where the member number sits on the gauge: 4 corners and 4 sides.</summary>
public enum SlotSpot : byte { 왼쪽위, 위, 오른쪽위, 왼쪽, 오른쪽, 왼쪽아래, 아래, 오른쪽아래 }
/// <summary>The HP number: off, 0–100 or 0–10.</summary>
public enum HpNumber : byte { 끄기, 백, 십 }

public sealed partial class SupportHpSettings
{
    const string Green = "#3FAE55", YellowDefault = "#E6B82E", RedDefault = "#E03A32", FlashDefault = "#FF0000", Empty = "#2A2E36", Text = "#F2F0EA";
    /// <summary>Below this contrast a band disappears into the empty part (WCAG's 3:1 for marks, eased: the fill also differs in length).</summary>
    const double MinContrast = 2;
    /// <summary>Neighbouring bands closer than this (RGB distance) read as one colour at a glance.</summary>
    const double MinDistance = 70;

    public SupportView View { get; set; } = SupportView.막대;
    public SupportFill Fill { get; set; } = SupportFill.세로;
    public SupportPlacement Placement { get; set; } = SupportPlacement.나란히;
    public IconSide IconSide { get; set; } = IconSide.위;
    public SlotSpot SlotPos { get; set; } = SlotSpot.위;
    public HpNumber HpNumberBar { get; set; } = HpNumber.끄기;
    public HpNumber HpNumberBox { get; set; } = HpNumber.백;
    public string GreenColor { get; set; } = Green;
    public string YellowColor { get; set; } = YellowDefault;
    public string RedColor { get; set; } = RedDefault;
    public string FlashColor { get; set; } = FlashDefault;
    public string EmptyColor { get; set; } = Empty;
    public string TextColor { get; set; } = Text;
    /// <summary>체력 창 불투명도 (user, 2026-12-17): one for all, like the window's place and look; 1 in an older file.</summary>
    public double Opacity { get; set; } = 1.0;

    /// <summary>How far the member number sticks out past its gauge's edge, per unit of its size: the renderer centres it
    /// 0.25 of its radius (0.62 × size) inside the edge, so 0.75 × 0.62 of the size is outside.</summary>
    public const double BadgeOverhang = 0.62 * 0.75;
    /// <summary>The smallest a number shrinks to before it moves in instead (smaller is hard to read at a glance).</summary>
    public const double BadgeMinShrink = 0.6;

    /// <summary>The member number's size and how far to move it in (DIPs) so the part outside its gauge fits within
    /// <paramref name="gap"/>, keeping it off the next member (간격, user 2026-11-26): it shrinks first, down to
    /// <see cref="BadgeMinShrink"/>, then moves in by what still sticks out.</summary>
    public static (double Size, double Inward) BadgeFit(double size, double gap)
    {
        gap = Math.Max(0, gap);
        if (size * BadgeOverhang <= gap) return (size, 0);
        double fit = Math.Max(size * BadgeMinShrink, gap / BadgeOverhang);
        return (fit, Math.Max(0, fit * BadgeOverhang - gap));
    }

    /// <summary>How far a low member's number moves off its fill (0.8 of its radius, 0.62 × size): toward the next member only
    /// as far as the 간격 still has room after <see cref="BadgeFit"/>.</summary>
    public static double LowShift(double size, double inward, double gap, bool towardNeighbour)
    {
        double shift = size * 0.62 * 0.8;
        return towardNeighbour ? Math.Min(shift, Math.Max(0, Math.Max(0, gap) - (size * BadgeOverhang - inward))) : shift;
    }

    /// <summary>The HP number mode of the view in use.</summary>
    [JsonIgnore] public HpNumber HpNumberNow => View == SupportView.상자 ? HpNumberBox : HpNumberBar;

    /// <summary>The HP number drawn on a member: HP of the cap rounded up, at least 1 while alive; none when off, dead or away.</summary>
    public static int? HpText(SupportBar bar, HpNumber mode)
    {
        if (mode == HpNumber.끄기 || bar.Dead || bar.Away) return null;
        int scale = mode == HpNumber.백 ? 100 : 10;
        double v = Math.Round(Math.Clamp(bar.Hp, 0, 1) * scale, 6);   // 0.82 * 100 is 82.00000000000001
        return Math.Max(1, (int)Math.Ceiling(v));
    }

    /// <summary>Sets one threshold (0–100) and pushes the others so 노랑 ≥ 빨강 ≥ 깜빡임 holds. <see cref="Band"/> still reads
    /// any order, for hand-edited files.</summary>
    public void SetThreshold(HpBand which, int value)
    {
        value = Math.Clamp(value, 0, 100);
        switch (which)
        {
            case HpBand.Yellow: Yellow = value; Red = Math.Min(Red, value); Flash = Math.Min(Flash, Red); break;
            case HpBand.Red: Red = value; Yellow = Math.Max(Yellow, value); Flash = Math.Min(Flash, value); break;
            case HpBand.Flash: Flash = value; Red = Math.Max(Red, value); Yellow = Math.Max(Yellow, Red); break;
        }
    }

    /// <summary>A band's colour; a code that doesn't parse gives the default.</summary>
    public Rgb ColorOf(HpBand band) => band switch
    {
        HpBand.Yellow => Parse(YellowColor, YellowDefault),
        HpBand.Red => Parse(RedColor, RedDefault),
        HpBand.Flash => Parse(FlashColor, FlashDefault),
        _ => Parse(GreenColor, Green),
    };
    [JsonIgnore] public Rgb EmptyRgb => Parse(EmptyColor, Empty);
    [JsonIgnore] public Rgb TextRgb => Parse(TextColor, Text);

    /// <summary>The colour settings (by property name) that are hard to tell apart: a band too near the empty colour (both
    /// named), or two neighbouring bands too near each other.</summary>
    public IReadOnlySet<string> WeakColors()
    {
        var weak = new HashSet<string>();
        (string Name, Rgb C)[] bands = [(nameof(GreenColor), ColorOf(HpBand.Normal)), (nameof(YellowColor), ColorOf(HpBand.Yellow)),
            (nameof(RedColor), ColorOf(HpBand.Red)), (nameof(FlashColor), ColorOf(HpBand.Flash))];
        foreach (var (name, c) in bands)
            if (HexColor.Contrast(c, EmptyRgb) < MinContrast) weak.UnionWith([name, nameof(EmptyColor)]);
        for (int i = 1; i < bands.Length; i++)
            if (Distance(bands[i - 1].C, bands[i].C) < MinDistance) weak.UnionWith([bands[i - 1].Name, bands[i].Name]);
        return weak;
    }

    /// <summary>기본 색으로: every colour back to its default.</summary>
    public void ResetColors() =>
        (GreenColor, YellowColor, RedColor, FlashColor, EmptyColor, TextColor) = (Green, YellowDefault, RedDefault, FlashDefault, Empty, Text);

    static Rgb Parse(string code, string fallback) => HexColor.TryParse(code, out var c) ? c : HexColor.TryParse(fallback, out var d) ? d : default;

    static double Distance(Rgb a, Rgb b) => Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));
}
