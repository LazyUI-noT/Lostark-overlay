using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>The 서포터 window's fast HP read (support-hp.plan.md, part 5). The panel read (1/s, Engine.PartyPanel.cs) finds
/// my party's bars; at the user's rate each live bar after mine is captured as its two HP rows only and read by
/// <see cref="BarFill"/> on the capture thread (a few hundred pixels a bar). Dead, away, classes and numbers stay at 1/s.</summary>
public sealed partial class Engine
{
    readonly SupportHpTracker _supportHp = new();
    TimeSpan _lastSupportHp = TimeSpan.MinValue;
    IReadOnlyList<SupportBar>? _supportBars;

    /// <summary>The 서포터 window wants the bars (it is set to show). Set from the UI thread; turns the panel read on too.</summary>
    public volatile bool ReadSupportHp;

    /// <summary>HP reads a second (<see cref="SupportHpSettings.SafeRate"/>). Set from the UI thread.</summary>
    public volatile int SupportHpRate = 5;

    /// <summary>Each live bar's rows to capture this step (screen rects) with its slot, or empty: off, not due, no fresh panel.
    /// A stale panel or none marks the bars stale at the same pace, keeping the last read; a panel stale for 2 s at most with the
    /// HUD shown is read on (<see cref="SupportHpGrace"/>).</summary>
    List<(PartySlot Slot, PixelRect Rect)> SupportHpRects(TimeSpan now)
    {
        if (_panelFeed is { } feed) feed.TrustHeld = ReadSupportHp;
        if (!ReadSupportHp)
        {
            if (_supportBars is not null) { _supportBars = null; _supportHp.Reset(); _supportHpNew = true; }
            return [];
        }
        // While a cut waits to be taken back or confirmed, a panel read that just landed is stepped at once, not at the next due step.
        bool landed = _supportHp.CutPending && _panelAt.Reads != _supportStepReads;
        if (!landed && !Elapsed(now, _lastSupportHp, TimeSpan.FromSeconds(1.0 / Math.Clamp(SupportHpRate, SupportHpSettings.MinRate, SupportHpSettings.MaxRate))))
            return [];
        _lastSupportHp = now;
        var seen = _panelAt;
        _supportStepReads = seen.Reads;   // handed out for this step: a read that never comes back can't keep `landed` true
        var panel = seen.Panel;
        _panelStaleSince = panel is { Stale: true } ? _panelStaleSince ?? now : null;
        if (panel is null || !SupportHpGrace.ReadsOn(panel.Stale, _hud.Visible, _panelStaleSince, now))
        {
            StepSupportHp(seen, new Dictionary<int, BarFill>());
            return [];
        }
        var rects = new List<(PartySlot, PixelRect)>();
        foreach (var s in panel.Mine.Skip(1))
            if (!s.Dead && !s.Away && s.Bar is { } b && b.Rows is var r && new PixelRect(_vp.X + r.X, _vp.Y + r.Y, r.Width, r.Height) is var screen && screen.Inside(_vp))
                rects.Add((s, screen));
        // Within the grace the stale copy's bars are read as fresh (its read count is unchanged, so nothing is confirmed by it).
        if (panel.Stale) seen = seen with { Panel = panel with { Stale = false } };
        if (rects.Count == 0) StepSupportHp(seen, new Dictionary<int, BarFill>());
        _rowsFrom = seen;
        return rects;
    }

    bool _supportHpNew;

    /// <summary>When the published panel was first seen stale here (null while fresh): <see cref="SupportHpGrace"/>.</summary>
    TimeSpan? _panelStaleSince;

    /// <summary>The captured rows → each bar's parts → the tracker.</summary>
    void ReadSupportHpRows(List<(PartySlot Slot, PixelRect Rect)> bars, List<Image> images, int at)
    {
        var fills = new Dictionary<int, BarFill>(bars.Count);
        for (int i = 0; i < bars.Count; i++)
        {
            var (slot, rect) = bars[i];
            fills[slot.Number] = slot.Bar!.Value.Read(images[at + i], rect.X - _vp.X, rect.Y - _vp.Y);
        }
        StepSupportHp(_rowsFrom, fills);
    }

    /// <summary>The panel the captured rows came from, with its read count: only a later read may confirm the emblem or an
    /// empty bar (<see cref="SupportHpTracker.Step"/>). Capture thread.</summary>
    PanelAt _rowsFrom = new(null, 0);

    long _supportStepReads;

    void StepSupportHp(PanelAt seen, IReadOnlyDictionary<int, BarFill> fills)
    {
        _supportStepReads = seen.Reads;
        var panel = seen.Panel;
        if (panel is null) _supportHp.CutSettled();
        var next = panel is null ? [] : _supportHp.Step([.. panel.Mine.Skip(1)], fills, panel.Stale || fills.Count == 0,
            emblems: panel.Layout is not (PanelLayout.Bar or PanelLayout.Unknown), panel: seen.Reads);
        TimeCut(seen.Reads);
        if (_supportBars is not null && next.SequenceEqual(_supportBars)) return;
        (_supportBars, _supportHpNew) = (next, true);
        if (SupportSaid(next) is var said && said != _supportSaid) System.Diagnostics.Trace.WriteLine($"[support] bars: {_supportSaid = said}");
    }

    string? _supportSaid;

    /// <summary>When the bars first showed cut at one place (<see cref="SupportHpTracker.CutPending"/>), and the panel read count then:
    /// the log says how long the cut stayed until a panel read took it back or confirmed it (user, 2026-12-03: a false low under 0.3 s).</summary>
    long? _cutShownAt;
    long _cutReadsAt;

    void TimeCut(long reads)
    {
        bool pending = _supportHp.CutPending;
        if (pending && _cutShownAt is null) (_cutShownAt, _cutReadsAt) = (System.Diagnostics.Stopwatch.GetTimestamp(), reads);
        else if (!pending && _cutShownAt is { } t0)
        {
            System.Diagnostics.Trace.WriteLine($"[support] cut settled after {System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F0} ms, {reads - _cutReadsAt} panel reads");
            _cutShownAt = null;
        }
    }

    /// <summary>The log's line for the bars, in 5% steps so a replay can follow HP, shield and lock without a line a read.</summary>
    static string SupportSaid(IReadOnlyList<SupportBar> bars) => bars.Count == 0 ? "none" : string.Join("  ", bars.Select(b =>
        $"{b.Number}: " + (b.Dead ? "dead" : b.Away ? "away" : $"hp {Step5(b.Fill.Hp)} shield {Step5(b.Fill.Shield)} lock {Step5(b.Fill.Lock)} of cap {Step5(b.Hp)}")
        + (b.Stale ? " stale" : "")));

    static int Step5(double share) => (int)Math.Round(share * 20) * 5;

    /// <summary>True once when the bars changed (publish).</summary>
    bool SupportHpChanged()
    {
        bool was = _supportHpNew;
        _supportHpNew = false;
        return was;
    }
}
