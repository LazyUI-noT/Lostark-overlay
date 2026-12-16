namespace GaugeOverlay.Core.Domain;

/// <summary>One fight row's widths: the checkbox and margins around the text, the top line without the raid name, the name, the
/// widest part of the second line, and the buttons as they are and with ⋯. <paramref name="Own"/>: the row whose 편집 is open,
/// wider than the others, so it is measured and cut on its own.</summary>
public readonly record struct FoldRow(double Around, double Line, double Name, double Second, double Full, double Folded, bool Own = false);

/// <summary>How a row is laid out: its widest raid name (infinity: whole), and its buttons under the text.</summary>
public readonly record struct RowFit(double NameMax, bool Below = false);

/// <summary>A column of fight rows (user, 2026-12-15: the time is never cut off). When any row's text would be cut with every
/// button out, the whole column folds 편집 · 내보내기 into ⋯, so the buttons line up; still too narrow, every row's raid name is
/// cut to the same width; with no room even for "…", the buttons go under the text. Decided from the widths alone, never from how
/// the column looks now, so it can't flicker. Pure.</summary>
public static class RowFold
{
    /// <summary>The raid name's room never goes under this: enough for "…".</summary>
    public const double MinName = 16;

    /// <summary>Room left over for the layout's rounding.</summary>
    public const double Slack = 2;

    /// <summary>For a column <paramref name="room"/> wide: whether it folds, and how each row is laid out. A row under 편집
    /// (<see cref="FoldRow.Own"/>) never folds the others.</summary>
    public static (bool Fold, RowFit[] Rows) Of(double room, IReadOnlyList<FoldRow> rows)
    {
        room -= Slack;
        // The names share one column: every row is as wide as the longest.
        double name = rows.Count == 0 ? 0 : rows.Max(r => r.Name);
        bool fold = rows.Any(r => !r.Own && r.Around + Math.Max(r.Line + name, r.Second) + r.Full > room);
        double Buttons(FoldRow r) => fold ? r.Folded : r.Full;
        bool Cramped(FoldRow r) => r.Around + Math.Max(r.Line + Math.Min(name, MinName), r.Second) + Buttons(r) > room;
        bool below = rows.Any(r => !r.Own && Cramped(r));
        double Spare(FoldRow r, bool under) => room - r.Around - r.Line - (under ? 0 : Buttons(r));
        double Cap(double spare) => spare >= name ? double.PositiveInfinity : Math.Max(MinName, spare);
        var shared = new RowFit(Cap(rows.Where(r => !r.Own).Select(r => Spare(r, below)).DefaultIfEmpty(double.PositiveInfinity).Min()), below);
        // The edited row is cut no less than the column, unless its buttons are under the text.
        RowFit Edited(FoldRow r) => Cramped(r) ? new(Cap(Spare(r, true)), true) : new(Math.Min(shared.NameMax, Cap(Spare(r, false))));
        return (fold, [.. rows.Select(r => r.Own ? Edited(r) : shared)]);
    }
}
