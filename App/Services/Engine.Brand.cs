using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.Services;

/// <summary>낙인 (user, 2026-11-15): while it is read (<see cref="MeterSettings.BrandRead"/>: not under
/// 읽지 않음, and its bar or the meter is on), the boss debuff row is read with 암수's (one strip, snap and walk: <see cref="AmsuWatch.Brand"/>,
/// <see cref="Engine.AmsuRects"/>); the bar is <see cref="BrandWatch"/>'s, written over the own-row reads in <see cref="_buffs"/>.
/// Only in a dungeon and at a 타겟 UI 버프 크기 the icons read at (<see cref="Amsu.Readable"/>); elsewhere it fades after the grace.</summary>
public sealed partial class Engine
{
    BrandWatch _brand = new();
    bool _brandOn;
    volatile bool _brandReading;

    /// <summary>낙인 is read now: switched on, the buff row planned and the boss debuff icons readable. A hidden HUD or a
    /// cutscene doesn't count. The record and the meter say N/A otherwise (<see cref="BrandRecord"/>).</summary>
    public bool BrandReading => _brandReading;

    /// <summary>Steps the 낙인 bar to <paramref name="t"/>: what this step's pass read is in <see cref="_brand"/>, the rest is its grace
    /// and end. True when the bar changed.</summary>
    bool StepBrand(Config config, TimeSpan t)
    {
        var was = _buffs[(int)BuffKind.낙인];
        _brandReading = config.BrandOn && _buffsOn && _fit is not null && Amsu.Readable(_vp, _fit, AmsuSize(config));
        if (!_brandOn)
        {
            // Turned off while up: end it now, or the record and the meter keep 낙인 for the rest of the fight.
            if (!was.Active) return false;
            _buffs[(int)BuffKind.낙인] = BuffState.Absent(BuffKind.낙인, t);
            return true;
        }
        var state = _brand.Expire(t);
        if (state.Active != was.Active)
            System.Diagnostics.Trace.WriteLine(state.Active ? $"[brand] on ({_brand.Icon})" : "[brand] off");
        _buffs[(int)BuffKind.낙인] = state;
        return state != was;
    }
}
