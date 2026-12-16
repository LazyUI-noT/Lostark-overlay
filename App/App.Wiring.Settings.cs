using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>Settings: upgraded, saved, swapped for 테스트 모드, and given to the engine and the windows on every change.</summary>
    sealed partial class AppSession
    {
        Settings? _normalSettings;   // in 테스트 모드: the ones to go back to
        readonly SaveDebounce _debounce = new();
        string? _colorsFor;   // the character whose look was last sent
        int _colorsProfile;   // and its profile: the colours are per profile (user, 2026-11-24)

        void UpgradeSettings()
        {
            // HP 변경 감지: a value raids.json now ships (or a newer one) replaces the learned one.
            if (HpChange.Prune(_raidGates, _settings.Raids)) _debounce.Changed(Clock.Now());
            if (_raidGates.Count > 0)   // no raids.json read: Found is empty, and every picture would go
                HpCrops.Clean(HpChange.Found(_raidGates, _settings.Raids).Select(f => (f.Gate.Id, f.Difficulty, f.To)));   // pictures of rows gone since
            // Every shipped 직업각인 has settings of its own (a new one starts from its class); saved by the debounced writer.
            if (ClassProfileMigration.EnsureOwn(_settings, _characters.Classes)) _debounce.Changed(Clock.Now());
        }

        void UpgradeLayout()
        {
            // 설정 → 직업 인식 marks what was added since: the first run of a version with the list records what ships now.
            // Saved by the debounced writer (retries a locked file); unsaved, the next start just records it again.
            if (_settings.SeenSupport is null)
            {
                _settings.SeenSupport = ClassSupport.Keys(_characters.Support(slot => slot.ToString()));
                _debounce.Changed(Clock.Now());
            }
        }

        void BuildUi()
        {
            bool firstRailRecord = _settings.RailSeen is null;   // the window records it while it is built (RailNews)
            _app.BuildUi(_settings, _characters, OnSettingsChanged);
            if (firstRailRecord && _settings.RailSeen is not null) _debounce.Changed(Clock.Now());   // saved, and flushed on exit
        }

        void WireSettingsWindow()
        {
            _app._settingsWindow.DetectLive = _engine.DetectLive;
            _app._settingsWindow.WatchFrames = _engine.WatchFrames;
            _app._settingsWindow.NewShotList = _app._newShots;
            _app._settingsWindow.TakeShot = _app._takeShot;   // after BuildUi: the window doesn't exist before it
        }

        void WireReadingShots()
        {
            // 읽는 자리's pictures (reading-place.plan.md B): 전분 or 암수 turning ! saves a raid one, encoded off the engine thread.
            var readingShots = new ReadingShotStore(ReadingShots.Dir);
            _engine.RaidShotTaken += (vp, game) => Task.Run(() =>
            {
                if (readingShots.SaveRaid(vp, game, DateTime.Now, auto: true) is { } failed) Trace.WriteLine($"[reading-place] raid picture not saved: {failed}");
            });
            _engine.BackdropTaken += (vp, game) => Task.Run(() =>
            {
                if (readingShots.SaveBackdrop(vp, game) is { } failed) Trace.WriteLine($"[reading-place] backdrop not saved: {failed}");
            });
            _app._settingsWindow.ReadingStore = readingShots;
        }

        void WireSettingsLookups()
        {
            _app._settingsWindow.RefreshRecords();
            _app._settingsWindow.GameArea = () => _engine.GameAreaKey;
            _app._settingsWindow.FitHud = () => _engine.FitHud;
            _app._settingsWindow.PartyMove = (id, p) =>
            {
                bool done = _party.SetParty(id, p);
                if (!done) _app.Tell(NoticeTopic.Party, "그 파티는 이미 4명입니다.", kind: NoticeKind.Party);
                return done;
            };
        }

        // [Test]: while 테스트 모드 is on, the live settings are its own (settings.test.json) and saves go there; these are the
        // ones to go back to. settings.json is written on the way in, so a crash can't lose them.
        void EnterTestSettings()
        {
            Save(now: true);
            _normalSettings = SettingsStore.Copy(_settings);
            Settings? test = null;
            try { if (File.Exists(_testStore.Path)) { test = _testStore.Load(out bool broken); if (broken) test = null; } }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[app] test settings not read: {ex.Message}"); }
            _settings.SwapIn(test ?? SettingsStore.Copy(_settings));
            ClassProfileMigration.EnsureOwn(_settings, _characters.Classes);
            _app._settingsWindow.SettingsSwapped(test: true);
        }

        void LeaveTestSettings()
        {
            if (_normalSettings is not { } normal) return;
            Save(now: true);
            _settings.LeaveTest(normal);   // the character played before, not the video's
            _characters.ForgetTest();
            _normalSettings = null;
            Save(now: true);   // with what the app learned meanwhile
            _app._settingsWindow.SettingsSwapped(test: false);
        }

        // A failed write (file locked, disk full) is logged and left pending, so the timer retries it.
        void Write()
        {
            try
            {
                if (_normalSettings is null) _store.Save(_settings);
                else
                {
                    _testStore.Save(_settings);
                    // What the app learned meanwhile also reaches settings.json, so a crash in 테스트 모드 can't lose it.
                    var merged = SettingsStore.Copy(_settings);
                    merged.LeaveTest(SettingsStore.Copy(_normalSettings));
                    _store.Save(merged);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine($"[app] settings save failed: {ex.Message}");
                _debounce.Changed(Clock.Now());
            }
        }

        void Save(bool now)
        {
            if (now) { _debounce.Flush(); Write(); }
            else _debounce.Changed(Clock.Now());
        }

        void FlushOnExit()
        {
            if (_normalSettings is { } normal) { Save(now: true); _settings.LeaveTest(normal); _normalSettings = null; }   // leaving in 테스트 모드
            Save(now: true);
            try { _lastSave.Wait(SaveOnExit); }   // a fight saved just before closing finishes writing
            catch (AggregateException ex) { Trace.WriteLine($"[records] save before exit failed: {ex.InnerException?.Message}"); }
            if (_recorder.Finish() is { } fight && StoreNow() is var store) store.Save(Named(_app.TakeSkills(fight), store == _testRecords), KeepNow());   // the fight under way when the app closes
        }

        string PartyName() => string.IsNullOrWhiteSpace(_settings.Party.DisplayName) ? "플레이어" : _settings.Party.DisplayName.Trim();

        // Your colours, box size, layout, 빈 칸 줄이기 and arrangements as you see them, for members who receive them.
        Look MyLook()
        {
            var a = ClassProfiles.Mine(_settings);
            return new Look(a.Colors, a.Width, a.Height, a.Layout, a.CloseGaps, a.SlotOrder, a.BarOrder, a.DockOrder);
        }

        void OnSettingsChanged() { Configure(); Save(now: false); }

        void Configure()
        {
            // First: the played class's looks and 줄 수 창 go to the party and the engine (class-profiles.plan.md, wiring fix).
            // Mid-drag the drop would land in the other class's spots: retried at the next change.
            if (!_app.AnyDragging && _settings.SyncClass()) { _app.ApplyProfile(); return; }   // ApplyProfile's change runs Configure again
            if (_settings.ActiveCharacter != _colorsFor || _settings.ActiveProfile != _colorsProfile)
            {
                (_colorsFor, _colorsProfile) = (_settings.ActiveCharacter, _settings.ActiveProfile);
                _party.PublishLook(MyLook());
            }
            _gateNotice = _gateNotice.ObserveCharacter(_settings.ActiveCharacter, _homework.Current);
            bool wrongClass = ClassWarning();   // another class on screen: its gauge is not this character's to learn from
            LoadIcons();
            UpdateIconCopy();   // also when 아이콘으로 표시 was just turned on for a group with nothing saved, or the class put right
            _engine.Configure(new Engine.Config(new Dictionary<string, Fit>(_settings.Fits), _characters.AdenSlots, _app._settingsWindow.DiagnosticsShown,
                MeterSettings.WithBrandRow(ClassProfiles.Reads(_settings, _characters.AdenSlots), _settings), _characters.Gauge, _characters.ActiveClass?.AdenRects, _characters.AdenDark,
                _characters.GaugeRule, wrongClass ? GaugeReadMode.Agreed : _settings.Gauge.ReadMode, wrongClass ? null : _settings.ActiveCharacter,
                _settings.Buffs.Size, _settings.ManualHud, _settings.ManualScreen, _settings.ActiveAdjusts(), wrongClass ? null : _characters.CoreWatches,
                wrongClass || _settings.ActiveCharacter is not { } active ? null : _settings.StackSkillsOf(active),
                !wrongClass && _settings.Judgment.On(_settings.ActiveCharacter)
                    ? new JudgmentPlan(_settings.Buffs.Size) : null,
                _settings.Buffs.ReadCount(_settings.HudFor(_engine.FitHud, _engine.GameAreaKey)), _settings.Debuffs.BossIconSize, _settings.Raids.Clone(), _raidGates, _bossNames,
                _settings.Meter.On, new Dictionary<string, PixelRect>(_settings.Meter.Panels), _settings.Amsu.On, FeatureRates.Capped(_settings.Amsu.ReadsPerSecond, _settings.ReadsPerSecond), _settings.ReadsPerSecond, _settings.Debuffs.Raid, _settings.AnyInRaidOnly, _settings.Debuffs.BossCount, _settings.Debuffs.BossShown, Geometry.Shown(_settings.Buffs.Size, _settings.Buffs.Shown, _settings.HudFor(_engine.FitHud, _engine.GameAreaKey)),
                HomeworkRead: !(_settings.Meter.On && _settings.Meter.Record), BossHpEvery: MeterSettings.ClampHpEvery(_settings.Meter.HpEvery),
                AmsuSearches: FeatureRates.Capped(_settings.Amsu.SearchesPerSecond, _settings.ReadsPerSecond),
                Ring: !wrongClass && _settings.Ring.On ? _characters.Ring : null,
                OrbPick: !wrongClass && _characters.OrbAsked ? OrbHue.For(_characters.ActiveClass?.Name) : null,
                BrandOn: MeterSettings.BrandRead(_settings), BuffsRaidOnly: _settings.Buffs.AnyInRaidOnly,
                RingRaidOnly: _settings.Ring is { On: true, RaidOnly: true }, JudgmentRaidOnly: _settings.JudgmentInRaidOnly,
                AutoAsAlways: _app._autoAsAlways, BuffRowAt: _settings.Buffs.RowAt(), AutoFit: _settings.AutoFit,
                SkillRate: FeatureRates.Capped(_settings.SkillReadsPerSecond, _settings.ReadsPerSecond), BuffRate: FeatureRates.Capped(_settings.BuffReadsPerSecond, _settings.ReadsPerSecond),
                DebuffRate: FeatureRates.Capped(_settings.DebuffReadsPerSecond, _settings.ReadsPerSecond),
                DurabilityOn: _settings.Durability.On, DurabilityRate: FeatureRates.Capped(_settings.Durability.ReadsPerSecond, _settings.ReadsPerSecond)));   // the same terms as AnyInRaidOnly, which turns the presence probes on   // only after a read asked for (detection.md)   // 숙제 without a recorded fight reads the bar itself
            _engine.ReadBehind = _settings.Screens.ReadBehind;
            _app.ApplyUi();
            Draw();
        }

        void StartTimers()
        {
            // Saving: debounced edits are flushed by a light timer; everything is flushed on exit.
            new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background,
                (_, _) => { if (_debounce.Due(Clock.Now())) Write(); }, _app.Dispatcher).Start();
            new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => _app.CheckInUse(), _app.Dispatcher).Start();   // hides them once reads stop
        }

        void ShowWindows()
        {
            Configure();
            _app._overlay.Show();
            foreach (var w in _app.Others) w.Show();
            _app.UpdateVisibility();
            _engine.Start();
            _app.ApplyDisplay();
        }
    }
}
