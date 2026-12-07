namespace GaugeOverlay.Core.Domain;

/// <summary>The 코어 saved with a fight (user, 2026-12-06) and the list row's 직업각인 line. Pure.</summary>
public static class RecordCore
{
    /// <summary>"331" (해 · 달 · 별 levels) while 코어 빌드 적용 is on for the 직업각인 played, else null.</summary>
    public static string? Of(CoreChoice? choice) => choice is { Apply: true } c ? $"{c.Sun}{c.Moon}{c.Star}" : null;

    /// <summary>The list row's second line after the character: "수라의길 · 코어331 · 전투력 5,004" (the class when no 직업각인;
    /// each part only when saved).</summary>
    public static string Line(FightRecord r)
    {
        string? build = string.IsNullOrWhiteSpace(r.MySubclass) ? r.MyClassName : r.MySubclass;
        string[] parts = [.. new[]
        {
            build,
            r.Core is { Length: > 0 } core ? $"코어{core}" : null,
            r.CombatPower is { } power ? $"전투력 {MenuPower.Text(power)}" : null,
        }.OfType<string>()];
        return string.Join(" · ", parts);
    }
}
