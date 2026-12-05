using System.Diagnostics;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>자동 맞춤 (auto-fit.plan.md, phase 2): a game screen size with no fit is fitted unasked once the skill bar shows outside a
/// dungeon (the channel box's gold arrow twice) and two solves of it agree (<see cref="AutoFitPlan"/>, Core). The fit is quiet: no failure
/// notices, the saved calibration of other sizes kept, slots saved untrusted, no stack skill learned and no class read
/// (<see cref="AutoFitted"/>; App skips the class check on the bar's return for it). After the tries or a minute with nothing, <see cref="FitNeeded"/>.</summary>
public sealed partial class Engine
{
    static readonly TimeSpan AutoLookEvery = TimeSpan.FromSeconds(1);
    AutoFitState _autoFit = new();
    string _autoFitFor = "";
    TimeSpan _lastAutoLook = TimeSpan.MinValue, _lastAutoChannel = TimeSpan.MinValue;
    int _autoChannelHits;
    /// <summary>The fit running now is the unasked one: <see cref="Recalibrate"/> keeps to its safe form.</summary>
    bool _autoFitting;

    /// <summary>A fit found unasked, with its message, the screen found (App saves both as of an asked one) and whether the bar wasn't known to show
    /// before it: its next shown edge is then this fit's, not the bar's return.</summary>
    public event Action<Viewport, Fit, string, ManualScreen?, bool>? AutoFitted;

    /// <summary>The game area has no fit: look for one (자동 맞춤), or tell App once that it needs one.</summary>
    void NoFit(TimeSpan now)
    {
        if (!Elapsed(now, _lastAutoLook, AutoLookEvery)) return;   // called every step while there is no fit
        _lastAutoLook = now;
        var monitor = GameWindow.MonitorBounds(_monitor);
        if (!AutoFitPlan.Supported(_config.AutoFit, manual: _config.Manual(_client) is not null, wide: Geometry.Detected(_vp, _client).Wide,
            windowed: (_client.Width, _client.Height) != (monitor.Width, monitor.Height)))
        {
            if (!_fitNeededRaised) { _fitNeededRaised = true; FitNeeded?.Invoke(_vp); }
            return;
        }
        string key = Geometry.ViewportKey(_vp);
        if (key != _autoFitFor) (_autoFit, _autoFitFor, _autoChannelHits) = (new(), key, 0);   // another screen size starts over
        bool eligible = CanRead && !_previewing;
        var (outside, hud) = eligible ? LookOutside(now) : (false, null);
        var (next, action) = AutoFitPlan.Step(_autoFit, new AutoFitLook(eligible, outside, hud, now));
        _autoFit = next;
        if (action == AutoFitAction.Notice)
        {
            Trace.WriteLine($"[autofit] {key}: no fit after {next.Tries} tries");
            _fitNeededRaised = true;
            FitNeeded?.Invoke(_vp);
        }
        else if (action == AutoFitAction.Fit)
        {
            Trace.WriteLine($"[autofit] {key}: try {next.Tries}, HUD {hud:0.0}");
            (_quietFit, _autoFitting) = (true, true);
            try { RunFit(); }
            finally { (_quietFit, _autoFitting) = (false, false); }
        }
    }

    volatile bool _hudRefitRequested;
    /// <summary>The game area the HUD refit was asked for: another one (a restart, a new size) drops it.</summary>
    Viewport? _hudRefitFor;

    /// <summary>자동 맞춤's HUD switch (auto-fit.plan.md, phase 6): the game shows another HUD 크기 than the fit's, outside a dungeon
    /// (App decides, <see cref="ApplyOffer"/>). The quiet fit runs on the next frame, as an unasked one: no class read, nothing deleted.</summary>
    /// <param name="forView">The game area the snapshot showed (<see cref="Snapshot.DetectView"/>), so the UI thread never reads <c>_vp</c>.</param>
    public void RequestHudRefit(Viewport forView) => (_hudRefitFor, _hudRefitRequested) = (forView, true);

    void HudRefit()
    {
        if (_testMode || _fit is null || !CanRead || _hudRefitFor != _vp) return;   // the game went behind or changed: App tries again (ApplyOffer.HudNext), then offers it
        Trace.WriteLine($"[autofit] {Geometry.ViewportKey(_vp)}: HUD refit (fit {_fit.Hud:0.0})");
        (_quietFit, _autoFitting) = (true, true);
        try { RunFit(); }
        finally { (_quietFit, _autoFitting) = (false, false); }
    }

    /// <summary>One look: the channel box's arrow (gold twice in a row means outside) and, outside, a solve of the skill bar.</summary>
    (bool Outside, double? Hud) LookOutside(TimeSpan now)
    {
        var corner = Geometry.ChannelCorner(_vp);
        var band = FitSolver.Band(_vp);
        if (!corner.Inside(_vp) || !band.Inside(_vp)) return (false, null);
        var cornerImg = new Image(corner.Width, corner.Height);
        var bandImg = new Image(band.Width, band.Height);
        if (!_source!.TryCapture([corner, band], [cornerImg, bandImg], TimeSpan.FromMilliseconds(100), out _)) return (false, null);
        bool gold = ChannelBox.IsOutside(cornerImg, _vp.Height / Geometry.ReferenceHeight);
        _autoChannelHits = ChannelBox.Hits(_autoChannelHits, _lastAutoChannel == TimeSpan.MinValue ? null : _lastAutoChannel, gold, now);
        _lastAutoChannel = now;
        if (_autoChannelHits < ChannelInARow) return (false, null);
        return (true, FitSolver.Solve(bandImg, band, _vp, false)?.Hud);
    }
}
