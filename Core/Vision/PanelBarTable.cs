using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>One display style of the party panel: the game area, HUD 크기 (the panel follows it; user, 2026-11-28), the layout
/// and whether it is my panel (the other party's bars are shorter).</summary>
public sealed record PanelBarKey(int ViewWidth, int ViewHeight, int Hud, PanelLayout Layout, bool Mine);

/// <summary>A learned row of <see cref="PanelBarTable"/>: the bars' length and pitch (px) for its key. <paramref name="Confirms"/>
/// reads agreed (it counts from <see cref="PanelBarTable.Confirms"/>); <paramref name="Against"/> reads in a row said
/// <paramref name="AgainstLength"/> instead.</summary>
public sealed record PanelBarSize(PanelBarKey Key, int Length, int Pitch, int Confirms, int Against = 0, int AgainstLength = 0);

/// <summary>The party bars' length per display style (party-hp-read.plan.md). The panel read decides the bar's end by colour up
/// to its dark frame, which a bar with a dark empty part or a bright scene behind it can miss; a length learned once for the
/// display style holds wherever the panel is moved. Before a row counts the length is the measured rule: 2.04 px per HUD %
/// at a 1080-row game area (party box.mp4 1080p HUD 80 / 100 / 110: 164 / 204 / 224–226 in layouts A, B and D; party
/// 105hud.mp4 and added.mp4, 1440 rows, HUD 105 / 100: within 1 px), 1.83 on the other party's panel (bel_other, ex1_other,
/// jong_other), 0.41 on layout C's teal bars, column or row (reference/LayoutC C_80 / C_110.mp4, 1440 rows scaled to 1070:
/// 32 / 45 px at HUD 80 / 110; party box.mp4 1080p: 46 px at HUD 110 (84 s), 34 at HUD 80 (100 s), sideways 33 (122 s)). Narrow bars (the other party's only, whose HP
/// nothing uses) have no rule. Not thread-safe: the panel reader's thread.</summary>
public sealed class PanelBarTable
{
    /// <summary>Reads within <see cref="Agree"/> px that make a row count; reads in a row against a counted row that move it.</summary>
    public const int Confirms = 5, Relearn = 10, Agree = 2;

    readonly Dictionary<PanelBarKey, PanelBarSize> _rows = [];

    public PanelBarTable(IEnumerable<PanelBarSize>? rows = null)
    {
        foreach (var r in rows ?? [])
            if (r?.Key is not null && r.Length > 0) _rows[r.Key] = r;   // a hand-edited or cut settings file starts without the row
    }

    /// <summary>The counted rows (what is saved: a row still counting is relearned after a restart).</summary>
    public IReadOnlyList<PanelBarSize> Rows => [.. _rows.Values.Where(r => r.Confirms >= Confirms)];

    /// <summary>How far a read may be off <see cref="Guess"/> to count (a dark scene behind a see-through empty part closes a
    /// low bar at its HP's end: added.mp4 158 s, 133 against 151; the rule held within 1 px on every clip).</summary>
    public const double GuessTol = 0.1;

    static double? PerHud(PanelLayout layout, bool mine) => layout switch
    {
        PanelLayout.IconBarBuffs => mine ? 2.04 : 1.83,
        PanelLayout.Bar or PanelLayout.Row => 2.04,
        PanelLayout.Column or PanelLayout.IconRow => 0.41,
        _ => null,
    };

    /// <summary>The rule's length for <paramref name="key"/>, or null (no rule for its layout).</summary>
    public static int? Guess(PanelBarKey key) =>
        PerHud(key.Layout, key.Mine) is { } k && key.Hud > 0 && key.ViewHeight > 0 ? (int)Math.Round(k * key.Hud * key.ViewHeight / 1080.0) : null;

    /// <summary>The bars' length for <paramref name="key"/> (a counted row, else <see cref="Guess"/>) and their pitch (a counted
    /// row only: the rule gives none).</summary>
    public (int? Length, int? Pitch) Expected(PanelBarKey key) =>
        _rows.TryGetValue(key, out var r) && r.Confirms >= Confirms ? (r.Length, r.Pitch > 0 ? r.Pitch : null) : (Guess(key), null);

    /// <summary>Whether <paramref name="key"/> has a counted row: its length is learned, not the rule's.</summary>
    public bool Learned(PanelBarKey key) => _rows.TryGetValue(key, out var r) && r.Confirms >= Confirms;

    /// <summary>How far (px) a longest length may be off <see cref="Guess"/> to count: the native clip's is 1 px off at 55, and the
    /// wrong ones 3 bars shared there (9 and 17 px) are far off. Larger screens are not measured.</summary>
    public const int LongestTol = 2;

    /// <summary>A read of layout C whose longest bars agree to the pixel at <paramref name="length"/>
    /// (<see cref="PartyPanelReader.TealEnds"/>). <see cref="Confirms"/> equal ones in a row make a row count. After that only a
    /// longer one, as many in a row, replaces it: HP is never longer than its bar, and an equal hit on everyone makes it shorter.
    /// Reads that teach nothing don't break a row. True only when a row starts counting or moves (worth saving).</summary>
    public bool ObserveLongest(PanelBarKey key, int length, int pitch)
    {
        if (length <= 0 || Guess(key) is not { } guess || Math.Abs(length - guess) > LongestTol) return false;
        if (!_rows.TryGetValue(key, out var r) || r.Confirms < Confirms && r.Length != length)
        {
            _rows[key] = new PanelBarSize(key, length, pitch, 1);
            return false;
        }
        int measured = pitch > 0 ? pitch : r.Pitch;
        if (r.Confirms < Confirms)
        {
            _rows[key] = r with { Confirms = r.Confirms + 1, Pitch = measured };
            return r.Confirms + 1 == Confirms;
        }
        if (length <= r.Length)
        {
            _rows[key] = r with { Against = 0, Pitch = measured };
            return false;
        }
        int against = r.AgainstLength == length ? r.Against + 1 : 1;
        if (against < Confirms)
        {
            _rows[key] = r with { Against = against, AgainstLength = length };
            return false;
        }
        _rows[key] = new PanelBarSize(key, length, measured, Confirms);
        return true;
    }

    /// <summary>A read whose bars ran in colour into their dark frame at <paramref name="length"/>, the panel's bar pitch
    /// <paramref name="pitch"/> (0: not measured). A length off the rule's guess by more than <see cref="GuessTol"/> is not
    /// counted. True only when a row starts counting or moves (worth saving; the count before it is memory only).</summary>
    public bool Observe(PanelBarKey key, int length, int pitch)
    {
        if (length <= 0 || Guess(key) is { } guess && Math.Abs(length - guess) > GuessTol * guess) return false;
        if (!_rows.TryGetValue(key, out var r) || r.Confirms < Confirms && Math.Abs(r.Length - length) > Agree)
        {
            _rows[key] = new PanelBarSize(key, length, pitch, 1);
            return false;
        }
        if (Math.Abs(r.Length - length) <= Agree)
        {
            if (r.Confirms >= Confirms)
            {
                // The pitch follows the latest measured one: a wrong one (a missed slot) never sticks.
                _rows[key] = r with { Against = 0, Pitch = pitch > 0 ? pitch : r.Pitch };
                return false;
            }
            _rows[key] = r with { Confirms = r.Confirms + 1, Pitch = pitch > 0 ? pitch : r.Pitch };
            return r.Confirms + 1 == Confirms;
        }
        int against = Math.Abs(r.AgainstLength - length) <= Agree ? r.Against + 1 : 1;
        if (against < Relearn)
        {
            _rows[key] = r with { Against = against, AgainstLength = against == 1 ? length : r.AgainstLength };
            return false;
        }
        _rows[key] = new PanelBarSize(key, length, pitch, Confirms);
        return true;
    }
}
