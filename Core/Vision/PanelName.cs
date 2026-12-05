using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>My name in my party panel's first slot (prep-character.plan.md step 2): white text on the red HP bar, past the slot
/// number or crown. The area comes from the bar the panel read found, so it follows the resolution, the ratio and HUD 크기 as
/// the panel read does. Layouts C, the icon row and the narrow panel draw no names. Pure.</summary>
public static class PanelName
{
    /// <summary>Where the number or crown ends, in bar heights from the bar's left (PartyPanelReader's number box: 0.1 + 0.75; the name starts just past it).</summary>
    const double PastMark = 0.8;
    /// <summary>The longest name (16 letters, CharacterName) is under this many bar heights; layout D's bar runs on past it.</summary>
    const double MaxWidth = 9;

    /// <summary>My panel's layouts that write names in the bar: A, B, D.</summary>
    public static bool Shows(PanelLayout layout) => layout is PanelLayout.IconBarBuffs or PanelLayout.Bar or PanelLayout.Row;

    /// <summary>The name's strip in game-area pixels (the bar's coordinates), or null: a layout without names, or no bar read.</summary>
    public static PixelRect? Area(PartyPanel? panel)
    {
        if (panel is not { Mine: [var me, ..] } || !Shows(panel.Layout) || me.Bar is not { Teal: false } b || b.H <= 0) return null;
        int top = b.Y1 - Math.Max(1, (int)Math.Round(0.06 * b.H)) - 1, left = b.X0 + (int)Math.Round(PastMark * b.H);   // PartyPanelReader.FillRows, back to the bar's top
        int width = Math.Min(b.X1 - left, (int)Math.Round(MaxWidth * b.H));
        return width < b.H ? null : new PixelRect(left, top, width, b.H + 2);
    }

    /// <summary>The 숙제 name an OCR read of <see cref="Area"/> gives: a slot digit or crown read with it is dropped, the rest
    /// cleaned and snapped (<see cref="CharacterName"/>); null unless it is a known name, so a misread never names anyone.</summary>
    public static string? Name(IReadOnlyList<string> lines, IReadOnlyCollection<string> known)
    {
        string text = string.Concat(lines.SelectMany(l => l)).TrimStart();
        text = new string([.. text.SkipWhile(c => !(c is >= '가' and <= '힣') && !char.IsAsciiLetter(c))]);
        if (CharacterName.Clean(text) is not { } read) return null;
        string snapped = CharacterName.Snap(read, known);
        return known.Contains(snapped) ? snapped : null;
    }
}
