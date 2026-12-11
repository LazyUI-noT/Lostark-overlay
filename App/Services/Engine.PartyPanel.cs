using System.Diagnostics;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>My party panel off the game screen (party-order-meter.plan.md, "Panel read in App"; party-panel.plan.md). While
/// <see cref="ReadPartyPanel"/> is on and the stay is on, the saved spot (the whole game area in 8-man content, or while a slow
/// search is due) is captured once a second with the step's other reads and handed to a pool task: the tracker's full find is
/// tens of ms at 1080p and seconds at 4K, never the capture thread's. A hidden HUD or a step that finds nothing keeps the last
/// read (stale). The stay ending resets the feed (classes, locks, tracker) at once, or when the task in flight is done.</summary>
public sealed partial class Engine
{
    static readonly TimeSpan PanelEvery = TimeSpan.FromSeconds(1);

    /// <summary>Dev (GAUGE_PANEL_ANYWHERE=1): the panel is read outside a dungeon too, so a replay of a clip with no meter or boss bar
    /// (the native clip's character window over the panel) can time the support window's false low. Never set by the app.</summary>
    static readonly bool PanelAnywhere = Environment.GetEnvironmentVariable("GAUGE_PANEL_ANYWHERE") == "1";

    volatile PartyPanelFeed? _panelFeed;
    TimeSpan _lastPanel = TimeSpan.MinValue;
    int _panelBusy, _panelResetPending, _panelWake, _panelNew, _panelGen;
    volatile PartyPanel? _partyPanel;
    readonly object _panelPublish = new();

    /// <summary>The published panel with the count of fresh reads so far, swapped as one under <c>_panelPublish</c>: the
    /// 서포터 read never pairs a new count with the panel before it (that would confirm the emblem from one read).</summary>
    sealed record PanelAt(PartyPanel? Panel, long Reads);
    volatile PanelAt _panelAt = new(null, 0);

    /// <summary>A member joined or left: the panels are looked for again at once (the tracker's back-off starts over).</summary>
    public void PartyRosterChanged() => Volatile.Write(ref _panelWake, 1);

    /// <summary>The panel as published, changed only under <c>_panelPublish</c> (the pool task's fresh read, the stale copy, a
    /// reset); false when it said the same as before, so nothing is published again.</summary>
    void PublishPanel(PartyPanel? panel, Func<PartyPanel?, PartyPanel?>? from = null, int? gen = null)
    {
        lock (_panelPublish)
        {
            if (gen is { } g && g != _panelGen) return;
            bool counted = from is null && panel is { Stale: false };   // a fresh read, even one saying the same (Engine.SupportHp.cs)
            var next = from is null ? panel : from(_partyPanel);
            bool same = PartyPanel.SameRead(next, _partyPanel);
            if (!same)
            {
                (_partyPanel, _panelNew) = (next, 1);
                if (Describe(next) is var said && said != _panelSaid) Trace.WriteLine($"[party] panel read: {_panelSaid = said}");
            }
            if (counted || !same) _panelAt = new(_partyPanel, _panelAt.Reads + (counted ? 1 : 0));
        }
    }

    string? _panelSaid;
    bool _panelEmpty;   // the last step found no panel (logged once per change)
    string? _panelMissed;   // why the last step placed no panel (logged once per change), null after a placed one

    /// <summary>The read for the log, without HP (it changes every second in a fight): party, layout, then slot:class
    /// (? unknown, + support, * leader, ~ away), my panel first.</summary>
    static string Describe(PartyPanel? p) => p is null ? "none"
        : $"party {p.MyParty?.ToString() ?? "-"} {p.Layout}{(p.Stale ? " stale" : "")} mine [{Slots(p.Mine)}] other [{Slots(p.Other)}]";

    static string Slots(IReadOnlyList<PartySlot> slots) => string.Join(' ', slots.Select(s =>
        $"{s.Number}:{s.ClassId?.ToString() ?? "?"}{(s.Support ? "+" : "")}{(s.Leader != PartyLeader.None ? "*" : "")}{(s.Away ? "~" : "")}"));

    /// <summary>The app wants the panel read (게임 순서 따르기 on, in a party). Set from the UI thread.</summary>
    public volatile bool ReadPartyPanel;

    /// <summary>The first setup saved the spot; engine pool thread. The argument is the new spot.</summary>
    public event Action<PanelSpot, SpotAction>? PanelSpotChanged;

    /// <summary>My panel cannot be told from another one: the app asks the user (a notice). Engine pool thread.</summary>
    public event Action? PanelAsk;

    /// <summary>The bar length table learned a row (engine pool thread): the rows to save.</summary>
    public event Action<IReadOnlyList<PanelBarSize>>? PanelBarsLearned;

    /// <summary>Starts the panel read afresh with the saved spot (null: not set up), the class names → <c>ClassInfo.Id</c> and
    /// the learned bar lengths.</summary>
    public void SetupPartyPanel(IReadOnlyDictionary<string, int> classIds, PanelSpot? saved, IEnumerable<PanelBarSize>? bars = null,
        PanelSpot? savedOther = null) =>
        _panelFeed = new PartyPanelFeed(classIds, saved, bars, savedOther);

    /// <summary>The other party's panel spot (8인) was saved or moved: save it (party-gear-anchor.plan.md phase 4).</summary>
    public event Action<PanelSpot>? OtherPanelSpotChanged;

    /// <summary>Eight-man content: false in a 가디언 토벌 or a gate with four players, true in another gate, null when the
    /// dungeon is not known (the tracker then gives no read for a panel it cannot place rather than guess).</summary>
    bool? EightMan() =>
        _dungeon is not { } d ? null
        : d.Kind == DungeonKind.Guardian ? false
        : RaidData.Find(_config.RaidGates ?? [], _raidRec.Gate) is { } gate ? !gate.SmallParty : null;

    /// <summary>The rect to capture for the panel this step, or null: not wanted, not in a stay, not due or one still running.
    /// With the HUD hidden nothing is captured and the last read is kept, marked stale.</summary>
    PixelRect? PartyPanelRect(TimeSpan now)
    {
        if (!(ReadPartyPanel || ReadSupportHp) || _panelFeed is null)
        {
            PublishPanel(null);   // off: the placement falls back to the host's order
            return null;
        }
        if (!_presence.InDungeon(now) && !PanelAnywhere) return PanelSkip("not in a dungeon");
        if (_hud.Visible == false)
        {
            PublishPanel(null, p => p is { Stale: false } ? p with { Stale = true } : p);
            return PanelSkip("skill bar hidden");
        }
        if (_hud.Visible != true) return PanelSkip("skill bar not known");
        // A cut seen by the 서포터 창's fast read asks for the next read at once (SupportHpTracker.CutPending): a window's false low goes back sooner.
        if (!(Elapsed(now, _lastPanel, PanelEvery) || _supportHp.CutPending) || Volatile.Read(ref _panelBusy) == 1) return null;
        var area = _panelFeed.Area(_vp.Width, _vp.Height, EightMan(), now, true, FitHud);
        var rect = new PixelRect(_vp.X + area.X, _vp.Y + area.Y, area.Width, area.Height);
        return rect.Inside(_vp) ? PanelSkip(null, rect) : PanelSkip("area off the game", null, area);
    }

    string? _panelSkipped;

    /// <summary>Logs why the panel isn't read, once per change (null: read again), and returns <paramref name="rect"/>.
    /// <paramref name="area"/> is only formatted into the log line, so an unchanged reason allocates nothing.</summary>
    PixelRect? PanelSkip(string? why, PixelRect? rect = null, PixelRect? area = null)
    {
        if (why != _panelSkipped)
            Trace.WriteLine($"[party] panel {(why is null ? "read again" : "not read: " + why)}{(area is { } a ? $" ({a})" : "")}");
        _panelSkipped = why;
        return rect;
    }

    /// <summary>True once when a finished read changed the panel (publish).</summary>
    bool PanelChanged() => Interlocked.Exchange(ref _panelNew, 0) == 1;

    /// <summary>The stay ended: the read starts over (the saved spot stays).</summary>
    void ResetPartyPanel()
    {
        (WantPanelName, _nameReads) = (false, 0);   // the next stay may read my name again, once the app asks
        lock (_panelPublish)
        {
            _panelGen++;
            (_partyPanel, _panelNew) = (null, 1);
            _panelAt = new(null, _panelAt.Reads);   // the count never goes back (SupportHpTracker compares it)
        }
        if (_panelFeed is null) return;
        if (Interlocked.CompareExchange(ref _panelBusy, 1, 0) == 0)
        {
            _panelFeed.Reset();
            Volatile.Write(ref _panelBusy, 0);
        }
        else Volatile.Write(ref _panelResetPending, 1);   // the task in flight resets when it is done
    }

    /// <summary>Hands the captured rect (a copy: the capture buffer is reused next step) to the pool.</summary>
    void StartPartyPanel(Image captured, PixelRect screenRect, TimeSpan t)
    {
        if (_panelFeed is not { } feed || Interlocked.CompareExchange(ref _panelBusy, 1, 0) != 0) return;
        _lastPanel = t;
        var img = captured.Copy();
        var area = new PixelRect(screenRect.X - _vp.X, screenRect.Y - _vp.Y, screenRect.Width, screenRect.Height);
        var (w, h, eight, guardian, gen) = (_vp.Width, _vp.Height, EightMan(), _dungeon?.Kind == DungeonKind.Guardian, Volatile.Read(ref _panelGen));
        double? hud = FitHud;   // the panel follows HUD 크기: its bars' length per display style (party-hp-read.plan.md)
        feed.Fighting = FightClock.Running(_meter.Clock, t, _presence.BossUp(t));   // no task in flight (_panelBusy): safe to set
        _ = Task.Run(() => ReadPartyPanelOnce(feed, img, area, w, h, t, eight, guardian, gen, hud));
    }

    // Why the panel was searched afresh, summed and logged once a minute (party-panel search cost, 2026-12-03): the find is the
    // panel read's peak, and the panel rarely moves.
    readonly Dictionary<string, (int Count, double Ms, int Whole)> _panelSearches = [];
    TimeSpan _panelSearchesSince = TimeSpan.MinValue;

    void CountSearch(string why, PixelRect area, int w, int h, TimeSpan took, TimeSpan t)
    {
        lock (_panelSearches)
        {
            if (_panelSearchesSince == TimeSpan.MinValue || t < _panelSearchesSince) _panelSearchesSince = t;
            var (n, ms, whole) = _panelSearches.GetValueOrDefault(why);
            _panelSearches[why] = (n + 1, ms + took.TotalMilliseconds, whole + (area.Width >= w && area.Height >= h ? 1 : 0));
            if (t - _panelSearchesSince < TimeSpan.FromSeconds(60)) return;
            Trace.WriteLine($"[party] searches in {(t - _panelSearchesSince).TotalSeconds:0} s: " + string.Join(", ",
                _panelSearches.OrderByDescending(x => x.Value.Ms).Select(x => $"{x.Key} {x.Value.Count} ({x.Value.Ms:0} ms, {x.Value.Whole} whole)")));
            _panelSearches.Clear();
            _panelSearchesSince = t;
        }
    }

    void ReadPartyPanelOnce(PartyPanelFeed feed, Image img, PixelRect area, int w, int h, TimeSpan t, bool? eight, bool guardian, int gen, double? hud)
    {
        long t0 = Stopwatch.GetTimestamp();
        try
        {
            if (Interlocked.Exchange(ref _panelResetPending, 0) == 1) feed.Reset();
            if (Interlocked.Exchange(ref _panelWake, 0) == 1) feed.RosterChanged();
            var got = feed.Step(img, area, w, h, t, eight, guardian, hud);
            if (got.BarsLearned) PanelBarsLearned?.Invoke(feed.BarSizes);
            if (got.Action == SpotAction.Saved && got.Spot is { } spot)   // not tied to the stay: always saved
            {
                Trace.WriteLine($"[party] panel spot {got.Action}: {spot.Area} {spot.Layout} in {spot.ViewWidth}x{spot.ViewHeight}");
                PanelSpotChanged?.Invoke(spot, got.Action);
            }
            if (got.OtherSaved && feed.OtherSpot is { } other)
            {
                Trace.WriteLine($"[party] other panel spot saved: {other.Area} {other.Layout} in {other.ViewWidth}x{other.ViewHeight} at HUD {other.Hud}");
                OtherPanelSpotChanged?.Invoke(other);
            }
            lock (_panelPublish)   // with ResetPartyPanel: a read of a stay that ended never lands after its reset
            {
                if (gen != _panelGen) { feed.Reset(); return; }
                PublishPanel(got.Panel, gen: gen);
                StartPanelName(got.Panel, img, area, gen);
                if ((got.Panel is null) != _panelEmpty) Trace.WriteLine($"[party] panel {((_panelEmpty = got.Panel is null) ? "not found" : "found")} in {area}");
                if (got.Why != _panelMissed && (_panelMissed = got.Why) is { } why) Trace.WriteLine($"[party] read missed: {why}");   // once per change
                if (feed.LastFewer is { } fewer) Trace.WriteLine($"[party] fewer bars taken: {fewer}");
            }
            if (got.Action == SpotAction.Ask) PanelAsk?.Invoke();
            if (got.FoundAfresh)
            {
                Perf.Add("파티 창 찾기", Stopwatch.GetTimestamp() - t0);
                CountSearch(got.SearchWhy ?? "?", area, w, h, Stopwatch.GetElapsedTime(t0), t);
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[party] panel read failed: {ex.GetType().Name} {ex.Message}");
        }
        finally
        {
            Perf.Add("파티 창 읽기", Stopwatch.GetTimestamp() - t0);
            Volatile.Write(ref _panelBusy, 0);
        }
    }
}
