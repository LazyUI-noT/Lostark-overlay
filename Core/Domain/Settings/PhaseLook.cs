namespace GaugeOverlay.Core.Domain;

/// <summary>A tier line's stroke on the timeline.</summary>
public enum PhaseDash { Solid, Dashed, Dotted }

/// <summary>A line's look on the timeline (구간 비교): its colour, stroke and thickness. <see cref="Shown"/> and <see cref="Cuts"/>
/// are the old per-tier switches: nothing draws or splits by them, <see cref="Data.PhaseLinesMigration"/> reads Cuts once.</summary>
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

/// <summary>구간 비교 (user, 2026-12-11), one per profile (<see cref="ProfileShows"/>): the switch, the one look of all lines and
/// the clock. Which lines split is each line's 타임라인, one for all (<see cref="GateLines"/>; user, 2026-12-14). The per-tier looks
/// and cut switches stay for an older file.</summary>
public sealed class PhaseLook
{
    public const double MinWidth = 0.5, MaxWidth = 3;
    /// <summary>The tiers with a look.</summary>
    public const int Tiers = 3;

    public bool On { get; set; }
    /// <summary>The look of every line; an older file's starts as its T1 look (<see cref="Normalize"/>).</summary>
    public TierLook LineLook { get => _line ??= Looks[0].Clone(); set => _line = value; }
    TierLook? _line;   // unset until first asked for: a file without one takes its T1 look, read after Looks
    // Old: read once by PhaseLinesMigration.
    public bool T4Cuts { get; set; }
    /// <summary>The clock starts at 0:00 in every 구간; off, it is the recorded fight time.</summary>
    public bool ClockPerPhase { get; set; }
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

    public PhaseLook Clone() => new() { On = On, LineLook = LineLook.Clone(), T4Cuts = T4Cuts, ClockPerPhase = ClockPerPhase, Looks = [.. Looks.Select(l => l.Clone())] };

    /// <summary>Hand edits repaired: exactly three old looks and the one look (T1's where a file has none), colours and widths
    /// valid. Returns this.</summary>
    public PhaseLook Normalize()
    {
        var d = Defaults();
        var looks = (Looks ?? []).Where(l => l is not null).Take(Tiers).ToList();
        for (int i = 0; i < Tiers; i++)
            if (i < looks.Count) looks[i] = looks[i].Normalized(d[i]); else looks.Add(d[i]);
        Looks = [.. looks];
        LineLook = LineLook.Normalized(d[0]);
        return this;
    }

    internal static bool IsColour(string? c) =>
        c is { Length: 7 or 9 } && c[0] == '#' && c.Skip(1).All(Uri.IsHexDigit);
}
