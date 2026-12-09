using System.Diagnostics;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>DPS 미터기 (project C): once a second while it is on, the boss HP text ("current/max") and the 전분 panel at its spot
/// for this game-area size; <see cref="MeterTracker"/> keeps the record and the boss damage. Nothing while it is off.
/// 전분 위치 찾기: with no spot, or one that stopped reading (the panel moved, a first run), and in a dungeon or with a boss bar read lately
/// (<see cref="PanelSearch"/>), the whole game area is captured with the step's other reads every <see cref="MeterAreas.SearchEvery"/> and
/// searched (<see cref="JeonbunFinder"/>); a spot found is used from the next read and handed to the app to keep
/// (<see cref="MeterPanelFound"/>).</summary>
public sealed partial class Engine
{
    MeterStatus _meter = MeterStatus.None;
    bool _meterOn, _meterFull, _meterChanged;   // _meterFull: this step reads the 전분 panel too, not the boss HP alone
    TimeSpan _lastMeter = TimeSpan.MinValue, _lastBossHp = TimeSpan.MinValue, _lastSearch = TimeSpan.MinValue;
    int _panelMisses;
    bool _panelSeen;   // the last full read saw the panel without reading it (감지 중's covered-panel why)
    bool _panelNoColumn;   // ...and the panel has none of the columns the meter reads (감지 중's pick-a-column why)
    (string Key, PixelRect Rect)? _foundPanel;   // found here, until the settings carry it
    const int AnySizeEvery = 4;   // 테스트 모드: the measuring search on every 4th search that misses (12 s)
    bool _frameTried;   // 테스트 모드: a 전분 frame match ran the measuring search and found nothing (until a panel is found)
    int _searches;
    double? _measuredScale;   // 테스트 모드: the panel's size last found, tried first next time

    /// <summary>서포터 확인 (support-proof.plan.md): read the support columns on each 전분 read, set by the app while my 직업각인 is a
    /// support; never in 테스트 모드.</summary>
    public bool ReadsProof { get; set; }

    /// <summary>A 전분 spot found for a game-area size (the key of MeterPanels); on the engine thread.</summary>
    public event Action<string, PixelRect>? MeterPanelFound;

    /// <summary>What to capture for the meter this step: the HP text and the 전분 panel (null: no spot for this size), the dungeon
    /// panel when its read is due, and the whole game area when a 전분 search is due.</summary>
    (PixelRect? Hp, PixelRect? Panel, PixelRect? Dungeon, PixelRect? Search) MeterRects(Config config, in StepView v)
    {
        var now = v.Due;
        if (config.MeterOn != _meterOn)
        {
            (_meterOn, _meter, _panelMisses, _panelSeen, _panelNoColumn) = (config.MeterOn, MeterStatus.None, 0, false, false);
            Publish(now);
        }
        // The dungeon panel: for the meter's records, and for 자동 인식 (the boss name is read as text only in a raid it names).
        bool dungeonOn = _meterOn || _raidWaits;
        if (dungeonOn && DungeonChanged(now)) Publish(now);
        var dungeon = dungeonOn ? DungeonRect(v) : null;
        if (!_meterOn) return (null, null, dungeon, null);
        _meterFull = MeterAreas.Full(v, _lastMeter);
        if (MeterAreas.Paused(v))   // the HUD hidden: nothing captured or read, the meter steps as a read that found nothing
        {
            if (_meterFull && StepPaused(now)) Publish(now);
            return (null, null, dungeon, null);
        }
        var hp = MeterAreas.Hp(v, _meterFull, _lastBossHp, TimeSpan.FromSeconds(config.BossHpEvery));
        if (!_meterFull) return (hp, null, dungeon, null);
        var panel = PanelSpot(config);
        return (hp, panel, dungeon, MeterAreas.Search(v, panel is not null, _panelMisses,
            _dungeon is { Kind: DungeonKind.Raid or DungeonKind.Guardian }, _lastSearch, noMeter: _dungeon?.Kind == DungeonKind.NonRaid));
    }

    /// <summary>The spot for this game-area size: one just found, else the saved one. A spot outside the game area would fail
    /// the shared capture (and every other read with it): left out.</summary>
    PixelRect? PanelSpot(Config config)
    {
        string key = Geometry.ViewportKey(_vp);
        PixelRect? p = _foundPanel is { } f && f.Key == key ? f.Rect
            : config.MeterPanels?.TryGetValue(key, out var saved) == true ? saved : null;
        return p is { } r && r.Inside(_vp) ? r : null;
    }

    /// <summary>Looks for the panel in the captured game area (<paramref name="img"/>), at the 1080p size and the one for this
    /// screen's height.</summary>
    void SearchPanel(Image img, TimeSpan now)
    {
        _lastSearch = now;
        var area = new PixelRect(_vp.X, _vp.Y, _vp.Width, _vp.Height);
        // 테스트 모드 (user, 2026-11-12): a cropped or zoomed video shows the panel at a size the picture's height doesn't give,
        // so its size is measured when the usual two miss, and tried first after. Measuring costs 15–60 ms on most frames, up
        // to 400 on a busy one (serka-g1-90s) and 700 on a Discord stream (discord_전분_sample.png), so it runs on every
        // AnySizeEvery-th search that misses only.
        double?[] sizes = [1.0, _vp.Height / 1080.0, _testMode ? _measuredScale : null];
        var found = sizes.OfType<double>().Distinct().Select(s => JeonbunFinder.Find(img, s)).FirstOrDefault(r => r is not null);
        // A compressed video's frame that shows the panel but not its digits measures at once (JeonbunFinder.FrameShows), only
        // while no spot was found yet: once found, a re-search (after a hidden HUD) measuring a frame half covered took a wrong
        // size (belgardin-party: 1.02, its digits unread, the fight cut at 41 s).
        bool every = _testMode && _searches++ % AnySizeEvery == 0;
        bool frame = !every && found is null && _testMode && _foundPanel is null && !_frameTried
            && sizes.OfType<double>().Distinct().Any(s => JeonbunFinder.FrameShows(img, s));
        if (found is null && (every || frame))
        {
            found = JeonbunFinder.FindAnySize(img);
            if (frame && found is null) _frameTried = true;   // a frame match that measured nothing: back to every 4th miss
        }
        if (found is { } r)
        {
            var spot = new PixelRect(area.X + r.X, area.Y + r.Y, r.Width, r.Height);
            double scale = Geometry.PanelScale(spot, _vp);
            if (_testMode) _measuredScale = scale;
            string key = Geometry.ViewportKey(_vp);
            (_foundPanel, _panelMisses, _frameTried) = ((key, spot), 0, false);
            Trace.WriteLine($"[meter] 전분 found at {spot} ({key}, scale {scale:0.##})");
            MeterPanelFound?.Invoke(key, spot);
            return;
        }
        Trace.WriteLine($"[meter] 전분 search: not on screen ({area})");
    }

    /// <summary>The meter's once-a-second step while <see cref="MeterAreas.Paused"/>: as <see cref="ReadMeter"/> with no HP and no
    /// panel read, so the last figures hold for <see cref="MeterTracker.Hold"/> and then clear as before (the party sees me as not
    /// read). A hidden panel is no miss: it starts no search when the HUD comes back. True: publish.</summary>
    bool StepPaused(TimeSpan t)
    {
        (_lastMeter, _lastBossHp, _panelSeen, _panelNoColumn) = (t, t, false, false);
        var next = MeterTracker.Step(_meter, null, null, false, t) with { TintAt = _tintAt, TintLast = _tintLast };
        if (FightClock.Restarted(_meter.Clock, next.Clock)) NewGate();
        bool changed = _meterChanged | next != _meter;
        (_meter, _meterChanged) = (next, false);
        return changed;
    }

    readonly JeonbunSoftReader _jeonbunSoft = new();   // 테스트 모드 강화 읽기: the panel checked against the fight's clock

    /// <summary>Reads the captured HP text and panel (null: no spot) and steps the meter. True: publish.</summary>
    bool ReadMeter(Image hp, (Image Image, double Scale)? panel, Image? shadow, TimeSpan t)
    {
        _lastBossHp = t;
        bool present = false;
        JeonbunReading? reading = null;
        if (_meterFull)   // a half step reads the boss HP alone: no panel read, so no miss either
        {
            _lastMeter = t;
            reading = panel is not var (img, scale) ? null : GameWindow.ReadsReinforced ? _jeonbunSoft.Read(img, scale, t) : JeonbunReader.Read(img, scale);
            present = reading is not null || panel is var (seen, at) && MeterPresent(seen, at);   // a meter that doesn't read yet is no miss
            _panelMisses = present ? 0 : _panelMisses + 1;
            _panelSeen = present && reading is null;
            _panelNoColumn = _panelSeen && panel is var (shown, size) && JeonbunReader.Why(shown, size) == JeonbunMiss.NoColumn;
        }
        long hpFrom = Stopwatch.GetTimestamp();
        var bar = BossBar(hp);
        // Its own line beside "DPS 미터기 (보스 HP · 전분)", which holds it too: what the dial (보스 체력 읽기 주기) costs.
        Perf.Add("└ 보스 HP 읽기", Stopwatch.GetTimestamp() - hpFrom);
        Perf.Count("보스 HP 읽기");
        var read = bar.Hp;   // a shield in brackets counts as HP (its breaking is damage)
        var gimmickWas = _shadow;
        // The 그림자 gimmick: no bar, its number gives the HP (Engine.Shadow.cs).
        var hpRead = ShadowStep(bar, shadow, t) ?? (read is var (cur, max, _) ? (cur, max) : null);
        Saw(meter: present, boss: hpRead is not null, t);
        // Between full steps the gimmick's fast reads move its number alone: a new status would go to the party and the record
        // at their rate too (App StepMeter runs on every new status).
        if (!_meterFull && _shadow is not null) return !Equals(gimmickWas, _shadow);
        var next = MeterTracker.Step(_meter, hpRead, reading, reading is not null, t, read?.Shield ?? 0) with { TintAt = _tintAt, TintLast = _tintLast };
        if (_meterFull && reading is not null && ReadsProof && !_testMode && panel is var (proofImg, proofScale)
            && JeonbunReader.ReadSupport(proofImg, proofScale) is { } cells)   // Desktop Duplication sees what is on top: any window over the game, no proof
            next = next with { Support = cells, SupportClear = _sourceSeesBehind || GameWindow.ViewOf(_hwnd).View == GameView.Clear };
        if (FightClock.Restarted(_meter.Clock, next.Clock)) NewGate();
        _meterChanged |= next != _meter;
        _meter = next;
        // Published once a second, as before: a half step's fresher boss HP goes out with the next full one (the party's meter
        // samples stay at their rate).
        if (!_meterFull) return false;
        bool changed = _meterChanged;
        _meterChanged = false;
        return changed;
    }
}
