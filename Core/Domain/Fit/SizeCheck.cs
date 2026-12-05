using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>What the app knows of a game size setting: ? not seen yet, ✓ seen at the set value, ✗ seen at another.</summary>
public enum SizeMark { Unsure, Confirmed, Wrong }

/// <summary>A clear read of a size on screen. <paramref name="Picture"/>: a hash of the area, so a frozen frame counts once.</summary>
public sealed record SizeReading(int Size, ulong Picture, TimeSpan At);

/// <summary>One size setting's evidence at its set value <paramref name="Current"/>: how many readings agreed with it lately, and the other
/// value seen instead (<paramref name="Rival"/>) in a row.</summary>
public sealed record SizeState(int Current, SizeMark Mark = SizeMark.Unsure, int Agreed = 0, int? Rival = null, int RivalReads = 0,
    TimeSpan? LastAt = null, ulong LastPicture = 0)
{
    /// <summary>The other value, once it has enough readings to take it (user, 2026-11-24: at least 10, whatever fights they came from).</summary>
    public int? Switch => RivalReads >= SizeCheck.SwitchReads ? Rival : null;
}

/// <summary>Turns size readings into a setting's mark (auto-fit.plan.md). Nothing read changes nothing: loading, a wipe and a hidden HUD
/// keep the count. Pure.</summary>
public static class SizeCheck
{
    /// <summary>Readings of the set value in a row for ✓, of one other value in a row for ✗, and to switch to it.</summary>
    public const int ConfirmReads = 2, WrongReads = 5, SwitchReads = 10;
    /// <summary>Readings closer than this are one: the same moment of the fight.</summary>
    public static readonly TimeSpan Spacing = TimeSpan.FromSeconds(3);
    /// <summary>The look's spacing once every size is settled (<see cref="SizeMarks.Settled"/>; user, 2026-12-03: the check ran every
    /// 3 s for the whole session). One reading against a size makes it unsettled, so a changed setting is followed at
    /// <see cref="Spacing"/> again from the next look.</summary>
    public static readonly TimeSpan SettledSpacing = TimeSpan.FromSeconds(30);

    /// <summary>What to capture to read the sizes this step: the skill-bar band (HUD 크기; null when it lies outside the game
    /// area), the buff row (버프 크기) and the boss debuff row (타겟 UI 버프 크기), all placed from the fit and the game area; or
    /// nothing: no fit, the HUD not up, or less than <see cref="Spacing"/> (<see cref="SettledSpacing"/> when
    /// <paramref name="settled"/>) since <paramref name="last"/>.</summary>
    public static (PixelRect? Band, PixelRect? Buffs, PixelRect? Boss) Areas(in StepView v, TimeSpan last, bool settled = false)
    {
        if (v.Fit is not { } fit || v.HudVisible != true || !StepDue.Elapsed(v.Due, last, settled ? SettledSpacing : Spacing)) return (null, null, null);
        var band = FitSolver.Band(v.Vp);
        return (band.Inside(v.Vp) ? band : null, IconRowSize.BuffArea(v.Vp, fit), IconRowSize.BossArea(v.Vp, fit));
    }

    public static SizeState Step(SizeState s, SizeReading? reading)
    {
        if (reading is not { } r || s.LastAt is { } last && (r.At - last < Spacing || r.Picture == s.LastPicture)) return s;
        var next = s with { LastAt = r.At, LastPicture = r.Picture };
        if (r.Size == s.Current)   // one clear read at the set value clears the other one
        {
            int agreed = s.Agreed + 1;
            return next with { Agreed = agreed, Rival = null, RivalReads = 0, Mark = agreed >= ConfirmReads ? SizeMark.Confirmed : s.Mark };
        }
        int reads = r.Size == s.Rival ? s.RivalReads + 1 : 1;
        return next with { Agreed = 0, Rival = r.Size, RivalReads = reads, Mark = reads >= WrongReads ? SizeMark.Wrong : s.Mark };
    }

    /// <summary>The setting changed (by the user or the app): what was seen is judged anew.</summary>
    public static SizeState At(SizeState s, int current) => s.Current == current ? s : new(current);
}
