namespace GaugeOverlay.Core.Domain;

/// <summary>A tier line's stroke on the timeline.</summary>
public enum PhaseDash { Solid, Dashed, Dotted }

/// <summary>One tier's look on the timeline (구간 비교): its colour, stroke and thickness, whether its lines show, and whether they
/// cut the fight into phases (구간 계산).</summary>
public sealed class TierLook
{
    public string Colour { get; set; } = "#e0a050";
    public PhaseDash Dash { get; set; } = PhaseDash.Solid;
    public double Width { get; set; } = 1.4;
    public bool Shown { get; set; } = true;
    public bool Cuts { get; set; } = true;

    public TierLook Clone() => (TierLook)MemberwiseClone();

    internal TierLook Normalized(TierLook fallback)
    {
        if (!PhaseLook.IsColour(Colour)) Colour = fallback.Colour;
        if (!Enum.IsDefined(Dash)) Dash = fallback.Dash;
        Width = double.IsFinite(Width) ? Math.Clamp(Width, PhaseLook.MinWidth, PhaseLook.MaxWidth) : fallback.Width;
        return this;
    }
}

/// <summary>구간 비교 (user, 2026-12-11), one per profile (<see cref="ProfileShows"/>): the switch and the look of tiers 1–3. T0 is
/// fixed and T4 is a fixed event mark that never cuts, so neither has a look here.</summary>
public sealed class PhaseLook
{
    public const double MinWidth = 0.5, MaxWidth = 3;
    public const int Tiers = 3;

    public bool On { get; set; }
    /// <summary>Tier 1, 2, 3 in that order; always three entries after <see cref="Normalize"/>.</summary>
    public TierLook[] Looks { get; set; } = Defaults();   // an array: the file's Populate mode would append to a default list

    /// <summary>T1 #e0a050 1.4 solid, T2 #8a8f99 1.0 dashed, T3 #5a5f69 1.0 dotted; all shown and cutting.</summary>
    public static TierLook[] Defaults() =>
    [
        new() { Colour = "#e0a050", Dash = PhaseDash.Solid, Width = 1.4 },
        new() { Colour = "#8a8f99", Dash = PhaseDash.Dashed, Width = 1.0 },
        new() { Colour = "#5a5f69", Dash = PhaseDash.Dotted, Width = 1.0 },
    ];

    /// <summary>Tier 1–3's look; null for T0, T4 or anything else.</summary>
    public TierLook? Of(int tier) => tier is >= 1 and <= Tiers && Looks.Length >= tier ? Looks[tier - 1] : null;

    public PhaseLook Clone() => new() { On = On, Looks = [.. Looks.Select(l => l.Clone())] };

    /// <summary>Hand edits repaired: exactly three looks, colours and widths valid. Returns this.</summary>
    public PhaseLook Normalize()
    {
        var d = Defaults();
        var looks = (Looks ?? []).Where(l => l is not null).Take(Tiers).ToList();
        for (int i = 0; i < Tiers; i++)
            if (i < looks.Count) looks[i] = looks[i].Normalized(d[i]); else looks.Add(d[i]);
        Looks = [.. looks];
        return this;
    }

    internal static bool IsColour(string? c) =>
        c is { Length: 7 or 9 } && c[0] == '#' && c.Skip(1).All(Uri.IsHexDigit);
}
