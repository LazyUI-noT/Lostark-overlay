using System.Diagnostics;
using System.IO;
using System.Windows;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>Every snapshot: the windows drawn, the party told, the meter's second, and the saved fight it is compared with.</summary>
    sealed partial class AppSession
    {
        Snapshot? _latest;
        IReadOnlyList<Player> _peers = [];
        int _pending;   // coalesces snapshot posts so at most one waits on the UI thread
        MeterHistory _meterHistory = new();
        MeterAlign _meterAlign = new();   // the party's figures on one 전분 second
        (MeterStatus? From, MeterView? View) _meterView = (null, null);   // built once per engine meter step (1 Hz)
        string? _compareKey;   // the meter's 비교 (CompareGhost)
        MeterGhost? _compareGhost;
        (string Gate, string? Difficulty, TimeSpan At)? _compareHeld;   // the raid 비교 holds through a moment without one
        readonly Dictionary<string, MeterGhost?> _compareRead = [];      // ghosts read this session by key, so a key back needs no read
        IReadOnlyList<FightHp> _fightHp = [];   // the values this raid uses (Engine.FightHpChanged)
        ShareTrack? _hiddenShare;   // 2-2 under way: my share of the HP its bar lost
        HiddenHpState? _hidden;   // 종막 2-3: its HP shows ???, estimated from my damage and that share
        BarCountState _hiddenBar = BarCountState.None;
        RaidStatus? _hiddenStatus;   // the 줄 수 창 while it is estimated
        System.Collections.Immutable.ImmutableDictionary<string, Detection>? _detectRemembered;   // the marks MapMemory last looked at
        TimeSpan? _frameAt;
        readonly SupportProof _supportProof = new();   // 서포터 확인 of the fight part being recorded (support-proof.plan.md)
        (int Fight, int Part) _proofOf;   // the 전분 record and the recorder's part it belongs to

        // The gates with learned and this raid's HP values: what RaidData.ByHp and HiddenHp (2-2 → 2-3) name a boss by.
        IReadOnlyList<RaidGate> HpGates() => HpChange.Effective(_raidGates, _settings.Raids, _fightHp);

        void WireSnapshots()
        {
            // Engine → UI (engine thread → dispatcher).
            // prep-character.plan.md step 2: my name off the party panel, for this stay's prep line (cleared on leaving).
            _engine.PanelNameRead += lines => _app.Dispatcher.BeginInvoke(() =>
                _prepName ??= PanelName.Name(lines, [.. _settings.Homework.Characters.Select(c => c.Name)]));
            _engine.InDungeonChanged += _ => _app.Dispatcher.BeginInvoke(() => _prepName = null);   // entering and leaving: never the last stay's
            _homework.Updated += () => _doneKey = null;   // a clear added or taken back: the prep guess reads them again
            _engine.SnapshotReady += s =>
            {
                _latest = s;
                if (Interlocked.Exchange(ref _pending, 1) == 0)
                    _app.Dispatcher.BeginInvoke(() =>
                    {
                        Interlocked.Exchange(ref _pending, 0);
                        var at = _latest?.At;
                        if (at is { } a) Perf.Delay("캡처→UI", (Clock.Now() - a).TotalMilliseconds);
                        Perf.Run("앱 처리 (미터 · 기록 · 파티 보내기)", Draw);
                        _app._settingsWindow.SetDungeonSeen(_latest?.Dungeon);
                        if (at is not { } b) return;
                        Perf.Delay("캡처→그리기 끝", (Clock.Now() - b).TotalMilliseconds);
                        if (_frameAt is null) System.Windows.Media.CompositionTarget.Rendering += OnFrame;
                        _frameAt = b;
                    });
            };
        }

        // Delay from a frame's capture to the UI (perf: [perf] 지연). The WPF frame is the next System.Windows.Media.CompositionTarget.Rendering,
        // where WPF lays out and hands the drawings to its render thread; the screen adds that thread's work and DWM's vblank.
        void OnFrame(object? sender, EventArgs e)
        {
            System.Windows.Media.CompositionTarget.Rendering -= OnFrame;
            if (_frameAt is { } at) Perf.Delay("캡처→WPF 프레임", (Clock.Now() - at).TotalMilliseconds);
            _frameAt = null;
        }

        // Draws yourself and the party; publishing again is a no-op unless something changed.
        void Draw()
        {
            // The engine doesn't know the class: yours is added here, for the party and for your own gauge's glow rule.
            var mine = _latest is { } s ? s with { ClassId = _characters.ClassId } : null;
            _homework.Playing(_characters.Active?.Class, _settings.KnownSubclass);   // returns at once unless they changed
            _app.PlayingClass(GameWindow.TestMode ? null : _characters.Active?.Class);   // for the skill map, read off the UI thread
            _app._meterReadAt = WindowLinger.LastRead(mine?.Meter);
            (_app._dungeonReadAt, _app._dungeonWas) = WindowLinger.StepDungeon(_app._dungeonReadAt, _app._dungeonWas, mine?.Dungeon, Clock.Now());
            var before = _app._presence;
            _app._presence = mine?.Presence ?? RaidPresence.None;
            EndFightOutside(before);
            if (_app.FollowGame(mine?.DetectView)) Save(now: false);   // the game's area changed: the windows moved to their share of it
            _app._settingsWindow.SetSizes(mine?.Sizes);   // 게임 설정 값's ✓ ? ✗ (before 감지: the map's red follows them)
            StepSizes();   // a size read 10 times at another value: switched or offered (auto-fit.plan.md, phase 6)
            StepStatus();
            NoticeSnapshot(mine);   // 알림 오버레이: sizes and a dungeon entered (notice-overlay.plan.md)
            if (mine is not null) _app._settingsWindow.SetDetect(mine);   // 감지 중 on the map, only redrawn while it shows
            if (mine is not null && !ReferenceEquals(mine.Detect, _detectRemembered) && !GameWindow.TestMode && mine.DetectView.Height > 0
                && MapMemory.Remember(_settings.SeenReads, Geometry.ViewportKey(mine.DetectView), mine.Detect)) Save(now: false);   // 기능 맵 keeps what worked lit
            if (mine is not null && !ReferenceEquals(mine.Detect, _detectRemembered) && !GameWindow.TestMode && _engine.GameAreaKey is { } cardArea
                && CardMemory.Remember(_settings.CardSeen, cardArea, CardStamp(mine.Sizes), mine.Detect)) Save(now: false);   // 세팅 정보 keeps what worked green
            _detectRemembered = mine?.Detect;
            _app._countReadAt = WindowLinger.Seen(_app._countReadAt, mine?.Raid?.Count is not null, Clock.Now());
            _app.CheckInUse();
            var myPlace = _app.RefreshPartyOrder(_engine, _party, mine, _characters);
            if (mine is not null) _party.Publish(mine, PartyName(), ClassProfiles.SentGroups(_settings), _settings.Party.SendGauge, myPlace, MyGate(mine.Meter?.Boss.Max));
            if (mine?.Meter is { } seen) _meterHistory.Casts.Observe(mine.Slots, seen.Clock, Clock.Now());   // every frame: a cast is an edge
            if (mine?.Meter is { } status && !ReferenceEquals(status, _meterView.From)) _meterView = (status, StepMeter(status));
            else if (mine?.Meter is null && _meterView.From is not null) (_meterHistory, _meterAlign, _meterView, _recordAgain) = (new(), new(), (null, null), null);   // off: graphs start over
            if (mine is not null && mine.Meter is not null) mine = mine with { MeterView = _meterView.View };
            if (mine?.Meter is not null || _recordTest && mine is not null)
            {
                var now = Clock.Now();
                _recorder.BrandRead = _engine.BrandReading;
                _recorder.ObserveMine(mine, now);
            }
            else if (_recorder.Finish() is { } fight)   // the meter went off
            {
                SetFightOutcome(_recordSeen, MeterView.OutcomeOf(fight.Cleared));
                Trace.WriteLine($"[records] fight ended ({fight.Gate ?? "?"}, {fight.Duration:0}s): meter off");
                SaveRecord(fight);
            }
            UpdateWindows(mine);
        }

        // The channel box's gold arrow: out of the dungeon, so the fight ends now, not after the frozen timer's limit
        // (channel-cue.plan.md); 클리어 / 실패 as when the meter goes off. Only on leaving a stay: in town the arrow
        // refreshes OutSeen every second.
        void EndFightOutside(RaidPresence before)
        {
            if (_app._presence.OutSeen is { } left && left != before.OutSeen && before.Since is not null && _recorder.Finish() is { } outFight)
            {
                SetFightOutcome(_recordSeen, MeterView.OutcomeOf(outFight.Cleared));
                Trace.WriteLine($"[records] fight ended ({outFight.Gate ?? "?"}, {outFight.Duration:0}s): outside (channel box)");
                SaveRecord(outFight);
            }
        }

        void UpdateWindows(Snapshot? mine)
        {
            var me = mine is null ? null : new Player("", mine);
            _app._overlay.Update(me);
            _app._buffs.Update(me);
            _app._gauge.Update(me);
            if (_settings.Apart && mine?.Gauge is not null) _app._gauge.PlaceAtHome(_app._overlay);   // no gauge read: no home, skip the forced layout
            _app._debuffs.Update(me);
            _app._judgment.Update(me);
            _app._amsu.Update(me);
            _app._ring.Update(me);
            _app._support.Update(me);
            _app._durability.Update(me);
            UpdateNonCombat(mine);
            _app._raid.Update(mine is not null ? new Player("", _hiddenStatus is not null && mine.Meter is not null ? mine with { Raid = _hiddenStatus } : mine) : null);
            _app._meter.Update(me);
            bool overGame = _app._overlay.Visibility == Visibility.Visible || _app._meter.Visibility == Visibility.Visible;
            _app._shadow.Update(mine?.Shadow is { } shadow ? (shadow.Text, shadow.Bar) : null, overGame, _settings.Raids.ShadowHpOpacity);
            _app._shadowDealt.Update(mine?.Shadow is { } gimmick ? (EasyRead.Of(gimmick.Dealt), gimmick.DealtLabel) : null, overGame, _settings.Raids.ShadowHpOpacity);
            _app._bossHp.Update(mine?.BossHp is { } boss ? (boss.Text, boss.Label) : null, overGame, _settings.Raids.BossHpOpacity);
            _app.ShowPeers(_peers);
        }

        // 서포터 확인 (support-proof.plan.md): this step's support read into the part's proof, handed to the recorder once proven.
        // Starts over with each 전분 record and each recorded part (a proof never carries into the next part, guard 10); never in
        // 테스트 모드 (guard 5). Live it unlocks with 전투 기록 off too; only the save needs a part recorded.
        RecordProof? StepProof(MeterStatus status, bool small)
        {
            var of = (status.Clock.Fight, _recorder.Part);
            if (GameWindow.TestMode || of != _proofOf)
            {
                _supportProof.Reset();
                _proofOf = of;
                if (GameWindow.TestMode) return null;
            }
            bool known = (RaidData.ByHp(HpGates(), status.Boss.Max)?.Gate ?? RaidData.Find(_raidGates, _app._raidSeen)) is not null;
            var proof = _supportProof.Step(status.Support, BossDamage.Taken(status.Boss), SupportProof.Players(small, known), Clock.Now(), status.Clock.Timer ?? 0, status.SupportClear);
            if (proof is not null) _recorder.Prove(proof, of.Part);
            return proof;
        }

        PartyGate MyGate(long? bossMax)
        {
            var byHp = RaidData.ByHp(HpGates(), bossMax);
            return PartyGate.Resolve(byHp?.Gate, byHp?.Difficulty, RaidData.Find(_raidGates, _app._raidSeen), _latest?.Dungeon?.Difficulty, bossMax);
        }

        // The meter's second: my figures to the party (내 피해량 보내기), then the view from mine and everyone's.
        MeterView StepMeter(MeterStatus status)
        {
            var role = _characters.Role == Role.서포터 ? MeterRole.서포터 : MeterRole.딜러;
            var myGate = MyGate(status.Boss.Max);
            if (_settings.Meter.Send && MeterTracker.Mine(status, role) is { } own)
                _party.SendMeter(own with { ClassId = _characters.ClassId, AtkBuffed = _meterHistory.MyAtkBuffed, Gate = myGate.IsUnknown ? null : myGate });   // my own 공증, for 버프 분배
            var (samples, me, host) = _party.Meter();
            if (!_settings.Meter.TakesParty) samples = [];   // not sharing, or not receiving: nobody else's figures, in the meter or the record
            _app._meter.Renderer.MeterMe = me;
            int myParty = _app.PlacedParty ?? _party.Members.FirstOrDefault(m => m.Id == me)?.Party ?? 1;
            // A 4-man raid (the gate by its HP, else the one recognised; any guardian raid): the buffs' party share too.
            bool small = (RaidData.ByHp(HpGates(), status.Boss.Max)?.Gate ?? RaidData.Find(_raidGates, _app._raidSeen))?.SmallParty == true
                || _latest?.Dungeon?.Kind == DungeonKind.Guardian;
            var header = HeaderBoss(status.Boss.Max);
            bool proven = StepProof(status, small) is not null;   // A: no lock at all
            _meterHistory.BrandRead = _engine.BrandReading;
            var view = BuffLock.Apply(MeterView.Build(status, role, PartyName(), _characters.ClassId, samples, me, host, _settings.Meter, _meterHistory, Clock.Now(), myParty, _meterAlign, _latest?.Buffs, small, _latest?.Daenantu == true, _app._meterOrder, myGate),
                BuffUnlock.Locked && !proven ? BuffLock.CapFor(HpGates(), _buffCaps, status.Boss.Max, RaidData.Find(_raidGates, _app._raidSeen), _latest?.Dungeon?.Difficulty, byHand: !_settings.Raids.Auto) : null)
                with
            {
                Dungeon = header.Name,
                BossGate = header.Gate,
                BossLevel = header.Level,
                BrandUnread = !_engine.BrandReading || _meterHistory.BrandMissed,
                Character = _homework.Current ?? _prepName,
                Skill = MeterSkill.Line(_settings, ClassProfiles.ActiveKey(_settings), _meterHistory, status.Clock.Timer, s => KeyNames.OfSlot(_settings, s)),
                Ghost = CompareGhost(status.Boss.Max),
                Waiting = WindowLinger.Waiting(_app._meterReadAt, _app.DungeonNameRead(), _app._presence, Clock.Now())
            };
            if (view.Waiting) view = view with { Prep = MeterPrep.At(_latest?.Dungeon, PrepWho(), RaidData.Find(_raidGates, _app._raidSeen) is { } seen ? RaidData.Label(seen) : null, GuessGate()) };
            _engine.WantPanelName = view.Waiting && _homework.Current is null && _prepName is null;
            long bossTaken = view.BossTaken;
            _recordAgain = () => RecordStep(status, role, samples, me, myParty, bossTaken, myGate);
            _recordAgain();
            if (!view.Waiting && !view.Running && _fightOutcome is { } fo && fo.Record == status.Clock.Fight)
                view = view with { Outcome = fo.Outcome };
            StepHidden(status, role);
            return view;
        }

        void SetFightOutcome(int record, MeterOutcome outcome)
        {
            _fightOutcome = (record, outcome);
            if (_meterView.View is { Waiting: false, Running: false } mv && _meterView.From?.Clock.Fight == record && mv.Outcome != outcome)
            {
                var updated = mv with { Outcome = outcome };
                _meterView = (_meterView.From, updated);
                if (_latest is { } snap) _app._meter.Update(new Player("", snap with { MeterView = updated }));
            }
        }

        string? _prepName;   // my name read off the party panel this stay (UI thread)

        // Who the prep line names (prep-character.plan.md): the ESC menu's name, else a guess from the class played (with none
        // picked, the party window's slot-1 icon: display only) and the read raid's entry level.
        PrepWho PrepWho()
        {
            var active = _characters.Active is { Class.Length: > 0 } a ? a : null;
            string? cls = active?.Class ?? (_latest?.PartyPanel?.Mine is [var me, ..] && me.ClassId is { } id ? UI.Emblems.Class(id)?.Name : null);
            string? sub = active?.Subclass is { Length: > 0 } s ? s : null;
            return PrepCharacter.Of(_homework.Current ?? _prepName, cls, sub, _settings.Homework.Characters, PrepCharacter.EntryLevel(_raidGates, _latest?.Dungeon), DoneThisWeek());
        }

        string? _doneKey;   // the raid title and week DoneThisWeek last read the clears for (UI thread)
        IReadOnlySet<string>? _done;

        // Who cleared the read raid this week (숙제), read from disk once per raid title, week and change of the clears.
        IReadOnlySet<string>? DoneThisWeek()
        {
            if (_latest?.Dungeon is not { Kind: DungeonKind.Raid, Title: { } title } dungeon) return null;
            var week = Homework.WeekStart(DateTime.Now);
            string key = $"{title}|{week:O}";
            if (key == _doneKey) return _done;
            _doneKey = key;
            _done = PrepCharacter.Done(_homework.Clears(), _homework.Raids, _raidGates, dungeon, week);   // Load returns [] on a read error
            return _done;
        }

        // Everyone's figures this second: the party's, and mine from this PC under my party name and party.
        List<MeterSample> Everyone(MeterStatus status, MeterRole role, IReadOnlyList<MeterSample> samples, ulong me, int myParty)
        {
            string myName = _party.Members.FirstOrDefault(m => m.Id == me)?.Name ?? PartyName();
            var all = samples.Where(s => s.Id != me).ToList();
            if (MeterTracker.Mine(status, role) is { } own) all.Add(own with { Id = me, Name = myName, ClassId = _characters.ClassId, Party = myParty });
            return all;
        }

        // 종막 2-3's estimated HP (HiddenHp) into the 줄 수 창, while its gate's 줄 수 창 is on: "≈45% / 70% · 1.2조", glowing at
        // its HP % left alerts. The share comes from 2-2 (its gate by HP, else 자동 인식: 하드 2-2 has no HP in the data).
        void StepHidden(MeterStatus status, MeterRole role)
        {
            var r = _settings.Raids;
            var now = Clock.Now();
            _hiddenShare = HiddenHp.Track(_hiddenShare, status, role, now);
            var was = _hidden;
            _hidden = HiddenHp.Step(_hidden, HpGates(), RaidData.Find(_raidGates, _app._raidSeen), status, _hiddenShare, role, now);
            if (was is null != _hidden is null)
                Trace.WriteLine(_hidden is { } on ? $"[raid] {on.Gate.Id}: HP estimated, max {on.Max / 1e8:0}억, 2-2 share {(on.Share is { } s ? $"{s * 100:0.0}%" : "none")}" : "[raid] HP estimate ended");
            if (_hidden is not { } est || !r.CountOn(est.Gate.Id))
            {
                (_hiddenStatus, _hiddenBar) = (null, BarCountState.None);
                return;
            }
            _hiddenBar = BarAlert.Update(_hiddenBar, (int)Math.Ceiling(est.LeftPercent), now, BarAlert.Thresholds(r.AlertsOf(est.Gate), r.OffsetOf(est.Gate.Id)));
            bool glow = r.Glow && BarAlert.Glowing(_hiddenBar, r.GlowUntil, r.GlowSeconds, r.GlowBars, now);
            _hiddenStatus = r.Shown(new RaidStatus(est.Gate, null, glow, HiddenHp.Label(est, status.Panel, role), glow ? GateBar.GlowMemo(est.Gate, r, _hiddenBar.FiredAt) : null));
        }

        // The dungeon panel last read gives the difficulty (and the name, when no known gate was seen); guardian raids are daily
        // content and aren't kept.
        // The meter header's dungeon, gate and difficulty (user 2026-12-03; the dungeon's name, not the boss's, 2026-12-05): by the
        // boss's max HP (raids.json, then the bosses learned from fights), else the recognised gate with the dungeon panel's difficulty.
        (string? Name, string? Gate, string? Level) HeaderBoss(long? max)
        {
            // "4막: 파멸의 성채" → "파멸의 성채", as BossNameText.Candidates names a raid; "3막" stays.
            static (string, string?) Of(RaidGate g) => g.Raid is { Length: > 0 } raid
                ? (raid[(raid.IndexOf(':') + 1)..].Trim(), g.Gate is { Length: > 0 } n ? n : null) : (RaidData.Label(g), null);
            if (RaidData.ByHp(HpGates(), max) is var (g, level)) { var (name, gate) = Of(g); return (name, gate, level); }
            if (max is { } hp && _settings.BossBook.TryGetValue(hp, out var learned)) return (_latest?.Dungeon is { Kind: DungeonKind.Raid, Title: { Length: > 0 } title } ? title : learned.Name, null, learned.Difficulty);
            if (RaidData.Find(_raidGates, _app._raidSeen) is { } seen) { var (name, gate) = Of(seen); return (name, gate, _latest?.Dungeon?.Difficulty); }
            return (null, null, null);
        }

        RaidGate? _gateGuess;
        string? _gateKey;

        // The gate expected at the entrance, before the boss's name (user, 2026-12-03): the one after this week's last cleared gate
        // of this character on this raid and difficulty, from the saved fights (MeterPrep.NextGate). Read off the UI thread when the
        // character, the panel's raid, the week or the record folder change, as 비교; null until then or when it can't tell.
        RaidGate? GuessGate()
        {
            var dungeon = _latest?.Dungeon;
            string? who = _homework.Current ?? _prepName;
            if (dungeon is not { Kind: DungeonKind.Raid } || who is null) return null;
            var store = StoreNow();
            var week = Homework.WeekStart(DateTime.Now);
            var candidates = BossNameText.Candidates(_raidGates, dungeon);
            // keyed on the resolved gates, not the panel's text, so a reread title doesn't drop the guess and read the disk again
            string key = $"{who}|{string.Join(',', candidates.Select(c => c.Id))}|{dungeon.Difficulty}|{week:O}|{store == _testRecords}|{store.Changed}";
            if (key == _gateKey) return _gateGuess;
            (_gateKey, _gateGuess) = (key, null);
            _ = Task.Run(() =>
            {
                try
                {
                    var next = MeterPrep.NextGate(store.List().Select(x => x.Record), candidates, who, dungeon.Difficulty, week);
                    _app.Dispatcher.BeginInvoke(() => { if (_gateKey == key) _gateGuess = next; });
                }
                catch (Exception ex)   // a guess only: no guess, and no retry until the key changes (a saved fight changes it)
                {
                    Trace.WriteLine($"[meter] gate guess not read: {ex.Message}");
                }
            });
            return null;
        }

        // The live fight's gate and difficulty as SaveRecord will name it: by its max HP, else the boss book and the dungeon panel.
        (string? Gate, string? Difficulty) LiveRaid(long? max) =>
            RaidData.ByHp(HpGates(), max) is var (g, level) ? (RaidData.Label(g), level)
            : BossBook.Resolve(_settings.BossBook, max, _latest?.Dungeon, RaidData.Find(_raidGates, _app._raidSeen) is { } seen ? RaidData.Label(seen) : null);

        // 비교 (lostark-api.plan.md phase 6): the saved fight of this raid and character, read off the UI thread when the
        // character, the raid, the pick or the record folder change (a deleted or edited fight drops at once); not per frame.
        MeterGhost? CompareGhost(long? max)
        {
            ((string? gate, string? difficulty), _compareHeld) = MeterCompare.Hold(LiveRaid(max), _compareHeld, Clock.Now());
            string? who = _homework.Current;
            string? chosen = who is not null && gate is not null ? _settings.MeterCompare.GetValueOrDefault(MeterCompare.Key(who, gate, difficulty)) : null;
            var store = StoreNow();
            var mode = _settings.CompareMode;   // 최근, 최고 DPS or the pressed one (user, 2026-12-15)
            string key = $"{who}|{gate}|{difficulty}|{chosen}|{mode}|{store == _testRecords}|{store.Changed}";
            if (key == _compareKey) return _compareGhost;
            if (_compareRead.TryGetValue(key, out var known))
            {
                (_compareKey, _compareGhost) = (key, known);
                return known;
            }
            (_compareKey, _compareGhost) = (key, null);
            _ = Task.Run(() =>
            {
                try
                {
                    var ghost = MeterCompare.Pick(store.List(), who, gate, difficulty, chosen, mode) is { } pick ? new MeterGhost(MeterCompare.Ghost(pick.Record), mode) : null;
                    _app.Dispatcher.BeginInvoke(() =>
                    {
                        if (_compareRead.Count >= 16) _compareRead.Clear();   // keys carry the store's change count: old ones never match again
                        _compareRead[key] = ghost;
                        if (_compareKey == key) _compareGhost = ghost;
                    });
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Trace.WriteLine($"[meter] 비교 not read: {ex.Message}");
                    _app.Dispatcher.BeginInvoke(() => { if (_compareKey == key) _compareKey = null; });   // the next step tries again
                }
            });
            return null;
        }
    }
}
