using System.Diagnostics;
using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

// One read step after StepDue (ecc-audit fix 8): which areas the side reads ask for, the capture plan, one capture, then each
// read from its own shot. The order areas are added and reads run in is the old Step's, kept as it was.
public sealed partial class Engine
{
    readonly CapturePlan _plan = new();   // reused each step: its lists go to TryCapture, which keeps neither

    /// <summary>The areas the side reads ask for this step, before the idle check (each reader's own waits decide them).</summary>
    readonly record struct SideAreas(
        PixelRect? Judg,
        (PixelRect? Name, PixelRect? Count, PixelRect? Hp) Raid,
        (PixelRect? Hp, PixelRect? Panel, PixelRect? Dungeon, PixelRect? Search) Meter,
        PixelRect? BossProbe, PixelRect? MeterProbe, PixelRect? Loading, PixelRect? Channel, PixelRect? Tabs, PixelRect? Place, PixelRect? Durability, PixelRect? PartyPanel,
        List<(PartySlot Slot, PixelRect Rect)> SupportHp, PixelRect? Support,
        (PixelRect? Title, PixelRect? Panel, PixelRect? Waiting, PixelRect? Watch) Menu,
        (PixelRect? Band, PixelRect? Buffs, PixelRect? Boss) Sizes,
        List<(string Id, PixelRect Area, bool Live)> Pictures, StepView View)
    {
        public bool Judging => Judg is not null;
        public bool Raiding => Raid.Name is not null || Raid.Count is not null || Meter.Hp is not null;
        /// <summary>Reads that ride on this step's capture: no frame wait of their own.</summary>
        public bool Any => Pictures.Count > 0 || Meter.Dungeon is not null || Meter.Search is not null || BossProbe is not null
            || MeterProbe is not null || Loading is not null || PartyPanel is not null || SupportHp.Count > 0 || Support is not null
            || Channel is not null || Tabs is not null || Place is not null || Durability is not null || Sizes.Band is not null || Menu.Title is not null || Menu.Panel is not null || Menu.Watch is not null;
    }

    /// <summary>Where each read's areas sit in <see cref="_plan"/> this step (<see cref="Shot.None"/>-like when not read), plus
    /// what the late areas asked for.</summary>
    struct StepShots
    {
        public Shot Slots, Label, Gauge, Buffs, Debuffs, Boss, Judg, RaidName, MeterPanel, AmsuStrip, Preview,
            PreviewPanel, Dungeon, Search, MeterProbe, Loading, PartyPanel, SupportHp, Support, Channel, Tabs, Place, Durability, Menu, MenuPanel,
            MenuWatch, BossRow, Shadow, Ring, SizesBand, SizesBuffs, SizesBoss, Pictures;
        public bool AmsuText;
    }

    SideAreas SideAreasOf(Config config, in StepDue step, TimeSpan due, TimeSpan now)
    {
        // What the due-and-where rules look at, once a step. The meter switch is config.MeterOn: MeterRects below copies it into
        // _meterOn before any rule that reads it, so both are the same wherever the view is read.
        var view = new StepView(_vp, _fit, _hud.Visible, _presence, config.MeterOn, RaidReadsOn(config), due);
        var judg = _judgmentWaits ? null : JudgmentPlan.Area(view, config.Judgment, step.Poll, _judgment);
        var raid = RaidRects(config, step.Poll, view);
        var meter = MeterRects(config, view);
        System.Diagnostics.Debug.Assert(view.MeterOn == _meterOn, "the view's meter switch is read only after MeterRects copied it");
        var (bossProbe, meterProbe, loading) = (BossProbeRect(config, view), MeterProbeRect(config, view), LoadingRect(view));
        var channel = ChannelRect(view);
        var tabs = OutsideTabs.Area(view, channel);   // the left-edge tabs ride on the channel corner's step
        var place = PlaceRect(view);   // the place name left of the channel box (Engine.Place)
        var durability = DurabilityRect(config, view);
        var partyPanel = PartyPanelRect(due);
        var supportHp = SupportHpRects(due);
        var support = SupportRect(step.DebuffSize, view);
        if (PanelChanged() | SupportHpChanged()) Publish(now);
        var menu = MenuRects(view);
        var pictures = PictureRects();   // 감지: a mark's moment or the Live box
        return new(judg, raid, meter, bossProbe, meterProbe, loading, channel, tabs, place, durability, partyPanel, supportHp, support, menu, SizeRects(config, view), pictures, view);
    }

    /// <summary>Every read's areas into <see cref="_plan"/>, in the capture's order, and the pictures to fill them.</summary>
    StepShots FillPlan(Config config, in StepDue step, List<SlotId> slots, GaugeDef? gaugeDef, RingDefs? ringDefs, in SideAreas a, TimeSpan due)
    {
        var p = _plan;
        p.Clear();
        var s = new StepShots { Slots = p.AddEach(slots, (this, _fit!, config), static (c, slot) => c.Item1.Rect(slot, c.Item2, c.Item3)) };
        s.Label = p.Add(step.Label ? Geometry.ToScreen(Geometry.RefAwakeningLabel, _vp, _fit!) : null);
        s.Gauge = p.Add(gaugeDef is null ? null : Geometry.ToScreen(gaugeDef.Ref, _vp, _fit!));
        s.Buffs = p.Add(step.BuffSize is { } size ? Geometry.BuffArea(_vp, _fit!, size, BuffRow(config, _fit).Count) : null);
        if (step.DebuffIcons) s.Debuffs = p.Add(Geometry.DebuffArea(_vp, _fit!, step.DebuffSize, step.DebuffBoxes));
        else if (step.FastTimers.Count > 0)   // each timer alone, at its box
            s.Debuffs = p.AddEach(step.FastTimers, Geometry.DebuffBoxes(_vp, _fit!, step.DebuffSize), static (boxes, box) => boxes[box].Timer);
        s.Boss = p.Add(step.Boss ? Geometry.BossRow(_vp, _fit!, BossSizeRead(config)) : null);
        s.Judg = p.Add(a.Judg);
        s.RaidName = p.Add(a.Raid.Name);
        s.MeterPanel = p.Add(a.Meter.Panel);
        var (amsuText, amsuStrip) = AmsuRects(config, step.Poll, a.View);
        (s.AmsuText, s.AmsuStrip) = (amsuText is not null, p.Add(amsuStrip));
        s.Preview = p.Add(step.Preview ? FitSolver.Band(_vp) : null);   // 위치 조정's bar score, from the same capture as the reads
        s.PreviewPanel = p.Add(step.Preview && _previewPanel is { } shown && shown.Inside(_vp) ? shown : null);
        (s.Dungeon, s.Search, s.MeterProbe, s.Loading) = (p.Add(a.Meter.Dungeon), p.Add(a.Meter.Search), p.Add(a.MeterProbe), p.Add(a.Loading));
        s.PartyPanel = p.Add(a.PartyPanel);
        s.SupportHp = p.AddEach(a.SupportHp, static b => b.Rect);
        (s.Support, s.Channel, s.Durability) = (p.Add(a.Support), p.Add(a.Channel), p.Add(a.Durability));
        s.Tabs = p.Add(a.Tabs);
        s.Place = p.Add(a.Place);
        s.Menu = p.Add(a.Menu.Title);   // the game menu: its title strip, its panel and waiting corner, the watched area (Engine.Menu.cs)
        s.MenuPanel = p.AddPair(a.Menu.Panel, a.Menu.Waiting);
        s.MenuWatch = p.Add(a.Menu.Watch);
        // The boss bar's text row (Geometry.BossTextRow) once, for all who read it this step: the 줄 수 count and the max HP, the
        // meter's HP, 암수's HP and the boss probe. One copy and one read (BossBar) instead of up to four.
        s.BossRow = p.Add(a.Raid.Count ?? a.Raid.Hp ?? a.Meter.Hp ?? amsuText ?? a.BossProbe);
        if (_shadow is not null && ShadowGate(config) is null) _shadow = null;   // switched off mid-gimmick: its text doesn't stay behind
        s.Shadow = p.Add(ShadowRect(config, a.Meter.Hp ?? (_meterOn ? null : a.BossProbe)));   // the 그림자 gimmick's number (Engine.Shadow.cs)
        s.Ring = ringDefs is null ? Shot.None
            : p.AddPair(Geometry.ToScreen(ringDefs.Left.Ref, _vp, _fit!), Geometry.ToScreen(ringDefs.Right.Ref, _vp, _fit!));
        (s.SizesBand, s.SizesBuffs, s.SizesBoss) = (p.Add(a.Sizes.Band), p.Add(a.Sizes.Buffs), p.Add(a.Sizes.Boss));
        s.Pictures = p.AddEach(a.Pictures, static x => x.Area);
        System.Diagnostics.Debug.Assert(s.Slots.At == 0 && s.Pictures.At + s.Pictures.Count == p.Rects.Count, "slots first, pictures last");
        for (int i = 0; i < s.Pictures.At; i++) p.Images.Add(Buffer(p.Rects[i]));
        for (int i = s.Pictures.At; i < p.Rects.Count; i++) p.Images.Add(new Image(p.Rects[i].Width, p.Rects[i].Height));   // pictures are kept: no reused buffer
        p.AssertFilled();
        return s;
    }

    /// <summary>The one capture of the step. False when there was no new frame (a still screen, the lock screen, UAC): the
    /// step is over.</summary>
    bool Capture(List<(string Id, PixelRect Area, bool Live)> pictures, out TimeSpan t)
    {
        long ts = 0;
        long capWall = Stopwatch.GetTimestamp(), capCpu = Perf.ThreadCpu();
        bool captured = _source!.TryCapture(_plan.Rects, _plan.Images, TimeSpan.FromMilliseconds(50), out ts);
        Perf.AddCpu("화면 캡처 (새 프레임 대기 포함)", Stopwatch.GetTimestamp() - capWall, Perf.ThreadCpu() - capCpu);
        if (captured)
        {
            t = Clock.FromTimestamp(ts);
            return true;
        }
        PicturesMissed(pictures);
        t = Clock.Now();
        if (Advance(t) | _gaugeSpent | KeepWhileHidden(t)) { _gaugeSpent = false; Publish(t); }   // a still screen (paused cutscene) keeps the dungeon too
        Thread.Sleep(50);   // capture unavailable (lock screen, UAC) or a static screen: don't spin
        return false;
    }

    /// <summary>Each read from its own shot, in the old Step's order, then the snapshot and 위치 조정's scores.</summary>
    void ReadStep(Config config, in StepDue step, List<SlotId> slots, GaugeDef? gaugeDef, RingDefs? ringDefs, in SideAreas a,
        in StepShots s, TimeSpan now, TimeSpan t)
    {
        var p = _plan;
        _gaps?.Add(t, Perf.TakeSinceFrame());
        TakePictures(a.Pictures, p.Images, s.Pictures.At, t);
        (_barRow, _barAt) = (null, t);   // the buffers are reused: a new step's row is read afresh
        StepReinforced();
        bool voteOnly = step.VoteOnly;
        bool changed = Perf.Run(voteOnly ? "스킬바 확인" : "스킬 쿨다운", () => ReadSlots(slots, p.Images, t, config, voteOnly)) | _gaugeSpent | KeepWhileHidden(t);
        _gaugeSpent = false;
        if (step.Debuffs || a.Judging || a.Raiding || s.AmsuText || s.AmsuStrip.Taken) _lastPoll = t;
        if (step.BuffSize is not null) _lastBuff = t;
        if (step.Boss) _lastBoss = t;
        if (gaugeDef is not null) _lastGauge = t;
        if (gaugeDef is not null && _hud.Visible == true) changed |= ReadGauge(config, gaugeDef, p.Get(s.Gauge), now, t);   // loading screens and cutscenes would read as empty
        else if (_hud.Visible == false) _gaugeFilter.Reset();   // reads from before a loading screen are stale
        if (ringDefs is not null) changed |= ReadRing(ringDefs, p.Get(s.Ring), p.Get(s.Ring, 1), t);
        changed |= ReadRows(config, step, a, s, t);
        changed |= ReadSides(config, step.DebuffSize, a, s, t);
        if (step.Label)
        {
            _lastLabel = t;
            var label = p.Get(s.Label);
            bool seen = Perf.Run("각성기 표시", () => AwakeningLabel.IsShown(label)), shown = AwakeningLabel.Hold(seen, _awakeningChanged, _labelMissed);
            _labelMissed = !seen;
            changed |= shown != _awakeningChanged;
            _awakeningChanged = shown;
        }
        changed |= Advance(t) | _bossHpChanged | StepDetect(config, t);
        _bossHpChanged = false;
        if (changed) Publish(t);
        if (step.Preview) ReadPreview(s, t);
    }

    /// <summary>The buff row, the debuff row (a frame pass with the boss row, or its fast timers) and 단심.</summary>
    bool ReadRows(Config config, in StepDue step, in SideAreas a, in StepShots s, TimeSpan t)
    {
        var p = _plan;
        bool changed = false;
        int debuffSize = step.DebuffSize, debuffBoxes = step.DebuffBoxes, debuffAt = s.Debuffs.At;
        var fastTimers = step.FastTimers;
        if (step.BuffSize is { } read)
        {
            var buffs = p.Get(s.Buffs);
            changed |= Perf.Run("버프", () => ReadBuffs(buffs, read, BuffRow(config, _fit).Count, BuffRow(config, _fit).Shown, t));
        }
        if (step.DebuffIcons)
        {
            var (row, boss) = (p.Get(s.Debuffs), p[s.Boss]);
            changed |= Perf.Run("디버프", () => ReadDebuffs(row, boss, debuffSize, BossSizeRead(config), t, debuffBoxes));
        }
        else if (fastTimers.Count > 0) changed |= Perf.Run("디버프 (시간)", () => ReadDebuffTimers(p.Images, debuffAt, fastTimers, debuffSize, t));
        if (a.Judging)
        {
            var judgRow = p[s.Judg];
            changed |= Perf.Run("단심", () => ReadJudgment(config.Judgment!, judgRow, t));
        }
        return changed;
    }

    /// <summary>The reads that ride on the step's capture: the meter, 암수, 낙인, the raid, the presence probes, the party and
    /// 서포터 reads, the dungeon and the game menu. Returns whether the snapshot changed.</summary>
    bool ReadSides(Config config, int debuffSize, in SideAreas a, in StepShots s, TimeSpan t)
    {
        var p = _plan;
        bool changed = false;
        var (bossRow, shadow) = (p[s.BossRow], p[s.Shadow]);
        if (a.Meter.Hp is not null)
        {
            var panel = s.MeterPanel.Taken ? (p.Get(s.MeterPanel), Geometry.PanelScale(p.Area(s.MeterPanel), _vp)) : ((Image, double)?)null;
            changed |= Perf.Run("DPS 미터기 (보스 HP · 전분)", () => ReadMeter(bossRow!, panel, shadow, t));
        }
        if (s.AmsuText || s.AmsuStrip.Taken)
        {
            var (text, strip) = (s.AmsuText ? bossRow : null, p[s.AmsuStrip]);
            changed |= Perf.RunCpu("암수", () => ReadAmsu(config, text, strip, t));
        }
        changed |= Perf.RunCpu("낙인", () => StepBrand(config, t));
        if (a.Raid.Name is not null || a.Raid.Count is not null)
        {
            var (name, count, hp) = (p[s.RaidName], a.Raid.Count is null ? null : bossRow, a.Raid.Hp is null ? null : bossRow);
            changed |= Perf.Run("레이드 (보스 이름 · 줄 수)", () => ReadRaid(config, name, count, hp, t));
        }
        if (a.BossProbe is not null) changed |= Perf.Run("보스 바 확인", () => ReadBossProbe(bossRow!, shadow, t));
        if (a.MeterProbe is { } probeRect) ReadMeterProbe(p.Get(s.MeterProbe), Geometry.PanelScale(probeRect, _vp), t);
        if (a.Loading is not null) ReadLoading(p.Get(s.Loading), t);
        if (a.Channel is not null) ReadChannel(p.Get(s.Channel), a.Tabs is null ? null : p.Get(s.Tabs), t);
        if (a.Place is not null) ReadPlaceLabel(p.Get(s.Place), t);
        if (a.Durability is not null)
        {
            var durImg = p.Get(s.Durability);
            changed |= Perf.RunCpu("내구도", () => ReadDurability(durImg, t));
        }
        if (a.Sizes is ({ } band, { } buffs, { } boss))
        {
            var (bandImg, buffImg, bossImg) = (p.Get(s.SizesBand), p.Get(s.SizesBuffs), p.Get(s.SizesBoss));
            changed |= Perf.Run("게임 설정 값 확인", () => ReadSizes((bandImg, band), (buffImg, buffs), (bossImg, boss), t));
        }
        if (a.PartyPanel is { } panelShot) StartPartyPanel(p.Get(s.PartyPanel), panelShot, t);
        if (a.SupportHp.Count > 0)
        {
            var (bars, at) = (a.SupportHp, s.SupportHp.At);
            changed |= Perf.Run("서포터 HP", () => { ReadSupportHpRows(bars, p.Images, at); return SupportHpChanged(); });
        }
        ReadMenuAndRest(debuffSize, a, s, t);
        return changed;
    }

    /// <summary>서포터 각성기, the dungeon name, the game menu and the 전분 search: no snapshot change of their own.</summary>
    void ReadMenuAndRest(int debuffSize, in SideAreas a, in StepShots s, TimeSpan t)
    {
        var p = _plan;
        if (a.Support is not null) { var row = p.Get(s.Support); Perf.Run("서포터 각성기", () => ReadSupport(row, debuffSize, t)); }
        if (a.Meter.Dungeon is not null) StartDungeon(p.Get(s.Dungeon), t);
        if (a.Menu.Title is not null) { var title = p.Get(s.Menu); Perf.Run("게임 메뉴 (제목 비교)", () => StepMenuTitle(title, t)); }
        if (a.Menu.Watch is not null) { var watch = p.Get(s.MenuWatch); Perf.Run("게임 메뉴 (칸 비교)", () => StepMenuWatch(watch, t)); }
        if (a.Menu.Panel is not null) StartMenu(null, p.Get(s.MenuPanel), p.Get(s.MenuPanel, 1), t);
        if (a.Meter.Search is not null) { var search = p.Get(s.Search); Perf.Run("전분 위치 찾기", () => SearchPanel(search, t)); }
    }

    void ReadPreview(in StepShots s, TimeSpan t)
    {
        _lastPreview = t;
        double bar = FitSolver.Score(_plan.Get(s.Preview), _plan.Area(s.Preview), _vp, _fit!);
        bool? panelReads = s.PreviewPanel.Taken ? PictureReads.Panel(_plan.Get(s.PreviewPanel), Geometry.PanelScale(_plan.Area(s.PreviewPanel), _vp)) : null;
        PreviewReads?.Invoke(_gen, AdjustReads.From(bar, _buffsOn ? _buffs : null, _debuffsOn ? _debuffs : null, panelReads));
    }
}
