using System.Collections.Immutable;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>감지 중 (Phase 5): each reader's ✓ ? ! from what this step already read (DetectBoard), into the snapshot.</summary>
public sealed partial class Engine
{
    ImmutableDictionary<string, Detection> _detect = DetectBoard.Empty;
    ImmutableDictionary<string, PixelRect> _detectAreas = ImmutableDictionary<string, PixelRect>.Empty;
    ImmutableDictionary<string, IReadOnlyList<GridLine>> _detectGrid = ImmutableDictionary<string, IReadOnlyList<GridLine>>.Empty;
    ImmutableDictionary<string, DetectPicture> _detectPictures = ImmutableDictionary<string, DetectPicture>.Empty;
    DetectPicture? _detectLivePicture;
    ImmutableHashSet<string> _detectRetakes = [];   // moved boxes waiting for their new picture (detect-pictures.plan.md)
    volatile string? _detectLiveId;
    TimeSpan _lastLive = TimeSpan.MinValue;
    /// <summary>Live: the one box, twice a second (pyosi-map.plan.md, Live's cost).</summary>
    static readonly TimeSpan LiveEvery = TimeSpan.FromMilliseconds(500);
    readonly List<(string Id, bool Live)> _pictureWanted = [];
    bool _pictureTaken;

    volatile FrameGaps? _gaps;
    /// <summary>리소스 검사's frame-gap check (null: off): each captured frame's time goes in with the parts that ran since the last one.</summary>
    public void WatchFrames(FrameGaps? gaps) => _gaps = gaps;

    /// <summary>The 감지 page's Live box (null: off, also when paused or the page closes). From the UI thread.</summary>
    public void DetectLive(string? id) => _detectLiveId = id;

    /// <summary>A raid reader turned ! (<see cref="ReadingShots.ShootsOnFail"/>): the whole game area at that moment, for 읽는 자리's
    /// raid pictures. On the engine thread; the image is the handler's to keep.</summary>
    public event Action<Viewport, Image>? RaidShotTaken;

    /// <summary>스킬창 first read on this game area this run (<see cref="ReadingShots.TakesBackdrop"/>): the whole game area, for the 표시
    /// page's chip cards. On the engine thread; the image is the handler's to keep.</summary>
    public event Action<Viewport, Image>? BackdropTaken;

    /// <summary>The wanted-picture ids of the whole game area (no reader's box has them).</summary>
    const string RaidShotId = "reading-place:raid", BackdropId = "reading-place:backdrop";
    Viewport? _backdropFor;   // the game area this run's backdrop was taken on
    /// <summary>One raid picture a dungeon stay (user, 2026-12-03; was one a 30 s): each cutscene turned 전분 or 암수 ! and saved
    /// another whole-area PNG. Cleared on entering and on leaving a dungeon (Engine.Presence.cs), so each stay takes one.</summary>
    bool _raidShotThisStay;

    /// <summary>The pictures StepDetect asked for, each reader's area plus its margin: they ride on the next step's capture (a
    /// capture of their own would wait for a new frame and take it from the reads).</summary>
    List<(string Id, PixelRect Area, bool Live)> PictureRects()
    {
        var game = new PixelRect(_vp.X, _vp.Y, _vp.Width, _vp.Height);
        var rects = _pictureWanted.Select(w => (w.Id, Area: w.Id is RaidShotId or BackdropId ? (game.Width > 0 && game.Height > 0 ? game : null)
                : _detectAreas.TryGetValue(w.Id, out var a) ? DetectBoard.Around(a, _vp) : null, w.Live))
            .Where(w => w.Area is not null).Select(w => (w.Id, w.Area!.Value, w.Live)).ToList();
        _pictureWanted.Clear();
        return rects;
    }

    /// <summary>No frame this step: a mark's moment is asked for again (Live asks on its own).</summary>
    void PicturesMissed(List<(string Id, PixelRect Area, bool Live)> wanted) =>
        _pictureWanted.AddRange(wanted.Where(w => !w.Live && w.Id != RaidShotId).Select(w => (w.Id, false)));   // a raid picture isn't retried: the next ! takes one

    /// <summary>Keeps the captured pictures (their own images, not the reused buffers).</summary>
    void TakePictures(List<(string Id, PixelRect Area, bool Live)> wanted, List<Image> images, int at, TimeSpan t)
    {
        for (int i = 0; i < wanted.Count; i++)
        {
            int k = i;
            if (wanted[k].Live) Perf.Run("Live", () => Keep(k));   // timed for 리소스 검사's Live row
            else Keep(k);
        }

        void Keep(int i)
        {
            var img = images[at + i];
            for (int b = 3; b < img.Bgra.Length; b += 4) img.Bgra[b] = 255;   // the desktop's alpha is undefined
            if (wanted[i].Id == RaidShotId)
            {
                System.Diagnostics.Trace.WriteLine($"[detect] raid picture {img.Width}x{img.Height}");   // no path or content (plan B)
                RaidShotTaken?.Invoke(_vp, img);
                return;
            }
            if (wanted[i].Id == BackdropId)
            {
                _backdropFor = _vp;
                System.Diagnostics.Trace.WriteLine($"[detect] backdrop {img.Width}x{img.Height}");
                BackdropTaken?.Invoke(_vp, img);
                return;
            }
            var p = new DetectPicture(img, wanted[i].Area, t, wanted[i].Id, DateTime.Now);
            if (wanted[i].Live) _detectLivePicture = _detectLiveId == wanted[i].Id ? p : null;
            else
            {
                _detectPictures = _detectPictures.SetItem(wanted[i].Id, p);
                _detectRetakes = _detectRetakes.Remove(wanted[i].Id);
                System.Diagnostics.Trace.WriteLine($"[detect] picture {wanted[i].Id} {img.Width}x{img.Height}");
            }
            _pictureTaken = true;
        }
    }

    /// <summary>A box moved (위치 조정 applied, a size setting) drops its kept picture and asks for one of where it reads now, on the
    /// next step's capture; asked again each step until one is taken (no frame, the area off the game). Not while 위치 조정 is open:
    /// the box is placed on the pictures it had. Nothing is asked while no box moved (detect-pictures.plan.md).</summary>
    /// <returns>Publish: a picture was dropped or a retake ended.</returns>
    bool StepRetakes(ImmutableDictionary<string, Detection> next)
    {
        bool changed = false;
        if (!_previewing)
            foreach (var id in DetectBoard.Retakes(_detectPictures, _detectAreas, _vp, next))
            {
                _detectPictures = _detectPictures.Remove(id);
                _detectRetakes = _detectRetakes.Add(id);
                changed = true;
            }
        var ended = _detectRetakes.Where(id => next.GetValueOrDefault(id) is not { Mark: not DetectMark.Waiting }   // off or ? again: no picture to show
            || !_detectAreas.TryGetValue(id, out var area) || DetectBoard.Around(area, _vp) is null).ToList();   // nowhere on the game to take it
        if (ended.Count > 0) { _detectRetakes = _detectRetakes.Except(ended); changed = true; }
        foreach (var id in _detectRetakes)
            if (!_pictureWanted.Any(w => w.Id == id && !w.Live)) _pictureWanted.Add((id, false));
        return changed;
    }

    /// <summary>Where each reader looks now (screen pixels), for the 감지 page: the areas the reads already use.</summary>
    ImmutableDictionary<string, PixelRect> Areas(Config config)
    {
        var areas = ImmutableDictionary.CreateBuilder<string, PixelRect>();
        if (_fit is not { } fit) return areas.ToImmutable();
        var slots = SlotInfo.All.Select(s => Geometry.Slot(s, _vp, fit, config.AdenRects)).ToList();
        int left = slots.Min(r => r.X), top = slots.Min(r => r.Y);
        areas["skill"] = new PixelRect(left, top, slots.Max(r => r.X + r.Width) - left, slots.Max(r => r.Y + r.Height) - top);
        areas["buff"] = Geometry.BuffArea(_vp, fit, config.DebuffSize, BuffRow(config, fit).Count);
        areas[DetectPlace.DebuffRow] = Geometry.DebuffArea(_vp, fit, config.DebuffSize);   // no map box: 위치 조정 moves it, the table reads it
        areas["boss"] = Geometry.BossTextRow(_vp, fit);
        areas["amsu"] = Geometry.BossDebuffStrip(_vp, fit, BossSizeRead(config));
        areas["judg"] = Geometry.BuffArea(_vp, fit, config.DebuffSize, Geometry.JudgmentBoxCount);
        if (ShownPanel(config) is { } panel) areas["g-jeonbun"] = panel;
        areas["dungeon"] = Geometry.DungeonPanel(_vp, fit);
        areas["char"] = Geometry.MenuArea(_vp, Geometry.RefMenuPanel);   // the ESC 게임 메뉴's panel, read while it is open
        if (PanelArea() is { } party) areas["partypanel"] = party;
        return areas.ToImmutable();
    }
    /// <summary>My 파티 창's saved spot on this game area (screen pixels); null before the first setup saved one or on another shape.</summary>
    PixelRect? PanelArea() => _panelFeed?.Spot?.AreaIn(_vp.Width, _vp.Height) is { } a ? new PixelRect(_vp.X + a.X, _vp.Y + a.Y, a.Width, a.Height) : null;

    /// <summary>The 전분 box the 감지 page draws: the session's while placing, else the spot in use, else with the meter on the usual spot, so
    /// the page can pick the box and place it. Null: the meter is off with no spot, nothing to show.</summary>
    PixelRect? ShownPanel(Config config) => _previewPanel ?? PanelSpot(config) ?? (_meterOn ? Geometry.UsualPanel(_vp) : null);

    (Viewport, Fit?) _detectLayout;
    /// <summary>The menu is read about 1/s while open: a name this recent still counts as finding.</summary>
    static readonly TimeSpan CharacterNamedFor = TimeSpan.FromSeconds(2.5);
    object? _areasKey;
    ImmutableDictionary<string, TimeSpan> _foundSent = ImmutableDictionary<string, TimeSpan>.Empty;   // each reader's LastFound as last published (세팅 정보)

    /// <returns>Publish: a mark changed.</returns>
    bool StepDetect(Config config, TimeSpan t)
    {
        // Another window, size or fit: start over. Not while 위치 조정 moves the fit: the pictures a box is placed on stay.
        var layout = _previewing && _detectLayout.Item1 == _vp ? _detectLayout : (_vp, _fit);
        if (layout != _detectLayout)
        {
            (_detectLayout, _detect, _detectPictures, _detectLivePicture, _detectRetakes) = (layout, DetectBoard.Empty, ImmutableDictionary<string, DetectPicture>.Empty, null, []);
            _pictureWanted.Clear();
        }
        var on = new HashSet<string>();
        if (!config.Reads.VoteOnly) on.Add("skill");
        if (_buffsOn) on.Add("buff");
        if (_gaugeOn) on.Add("aden");
        if (_meterOn) { on.Add("g-jeonbun"); on.Add("dungeon"); }
        if (_meterOn || BossHpPlan.Wanted(config.Raids, config.RaidGates ?? [], config.HomeworkRead)) on.Add("boss");
        if (_amsuOn || _brandOn) on.Add("amsu");   // the boss debuff row: 암수 and 낙인 read it
        if (_judgmentOn) on.Add("judg");
        if (ReadPartyPanel || ReadSupportHp) on.Add("partypanel");
        if (Ocr.Value is not null) on.Add("char");   // the game menu read has no switch: on wherever Windows OCR is
        // Without a fit the skill reader already fails at once and there is no strip, so 암수 isn't failed for size too.
        var inputs = new DetectInputs(Seen, _fit is not null, _hud.Visible, _buffs.Any(b => b.Active), _gauge is not null,
            _presence.InDungeon(t), _presence.BossUp(t), _meter.PanelFound, _bossHp.View is not null, _dungeon is { Kind: DungeonKind.Raid or DungeonKind.Guardian },
            _fit is not { } fit || Amsu.Readable(_vp, fit, BossSizeRead(config)), _amsu.Up.Count > 0, _judgment.IconSeen,
            Interlocked.Read(ref _menuNamedTicks) is var named && named > 0 && t - TimeSpan.FromTicks(named) <= CharacterNamedFor,
            (_amsuOn && _amsuWatch.Filled > 0) || (_brandOn && _brand.Filled > 0), _panelSeen, _panelNoColumn, _partyPanel is { Stale: false });
        var next = DetectBoard.Step(_detect, inputs, on, t);
        bool changed = next.Count != _detect.Count || next.Any(kv => _detect.GetValueOrDefault(kv.Key) is var was && (was?.Mark != kv.Value.Mark || was?.Why != kv.Value.Why
            || was?.Block != kv.Value.Block));
        (bool found, _foundSent) = DetectBoard.Republish(_foundSent, next);
        changed |= found;
        foreach (var id in DetectBoard.Moments(_detect, next)) _pictureWanted.Add((id, false));   // the moment a mark turns, next step
        if (next.Any(kv => ReadingShots.ShootsOnFail(kv.Key) && kv.Value.Mark == DetectMark.Failed && _detect.GetValueOrDefault(kv.Key)?.Mark != DetectMark.Failed)
            && !_pictureWanted.Any(w => w.Id == RaidShotId) && !_raidShotThisStay)
        {
            _raidShotThisStay = true;
            _pictureWanted.Add((RaidShotId, false));
        }   // 전분 or 암수 turned !: the whole game area too (reading-place.plan.md B)
        if (ReadingShots.TakesBackdrop(_backdropFor == _vp, next.GetValueOrDefault("skill")) && !_pictureWanted.Any(w => w.Id == BackdropId))
            _pictureWanted.Add((BackdropId, false));   // 스킬창 first read: the chip cards' backdrop (user, 2026-11-19)
        _detectPictures = _detectPictures.RemoveRange(_detectPictures.Keys.Where(id => !next.ContainsKey(id)).ToList());   // switched off
        changed |= StepRetakes(next);
        if (_detectLiveId is not { } live) { changed |= _detectLivePicture is not null; _detectLivePicture = null; }
        else if (Seen && Elapsed(t, _lastLive, LiveEvery)) { _lastLive = t; _pictureWanted.Add((live, true)); }
        changed |= _pictureTaken;
        _pictureTaken = false;
        foreach (var (id, d) in next)
            if (_detect.GetValueOrDefault(id)?.Mark != d.Mark && d.Mark != DetectMark.Waiting)
                System.Diagnostics.Trace.WriteLine($"[detect] {id} {(d.Mark == DetectMark.Concrete ? "✓" : "!")} at {t.TotalSeconds:0.0}s{(d.Why is { } why ? $": {why}" : "")}");
        _detect = next;
        var areasKey = (_vp, _fit, config.DebuffSize, BuffRow(config, _fit).Count, BossSizeRead(config), ShownPanel(config), config.AdenRects, PanelArea());   // AdenRects: a class switch to 발키리 moves Z/C
        if (areasKey.Equals(_areasKey)) return changed;
        (_areasKey, _detectAreas) = (areasKey, Areas(config));   // only when the layout moves
        _detectGrid = _fit is not { } gridFit ? ImmutableDictionary<string, IReadOnlyList<GridLine>>.Empty
            : _detectAreas.Keys.ToImmutableDictionary(id => id, id => ReadingGrid.Of(id, _vp, gridFit, config.DebuffSize, BuffRow(config, gridFit).Count, BossSizeRead(config), ShownPanel(config), config.AdenRects));
        return true;
    }
}
