namespace GaugeOverlay.Core.Domain;

/// <summary>설정 → DPS 미터기 → 글자 크기 (user, 2026-11-28): one size per part of the meter, in %, 100 = as designed. Text grows
/// inside the window's size; the window itself keeps its 너비 / 높이 (편집 모드). Local only: never sent to the party.</summary>
public sealed record MeterFonts
{
    public const int Min = 70, Max = 150, Step = 10, Default = 100;

    /// <summary>The timer, the boss and my share at the top.</summary>
    public int Header { get; init; } = Default;
    /// <summary>The members: names, figures, DPS, class; and the bars' and 파티 비교's labels.</summary>
    public int Rows { get; init; } = Default;
    /// <summary>The DPS graph's axis labels and line names.</summary>
    public int Graph { get; init; } = Default;
    /// <summary>버프 적용률's three bars.</summary>
    public int Buff { get; init; } = Default;
    /// <summary>The prep screen (전분 at --:--): raid · difficulty, class · 직업각인.</summary>
    public int Prep { get; init; } = Default;

    /// <summary>A size in range, on a step: what a slider or a hand edit gives.</summary>
    public static int Clamp(int percent) => Math.Clamp((int)Math.Round(percent / (double)Step, MidpointRounding.AwayFromZero) * Step, Min, Max);

    /// <summary>The factor a text size is multiplied by.</summary>
    public static double Scale(int percent) => Clamp(percent) / 100.0;

    public MeterFonts Clamped() => new() { Header = Clamp(Header), Rows = Clamp(Rows), Graph = Clamp(Graph), Buff = Clamp(Buff), Prep = Clamp(Prep) };
}
