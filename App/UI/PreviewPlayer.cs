using System.Windows.Threading;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>▶ 실행해 보기 for a preview's renderers: stopped, they show the sample frozen; running, a <see cref="PreviewSim"/>
/// drives them, and a clicked box acts as if used (<see cref="Click"/>). With <see cref="Once"/> (설정 page previews) they stay
/// still until a click plays one window's cycle, then hold the sample again, the timer stopped.</summary>
sealed class PreviewPlayer
{
    readonly OverlayRenderer[] _targets;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    Player? _sample;
    PreviewSim? _sim;

    public PreviewPlayer(params OverlayRenderer[] targets)
    {
        _targets = targets;
        _timer.Tick += (_, _) => Push();
    }

    public bool Running => _sim is not null;

    /// <summary>재생 (설정 page previews, user 2026-12-17): still until a click; a click (or Space) plays that window's cycle
    /// from its start once, then the timer stops and the sample shows again. Off: ▶ plays on until stopped.</summary>
    public bool Once { get; set; }
    TimeSpan _until;

    /// <summary>How often the sample is pushed to the boxes (50 ms; the 설정 → 표시 scene slower).</summary>
    public TimeSpan Every { get => _timer.Interval; set => _timer.Interval = value; }

    /// <summary>The sample for the class shown; a running play starts over with it.</summary>
    public void Show(Player sample)
    {
        _sample = sample;
        if (_sim is null) Freeze();
        else Start();
    }

    public void Start()
    {
        if (_sample is null) return;
        if (Once) { Stop(); return; }   // still until a click plays a cycle
        _sim = new PreviewSim(_sample.Snapshot, Clock.Now());
        _timer.Start();
        Push();
    }

    public void Stop()
    {
        _timer.Stop();
        _sim = null;
        Freeze();
    }

    /// <summary>초기화: every box ready, the buffs off, the gauge empty.</summary>
    public void Reset()
    {
        _sim?.Reset(Clock.Now());
        if (_sim is not null) Push();
    }

    /// <summary>While running: <paramref name="part"/> acts as if used (the gauge as <paramref name="gauge"/> says).</summary>
    public void Click(Part part, GaugePlay gauge)
    {
        if (Once)
        {
            if (Begin(PreviewSim.CycleOf(part)) is not { } at) return;
            if (part == Part.게이지) _sim!.PlayGauge(at, gauge);
            else _sim!.Restart(part, at);
            Push();
            return;
        }
        if (_sim is null) return;
        _sim.Click(part, Clock.Now(), gauge);
        Push();
    }

    /// <summary>While running: a looping window (디버프, 단심, 암수) jumps to its next phase (<see cref="PreviewSim.Skip"/>).</summary>
    public void Skip(OverlayPart window)
    {
        if (Once)
        {
            if (PreviewSim.Cycle(window) is not { } length || Begin(length) is not { } at) return;
            _sim!.Restart(window, at);
            Push();
            return;
        }
        if (_sim is null) return;
        _sim.Skip(window, Clock.Now());
        Push();
    }

    /// <summary>자동: the boxes are used in turn without clicks (<see cref="PreviewSim.Auto"/>); the value gives the gauge's
    /// section count. Null: only clicks use them.</summary>
    public Func<GaugePlay>? Auto { get; set; }

    /// <summary>재생: a cycle of <paramref name="length"/> starts now; the timer runs until the last cycle playing ends.
    /// Null without a sample.</summary>
    TimeSpan? Begin(TimeSpan length)
    {
        if (_sample is null) return null;
        var now = Clock.Now();
        if (_sim is null)
        {
            _sim = new PreviewSim(_sample.Snapshot, now) { OnlyPlayed = true };
            _until = now;
            _timer.Start();
        }
        if (now + length > _until) _until = now + length;
        return now;
    }

    void Push()
    {
        if (_sim is null) return;
        var now = Clock.Now();
        if (Once && now >= _until) { Stop(); return; }   // the cycle played: hold the sample, nothing ticks
        if (!Once && Auto is { } gauge) _sim.Auto(now, gauge());
        var p = new Player("", _sim.At(now));
        foreach (var t in _targets) t.Update(p);
    }

    void Freeze()
    {
        if (_sample is null) return;
        foreach (var t in _targets) t.Update(_sample, _sample.Snapshot.At);
    }

    /// <summary>Sample boxes for the active class, or for <paramref name="target"/> (the 직업각인 picked in 설정): its class (for the
    /// gauge's splits and glow) and 아덴 slots.</summary>
    public static Player SampleFor(CharacterService c, PreviewTarget? target = null, bool? gameOrder = null)
    {
        var (self, _) = DemoSnapshots.Sample(Clock.Now(), target?.AdenSlots ?? c.AdenSlots, gameOrder);
        return new Player(self.Name, self.Snapshot with { ClassId = target?.ClassId ?? c.ClassId });
    }

    /// <summary>How the active class's (or <paramref name="target"/>'s) gauge fills and is spent: a click fills one section.</summary>
    public static GaugePlay Gauge(Settings s, CharacterService c, PreviewTarget? target = null)
    {
        var (cls, sub) = target is not null ? (c.Classes.FirstOrDefault(k => k.Name == target.Class), target.Subclass) : (c.ActiveClass, c.Active?.Subclass);
        if (cls is null || sub is null) return GaugePlay.Plain;
        var rule = cls.Subclasses.GetValueOrDefault(sub);
        return new(GaugeBar.Resolve(s, cls.Name, sub, rule).Splits, rule);
    }
}
