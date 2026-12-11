using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>One step's outcome of <see cref="PartyPanelFeed"/>.</summary>
/// <param name="Panel">The panel as locked, or the last one kept (stale) when this step read none; null before any read.</param>
/// <param name="Action">What happened to the saved spot.</param>
/// <param name="Spot">The saved spot after this step.</param>
/// <param name="FoundAfresh">The tracker searched afresh (the slow part) in this step.</param>
/// <param name="BarsLearned">The bar length table changed in this step (<see cref="PartyPanelFeed.BarSizes"/>: save it).</param>
/// <param name="Why">Why this step placed no panel (the last one kept, stale), for the log; null when it placed one.</param>
public sealed record FeedResult(PartyPanel? Panel, SpotAction Action, PanelSpot? Spot, bool FoundAfresh, bool BarsLearned = false, string? Why = null)
{
    /// <summary>Why the tracker searched afresh this step (<see cref="PartyPanelTracker.LastSearchWhy"/>), null when it didn't.</summary>
    public string? SearchWhy { get; init; }

    /// <summary>The other party's spot was saved or moved this step (<see cref="PartyPanelFeed.OtherSpot"/>: save it).</summary>
    public bool OtherSaved { get; init; }
}

/// <summary>The whole panel read for the app, minus the capture (party-order-meter.plan.md, "Panel read in App"): the timed
/// <see cref="PartyPanelTracker"/> (with <see cref="PartyLock.NeedsClasses"/>), <see cref="PartyPanelCombine"/>, the class
/// lock and the saved spot. A step with no panel keeps the last read (<see cref="PartyLock.Stale"/>), never clears it; only
/// <see cref="Reset"/> (the stay ended) does. Not thread-safe: one reader thread, and a full find can take seconds at 4K, so
/// not the capture thread.</summary>
public sealed class PartyPanelFeed(IReadOnlyDictionary<string, int> classIds, PanelSpot? saved, IEnumerable<PanelBarSize>? barSizes = null,
    PanelSpot? savedOther = null)
{
    readonly PartyPanelTracker _tracker = new();
    readonly PanelBarTable _bars = new(barSizes);
    (int W, int H, int Hud) _style;

    /// <summary>The bar length table as learned so far (<see cref="FeedResult.BarsLearned"/>).</summary>
    public IReadOnlyList<PanelBarSize> BarSizes => _bars.Rows;
    readonly PartyLock _lock = new();
    readonly PanelSpotKeeper _keeper = new(saved);
    readonly OtherSpotKeeper _other = new(savedOther);

    /// <summary>My panel where this stay last placed it (relative to the game area), for 8인 content's area when no spot is saved.</summary>
    PanelSpot? _mineNow;
    readonly FourManGuess _size = new();
    PixelRect? _lastArea;

    public PanelSpot? Spot => _keeper.Spot;

    /// <summary>The other party's panel spot (8인), saved across sessions (<see cref="FeedResult.OtherSaved"/>).</summary>
    public PanelSpot? OtherSpot => _other.Spot;

    /// <summary>Icons matched and kept from the last match so far (the cost probe's numbers).</summary>
    internal (int Matched, int Kept) IconCounts => _tracker.IconCounts;

    /// <summary><see cref="PartyPanelTracker.TrustHeld"/>: on while the 서포터 window reads.</summary>
    public bool TrustHeld { get => _tracker.TrustHeld; set => _tracker.TrustHeld = value; }

    /// <summary><see cref="PartyPanelTracker.Fighting"/>: on while a fight runs, so searches keep their gap.</summary>
    public bool Fighting { get => _tracker.Fighting; set => _tracker.Fighting = value; }

    /// <summary>The held panels' checks when the last step searched because they failed, for the log (null otherwise).</summary>
    public string? LastCheck => _tracker.LastCheck;

    /// <summary><see cref="PartyPanelTracker.LastFewer"/>: a shorter find taken over a kept panel, for the log.</summary>
    public string? LastFewer => _tracker.LastFewer;

    /// <summary>The last panel (stale or not), null since the last <see cref="Reset"/>.</summary>
    public PartyPanel? Last => _lock.Last;

    /// <summary>Whether the next step should match the class icons.</summary>
    public bool NeedsClasses(TimeSpan at) => _lock.NeedsClasses(at);

    /// <summary>The rect of the game area (relative to it) the next step should be given: the saved spot with its margin; the
    /// whole area without one, when the game area has another shape than when it was saved, or while a slow search is due. In
    /// 8-man content: my spot (saved, else where this stay placed it) and the other party's saved spot together (phase 4), the
    /// whole area while either isn't known at this HUD 크기 (<paramref name="hud"/>) or the other was missed for
    /// <see cref="PanelSpotKeeper.MissFor"/>.</summary>
    public PixelRect Area(int width, int height, bool? eightMan, TimeSpan at, bool hudVisible, double? hud = null)
    {
        var whole = new PixelRect(0, 0, width, height);
        // While the fight floor holds a search, keep the last area: another one would drop the panels held (no cheap read).
        if (_lastArea is { } last && _tracker.Holding(at) && last.X + last.Width <= width && last.Y + last.Height <= height) return last;
        if (eightMan == true)
        {
            if (_keeper.WantsFull(at, hudVisible) || hud is not { } p) return whole;
            var mine = (_keeper.Spot ?? _mineNow)?.SearchArea(width, height);
            return mine is { } a && _other.SearchArea(width, height, HudKey(p), at) is { } b ? Union(a, b) : whole;
        }
        if (_keeper.Spot is not { } spot || _keeper.WantsFull(at, hudVisible)) return whole;
        return spot.SearchArea(width, height) ?? whole;
    }

    static bool Inside(PixelRect r, PixelRect outer) =>
        r.X >= outer.X && r.Y >= outer.Y && r.X + r.Width <= outer.X + outer.Width && r.Y + r.Height <= outer.Y + outer.Height;

    static PixelRect Union(PixelRect a, PixelRect b)
    {
        int x0 = Math.Min(a.X, b.X), y0 = Math.Min(a.Y, b.Y);
        return new PixelRect(x0, y0, Math.Max(a.X + a.Width, b.X + b.Width) - x0, Math.Max(a.Y + a.Height, b.Y + b.Height) - y0);
    }

    /// <summary>Reads <paramref name="img"/>, the capture of <paramref name="area"/> (as <see cref="Area"/> gave it), at
    /// <paramref name="at"/>. <paramref name="eightMan"/>: from the dungeon read, null when unknown (then
    /// <see cref="FourManGuess"/> may take it as 4-man). <paramref name="guardian"/>:
    /// a 가디언 토벌 (the first setup saves the spot there). <paramref name="hud"/>: HUD 크기 % (the panel follows it), null when
    /// not known: then no bar length is expected or learned (party-hp-read.plan.md). size: the panel's size when the height
    /// isn't the game's rows (a test's crop); else the HUD size and the height give it.</summary>
    public FeedResult Step(Image img, PixelRect area, int width, int height, TimeSpan at, bool? eightMan, bool guardian, double? hud = null,
        PanelSize? size = null)
    {
        int h = hud is { } p ? HudKey(p) : 0;
        _style = (width, height, h);
        _tracker.Expect = h > 0 ? (layout, mine) => _bars.Expected(new PanelBarKey(width, height, h, layout, mine)) : null;
        _tracker.Learned = h > 0 ? (layout, mine) => _bars.Learned(new PanelBarKey(width, height, h, layout, mine)) : null;
        // The panel's size from HUD 크기: the search tries that one size (party-gear-anchor.plan.md phase 3). Another size (a refit)
        // drops the panels held, found at the old one. None known: no search at all (user, 2026-12-04: a wrong or missing HUD 크기
        // is the user's to fix with 자동 맞추기); the last read stays, stale, and the log says why once.
        size ??= h > 0 ? new PanelSize(h, height) : null;
        if (_tracker.Size != size)
        {
            if (_tracker.Size is not null) _tracker.Reset("size");
            _tracker.Size = size;
        }
        if (size is null) return new FeedResult(_lock.Stale(), SpotAction.None, _keeper.Spot, false, false, NoSize);
        bool full = area.Width >= width && area.Height >= height;
        // The tracker keeps its panels in the coordinates of the image it found them in: another area (8-man content known or
        // not, the dungeon read dropping out, a slow search) is another image, so it finds afresh.
        // The panels held move with the image (PartyPanelTracker.Moved): a search at a bad moment falls back on them.
        if (_lastArea is { } was && was != area)
            _tracker.Moved(was.X - area.X, was.Y - area.Y, img.Width, img.Height, full ? "area: to whole" : "area: to spot");
        else if (_lastArea is null) _tracker.Reset("first");
        _lastArea = area;
        if (_keeper.WantsFull(at, true) && full && !_tracker.Holding(at)) _tracker.Reset("slow search");   // the slow search is wanted now, not at the back-off
        var reads = _tracker.Find(img, new PixelRect(0, 0, img.Width, img.Height), at, _lock.ClassesFor(at), eightMan == true);
        bool afresh = _tracker.LastFoundAfresh;
        string? searchWhy = _tracker.LastSearchWhy;
        var placed = reads.Select(r => r with
        {
            Area = new PixelRect(r.Area.X + area.X, r.Area.Y + area.Y, r.Area.Width, r.Area.Height),
            Slots = [.. r.Slots.Select(s => s.Bar is { } b ? s with { Bar = b.Moved(area.X, area.Y) } : s)],
        }).ToList();
        PanelRead? mine = null;
        var action = _tracker.LastHeld ? SpotAction.None   // nothing was looked for: not a miss of the saved spot
            : _keeper.Observe(placed, full, width, height, true, guardian, at, out mine);
        // 4-man content has no other party: a second panel found there is something else (partypanel_ingame_test 616 s: the boss
        // debuff row's red-framed icons, a Narrow panel with no party number) and must not keep mine from being placed.
        // My header numbered (1파티, 2파티) is 8-man content's own; 4-man content titles it 파티. A 4-man dungeon read beside it is stale
        // (review: it dropped the other party in an 8-man raid until it updated), so the size is taken as not known. Another
        // panel's number alone doesn't overrule it: that may be a false find beside my 4-man title.
        if (eightMan == false && mine is { PartyKnown: true, Party: not null }) eightMan = null;
        var others = eightMan == false ? [] : placed.Where(r => !r.Mine).ToList();
        eightMan = _size.Observe(eightMan, mine, others, at);
        var panel = mine is null || others.Count > 1 ? null
            : PartyPanelCombine.Combine(mine, others.FirstOrDefault(), eightMan, classIds, at, _rosterChanged ? null : _placed, _otherSeen);
        if (panel is not null && others.Count == 1) _otherSeen = at;
        // Kept while my panel stays inside its search area: a rect a pixel off each step would change 8인 content's area, and
        // another area is a fresh search.
        if (mine is not null && (_mineNow?.SearchArea(width, height) is not { } kept || !Inside(mine.Area, kept)))
            _mineNow = new PanelSpot(mine.Area, mine.Layout, width, height);
        // The other party's spot (phase 4): not from a held step, which looked for nothing new.
        bool otherSaved = eightMan == true && !_tracker.LastHeld && _other.Observe(others, panel is not null && others.Count == 1, full, width, height, h, at, mine is not null);
        if (panel is not null) _rosterChanged = false;   // placed from its own digits: the numbering is this roster's again
        bool learned = h > 0 && reads.Aggregate(false, (any, r) => Learn(r) | any);
        if (panel is null)
        {
            string why = _tracker.LastMiss ?? (reads.Count == 0 ? "search found nothing" + (_tracker.LastCheck is { } c ? $" (after {c})" : "")
                : mine is null ? $"no panel of mine among {string.Join(", ", reads.Select(r => $"{(r.Mine ? "mine" : "other")} {r.Layout} {r.Slots.Count}"))}"
                : others.Count > 1 ? "more than one other panel" : "not placed (party or numbering)");
            return new FeedResult(_lock.Stale(), action, _keeper.Spot, afresh, learned, why) { SearchWhy = searchWhy, OtherSaved = otherSaved };
        }
        var applied = _lock.Apply(panel);
        _placed = applied;
        return new FeedResult(applied, action, _keeper.Spot, afresh, learned) { SearchWhy = searchWhy, OtherSaved = otherSaved };
    }

    /// <summary>Why no panel is read while HUD 크기 isn't known (<see cref="FeedResult.Why"/>, logged once per change).</summary>
    internal const string NoSize = "no HUD size known (no fit yet): no search";

    /// <summary>The table's HUD for a fit's HUD: the game's preset when within 2 % (a fit reads 99.6 for 100), else rounded.</summary>
    internal static int HudKey(double hud) =>
        Settings.NearestHud(hud) is var preset && Math.Abs(preset - hud) <= 2 ? preset : (int)Math.Round(hud);

    // A read whose bars ran in colour into their frame, two at least agreeing (one alone may have closed on a dark scene at its
    // HP's end): one more vote for this display style's length. The pitch only from three bars or more (two may be a slot apart).
    // Layout C's lengths already agree to the pixel (TealEnds). Sideways layouts (Row, IconRow) have no pitch.
    bool Learn(PanelRead r)
    {
        if (r.Ends is not { Count: >= 2 } ends || PartyPanelReader.Agreed(ends) is not { } length) return false;
        var rows = r.Slots.Select(s => s.Bar).OfType<HpBar>().Select(b => b.Y1).Order().ToList();
        int pitch = rows.Count >= 3 && r.Layout is not (PanelLayout.Row or PanelLayout.IconRow) ? rows.Zip(rows.Skip(1), (a, b) => b - a).Min() : 0;
        var key = new PanelBarKey(_style.W, _style.H, _style.Hud, r.Layout, r.Mine);
        return r.Layout is PanelLayout.Column or PanelLayout.IconRow ? _bars.ObserveLongest(key, length, pitch) : _bars.Observe(key, length, pitch);
    }

    /// <summary>The last panel placed (never the stale copy a refused read leaves in <see cref="PartyLock.Last"/>): its numbering
    /// settles the next unclear read (PartyPanelCombine.Combine's <c>last</c>). A refused read marking it stale made the next
    /// unclear read refused too, every other read on C_110.mp4 (the 서포터 창's fast read stops on a stale panel). A hidden HUD
    /// (<see cref="Stale"/>) or a reset drops it.</summary>
    PartyPanel? _placed;

    /// <summary>When a placed panel last had the other party's panel read beside mine (PartyPanelCombine.Combine's
    /// <c>otherSeen</c>); dropped with <see cref="_placed"/>.</summary>
    TimeSpan? _otherSeen;

    /// <summary>A member joined or left: look for the panels again at once.</summary>
    public void RosterChanged()
    {
        _tracker.RosterChanged();
        _rosterChanged = true;
    }

    /// <summary>A member joined or left since the last panel placed from its own digits: the last numbering may be another party's.</summary>
    bool _rosterChanged;

    /// <summary>A step where the panel cannot be seen (HUD hidden, loading, a cutscene): the last read, marked stale.</summary>
    public PartyPanel? Stale()
    {
        (_placed, _otherSeen) = (null, null);
        return _lock.Stale();
    }

    /// <summary>The stay ended: classes, locks, the tracker and the spot's miss clock start over (the saved spot stays).</summary>
    public void Reset()
    {
        (_placed, _otherSeen, _mineNow) = (null, null, null);
        _lastArea = null;
        _other.Reset();
        _tracker.Reset("stay");
        _lock.Reset();
        _keeper.Reset();
        _size.Reset();
    }
}
