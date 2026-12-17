namespace GaugeOverlay.Core.Domain;

/// <summary>설정 → 전투 오버레이 → 내구도: warns over the character when the top-right weapon (sword) durability icon
/// turns yellow (damaged) or red (broken, -90% dmg). Pickaxe is ignored. Profile-scoped (place, size, opacity, display
/// conditions), while <see cref="ReadsPerSecond"/> is one for all (capped by 인식 속도 상한).</summary>
public sealed class DurabilitySettings : IWindowPlace
{
    public const double MinOpacity = 0.1;
    public const double MinScale = 0.5, MaxScale = 2.0;
    public const int MinRate = 1, MaxRate = 5, DefaultRate = 1;

    /// <summary>내구도 오버레이 켜기/끄기 (on by default).</summary>
    public bool On { get; set; } = true;
    /// <summary>노랑 (손상) 표시 조건: 비전투 시 (전분 카운트 X) / 항상 표시 / 끄기.</summary>
    public DurabilityYellowMode YellowMode { get; set; } = DurabilityYellowMode.OutOfCombat;
    /// <summary>빨강 (파손) 항상 표시 (전투 중에도 즉시 표시, 피해량 -90%).</summary>
    public bool RedEnabled { get; set; } = true;
    /// <summary>불투명도 (0.2–1.0).</summary>
    public double Opacity { get; set; } = 1.0;
    /// <summary>내구도 인식 주기 (reads/s, 1–5, capped by 인식 속도 상한; one for all).</summary>
    public int ReadsPerSecond { get; set; } = DefaultRate;

    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    /// <summary>크기 배율 (0.5–2.0); Height tracks Width so the icon stays square.</summary>
    public double Width { get; set; } = 1.0;
    public double Height { get; set; } = 1.0;

    public static int ClampRate(int perSecond) => Math.Clamp(perSecond, MinRate, MaxRate);

    public TimeSpan Every(int cap) => TimeSpan.FromSeconds(1.0 / Math.Max(MinRate, FeatureRates.Capped(ClampRate(ReadsPerSecond), cap)));

    public DurabilitySettings Copy() => (DurabilitySettings)MemberwiseClone();

    public void Clamp()
    {
        if (!Enum.IsDefined(YellowMode)) YellowMode = DurabilityYellowMode.OutOfCombat;
        Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, MinOpacity, 1.0) : 1.0;
        Width = double.IsFinite(Width) ? Math.Clamp(Width, MinScale, MaxScale) : 1.0;
        Height = Width;
        ReadsPerSecond = ClampRate(ReadsPerSecond);
    }
}
