using System.Diagnostics;
using System.IO;
using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

// The 아덴 gauge, the ring (기력·충격) and 수라의길's cue.
public sealed partial class Engine
{
    /// <summary>The 아덴 gauge from its orb's picture, with the HUD shown: the filter, 직업각인 색, 수라의길's drain and the
    /// learned gains. Returns whether the gauge changed.</summary>
    bool ReadGauge(Config config, GaugeDef gaugeDef, Image orb, TimeSpan now, TimeSpan t)
    {
        bool changed = false;
        double v = Perf.Run("아덴 게이지", () => _gaugeFilter.Add(gaugeDef.Read(orb), t));
        if (config.OrbPick is { } pick && v >= OrbHue.MinFill && t - _orbHueAt >= OrbHueEvery) StepOrbHue(orb, gaugeDef, pick, t);
        changed |= v != _gauge;
        _gauge = v;
        if (_gaugeFilter.TakeDrainedFromFull() && config.GaugeRule?.DrainSlot is { } drained)   // 수라의길's Z: its flash is often unread
        {
            var was = _states[(int)drained];
            var used = CooldownTracker.UsedElsewhere(was, t);
            if (used != was) (_states[(int)drained], changed) = (used, true);
            // Whatever the slot read (an Unreadable blip at Z too): 코어 322's window starts, and the gauge is read every
            // frame through the drain as after any cast. A watch already open is only extended.
            _castAt = t;
            WatchAfterCast(config, drained, t);
            changed |= StepCue(drained, config, t);
        }
        if (!_previewing) _gains.Seen(v, t);
        if (Elapsed(now, _gainsSavedAt, GainsSaveEvery)) { SaveGains(); _gainsSavedAt = now; }
        return changed;
    }

    void StepOrbHue(Image orb, GaugeDef def, (string Below, string Above) pick, TimeSpan t)
    {
        _orbHueAt = t;
        _orbVote = _orbVote.Add(Perf.Run("직업각인 색", () => OrbHue.Median(orb, def)), t);
        if (_orbVote.Pick(pick) is not { } sub) return;
        _orbVote = OrbVote.Empty;
        OrbSubclassSeen?.Invoke(sub);
    }

    /// <summary>The ring's halves through their filters; with the HUD hidden (loading, cutscene) nothing is read and the ring is
    /// dropped (no value: the window draws nothing) instead of keeping the last value. Returns whether it changed.</summary>
    bool ReadRing(RingDefs defs, Image left, Image right, TimeSpan t)
    {
        _lastRing = t;
        RingState? next = null;
        if (_hud.Visible == true)
            next = new(Perf.Run("기력·충격", () => _ringLeft.Add(defs.Left.Read(left), t)), _ringRight.Add(defs.Right.Read(right), t));
        else ResetRing();
        bool changed = next != _ring;
        _ring = next;
        if (next is not null && Cued(_config))
        {
            bool cueChanged = _cue.Read(next.Left, next.Right, t);
            if (cueChanged || !(Math.Abs(next.Left - _cueLogged.Left) < RingTrack.Step && Math.Abs(next.Right - _cueLogged.Right) < RingTrack.Step))   // NaN (nothing logged yet) logs
            {
                _cueLogged = next;
                LogCue($"yellow {next.Left:0.00} green {next.Right:0.00}", t);
            }
            changed |= cueChanged;
        }
        return changed;
    }

    // [cue] log (user, 2026-11-18): moves of either half and casts with the cue after each, to measure Z's lag in a raid or a replay.
    static readonly RingState NothingLogged = new(double.NaN, double.NaN);
    RingState _cueLogged = NothingLogged;
    void LogCue(string what, TimeSpan t) =>
        Trace.WriteLine($"[cue] {t.TotalSeconds:0.00}s {what} -> {(_cue.Cue?.Last is { } side ? side.ToString() : "-")}{(_cue.Cue?.AfterZ == true ? " Z" : "")}");

    bool Cued(Config config) => !_previewing && !_ringWaits && config.Ring is not null && RingCue.For(config.Character);   // a fit being moved: no casts

    // Two value-type fields (0 heap allocations) to lock 수라의길's 초각스 side from its ready icon colour before first cast.
    RingSide? _chogakVote;
    int _chogakVotes;

    void StepChogakIcon(Image crop, Config config, TimeSpan t)
    {
        if (!Cued(config) || _cue.Learned(SlotId.초각스) is not null) return;
        if (BreakerChogak.Read(crop) is not { } side) { (_chogakVote, _chogakVotes) = (null, 0); return; }
        _chogakVotes = side == _chogakVote ? _chogakVotes + 1 : 1;
        _chogakVote = side;
        if (_chogakVotes < 2) return;
        _cue.Seed(SlotId.초각스, side);
        LogCue($"chogak icon -> {side}", t);
    }

    /// <summary>수라의길's cue after <paramref name="slot"/> was cast (a 아덴 slot is Z): RingTrack. Returns whether the cue changed.</summary>
    bool StepCue(SlotId slot, Config config, TimeSpan t)
    {
        if (!Cued(config)) return false;
        bool z = config.AdenSlots.Contains(slot), changed = _cue.Cast(slot, z, t);
        LogCue($"cast {slot}{(z ? " Z" : "")}", t);
        return changed;
    }
}
