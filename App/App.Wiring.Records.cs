using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>전투 기록 and 휴지통: the fight being recorded, its save, and its verdict.</summary>
    sealed partial class AppSession
    {
        readonly FightRecorder _recorder = new();   // 전투 기록: the fight the meter follows
        readonly RecordStore _importedRecords = new(Path.Combine(RecordStore.DefaultDir, "imported"));   // other users' fights: apart, never pruned
        Task _lastSave = Task.CompletedTask;
        // The last fight's 클리어 / 실패, settled by the next 전분 record's boss once its bar is read (FightSettle). One at a time:
        // the next fight saved replaces it. Temp, not shown.
        (ToSettle State, Task<string?> Saving, RecordStore Store)? _toSettle;
        // The last fight saved and the 전분 record it was in: a fight that ends later in the same record is the rest of it (cut at
        // a stop under the kill line or at the pause limit), joined into its file (FightRegions.Rejoined, user 2026-11-11).
        // Fight holds every part's boss reads, for the verdict. In memory only: an app restart in between joins nothing.
        (FightRecord Fight, Task<string?> Saving, RecordStore Store, int Record)? _lastSaved;
        int _recordSeen;   // the 전분 record at the last RecordStep
        (int Record, MeterOutcome Outcome)? _fightOutcome;   // the finished fight's assumed outcome for the meter header
        Action? _recordAgain;   // the last RecordStep, set by StepMeter

        RecordStore StoreNow() => GameWindow.TestMode ? _testRecords : _records;

        int KeepNow() => _settings.RecordKeep;

        void SaveHeldFights()
        {
            foreach (var s in new[] { _records, _testRecords })   // 자동 저장 off's last fight, from before 0.20
                try { s.SaveHeld(KeepNow()); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] held fight not saved: {ex.Message}"); }
        }

        void StartRecorderTimer()
        {
            // The recorder's own second: the engine publishes a status only when something on screen changed, and with the HUD and
            // 전분 gone nothing does, so the death save's 5 s and 멈춤 허용 would run out only at the next change. The last status
            // is stepped again while a fight is recording; the recorder's waits go by the time given, not by the status.
            new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) =>
            {
                if (_recorder.Recording && _latest?.Meter is { } shown && ReferenceEquals(shown, _meterView.From)
                    && FightRecorder.MayStepAgain(Clock.Now(), _engine.ReadAt, _engine.ReadingSince)) _recordAgain?.Invoke();
            }, _app.Dispatcher).Start();
        }

        void StartRecordTest()
        {
            var standIn = FightClockState.None;
            var start = Clock.Now();
            new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) =>
            {
                var now = Clock.Now();
                if (!GameWindow.TestMode)
                {
                    if (_recorder.Finish() is { } done)
                    {
                        Trace.WriteLine($"[record-test] saved: {done.Duration:0} s, {done.Events.Count} events");
                        SaveRecord(done);
                    }
                    (standIn, start) = (FightClockState.None, now);
                    return;
                }
                if (standIn.Timer is null) Trace.WriteLine("[record-test] 테스트 모드 on: recording");
                standIn = FightClock.Update(standIn, (int)(now - start).TotalSeconds, now);
                (_recorder.Me, _recorder.MyClass, _recorder.MySubclass) = (PartyName(), _characters.ClassId, _characters.Active?.Subclass);
                _recorder.InRaid = true;   // the stand-in clock records whatever is on screen
                if (_recorder.Step(MeterStatus.None with { Clock = standIn }, [], [new(PartyName(), _characters.ClassId, null, 1)], 0, "녹화 시험",
                    now, DateTime.Now) is { } fight) SaveRecord(fight);
            }, _app.Dispatcher).Start();
        }

        void WireRecords()
        {
            _app._settingsWindow.Records = _records;
            _app._settingsWindow.TestRecords = _testRecords;
            _app._settingsWindow.ImportedRecords = _importedRecords;
            _app._settingsWindow.BestRecordChanged += best => _app.Tell(NoticeTopic.BestRecord, $"최고 DPS 기록 바뀜: {best.Amounts}", key: RailNews.BestPrefix + best.Key);
            Task.Run(() =>   // the fights read off the UI thread first: what is the best now, so the next save can tell a change
            {
                try { _records.List(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] list failed: {ex.Message}"); return; }
                _app._settingsWindow.RefreshRecords();
            });
            EmptyBins();
            new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => EmptyBins(), _app.Dispatcher).Start();
        }

        // 휴지통 비우기 (user, 2026-11-10): every week at the chosen day and hour; a time passed while the app was off runs at start.
        void EmptyBins()
        {
            if (BinSchedule.Due(DateTime.Now, _settings.BinEmptyDay, _settings.BinEmptyHour, _settings.BinEmptiedAt) is not { } at) return;
            bool done = true;
            foreach (var store in new[] { _records, _testRecords, _importedRecords })
                try { Trace.WriteLine($"[records] bin emptied: {store.EmptyBin(at.ToUniversalTime())}"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { done = false; Trace.WriteLine($"[records] bin emptying failed: {ex.Message}"); }
            if (!done) return;   // a file held open: tried again next minute, not marked as run
            _settings.BinEmptiedAt = at;
            Save(now: false);
            _app._settingsWindow.RefreshRecords();
        }

        // 전투 기록's second: everyone's figures (mine from this PC, as the meter shows them) and who is in the fight.
        void RecordStep(MeterStatus status, MeterRole role, IReadOnlyList<MeterSample> samples, ulong me, int myParty, long bossTaken, PartyGate? myGate = null)
        {
            if (!_settings.Meter.Record)   // 전투 기록 off: a fight under way is dropped, not saved
            {
                if (_recorder.Finish() is { } dropped) Trace.WriteLine($"[records] fight dropped ({dropped.Gate ?? "?"}, {dropped.Duration:0}s): 전투 기록 off");
                return;
            }
            // Any raid dungeon (user, 2026-11-03; guardian raids and non-raid contents like 천상/지옥/나락/카던 excluded): its panel read, or unread with a boss bar (saved as 알 수 없음,
            // named in 편집). The 전분 timer alone (a dummy, the field) starts nothing.
            bool inRaid = _latest?.Dungeon is { } dungeon ? dungeon.Kind == DungeonKind.Raid : status.Boss.Max is not null;
            if (inRaid != _recorder.InRaid)
                Trace.WriteLine($"[records] in raid: {inRaid} (dungeon {_latest?.Dungeon?.Kind.ToString() ?? "unread"}, boss bar {(status.Boss.Max is null ? "unread" : "read")})");
            _recorder.InRaid = inRaid;
            _recorder.ShadowOn = _latest?.Daenantu == true;
            _recorder.AmsuOn = _settings.Amsu.On;   // the bombs are recorded (and their gain shown) only while read
            _recorder.Support = role == MeterRole.서포터;
            _recorder.BrandRead = _engine.BrandReading;   // 낙인 N/A for a fight not read through (BrandRecord)
            (_recorder.Panel, _recorder.SupportClass, _recorder.Classes) = (_latest?.PartyPanel, _engine.SupportClass, _characters.Classes);   // 파티 자리
            _recorder.PauseLimit = TimeSpan.FromSeconds(Math.Clamp(_settings.RecordPauseSeconds, Settings.MinRecordPause, Settings.MaxRecordPause));
            // My name as the party knows it (a taken name gets a number there), so no member's lane is mine.
            string myName = _party.Members.FirstOrDefault(m => m.Id == me)?.Name ?? PartyName();
            (_recorder.Me, _recorder.MyClass, _recorder.MySubclass) = (myName, _characters.ClassId, _characters.Active?.Subclass);
            bool filterGate = _settings.Meter.FilterByGate && myGate is { IsUnknown: false };
            var usedSamples = filterGate ? [.. samples.Where(s => s.Id == me || PartyGate.Compatible(myGate, s.Gate))] : samples;
            var all = Everyone(status, role, usedSamples, me, myParty);
            List<RecordMember> members =
            [
                new(myName, _characters.ClassId, null, myParty),
                .. _party.Members.Where(m => m.Id != me && (!filterGate || PartyGate.Compatible(myGate, m.Gate))).Select(m => new RecordMember(m.Name, _peers.FirstOrDefault(p => p.Name == m.Name)?.Snapshot.ClassId ?? 0, null, m.Party)),
            ];
            string? gate = RaidData.Find(_raidGates, _app._raidSeen) is { } g ? RaidData.Label(g) : null;
            bool wasRecording = _recorder.Recording;
            int recordBefore = _recordSeen;
            _recordSeen = status.Clock.Fight;
            var clockNow = Clock.Now();
            _recorder.Cutscene(_engine.HudVisible, _engine.Loading, _engine.BannerRead(clockNow) ? _latest?.AwakeningChanged : null, status.Boss.Max, clockNow);
            _recorder.PlaceName = _engine.Place;   // the place names the label showed go into the record (location-read.plan.md)
            var ended = _recorder.Step(status, all, members, bossTaken, gate, Clock.Now(), DateTime.Now);
            if (!wasRecording && _recorder.Recording)
            {
                Trace.WriteLine($"[records] fight started ({gate ?? "gate unread"}, 전분 {status.Clock.Fight})");
                if (StoreNow() != _testRecords) _api.LookupAtStart(_homework.Current);   // the 전투력 it is played at: one call (user, 2026-12-06)
            }
            if (ended is { } fight)
            {
                Trace.WriteLine($"[records] fight ended ({fight.Gate ?? "?"}, {fight.Duration:0}s, {(fight.Cleared switch { true => "클리어", false => "실패", _ => "결과 모름" })}, "
                    + $"{fight.Events.Count} events, {fight.Samples.Count} samples){(_recorder.Restarted ? ": new 전분 record" : "")}");
                int record = _recorder.Restarted ? recordBefore : status.Clock.Fight;   // the one the fight was in
                SetFightOutcome(record, MeterView.OutcomeOf(fight.Cleared));
                var cut = _lastSaved is { } l && l.Record == record && l.Store == StoreNow() ? _lastSaved : null;
                var saving = SaveRecord(fight, cut?.Saving);
                // A retry starts on the first bar, which only the cut part may hold: the verdict looks at every part's.
                var whole = cut is { } c ? fight with { Boss = [.. c.Fight.Boss, .. fight.Boss] } : fight;
                _lastSaved = (whole, saving, StoreNow(), record);
                _toSettle = FightSettle.After(whole, _recorder.Restarted, status.Clock.Fight) is { } waiting ? (waiting, saving, StoreNow()) : null;
            }
            else Settle(status);
        }

        // Written once, off the UI thread, when a fight ends (spec § D Cost budget).
        // The class played, for the file name and the list; a 테스트 모드 fight is [Test] until 편집 gives it one (user, 2026-11-05).
        // With the character's 전투력 and item level from the API (lostark-api.plan.md phase 5); a [Test] fight's class isn't played.
        FightRecord Named(FightRecord fight, bool test)
        {
            var named = _homework.Name(fight with { MyClassName = test ? RecordCharacter.TestClass : _characters.Active?.Class });
            // No 전투력 without a key (settings-access.plan.md B): fights saved before keep theirs.
            return test || !CredentialVault.Saved ? named : RecordPower.Stamp(named, _settings.CombatPower, _api.Levels, _api.AtStart);
        }

        // Returns the saved file's name once written (null: not saved). rejoin: the save of the fight this one may be the rest of.
        Task<string?> SaveRecord(FightRecord fight, Task<string?>? rejoin = null)
        {
            var dungeon = _latest?.Dungeon;
            if (dungeon?.Kind is DungeonKind.Guardian or DungeonKind.NonRaid) { Trace.WriteLine($"[records] {dungeon.Kind} ({dungeon.Title}): not saved"); return Task.FromResult<string?>(null); }
            long? hp = BossBook.FightHp(fight.Boss);   // one per gate and difficulty: names the fight once learned
            if (RaidData.ByHp(HpGates(), hp) is var (shipped, level))   // a gate raids.json knows by HP: its own name
                return Store(fight with { Gate = RaidData.Label(shipped), Difficulty = level }, rejoin);
            // A video's fight names nothing for the game: boss names are learned only from real fights.
            if (!GameWindow.TestMode && BossBook.ToLearn(_settings.BossBook, hp, dungeon) is { } learned)
            {
                _settings.BossBook[hp!.Value] = learned;
                Trace.WriteLine($"[records] boss HP {hp} learned as {learned.Name} [{learned.Difficulty}]");
                Save(now: false);
            }
            var (name, difficulty) = BossBook.Resolve(_settings.BossBook, hp, dungeon, fight.Gate);
            return Store(fight with { Gate = name, Difficulty = difficulty }, rejoin);
        }

        Task<string?> Store(FightRecord fight, Task<string?>? rejoin)
        {
            var store = StoreNow();   // read now: test mode may end before the save runs
            fight = _app.TakeSkills(fight);   // the slots' skills, read during the fight
            // The 코어 set for the 직업각인 the fight was played on (user, 2026-12-06), read here on the UI thread; a 테스트 모드
            // fight's class isn't played.
            if (store != _testRecords && _characters.Active is { Class: { } cls } && fight.MySubclass is { } sub)
                fight = fight with { Core = RecordCore.Of(_settings.CoreOf(Settings.CharacterKey(cls, sub))) };
            var saving = Task.Run(() =>
            {
                string? file = null;
                try
                {
                    var named = Named(fight, store == _testRecords);
                    var key = ProofKey.Key;   // 서포터 확인: signed for this install; a [Test] fight saves none (guard 5)
                    named = store == _testRecords || key is null ? named with { Proof = null } : ProofSigner.Sign(named, key);
                    // Waited for before the list is read, so the list has it (that save catches everything: it never throws).
                    string? cutFile = rejoin?.Result;
                    var joined = RecordJoin.Of(store.List(), named, cutFile);
                    if (joined is not null) Trace.WriteLine($"[records] {joined.File} goes on: saved as {joined.Whole.Gate}{(joined.Cut is null ? "" : " (rejoined)")}");
                    file = joined is not null ? EditOrSave(store, joined.File, ProofSigner.Joined(joined.Whole, joined.Before, named, key), named) : store.Save(named, KeepNow());
                    if (store == _records)   // a clear counts even when the fight isn't kept
                    {
                        // The cut part's clear was counted when it was saved: the whole fight's result decides now.
                        if (joined?.Cut is { Cleared: true } cut) _homework.Failed(cut);
                        _homework.Saved(joined?.Cut is null ? named : joined.Whole);
                    }
                    Trace.WriteLine($"[records] saved {file}");
                    _app._settingsWindow.RefreshRecords();
                    return file;
                }
                // Any error: the task's result is all that is kept, so one not caught here would vanish with it.
                catch (Exception ex)
                {
                    Trace.WriteLine(file is null ? $"[records] save failed ({fight.Gate ?? "?"}): {ex.GetType().Name}: {ex.Message}"
                        : $"[records] saved {file}, then failed: {ex.GetType().Name}: {ex.Message}");
                    return file;
                }
            });
            _lastSave = saving;
            return saving;
        }

        // The merge's 2-1 file gone meanwhile (deleted or renamed in 전투 기록 as the fight ended): this part saved on its own
        // instead, never lost (csharp-reviewer, 2026-11-10).
        string EditOrSave(RecordStore store, string file, FightRecord merged, FightRecord named)
        {
            try { return store.Edit(file, merged, KeepNow()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine($"[records] {file} not editable before the merge ({ex.GetType().Name}): saved apart");
                return store.Save(named, KeepNow());
            }
        }

        // The next record's boss settles the last saved fight (FightSettle).
        void Settle(MeterStatus status)
        {
            if (_toSettle is not { } s) return;
            bool hit = status.Boss.Max is not null && BossDamage.Taken(status.Boss) > 0;
            var (next, judge) = FightSettle.Step(s.State, _app._inDungeon, status.Clock.Fight, hit, s.Saving.IsCompleted);
            _toSettle = next is null ? null : s with { State = next };
            if (!judge || s.Saving.Result is not { } file || FightSettle.Change(s.State.Fight, status.Boss.Max!.Value, HpGates()) is not { } cleared) return;
            if (_lastSaved is { } saved) SetFightOutcome(saved.Record, MeterView.OutcomeOf(cleared));
            Trace.WriteLine($"[records] {file}: {(cleared ? "클리어" : "실패")} by the next record's boss");
            _ = Task.Run(() =>
            {
                try
                {
                    if (s.Store.SetCleared(file, cleared) is { } settled && s.Store == _records)
                    {
                        if (cleared) _homework.Saved(settled);
                        else _homework.Failed(settled);   // saved as 클리어 (the bar gone), then the same boss again
                    }
                    _app._settingsWindow.RefreshRecords();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] result not written: {ex.Message}"); }
            });
        }
    }
}
