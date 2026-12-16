namespace GaugeOverlay.Core.Domain;

/// <summary>A 설정 page's sections when the page is entered (user, 2026-12-13): one whose feature is off starts folded.</summary>
public static class SectionDefault
{
    /// <summary>The page's fold state on entry. <paramref name="on"/>: the section it would open is on. <paramref name="asked"/>:
    /// that section was asked for by name (검색, a link), which opens it either way. <paramref name="foldedForOff"/>: it is folded
    /// only because it was off, so it opens again once on; a fold the user chose stays.</summary>
    public static (bool AllFolded, bool FoldedForOff) OnEntry(bool allFolded, bool foldedForOff, bool on, bool asked)
    {
        if (asked) return (false, false);
        if (foldedForOff) allFolded = false;
        return on || allFolded ? (allFolded, false) : (true, true);
    }
}
