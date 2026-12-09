using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>Weapon (sword) durability read at the top-right HUD (left of minimap; pickaxe ignored).
/// Polled at <see cref="Engine.Config.DurabilityRate"/> (1–5/s, capped by 인식 속도 상한), paused when the HUD is hidden
/// or when the feature is off.</summary>
public sealed partial class Engine
{
    DurabilityState _durability = DurabilityState.Clean;
    bool _durabilityOn;
    TimeSpan _lastDurability = TimeSpan.MinValue;

    PixelRect? DurabilityRect(Config config, in StepView v)
    {
        if (!config.DurabilityOn)
        {
            if (_durabilityOn)
            {
                (_durabilityOn, _durability, _lastDurability) = (false, DurabilityState.Clean, TimeSpan.MinValue);
                Publish(v.Due);
            }
            return null;
        }
        _durabilityOn = true;
        if (v.Fit is null || v.HudVisible != true) return null;
        var every = TimeSpan.FromSeconds(1.0 / Math.Max(DurabilitySettings.MinRate, config.DurabilityRate));
        if (!StepDue.Elapsed(v.Due, _lastDurability, every)) return null;
        var rect = Geometry.DurabilitySword(v.Vp, v.Fit);
        return rect.Width > 0 && rect.Height > 0 && rect.Inside(v.Vp) ? rect : null;
    }

    bool ReadDurability(Image crop, TimeSpan now)
    {
        _lastDurability = now;
        var next = _durability.Step(DurabilityReader.Read(crop));
        bool changed = next.Level != _durability.Level;
        if (changed) System.Diagnostics.Trace.WriteLine($"[durability] {_durability.Level} -> {next.Level}");
        _durability = next;
        return changed;
    }
}
