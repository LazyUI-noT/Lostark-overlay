using System.Diagnostics;
using System.IO;
using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

// A cast and what it does to the gauge: the arm, and the learned gains (gains.json).
public sealed partial class Engine
{
    // A cast seen (ready → cooldown): a spend arms the gauge for its drop, and every cast is learned from and, in
    // Predicted, tells the filter the rise to expect. Nothing reads the keyboard, so a cast is known only once the
    // screen shows the cooldown: the gauge is read every frame from here (GaugePace).
    void Cast(SlotId slot, Config config, TimeSpan at)
    {
        _castAt = at;
        StepCue(slot, config, at);   // the cast already changed a slot: published anyway
        Arm(slot, config, at);
        WatchAfterCast(config, slot, at);
        if (_gauge is not { } gauge || _hud.Visible != true) return;
        if (!_previewing) _gains.Cast(slot, at, gauge);   // a gauge read at a fit still being moved teaches nothing
        if (config.ReadMode == GaugeReadMode.Predicted && _gains.Expected(slot) is { } rise and > 0) _gaugeFilter.Expect(rise, at + GaugeGains.Window);
    }

    void Arm(SlotId slot, Config config, TimeSpan at)
    {
        if (_hud.Visible != true || config.GaugeRule is not { } rule || _gauge is not { } gauge) return;   // hidden: _gauge is stale
        if (!rule.SpendsAtOnce(slot))
        {
            if (rule.AfterSpend(slot, gauge) is { } left) _gaugeFilter.Arm(left, rule.SpendMargin(slot), at + GaugeFilter.ArmFor);
            return;
        }
        // Always spent: the cast drops the gauge at once and the read follows. Only a cast with the game in front is a use.
        if (_foreground && _spender.Press(rule, slot, gauge, at) is { } remains) (_gauge, _gaugeSpent) = (_gaugeFilter.Spend(remains, at), true);
    }

    // Keeps what the last character learned, then starts from what key learned before (gains.json).
    void SwitchGains(string? key)
    {
        SaveGains();
        _savedGains ??= _gainStore.Load();
        _gains = new(key is not null ? _savedGains.GetValueOrDefault(key) : null);
        (_gainsFor, _gainsSaved) = (key, _gains.Version);
    }

    void SaveGains()
    {
        // 테스트 모드: casts in a video teach nothing kept (the character may be the user's own).
        if (_testMode || _gainsFor is null || _savedGains is null || _gains.Version == _gainsSaved) return;
        _savedGains[_gainsFor] = _gains.Export();
        _gainsSaved = _gains.Version;
        WriteGains();
    }

    void ForgetGains()
    {
        (_gains, _gainsSaved) = (new(), 0);
        if (!_testMode && _gainsFor is not null && _savedGains?.Remove(_gainsFor) == true) WriteGains();
    }

    void WriteGains()
    {
        try { _gainStore.Save(_savedGains!); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[gains] save failed: {ex.Message}"); }
    }
}
