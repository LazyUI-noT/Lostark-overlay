using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The party panel read every step (party-panel.plan.md "Detection notes"). Finding the panels is the slow part
/// (colours over the whole area, shapes, the gear match: tens of ms to seconds at 4K); reading them is a few thousand
/// pixels. The tracker keeps where each panel was found and, each step, only checks that its header and bars are still
/// there (and that no bar has been added) before reading the slots; anything else (a member joined or left, the layout or
/// size changed, the panel moved or went) finds the panels afresh. Not thread-safe: one reader thread.</summary>
public sealed class PartyPanelTracker
{
    List<PartyPanelReader.PanelSpot> _spots = [];
    List<double[]> _below = [];   // per spot, per bar: the bar colour just below its end when it was found
    // The last panels a find gave, kept after a find or check that lost them (user, 2026-11-29: a red scene behind the panel,
    // 세르카's fire, is bar colour all round the bars, so neither the find nor the check holds there): while every kept panel's
    // header still stands where it was (Stands), they are read as found. A hidden HUD or a closed panel takes the header too.
    List<PartyPanelReader.PanelSpot> _kept = [];
    int _tealFewer;   // finds in a row that gave the kept layout C column with fewer bars (or none)
    const int TealHold = 3;
    List<double[]> _keptBelow = [];
    int _keptNumbers;

    /// <summary>The same panels, their headers within 3 px in place and height (the measured width drifts with the scene
    /// through its see-through end, belgardin 192–231; layout B's header is taller than A's, its bars 1.8 bar heights over): a
    /// panel can't move or lay out its bars again without its header (belgardin's red veins: bars found 4–10 px left, or at
    /// another pitch, under the same header). A find that reads more slot numbers than the kept one is taken.</summary>
    static bool SameHeaders(List<PartyPanelReader.PanelSpot> a, List<PartyPanelReader.PanelSpot> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Mine == p.Second.Mine
            && p.First.Header is { } h1 && p.Second.Header is { } h2 && Math.Abs(h1.Rect.X - h2.Rect.X) <= 3 && Math.Abs(h1.Rect.Y - h2.Rect.Y) <= 3
            && Math.Abs(h1.Rect.Height - h2.Rect.Height) <= 3);

    static bool SameCounts(List<PartyPanelReader.PanelSpot> a, List<PartyPanelReader.PanelSpot> b) =>
        a.Zip(b).All(p => p.First.Bars.Count == p.Second.Bars.Count);

    /// <summary>Bars moved a few pixels under the same header (more than 3, less than 0.8 bar heights): the left end taken
    /// from a scene through the panel's gap (belgardin: x 48–54 for 58), never a layout (A against B: 1.8 bar heights, with
    /// another header). The slot digits still read there, so this wins over a find's numbers.</summary>
    static bool Nudged(List<PartyPanelReader.PanelSpot> a, List<PartyPanelReader.PanelSpot> b) =>
        a.Zip(b).Any(p => p.First.Bars.Zip(p.Second.Bars).Any(q => Math.Abs(q.First.X0 - q.Second.X0) > 3 || Math.Abs(q.First.Y0 - q.Second.Y0) > 3))
        && a.Zip(b).All(p => p.First.Bars.Zip(p.Second.Bars).All(q => Math.Abs(q.First.X0 - q.Second.X0) < 0.8 * q.Second.H && Math.Abs(q.First.Y0 - q.Second.Y0) < 0.8 * q.Second.H));

    /// <summary>A layout C column found with bars that don't start together, where the kept one reads more slot numbers in this
    /// same picture, is put back. It has no header for <see cref="SameHeaders"/>, and a teal scene fails
    /// <see cref="TealThere"/> (1440p native.mp4, 712 s: bars 66 px wide for 56, starting at 48–52, and no number read, held to
    /// 740 s, while the kept ones read 3124). A column's bars start at one x, so such a find isn't one. Bars that grew or moved
    /// together are taken as found. Only on the kept column's slots, while its gear stands.</summary>
    void KeepReadable(PanelMask m)
    {
        for (int i = 0; i < _spots.Count; i++)
        {
            var found = _spots[i];
            if (!found.Teal || found.Layout != PanelLayout.Column || found.Bars.All(b => b.X0 == found.Bars[0].X0)) continue;
            int k = _kept.FindIndex(s => s.Teal && s.Mine == found.Mine && SameSlots(s, found));
            if (k >= 0 && Stands(m, _kept[k]) && Numbers([Read(m, _kept[k], null)]) > Numbers([Read(m, found, null)]))
                (_spots[i], _below[i]) = (_kept[k], _keptBelow[k]);
        }
    }

    /// <summary>A dead member stays in the column (the game keeps the slot, its emblem over the empty bar), but the finder misses
    /// that bar. A layout C column found on the kept column's slots takes back each kept bar it missed that shows a dead member,
    /// also when it found a slot the kept one lacked (종탑 416 s: the near search reached the top slot as member 4 died).</summary>
    void KeepDead(PanelMask m)
    {
        for (int i = 0; i < _spots.Count; i++)
        {
            var found = _spots[i];
            if (!found.Teal) continue;
            var column = _kept.FirstOrDefault(k => k.Teal && k.Mine == found.Mine && k.Layout == found.Layout
                && found.Bars.Any(f => k.Bars.Any(b => SameSlot(b, f))));
            if (column is null) continue;
            var dead = column.Bars.Where(b => !found.Bars.Any(f => SameSlot(b, f)) && IsDeadSlot(m, b)).ToList();
            if (dead.Count == 0) continue;
            _spots[i] = found with { Bars = [.. found.Bars.Concat(dead).OrderBy(b => b.Y0)] };
            _below[i] = [.. _spots[i].Bars.Select(b => Below(m, _spots[i], b))];
        }
    }

    static bool IsDeadSlot(PanelMask m, PanelBar b) =>
        PartyPanelFinder.TealEmpty(m, b) && DeadCheck.IsDead(m.Img, PartyPanelFinder.TealIcon(b), dim: true);

    static bool SameSlots(PartyPanelReader.PanelSpot a, PartyPanelReader.PanelSpot b) =>
        a.Layout == b.Layout && a.Bars.Count == b.Bars.Count
        && a.Bars.Zip(b.Bars).All(p => p.First.X0 < p.Second.X1 && p.Second.X0 < p.First.X1 && p.First.Y0 < p.Second.Y1 && p.Second.Y0 < p.First.Y1);

    /// <summary>The same panels with the same bar counts, their headers within 3 px in place and size (layout B's header is
    /// narrower than A's): a find that placed the same bars elsewhere
    /// (세르카 at 163 s: bars from the scene's edge, read as layout B with no slot number). A real layout change reads its
    /// numbers, so it is taken.</summary>
    static bool SameBars(List<PartyPanelReader.PanelSpot> a, List<PartyPanelReader.PanelSpot> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Mine == p.Second.Mine && p.First.Bars.Count == p.Second.Bars.Count
            && p.First.Header is { } h1 && p.Second.Header is { } h2 && Math.Abs(h1.Rect.X - h2.Rect.X) <= 3 && Math.Abs(h1.Rect.Y - h2.Rect.Y) <= 3
            && Math.Abs(h1.Rect.Width - h2.Rect.Width) <= 3 && Math.Abs(h1.Rect.Height - h2.Rect.Height) <= 3);

    static int Numbers(IEnumerable<PanelRead> reads) => reads.Sum(r => r.Slots.Count(s => s.Number is not null));

    /// <summary>The bars' length and pitch for a found panel's layout and side (<see cref="PanelBarTable.Expected"/> for the
    /// display style), or null: not known. A found panel whose pitch disagrees with a learned one is something else (a scene
    /// read as bars) and not taken; the length is every read's bar end (party-hp-read.plan.md).</summary>
    public Func<PanelLayout, bool, (int? Length, int? Pitch)>? Expect { get; set; }

    /// <summary>Whether <see cref="Expect"/>'s length was learned, not the rule's (<see cref="PanelBarTable.Learned"/>).</summary>
    public Func<PanelLayout, bool, bool>? Learned { get; set; }

    /// <summary>Whether the last call found the panels again (false: it only checked and read).</summary>
    public bool LastFoundAfresh { get; private set; }

    /// <summary>Why the last call searched afresh, for the log (null: it didn't): first, nothing held, check failed, rescan,
    /// incomplete, untimed, roster, or the reason given to <see cref="Reset"/>.</summary>
    public string? LastSearchWhy { get; private set; }

    string? _resetWhy;

    /// <summary>How often the panels are searched for again whatever the check says: a panel that appears later (the other
    /// party's, a header panel) is never found by checking the ones held.</summary>
    public static readonly TimeSpan Rescan = TimeSpan.FromSeconds(3);

    /// <summary><see cref="Rescan"/> while my panel's gear is found and held: only a panel that appears later is looked for
    /// (party-gear-anchor.plan.md phase 2).</summary>
    public static readonly TimeSpan AnchoredRescan = TimeSpan.FromSeconds(30);

    /// <summary>The wait before the next search when none is held, or fewer than 8-man content expects: it starts here and
    /// doubles with every search that finds nothing new, up to <see cref="BackoffCap"/>. A search that changes the panels
    /// held, or <see cref="Reset"/>, starts it over. (A full find costs tens of ms at 1080p and seconds at 4K.)</summary>
    public static readonly TimeSpan BackoffStart = TimeSpan.FromSeconds(1);

    public static readonly TimeSpan BackoffCap = TimeSpan.FromSeconds(30);

    /// <summary>The cap while 8-man content holds one panel and expects the other: it is likely to show soon (it was moved, or
    /// a member came in), so it is looked for at least this often.</summary>
    public static readonly TimeSpan MissingCap = TimeSpan.FromSeconds(5);

    /// <summary>With every panel held, search again only when the check fails, not every <see cref="Rescan"/>
    /// (support-hp.plan.md part 3: the 서포터 window reads at 5/s and trusts the frame check). A panel that shows later is then
    /// found only through a failed check or <see cref="RosterChanged"/>; missing ones in 8-man content are still looked for.</summary>
    public bool TrustHeld { get; set; }

    /// <summary>The panel's size from HUD 크기 and the game area's rows: a search tries that one size (party-gear-anchor.plan.md
    /// phase 3). Null tries every size (tests and the offline sweeps; the app runs no search without it, PartyPanelFeed).</summary>
    public PanelSize? Size { get; set; }

    /// <summary>While <see cref="Fighting"/>, at most one search per this gap, whatever asks for it (a failed check, the
    /// timed rescan, a <see cref="Reset"/> for another area, <see cref="RosterChanged"/>): a full find costs tens of ms at
    /// 1080p and seconds at 4K, and searching every step mid-fight drops frames (user, 2026-11-23). In between, the panels
    /// held are read from the check, or none (the caller keeps the last read, stale); after a <see cref="Reset"/> mid-gap
    /// nothing is held, so the read is stale until the gap ends.</summary>
    public static readonly TimeSpan FightGap = TimeSpan.FromSeconds(10);

    /// <summary>A fight is on (<see cref="FightClock.Running"/>: the fight timer counting down): searches keep
    /// <see cref="FightGap"/>. A fight's start lifts the floor once, so its first search isn't held by one just before.</summary>
    public bool Fighting
    {
        get => _fighting;
        set { if (value && !_fighting) _lastSearch = null; _fighting = value; }
    }

    /// <summary>The last call searched for nothing because <see cref="FightGap"/> held it: "not found" there is not a miss.</summary>
    public bool LastHeld { get; private set; }

    /// <summary>Why the last step gave no panel of mine, for the log (null when it gave one or nothing was asked of it): each
    /// held panel's check, or the search's result.</summary>
    public string? LastMiss { get; private set; }

    /// <summary>The held panels' checks when the last call searched because they failed, for the log (null otherwise).</summary>
    public string? LastCheck { get; private set; }

    /// <summary>A find with fewer bars taken over a kept panel under the same header, with each kept bar it left out and what
    /// showed there (bar colour, dead emblem, class icon), for the log (user 2026-12-10: members lost on 종탑 1관문, no recording).</summary>
    public string? LastFewer { get; private set; }

    /// <summary>The fight floor would hold a search at <paramref name="at"/>.</summary>
    public bool Holding(TimeSpan at) => FloorHolds(at);

    bool _fighting;

    TimeSpan? _lastFull;
    TimeSpan? _lastSearch;   // the floor's clock: Reset and RosterChanged don't clear it
    TimeSpan _wait = BackoffStart;
    string? _held;

    /// <summary>When the next timed search is due (the caller's clock), or null before the first. Only a call at or after this
    /// time searches while no panel (or too few) is held; with the panels held a search also runs when the check fails.</summary>
    public TimeSpan? NextFullFind { get; private set; }

    /// <summary>Every panel in <paramref name="area"/>, as <see cref="PartyPanelReader.Find"/> gives them, with no timed
    /// search: use the overload with the time where a panel can appear later.</summary>
    public IReadOnlyList<PanelRead> Find(Image img, PixelRect area, bool classes = true) => Step(img, area, null, All(classes), false);

    /// <summary>As above, searching afresh also every <see cref="Rescan"/>, and on the back-off (<see cref="BackoffStart"/>) while
    /// <paramref name="eightMan"/> content has fewer than the two panels. <paramref name="at"/> is the caller's clock; one
    /// that goes back searches at once.</summary>
    public IReadOnlyList<PanelRead> Find(Image img, PixelRect area, TimeSpan at, bool classes = true, bool eightMan = false) =>
        Step(img, area, at, All(classes), eightMan);

    /// <summary>As above, matching only the icons <paramref name="classes"/> asks for (PartyLock.ClassesFor); null: none.</summary>
    public IReadOnlyList<PanelRead> Find(Image img, PixelRect area, TimeSpan at, ClassAsk? classes, bool eightMan) =>
        Step(img, area, at, classes, eightMan);

    static ClassAsk? All(bool classes) => classes ? static (_, _, _) => true : null;

    bool Complete(bool eightMan) => _spots.Count > 0 && !(eightMan && _spots.Count < 2) && !_gap;

    /// <summary>A held A or B panel reads slot numbers further apart than its slots (1 and 4 with two between): the find missed
    /// members between them (hurt or dead, partypanel_ingame_test 77-465 s held 2 of 4), so it isn't complete and is searched
    /// again on the back-off; the find with more slots is kept (party-panel-red-dead.plan.md step 3).</summary>
    bool _gap;

    static bool Gapped(PartyPanelReader.PanelSpot s, PanelRead r) =>
        !s.Teal && r.Slots.Select(x => x.Number).OfType<int>().ToList() is { Count: >= 2 } n && n.Max() - n.Min() + 1 > r.Slots.Count;

    IReadOnlyList<PanelRead> Step(Image img, PixelRect area, TimeSpan? at, ClassAsk? classes, bool eightMan)
    {
        (LastFoundAfresh, LastHeld, LastMiss, LastSearchWhy, LastCheck, LastFewer) = (false, false, null, null, null, null);
        bool local = false;   // the search below covers only the panels held (their gear stands)
        bool hold = FloorHolds(at);
        if (_spots.Count > 0 && (hold || !Due(at, eightMan)))
        {
            using var near = new PanelMask(img, Region(_spots, area));
            if (_spots.Select((s, i) => Holds(near, s, _below[i])).All(ok => ok))
                return [.. _spots.Select(s =>
                {
                    var r = Read(near, s, classes);
                    Note(s, r);
                    return r;
                })];
            // In a fight no search comes for up to FightGap: a panel that still stands (its header, or layout C's gear) is read
            // where it was meanwhile, as a kept one is, not left unread (C_110.mp4: one failed check, a teal flash, left the
            // 서포터 창 stale for 10 s; 60 of 157 reads).
            // The bars first: the gear match is the costly part.
            // Each panel on its own: in 8-man content my layout C column stands beside the other party's A panel (cut-0-18m.mp4
            // 905–913 s: the A panel's check made the whole read wait 9 s, over two deaths). An A or B panel is read
            // only while its header and every bar stand (Holds, standing), so one whose member left isn't (review).
            if (hold && Standing(near, eightMan) is { Count: > 0 } standing)
            {
                if (!standing.Any(s => s.Mine)) LastMiss = "held, mine fell: " + Checks(near);
                return [.. standing.Select(s => Unread(near, s, Read(near, s, classes), eightMan))];
            }
            if (hold) { (LastHeld, LastMiss) = (true, "held, none stood: " + Checks(near)); return []; }
            // My panel's gear still matches where it was: the panel hasn't moved (party-gear-anchor.plan.md phase 2), so the search
            // covers only the panels held (Region: their bars, header and the next slot's place, so a member who joined or left is
            // found there too); a red scene through a bar or the header (세르카's fire at 91 s, 169 s) made the whole-area search
            // find the same panel. Only the headers failing, dim (a fade to a cutscene dims the whole screen, 세르카 at 116–119 s):
            // nothing is searched at all (a search there found nothing and started the back-off); the caller keeps the last read, stale.
            LastCheck = Checks(near);   // the search below follows this failed check
            if (_spots.Any(s => s.Mine && GearStands(img, s)))
            {
                if (_spots.Select((s, i) => Fails(near, s, _below[i], gear: g => GearStands(img, g))).All(f => f is null or "header")
                    && !_spots.Any(s => s.Mine && s.Header is { } h && HeaderLit(img, h.Rect)))
                {
                    (LastHeld, LastMiss, LastCheck) = (true, "held, gear stands: " + LastCheck, null);
                    return [];
                }
                (area, local) = (Region(_spots, area), true);
            }
        }
        else if (_spots.Count == 0 && _kept.Count > 0 && KeptStand(img, area, classes, eightMan) is { } back)   // the kept panels back (the HUD shown again)
            return back;
        else if (_spots.Count == 0 && at is not null && (hold || !Due(at, eightMan)))   // nothing held: wait out the back-off
        {
            (LastHeld, LastMiss) = (hold, hold ? "held, nothing kept" : "waiting out the back-off");
            return [];
        }
        LastFoundAfresh = true;
        LastSearchWhy = local ? "gear stands, searched near" : _resetWhy ?? (at is null ? "untimed" : _lastFull is null ? "first" : _spots.Count == 0 ? "nothing held"
            : !Due(at, eightMan) ? "check failed" : Complete(eightMan) ? "rescan" : "incomplete");
        _resetWhy = null;
        _lastFull = _lastSearch = at;
        using var m = new PanelMask(img, area);
        _spots = PitchChecked(PartyPanelReader.Locate(m, Size));
        _below = [.. _spots.Select(sp => sp.Bars.Select(b => Below(m, sp, b)).ToArray())];
        KeepReadable(m);
        KeepDead(m);
        KeepShown(m, eightMan);
        NoteGears(img);   // after the Keeps: a spot they give other bars is a new key, and needs its gear box
        var reads = _spots.Select(s => Read(m, s, classes)).ToList();
        int numbers = Numbers(reads);
        _foundNumbers = numbers;
        // Layout C has no header to tell a missed bar from a member gone: a find with fewer bars on the kept column's slots (or none)
        // while its gear stands is taken only when it holds for TealHold finds in a row (a scene fools one find: cut-0-18m.mp4
        // 269.5 s, 701 s, 904 s; a member who left stays gone). No test of each slot: every one a scene fooled (review).
        // Per kept column, beside any A panel (8-man content: the other party's panel is found, my column missed, cut-0-18m.mp4
        // 918–930 s). A column counts as missed only when no panel of its side was found at all (a layout switch is taken).
        var keptBefore = _kept;
        var columns = _kept.Where(s => s.Teal).ToList();
        bool fewer = columns.Count > 0 && columns.All(s => Stands(m, s))
            && columns.Any(k => !_spots.Any(s => s.Mine == k.Mine) || _spots.Any(s => s.Teal && s.Mine == k.Mine && Lesser(m, s, _kept)));
        // A dead member stays in the column (the game keeps the slot, its emblem over the empty bar; the finder misses it at the
        // column's ends, 905 s): a find missing only dead slots is never taken.
        bool onlyDead = fewer && _spots.Count > 0 && MissingDead(m, _spots, columns);
        _tealFewer = fewer && !onlyDead ? _tealFewer + 1 : 0;
        // Not short: the kept panels' own hold (a red scene, a worse find).
        if (fewer ? onlyDead || _tealFewer < TealHold
            : _kept.Count > 0 && _kept.All(s => Stands(m, s) && BarsShow(m, s))
            && (_spots.Count == 0 || _spots.Any(s => Lesser(m, s, _kept))
                || SameHeaders(_spots, _kept) && SameCounts(_spots, _kept) && (numbers < _keptNumbers || Nudged(_spots, _kept))))
        {
            // A red scene: nothing found, or a panel found worse under the same header (part of the bars, or bars placed where
            // no slot number reads: 세르카 at 163 s).
            // Only the kept columns when they are what's short: an A or B panel found beside them stays as found (review).
            if (fewer && _spots.Any(s => !s.Teal))
            {
                var both = _kept.Zip(_keptBelow).Where(k => k.First.Teal).Concat(_spots.Zip(_below).Where(f => !f.First.Teal)).ToList();
                (_spots, _below) = ([.. both.Select(x => x.First)], [.. both.Select(x => x.Second)]);
            }
            else (_spots, _below) = (_kept, _keptBelow);
            reads = [.. _spots.Select(s => Read(m, s, classes))];
        }
        else if (_kept.Zip(_keptBelow).Where(k => !k.First.Teal && !_spots.Any(f => f.Mine == k.First.Mine)
            && Stands(m, k.First) && BarsShow(m, k.First)).ToList() is { Count: > 0 } missing)
        {
            // In 8-man content one panel can be missed while the other is found or covered (belgardin 214 s, 512 s: mine missed
            // beside other; 435 s: other covered by death popup, mine still stands): restore each kept non-teal panel that still stands.
            _spots = [.. _spots, .. missing.Select(x => x.First)];
            _below = [.. _below, .. missing.Select(x => x.Second)];
            reads = [.. _spots.Select(s => Read(m, s, classes))];
            numbers = Numbers(reads);
            _foundNumbers = numbers;
            if (numbers > 0 || _keptNumbers == 0)
                (_kept, _keptBelow, _keptNumbers) = (_spots, _below, numbers);
        }
        else if (_spots.Count > 0 && (numbers > 0 || _keptNumbers == 0))
            (_kept, _keptBelow, _keptNumbers) = (_spots, _below, numbers);   // a find that reads no slot number isn't kept over one that did (B and some narrow ones read none: kept as found)
        reads = [.. _spots.Zip(reads).Select(x => Unread(m, x.First, x.Second, eightMan))];
        foreach (var (sp, r) in _spots.Zip(reads)) Note(sp, r);
        LastFewer = Fewer(m, keptBefore, _spots);
        _gap = _spots.Zip(reads).Any(x => Gapped(x.First, x.Second));
        var held = string.Join(";", _spots.Select(s => $"{s.Mine}{s.Layout}{s.Bars.Count}{s.Bars[0].X0},{s.Bars[0].Y0}"));
        var cap = eightMan && _spots.Count > 0 ? MissingCap : BackoffCap;
        _wait = held != _held ? BackoffStart : TimeSpan.FromTicks(Math.Min(_wait.Ticks * 2, cap.Ticks));
        _held = held;
        if (at is { } now) NextFullFind = now + (Complete(eightMan) ? Rescan : _wait);
        return reads;
    }

    // Every read goes through here: the length and whether it was learned always travel together.
    PanelRead Read(PanelMask m, PartyPanelReader.PanelSpot s, ClassAsk? classes) =>
        PartyPanelReader.Read(m, s, classes, Length(s), Learned?.Invoke(s.Layout, s.Mine) == true, KeepIcons ? _icons : null);

    // The icons last matched, by place: a recheck of an icon that looks as before costs no match (party-class-cost.plan.md step 2).
    readonly PartyIcons.Memory _icons = new();

    /// <summary>How many icons were matched and how many kept (the cost probe's numbers).</summary>
    internal (int Matched, int Kept) IconCounts => (_icons.Matched, _icons.Kept);

    /// <summary>False: every icon asked is matched afresh (the class-lead sweep wants each match, not the kept ones).</summary>
    internal bool KeepIcons { get; set; } = true;

    int? Length(PartyPanelReader.PanelSpot s) => Expect?.Invoke(s.Layout, s.Mine).Length;

    /// <summary>The pitch tolerance against a learned one: 8 %, at least 3 px (party box.mp4: 62–64 for one style).</summary>
    const double PitchTol = 0.08;

    /// <summary>Finds in a row whose panels all failed the pitch check; at <see cref="PitchGiveUp"/> the check stands aside (a
    /// learned pitch that is wrong must not hide the real panel for good).</summary>
    int _pitchMisses;
    const int PitchGiveUp = 3;

    List<PartyPanelReader.PanelSpot> PitchChecked(List<PartyPanelReader.PanelSpot> found)
    {
        var kept = _pitchMisses >= PitchGiveUp ? found : found.Where(PitchFits).ToList();
        _pitchMisses = found.Count > 0 && kept.Count == 0 ? _pitchMisses + 1 : 0;
        return kept;
    }

    bool PitchFits(PartyPanelReader.PanelSpot s)
    {
        if (s.Teal || s.Bars.Count < 2 || s.Layout == PanelLayout.Row || Expect?.Invoke(s.Layout, s.Mine).Pitch is not { } want) return true;
        // A slot the find missed between two (a 2-member panel, an away bar) doubles the step: any whole number of pitches.
        int pitch = s.Bars[1].Y0 - s.Bars[0].Y0, k = Math.Max(1, (int)Math.Round(pitch / (double)want));
        return Math.Abs(pitch - k * want) <= Math.Max(3, PitchTol * want) * k;
    }

    /// <summary>The fight floor holds the next search back (a clock that went back lifts it).</summary>
    bool FloorHolds(TimeSpan? at) =>
        Fighting && at is { } now && _lastSearch is { } last && now >= last && now - last < FightGap;

    bool Due(TimeSpan? at, bool eightMan)
    {
        if (at is not { } now) return false;
        if (_lastFull is not { } last || now < last || NextFullFind is not { } next) return true;
        // Every panel held and my panel's gear found: its check catches a move, a member joined or left, a HUD change (the
        // gear's place and size), so the timed search only looks for a panel that appears later (the other party's where the
        // party size is unknown), at AnchoredRescan (party-gear-anchor.plan.md phase 2; the panel rarely moves, user).
        if (Complete(eightMan)) return !TrustHeld && now >= last + (GearAnchored ? AnchoredRescan : Rescan);
        return now >= next;
    }

    /// <summary>The party's roster changed (a member joined or left): the panels may have changed, so the back-off starts over
    /// and the next timed call searches.</summary>
    public void RosterChanged()
    {
        _seen.Clear();
        (_lastFull, _wait, _held, _kept, _keptBelow, _gap, _resetWhy) = (null, BackoffStart, null, [], [], false, "roster");
    }

    /// <summary>The next image covers another area of the screen, its origin (<paramref name="dx"/>, <paramref name="dy"/>) from
    /// the last one's in the old image's terms (8-man content's area set from the saved spots, the dungeon read dropping out). The
    /// panels haven't moved on the screen, so the kept ones stay, moved into the new image (those wholly inside it), and the
    /// search falls back on them as it does in one area: a search in the new area at a bad moment (a member drained to a
    /// sliver of HP, purple scenery through 2번 파티's header) then can't lose my panel for the fight's search gap (user
    /// 2026-12-10, 벨가르딘 하드 4:29: Reset dropped them, my panel was missed and the window stayed stale 10 s). Otherwise as
    /// <see cref="Reset"/>.</summary>
    public void Moved(int dx, int dy, int width, int height, string why)
    {
        var gears = new Dictionary<PartyPanelReader.PanelSpot, PixelRect>(_gearAt);
        int numbers = _foundNumbers;
        var seen = _seen.Select(x => (Bar: new PanelBar(x.Bar.X0 + dx, x.Bar.Y0 + dy, x.Bar.X1 + dx, x.Bar.Y1 + dy), x.Slot)).ToList();
        var kept = _kept.Zip(_keptBelow).Select(k => (Was: k.First, Spot: k.First.Moved(dx, dy), Below: k.Second)).Where(k => k.Spot.Inside(width, height)).ToList();
        Reset(why);
        _seen.AddRange(seen);
        (_kept, _keptBelow) = ([.. kept.Select(k => k.Spot)], [.. kept.Select(k => k.Below)]);
        // My gear's place moves too (review): the gear-stands hold and the anchored rescan stay on for the kept panel.
        foreach (var k in kept)
            if (gears.TryGetValue(k.Was, out var g)) _gearAt[k.Spot] = new PixelRect(g.X + dx, g.Y + dy, g.Width, g.Height);
        if (kept.Count > 0) _foundNumbers = numbers;   // the slot numbers the kept panels read: GearAnchored asks for them
    }

    /// <summary>Drops the panels held; the next call searches afresh, logged as <paramref name="why"/>.</summary>
    public void Reset(string why = "reset")
    {
        _resetWhy = why;
        _spots = [];
        _icons.Clear();   // another area, layout or stay: no icon is the one last matched
        (_kept, _keptBelow, _tealFewer) = ([], [], 0);
        _seen.Clear();
        _gearAt.Clear();   // the gears noted belong to the panels dropped (review; tidy only: with no spot held none is asked)
        _foundNumbers = 0;
        _lastFull = null;
        NextFullFind = null;
        (_wait, _held, _gap) = (BackoffStart, null, false);
    }

    // Everything the read touches, measured from the bars: icons and digits left of the bar (up to 3 bar heights), crowns
    // above, buffs and the next bar below; layout C's icons above their thin bars (a bar's width).
    static PixelRect Region(List<PartyPanelReader.PanelSpot> spots, PixelRect area)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        foreach (var s in spots)
            foreach (var b in s.Bars)
            {
                // Layout C: the slot above too (a column found short at its top stays short otherwise: 종탑 0–416 s, the top slot
                // 108 px over the first bar held, 96 px of room).
                int l = s.Teal ? (int)(0.8 * b.W) : 3 * b.H, t = s.Teal ? (int)(1.6 * b.W) + Pitch(s) : 2 * b.H, r = s.Teal ? (int)(0.8 * b.W) : 2 * b.H;
                int d = s.Teal ? (int)(0.8 * b.W) + Pitch(s) : Math.Max(2 * b.H, Pitch(s) + b.H);   // the next bar's place too
                (x0, y0, x1, y1) = (Math.Min(x0, b.X0 - l), Math.Min(y0, b.Y0 - t), Math.Max(x1, b.X1 + r), Math.Max(y1, b.Y1 + d));
            }
        // The header too, with room to look past its ends: bars found short can end well before it (1440p native.mp4, 925.5 s:
        // 168 px wide for 243, the header's right end 20 px past this area).
        foreach (var r in spots.Select(s => s.Header?.Rect).OfType<PixelRect>())
        {
            int past = Math.Max(2, r.Height / 6) + 2;
            (x0, y0, x1, y1) = (Math.Min(x0, r.X - past), Math.Min(y0, r.Y), Math.Max(x1, r.Right + past), Math.Max(y1, r.Bottom));
        }
        x0 = Math.Max(x0, area.X); y0 = Math.Max(y0, area.Y);
        x1 = Math.Min(x1, area.X + area.Width); y1 = Math.Min(y1, area.Y + area.Height);
        return new PixelRect(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    // The colour just inside the left end of the rect and not just outside it: a panel moved a few pixels, made bigger or
    // laid out again keeps its middle but not its left end. (Only the left: bars end at different lengths, measured on bel_mine
    // 214 px for the median and up to 226 for one, and a header's right end carries the buttons. The strip is a sixth of the
    // height wide, one pixel off the end.)
    static bool Edges(PanelMask m, int x0, int y0, int x1, int y1, ushort flags, double inside, double outside, ushort? past = null)
    {
        int w = Math.Max(2, (y1 - y0) / 6);
        return m.Share(x0, y0, x0 + w, y1, flags) >= inside && m.Share(x0 - 1 - w, y0, x0 - 1, y1, past ?? flags) < outside;
    }

    static int Pitch(PartyPanelReader.PanelSpot s) =>
        s.Bars.Count >= 2 ? s.Bars[1].Y0 - s.Bars[0].Y0 : s.Teal ? s.Bars[0].H * 3 : (int)(3.5 * s.Bars[0].H);   // alone: the widest pitch seen

    /// <summary>A find of a kept panel (the same header, ±3 px) with fewer bars while every kept bar still shows a bar's own
    /// colours where it was, or a dead member (<see cref="PartyPanelFinder.DeadShows"/>): in a red scene the finder can take
    /// part of the bars (세르카 at 9 s: 2 of 4), and a dead slot at the end, or a hurt one below it, is lost when a bright scene
    /// shows through its bar (partypanel_ingame_test with the dead member moved to slot 4, or to 3 above a hurt one; "Dead stays
    /// dead", status/decisions/party-support.md). A member who left leaves neither; a layout change keeps the count and is taken.</summary>
    // My panel in a layout whose icon sits where DeadShows looks (B has none; Narrow's lies on the bar; the other party's wide
    // panel is placed elsewhere, review).
    static bool Emblems(PartyPanelReader.PanelSpot s) => s.Mine && s.Layout is not (PanelLayout.Bar or PanelLayout.Narrow);

    static bool Lesser(PanelMask m, PartyPanelReader.PanelSpot found, List<PartyPanelReader.PanelSpot> kept)
    {
        // Layout C has no header: a find whose bars all lie on the kept column's slots, but fewer (cut-0-18m.mp4 269.5 s and
        // 315.5 s: 2 of 4 alive members; 905 s: the two dead ones at the ends). Whether it is taken: Step's TealHold.
        if (found.Teal)
        {
            var column = kept.FirstOrDefault(k => k.Teal && k.Mine == found.Mine && k.Layout == found.Layout
                && found.Bars.All(f => k.Bars.Any(b => SameSlot(b, f))));
            return column is not null && found.Bars.Count < column.Bars.Count;
        }
        if (found.Header is not { } fh) return false;
        var same = kept.FirstOrDefault(k => k.Header is { } kh && k.Mine == found.Mine && Math.Abs(kh.Rect.X - fh.Rect.X) <= 3 && Math.Abs(kh.Rect.Y - fh.Rect.Y) <= 3);
        return same is not null && found.Bars.Count < same.Bars.Count
            && same.Bars.All(b => BarThere(m, b) || Emblems(same) && PartyPanelFinder.IconShows(m, b));   // IconShows covers DeadShows
    }

    static string? Fewer(PanelMask m, List<PartyPanelReader.PanelSpot> kept, List<PartyPanelReader.PanelSpot> taken)
    {
        List<string>? lines = null;
        foreach (var k in kept)
        {
            if (k.Teal || k.Header is not { } kh) continue;
            var f = taken.FirstOrDefault(s => s.Mine == k.Mine && s.Header is { } fh && Math.Abs(fh.Rect.X - kh.Rect.X) <= 3 && Math.Abs(fh.Rect.Y - kh.Rect.Y) <= 3);
            if (f is null || f.Bars.Count >= k.Bars.Count) continue;
            bool icons = Emblems(k);   // the dead emblem and class icon are looked for only where the icon box is (layout A, mine)
            var left = k.Bars.Select((b, i) => (b, i)).Where(x => !f.Bars.Any(fb => SameSlot(x.b, fb)))
                .Select(x => $"bar {x.i + 1} colour {(BarThere(m, x.b) ? "yes" : "no")}"
                    + (icons ? $" dead {(PartyPanelFinder.DeadShows(m, x.b) ? "yes" : "no")} icon {(PartyPanelFinder.IconShows(m, x.b) ? "yes" : "no")}" : ""));
            (lines ??= []).Add($"{(k.Mine ? "mine" : "other")} {k.Layout} {k.Bars.Count} → {f.Bars.Count}: {string.Join(", ", left)}");
        }
        return lines is null ? null : string.Join("; ", lines);
    }

    /// <summary>Half the kept panel's bars or more still show a bar's own colours: a header left on screen without its bars (a
    /// folded panel, an overlay over the bars) doesn't hold the kept panel.</summary>
    /// <summary>Every bar of the kept panels that the find didn't place (±3 px) shows a dead member: the emblem over the dark
    /// empty bar, as the slot read decides 죽음.</summary>
    /// <summary>Two layout C bars on one slot: the same left end (±3 px) and rows that overlap. A bar can be found a few rows
    /// taller or shorter (종탑 416 s: 754–760 kept, 750–761 found); the slots are a pitch apart, far more than a bar's height.</summary>
    static bool SameSlot(PanelBar a, PanelBar b) => Math.Abs(a.X0 - b.X0) <= 3 && a.Y0 <= b.Y1 && b.Y0 <= a.Y1;

    static bool MissingDead(PanelMask m, List<PartyPanelReader.PanelSpot> found, List<PartyPanelReader.PanelSpot> kept)
    {
        var placed = found.SelectMany(f => f.Bars).ToList();
        var missing = kept.SelectMany(k => k.Bars).Where(b => !placed.Any(f => SameSlot(b, f))).ToList();
        return missing.Count > 0 && missing.All(b => IsDeadSlot(m, b));
    }

    /// <summary>The held panels read while the fight floor holds the search: each one whose check passes, or a layout C column
    /// whose bars show and gear stands (C_110.mp4: a teal flash fails the check).</summary>
    List<PartyPanelReader.PanelSpot> Standing(PanelMask m, bool eightMan) =>
        [.. _spots.Where((s, i) => Holds(m, s, _below[i]) || (s.Teal ? BarsShow(m, s) && Stands(m, s) : Holds(m, s, _below[i], standing: true))
            || PartlyStands(m, s, eightMan))];

    /// <summary>Each held panel's check for the log: a layout C column's bars showing and its gear, an A or B panel's header and
    /// bars (<see cref="Holds"/>).</summary>
    string Checks(PanelMask m) => string.Join("; ", _spots.Select((s, i) => $"{(s.Mine ? "mine" : "other")} {s.Layout} "
        + (s.Teal ? $"bars {s.Bars.Count(b => TealThere(m, b))}/{s.Bars.Count} gear {(Stands(m, s) ? "ok" : "no")}"
            : $"check {Fails(m, s, _below[i], gear: g => GearStands(m.Img, g)) ?? "ok"}, standing {Fails(m, s, _below[i], standing: true, g => GearStands(m.Img, g)) ?? "ok"}")));

    static bool BarsShow(PanelMask m, PartyPanelReader.PanelSpot s) => s.Bars.Count(b => s.Teal ? TealThere(m, b) : BarThere(m, b)) * 2 >= s.Bars.Count;

    /// <summary>A teal bar still where it was and as thin: fill (any colour, or away's dim teal) at its left end's middle row, none
    /// 2 and 3 px above or below there (bars grown in place, or a teal scene round them, are not the bars kept). Both rows: a bar
    /// can be found a row short at both ends (native.mp4 940 s: 605–614 for 604–615), and 2 px alone then met its own edge row (972 s);
    /// 3 px alone passes the bar's dark frame onto a teal scene (908 s: an aurora, 0 of 4 bars).</summary>
    internal static bool TealThere(PanelMask m, PanelBar b)
    {
        const ushort fill = PanelMask.TealFill | PanelMask.DimTeal;
        int y = (b.Y0 + b.Y1) / 2, on = 0, edge = 0, all = 0;
        for (int x = b.X0 + 1; x <= b.X0 + Math.Max(4, b.H / 2) && x < b.X1; x++)
        {
            all++;
            if (m.Is(x, y, fill)) on++;
            if ((m.Is(x, b.Y0 - 2, fill) && m.Is(x, b.Y0 - 3, fill)) || (m.Is(x, b.Y1 + 1, fill) && m.Is(x, b.Y1 + 2, fill))) edge++;
        }
        // A dead or drained member's bar shows no fill at its start, only the dark empty bar (review): still the bar kept.
        return all > 0 && (on >= 0.5 * all && edge <= 0.25 * all || PartyPanelFinder.TealEmpty(m, b));
    }

    /// <summary>The bar's left end, on the rows the fill is read on, mostly HP red, shield white or lock grey (not the scene's
    /// dark red or a cleared slot).</summary>
    static bool BarThere(PanelMask m, PanelBar b)
    {
        var (y1, y2) = PartyPanelReader.FillRows(b);
        int hit = 0, all = 0;
        for (int y = y1; y <= y2; y++)
            for (int x = b.X0 + 2; x < b.X0 + Math.Max(4, b.H * 3 / 2); x++)
            {
                if (!m.In(x, y)) continue;
                all++;
                var (bl, g, r) = m.Img.Pixel(x, y);
                if ((PanelMask.Classify(r, g, bl) & (PanelMask.Red | PanelMask.Grey)) != 0 || BarFill.LockLike(m.Img, x, y)) hit++;
            }
        return all > 0 && hit >= 0.5 * all;
    }

    /// <summary>The bar starts where it did: its colour from its first columns, and not just left of them, or at least not in the
    /// dark frame's one column (cnative_500_panel, bar 4: red scenery to its left, 0.65, the frame 0.00, the bar 1.00). A panel that
    /// moved sideways has neither there (review: HP read at the old place was wrong, even 0 %).
    /// <paramref name="past"/>: the colours that count left of it (Own; the fill's by default). The frame column alone also takes
    /// bright lava left of a bar (belg_lava, 88 s: HP red itself).</summary>
    static bool LeftEnd(PanelMask m, PanelBar b, ushort fill, double need, ushort? past = null)
    {
        int w = Math.Max(2, b.H / 6);
        return Edges(m, b.X0, b.Y0, b.X1, b.Y1, fill, need, need, past)
            || m.Share(b.X0, b.Y0, b.X0 + w, b.Y1, fill) >= need && m.Share(b.X0 - 1, b.Y0, b.X0, b.Y1, past ?? fill) < need;
    }

    /// <summary>An A or B panel kept through a failed search: half its bars' left ends at least where they were. A panel that moved
    /// sideways meanwhile keeps its header's edge when that was found 4–6 px late and it moved as far (cnative_500_panel +6 px), and
    /// red scenery left of a bar can pass for its edge (there, bar 4: 0.65 inside, 0.27 just left of it; one of four). Not every
    /// bar's edge: a red scene left of a bar takes its edge (A_red_scene_keeps_the_panel_found_before_it). Not asked of layout C:
    /// it stands by its gear (Stands, CGear) and its bars by TealThere. BarsShow and this vote apart, so they may be met by
    /// different bars (red scenes). A 2-bar panel needs one edge, so one coincidence passes there.</summary>
    static bool Edged(PanelMask m, PartyPanelReader.PanelSpot s) => s.Teal || s.Bars.Count(b => LeftEnd(m, b, PanelMask.Bar, Held)) * 2 >= s.Bars.Count;

    // My panels' gear boxes as found (party-gear-anchor.plan.md phase 2), for GearStands; only the panels held or kept.
    readonly Dictionary<PartyPanelReader.PanelSpot, PixelRect> _gearAt = [];

    // A find that read no slot number may be a scene taken for the panel (1440p native.mp4 712 s: teal bars, "????"), which the
    // next timed search replaces: only one that read numbers anchors.
    /// <summary>For tests: <see cref="GearAnchored"/>.</summary>
    internal bool GearAnchoredForTest => GearAnchored;

    bool GearAnchored => _foundNumbers > 0 && _spots.Any(s => s.Mine && _gearAt.ContainsKey(s));

    int _foundNumbers;   // slot numbers the last search read

    void NoteGears(Image img)
    {
        foreach (var k in _gearAt.Keys.Where(k => !_spots.Contains(k) && !_kept.Contains(k)).ToList()) _gearAt.Remove(k);
        foreach (var s in _spots.Where(s => s.Mine && !_gearAt.ContainsKey(s)))
            if ((s.Teal ? PartyPanelReader.CGearBox(img, s.Bars, s.Layout == PanelLayout.IconRow, s.Size)
                : s.Header is { Gear: true } hd ? PartyPanelFinder.GearBox(img, hd.Rect, s.Size) : null) is { } box)
                _gearAt[s] = box;
    }

    /// <summary>My panel's gear still matches where it was found, at the size it was found (±2 px; one size, no search over
    /// sizes): the panel hasn't moved and HUD 크기 hasn't changed, since the bars' place and height follow the gear's. Dim or not:
    /// a fade dims the colours, not the shape (0.90 at 세르카 117 s). False for a panel whose gear wasn't found.</summary>
    bool GearStands(Image img, PartyPanelReader.PanelSpot s) =>
        _gearAt.TryGetValue(s, out var g)
        && PanelGlyphs.GearOfSide(img, new PixelRect(g.X - 2, g.Y - 2, g.Width + 4, g.Height + 4), g.Width).Score >= GearHolds;

    /// <summary>The gear's match to stand (PartyPanelFinder.MinGear's 0.75): 0.90–0.98 on every fixture with the gear (lit, dim,
    /// fire), 0.56–0.58 where none stands at the place (added_14, box_72_B, cnative_694_gear: GearGeometrySweep).</summary>
    const double GearHolds = 0.75;

    /// <summary>The kept panels' reads when every kept header stands (they are held again), else null.</summary>
    IReadOnlyList<PanelRead>? KeptStand(Image img, PixelRect area, ClassAsk? classes, bool eightMan)
    {
        using var near = new PanelMask(img, Region(_kept, area));
        if (!_kept.All(s => BarsShow(near, s) && Edged(near, s) && Stands(near, s))) return null;   // the bars first: the gear match costs more
        (_spots, _below) = (_kept, _keptBelow);
        return [.. _spots.Select(s => Unread(near, s, Read(near, s, classes), eightMan))];
    }

    /// <summary>The panel's header where it was found: its colour inside its left end and not just outside it, and over half of
    /// its left half (the title's letters take the rest); or, on my panel, its gear button there (세르카's fire tints the
    /// see-through green past the colour test, 0.08–0.45 of it left, while the gear still matches at 0.89–0.91). A panel
    /// without a header never stands.</summary>
    static bool Stands(PanelMask m, PartyPanelReader.PanelSpot s)
    {
        if (s.Teal) return PartyPanelReader.CGear(m, s.Bars, s.Layout == PanelLayout.IconRow, s.Size);   // layout C: no header, its gear button stands
        if (s.Header is not { } hd) return false;
        var r = hd.Rect;
        ushort flag = hd.Purple ? PanelMask.Purple : PanelMask.Green;
        return Edges(m, r.X, r.Y, r.X + r.Width, r.Y + r.Height, flag, 0.5, 0.5) && m.Share(r.X, r.Y, r.X + r.Width / 2, r.Y + r.Height, flag) >= 0.5
            || hd.Gear && HeaderLit(m.Img, r) && PartyPanelFinder.Gear(m, r, s.Size);
    }

    /// <summary>The header by its colour and its right end alone, while no search can come: found once with its start too far right
    /// (1440p native.mp4, 925.5 s: x 2626 for 2622), its own colour lies outside that start, and the other party's header has
    /// no gear to stand by. A scene of its colour goes on past its right end.</summary>
    static bool RightEnd(PanelMask m, PartyPanelReader.PanelSpot s)
    {
        if (s.Header is not { } hd) return false;
        var r = hd.Rect;
        ushort flag = hd.Purple ? PanelMask.Purple : PanelMask.Green;
        int w = Math.Max(2, r.Height / 6), end = r.X + r.Width;
        return m.Share(end - w, r.Y, end, r.Y + r.Height, flag) >= 0.5 && m.Share(end + 1, r.Y, end + 1 + w, r.Y + r.Height, flag) < 0.5
            && m.Share(r.X, r.Y, r.X + r.Width / 2, r.Y + r.Height, flag) >= 0.5;
    }

    /// <summary>The header at full strength (the median of each pixel's brightest channel 56 or more: green on 1번 or the 4-man
    /// title, red and blue on 2번's purple): a fade to a cutscene dims the whole screen (세르카 at 114–117 s: 24–32 against
    /// 84–90 lit, fire or not) while the gear's shape still matches, and the bars then read as away.</summary>
    static bool HeaderLit(Image img, PixelRect r)
    {
        var g = new List<int>();
        for (int y = r.Y + 2; y < r.Y + r.Height - 2; y += 2)
            for (int x = r.X + 2; x < r.X + r.Width - 2; x += 2)
                if (x >= 0 && y >= 0 && x < img.Width && y < img.Height && img.Pixel(x, y) is var (pb, pg, pr)) g.Add(Math.Max(pr, Math.Max(pg, pb)));
        if (g.Count == 0) return false;
        g.Sort();
        return g[g.Count / 2] >= 56;
    }

    const double BelowRise = 0.35;

    // The bar colour in the rows just past a bar's end (the buffs under a bar in layout A, text and gaps make it vary:
    // what counts is a rise from when the bar was found).
    static double Below(PanelMask m, PartyPanelReader.PanelSpot s, PanelBar b, ushort? own = null)
    {
        ushort fill = s.Teal ? (ushort)(PanelMask.TealFill | PanelMask.DimTeal | PanelMask.Grey) : own ?? Own(m, b);
        int y = b.Y1 + (s.Teal ? 0 : 1);
        return m.Share(b.X0 + b.W * 2 / 5, y, b.X1 - 1, y + (s.Teal ? 2 : 3), fill);
    }

    const double Held = 0.45;   // a bar row's share of bar colour, as PartyPanelFinder.BarColumns asks

    // The header is still its colour, every bar still bar-coloured, and no bar below the last one (a member joined).
    // standing: the panel is read on where it is while no search can come (Standing), on weaker signs. A bar counts by its left end
    // (BarThere, and the edge there: a panel that moved sideways reads wrong HP, even 0 %, at the old place: review), as lost HP is dark: under about 67 % with no shield its right part isn't bar colour (1440p native.mp4, 919 s: 57 %
    // HP, 0.32). The header by its colour or its gear (Stands): found 4–6 px too far left over scenery in its colour, its left edge
    // fails afterwards (cut-0-10m30s); or by its colour and right end (RightEnd). Every bar must still be there, with none added below.
    bool Holds(PanelMask m, PartyPanelReader.PanelSpot s, double[] below, bool standing = false) => Fails(m, s, below, standing, s => GearStands(m.Img, s)) is null;

    /// <summary>Why <see cref="Holds"/> fails, for the log (null: it holds): the header, a bar (its slot, from 1) or one added below.</summary>
    /// <paramref name="gear"/>: whether my panel's gear stands where it was (GearStands); asked only when a bar's foot rises.
    static string? Fails(PanelMask m, PartyPanelReader.PanelSpot s, double[] below, bool standing = false, Func<PartyPanelReader.PanelSpot, bool>? gear = null)
    {
        if (standing ? !Stands(m, s) && !RightEnd(m, s)
            : s.Header is { } hd && !Edges(m, hd.Rect.X, hd.Rect.Y, hd.Rect.X + hd.Rect.Width, hd.Rect.Y + hd.Rect.Height,
                hd.Purple ? PanelMask.Purple : PanelMask.Green, 0.5, 0.5)
                && !(s.Mine && HeaderLit(m.Img, hd.Rect) && gear?.Invoke(s) == true)) return "header";
        ushort fill = s.Teal ? (ushort)(PanelMask.TealFill | PanelMask.DimTeal | PanelMask.Grey) : PanelMask.Bar;
        double need = s.Teal ? 0.6 : Held;
        for (int i = 0; i < s.Bars.Count; i++)
        {
            var b = s.Bars[i];
            ushort own = s.Teal ? fill : Own(m, b);   // once per bar: BarThere reads about a bar height squared of pixels
            if (!BarStands(m, s, b, own, standing, gear)) return $"bar {i + 1}";
            // Bar colour where the bar ended: one made taller in place keeps its top left. Not while my panel's gear stands where it
            // was: a red scene under the last bar (세르카's fire at 92 s) is bar colour there, and the bars can't grow under a gear
            // that stayed (their height follows HUD 크기 with the gear's; party-gear-anchor.plan.md phase 2).
            if (Below(m, s, b, own) > below[i] + BelowRise && !(s.Mine && gear?.Invoke(s) == true)) return $"below {i + 1}";
        }
        if (s.Bars.Count >= 4 || s.Layout == PanelLayout.Row || s.Layout == PanelLayout.IconRow) return null;
        // Layout C: a bar one pitch over the top one is a slot the find missed (종탑 0–416 s: the first finds, on fade frames, missed
        // the top slot, and only a failed check searches again while the 서포터 창 reads).
        // The bar's own test at its start (as each held bar's above): a bar found short shifts its edge rows into the real bar there.
        if (s.Teal && s.Bars[0] is var top && (top.Y0 - Pitch(s), top.Y1 - Pitch(s)) is var (y0, y1) && y0 >= 0
            && m.Share(top.X0, y0, top.X0 + Math.Max(4, top.W / 4) - 1, y1, fill) >= need
            && Edges(m, top.X0, y0, top.X0 + Math.Max(4, top.W / 4), y1, fill, 0, need)) return "added above";
        var last = s.Bars[^1];
        if (s.Bars.Count < 2)   // alone: any bar-coloured band below, at any pitch
        {
            int rows = 0;
            for (int y = last.Y1; y < last.Y1 + Pitch(s); y++)
                if (m.Share(last.X0 + last.W * 2 / 5, y, last.X1 - 1, y + 1, fill) >= need) rows++;
            return rows < 0.5 * last.H ? null : "added";
        }
        int pitch = Pitch(s);
        return m.Share(last.X0 + last.W * 2 / 5, last.Y0 + pitch, last.X1 - 1, last.Y1 + pitch, s.Teal ? fill : Own(m, last)) < need ? null : "added";
    }

    /// <summary>One bar of a held panel still where it was (<see cref="Fails"/>'s test of it).</summary>
    static bool BarStands(PanelMask m, PartyPanelReader.PanelSpot s, PanelBar b, ushort own, bool standing, Func<PartyPanelReader.PanelSpot, bool>? gear)
    {
        ushort fill = s.Teal ? (ushort)(PanelMask.TealFill | PanelMask.DimTeal | PanelMask.Grey) : PanelMask.Bar;
        double need = s.Teal ? 0.6 : Held;
        // A teal bar is checked at its start only: it is the panel's longest bar's width (PartyPanelFinder.Widest), and a
        // hurt member's lost HP past the fill is drawn dark (C_110.mp4 150 s: red 10 px of 45). Its first columns can be the
        // frame's dark teal on some rows only (lc110_120: 0.29), so only the start's share and the column left of it count.
        int from = s.Teal ? b.X0 : b.X0 + b.W * 2 / 5, to = s.Teal ? b.X0 + Math.Max(4, b.W / 4) : b.X1;
        bool there = standing ? BarThere(m, b) && LeftEnd(m, b, fill, need)
            : m.Share(from, b.Y0, to - 1, b.Y1, fill) >= need
                && (s.Teal ? Edges(m, b.X0, b.Y0, to, b.Y1, fill, 0, need) : LeftEnd(m, b, fill, need, own));
        // A dead member's bar, or a hurt one whose see-through lost HP shows a dark scene, has no bar colour past its start
        // (PartyPanelFinder.Faint; partypanel_ingame_test 78-86 s): a hurt one still by its left end (a panel moved sideways),
        // a dead one by its emblem. An alive member at ~0% HP (belgardin 270–271 s bar 4, 273 s bar 3) shows an empty
        // translucent bar with no dead emblem; while my panel's gear stands, its bright gold slot digit still marks the slot.
        there = there || !s.Teal && PartyPanelFinder.Faint(m, b) && (own == PanelMask.Bar || LeftEnd(m, b, fill, need, own))
            // Bar colour gone past its start (dead, drained, or a bright scene through the lost HP, as at 20 % over sky) while my
            // panel's gear stands: icon layouts by class icon or death emblem + digit (user, 2026-12-10: the icon decides, not the
            // bar), layouts without the icon box (B, Narrow) by digit. A bar whose start is still HP red, white or grey (Own) needs
            // its left end too, so a live bar moved sideways isn't held here (HurtMemberHeldTests).
            || !s.Teal && s.Mine && (own == PanelMask.Bar || LeftEnd(m, b, fill, need, own)) && gear?.Invoke(s) == true
                && (Emblems(s) ? PartyPanelFinder.IconShows(m, b) : PanelGlyphs.ReadMark(m, PartyPanelReader.MarkBox(b)).Digit is not null);
        return there;
    }

    // One slot not readable while the panel stands (user, 2026-12-13): 8-man content, my layout A panel only; B, C, the other
    // party and 4-man content stay as they were. The header lit: a fade to a cutscene dims it, and nothing is read then.
    bool Partial(PanelMask m, PartyPanelReader.PanelSpot s, bool eightMan) =>
        eightMan && s is { Mine: true, Teal: false, Layout: PanelLayout.IconBarBuffs, Header: { } h }
        && HeaderLit(m.Img, h.Rect) && (Stands(m, s) || GearStands(m.Img, s));

    // Down only when it fails both tests: the left-end test of a held panel counts the away colour left of a bar (Own), so a dim
    // red floor alone would take a live bar for lost.
    bool Down(PanelMask m, PartyPanelReader.PanelSpot s, PanelBar b)
    {
        var own = Own(m, b);
        return !BarStands(m, s, b, own, standing: true, x => GearStands(m.Img, x)) && !BarStands(m, s, b, own, standing: false, x => GearStands(m.Img, x));
    }

    // Half the slots or more still read: with most of them lost, it is no panel to read.
    bool PartlyStands(PanelMask m, PartyPanelReader.PanelSpot s, bool eightMan) =>
        Partial(m, s, eightMan) && s.Bars.Count(b => Down(m, s, b)) is var down && down > 0 && down * 2 <= s.Bars.Count;

    // What each slot of my panel last read, by its bar: a slot not readable keeps its number, class and place.
    readonly List<(PanelBar Bar, PanelSlotRead Slot)> _seen = [];

    void Note(PartyPanelReader.PanelSpot s, PanelRead r)
    {
        if (!s.Mine || s.Teal || r.Slots.Count != s.Bars.Count) return;
        for (int i = 0; i < s.Bars.Count; i++)
        {
            if (r.Slots[i].Number is null) continue;
            var bar = s.Bars[i];
            _seen.RemoveAll(x => SameSlot(x.Bar, bar));
            _seen.Add((bar, r.Slots[i]));
        }
    }

    /// <summary>The read with no HP for each slot read before whose bar no longer stands (the caller keeps its last, dimmed),
    /// its number and class as last seen: also a bar a search placed, as a bright cover reads as an empty one. A first read is
    /// taken as found, and the death emblem and the away bar say what they are.</summary>
    PanelRead Unread(PanelMask m, PartyPanelReader.PanelSpot s, PanelRead r, bool eightMan)
    {
        if (r.Slots.Count != s.Bars.Count || !Partial(m, s, eightMan)) return r;
        return r with
        {
            Slots = [.. r.Slots.Select((slot, i) =>
            {
                var bar = s.Bars[i];
                if (slot.Dead || slot.Away || _seen.FirstOrDefault(x => SameSlot(x.Bar, bar)).Slot is not { } was || !Down(m, s, bar)) return slot;
                return slot with { Number = was.Number, Leader = was.Leader, Support = was.Support, Class = was.Class, Hp = null, Fill = null, Bar = null };
            })],
        };
    }

    /// <summary>Something of a slot's member left while its bar can't be read: its slot digit, bright or dim, or the death
    /// emblem or a class icon in its icon box. Any one of them (<see cref="PartyPanelFinder.IconShows"/> asks the digit and the
    /// icon both; a cover over the bar takes the digit with it).</summary>
    static bool SlotShows(PanelMask m, PanelBar b)
    {
        var mark = PartyPanelReader.MarkBox(b);
        if (PanelGlyphs.ReadMark(m, mark).Digit is not null
            || PartyPanelReader.BarGround(m, mark) && PanelGlyphs.ReadMark(m, mark, dim: true).Digit is not null) return true;
        int h = b.H;
        var box = new PixelRect((int)Math.Round(b.X0 - 2.1 * h), (int)Math.Round(b.Y0 - 0.73 * h), (int)Math.Round(2.1 * h), (int)Math.Round(2.1 * h));   // layout A's icon, as the slot read places it
        return DeadCheck.IsDead(m.Img, box) || PartyIcons.Read(m.Img, box).Class is not null;
    }

    /// <summary>A find of my panel with fewer slots than the kept one under the same header: each kept slot it left out stays
    /// while its bar stands, or its class icon, death emblem or digit shows (user, 2026-12-13). A member who left shows none.</summary>
    void KeepShown(PanelMask m, bool eightMan)
    {
        for (int i = 0; i < _spots.Count; i++)
        {
            var found = _spots[i];
            if (found.Header is not { } fh) continue;
            var kept = _kept.FirstOrDefault(k => k.Mine == found.Mine && k.Layout == found.Layout && k.Header is { } kh
                && Math.Abs(kh.Rect.X - fh.Rect.X) <= 3 && Math.Abs(kh.Rect.Y - fh.Rect.Y) <= 3);
            if (kept is null || !Partial(m, kept, eightMan)) continue;
            var back = kept.Bars.Where(b => !found.Bars.Any(f => SameSlot(b, f)) && (!Down(m, kept, b) || SlotShows(m, b))).ToList();
            if (back.Count == 0) continue;
            _spots[i] = found with { Bars = [.. found.Bars.Concat(back).OrderBy(b => b.Y0)] };
            _below[i] = [.. _spots[i].Bars.Select(b => Below(m, _spots[i], b))];
        }
    }

    /// <summary>The colours that count as an A or B bar past its own rect (left of it, under it, a bar added below): a live member's
    /// bar starts HP red, shield white or lock grey (BarThere), and then only those do. The dark colour of an away bar or one before
    /// entering is shared by dim red scenery: 벨가르딘's red floor, (43,15,19) in the gap left of the bars and under them (belg_veins,
    /// belgardin-party 70 s), took the panel for gone and its HP went stale for the whole floor.</summary>
    static ushort Own(PanelMask m, PanelBar b) => BarThere(m, b) ? (ushort)(PanelMask.Red | PanelMask.Grey) : PanelMask.Bar;
}
