using System.Diagnostics;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>What the engine and the game window report: the raid, the fit, what is learned, the class, the diagnostics.</summary>
    sealed partial class AppSession
    {
        // Dev: 클래스 인식 자동 on a replay's video too (class-detect.plan.md).
        readonly bool _classDev = Environment.GetEnvironmentVariable("GAUGE_CLASS_DETECT") == "1";
        readonly System.Collections.Concurrent.ConcurrentDictionary<SlotId, Engine.DebugRow> _debugRows = new();
        int _debugPending;
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, Engine.ExtraDebugRow> _extraRows = new();
        int _extraPending;

        void WireGameState()
        {
            _app._gameForeground = _foreground.IsGameForeground;
            _engine.GameForeground = _app._gameForeground;   // calibration pictures and 스킬창 맞추기 only while the game is in front
            _engine.InDungeonChanged += inside => _app.Dispatcher.BeginInvoke(() =>
            {
                _app._inDungeon = inside;
                _app.UpdateVisibility();
                // The bar is often back before the dungeon is known: entering one starts a 직업각인 watch, which also stops a class
                // watch from the bar's return switching the class inside (class-detect: never in a dungeon).
                if (inside) WatchClass(ClassDetect.OnBarBack(_settings.ClassDetect, true, GameWindow.TestMode, _classDev));
            });
            _engine.ReadBehind = _settings.Screens.ReadBehind;
            _engine.ShownBehindChanged += shown => _app.Dispatcher.BeginInvoke(() => { _app._gameBehind = shown; _app.UpdateVisibility(); });
            _engine.BehindChanged += status => _app.Dispatcher.BeginInvoke(() => _app._settingsWindow.SetBehindStatus(status));
            _engine.OtherAppForeground = _foreground.IsOtherForeground;   // another app in front: nothing is read (outside 테스트 모드)
            _foreground.OtherChanged += other => _engine.OtherAppForeground = other;
        }

        void WireGameEvents()
        {
            _engine.GameRunningChanged += running => _app.Dispatcher.BeginInvoke(() => { _app._tray.SetGameRunning(running); _app._settingsWindow.SetGameRunning(running); if (running) _app.ApplyDisplay(); });
            _engine.RaidRecognised += id => _app.Dispatcher.BeginInvoke(() =>
            {
                _app._raidSeen = id;
                _app._tray.SetRaid(_settings.Raids, _raidGates, id);
                _app._settingsWindow.SetRaidSeen(id, _latest?.Dungeon?.Difficulty);
            });
            // HP 변경 감지: this raid's values; confirmed ones are kept (a video's fight changes nothing for the game).
            _engine.FightHpChanged += list => _app.Dispatcher.BeginInvoke(() =>
            {
                var before = _fightHp;   // what this raid had: a value new to the list is a raid that read it (HP 변경 감지's count)
                _fightHp = list;
                if (!GameWindow.TestMode && HpChange.Keep(_raidGates, _settings.Raids, list, DateTime.UtcNow, before))
                {
                    Trace.WriteLine("[raid] HP change kept");
                    Configure();   // the engine's copy of the 레이드 settings, for after this raid
                    Save(now: false);
                }
                _app._settingsWindow.SetFightHp(list);
            });
        }

        /// <summary>When an unasked fit found the bar hidden: its bar-shown edge, if soon (<see cref="ClassDetect.AfterAutoFit"/>), 클래스 인식 자동 skips.</summary>
        TimeSpan? _autoFitBarAt;

        /// <summary>Starts 클래스 인식 자동's watch, if any, and asks the engine for the next ready 초각스.</summary>
        void WatchClass(ClassWatch watch)
        {
            if (watch != ClassWatch.없음 && _characters.WatchClass(watch == ClassWatch.직업각인)) _engine.RequestSubclass();
        }

        void WireFit()
        {
            _engine.HudVisibleChanged += visible => _app.Dispatcher.BeginInvoke(() =>
            {
                _app._hudVisible = visible;
                _app.UpdateVisibility();
                // 클래스 인식 자동: the bar back, the next ready 초각스 tells the class (in a dungeon the 직업각인 only).
                bool afterAutoFit = visible && ClassDetect.AfterAutoFit(_autoFitBarAt, Clock.Now());
                if (visible) _autoFitBarAt = null;
                if (visible) WatchClass(ClassDetect.OnBarBack(_settings.ClassDetect, _app._inDungeon, GameWindow.TestMode, _classDev, afterAutoFit));
            });
            _engine.FitNeeded += vp => _app.Dispatcher.BeginInvoke(() =>
            {
                if (_settings.FirstRunDone) _app.Tell(NoticeTopic.NoFit, $"이 게임 화면 크기({vp.Width}×{vp.Height})에 맞춘 스킬창이 없습니다. 모든 스킬이 준비되면 설정 → 인게임 설정 → 자동 맞추기를 누르세요.", NoticeKind.Problem);
            });
            _engine.AutoFitted += (vp, fit, message, detected, barNew) => _app.Dispatcher.BeginInvoke(() =>
            {
                if (detected is not null) _settings.DetectedScreen = detected;   // 직접 입력 starts from it
                _settings.Fits[Geometry.ViewportKey(vp)] = fit;
                _autoFitBarAt = barNew ? Clock.Now() : null;
                HudRefitted();
                Configure();
                Save(now: true);
                _app._settingsWindow.SetFitResult(message, false);
                FirstRunOver();
                StepGuide();
                if (!CardFitted()) _app.Tell(NoticeTopic.FitResult, message, NoticeKind.Guide);
            });
            _engine.FitFinished += (vp, fit, message, detected, test, canRevert) => _app.Dispatcher.BeginInvoke(() =>
            {
                // 테스트 모드 (as the engine ran the fit, not as the flag is now: it may have been switched meanwhile): a fit of the
                // video in front is the engine's alone (memory); the game's saved fits stay as they are.
                if (detected is not null && !test) _settings.DetectedScreen = detected;   // 직접 입력 starts from it
                if (fit is not null && !test) { _settings.Fits[Geometry.ViewportKey(vp)] = fit; Configure(); Save(now: true); }
                // A 테스트 모드 fit request says what its fine-tune did ("자동 맞춤 82.5% · +3, −1 px"), and 되돌리기 what it put back.
                var text = (test ? "테스트 모드: " : "") + (test && fit is not null ? message : FitText(vp, fit, message));
                _app._settingsWindow.SetFitResult(text, canRevert);
                if (fit is not null && !test) FirstRunOver();
                StepGuide();
                if (fit is not null && !test && CardFitted()) return;   // the card tells it
                _app.Tell(NoticeTopic.FitResult, text, fit is null ? NoticeKind.Problem : NoticeKind.Guide);
            });
        }

        void WireLearned()
        {
            _engine.EmblemCaptured += emblem => _app.Dispatcher.BeginInvoke(() =>
            {
                if (_characters.OnEmblem(emblem) is { } note)
                {
                    _app._settingsWindow.Reload();
                    _app.Tell(NoticeTopic.Subclass, note);
                }
                _characters.CheckClass(emblem);   // against the class now set; Configure (below) warns if it's another
                OnSettingsChanged();   // also saves a newly learned emblem
            });
            _engine.IconSeen += (slot, icon, run) => _app.Dispatcher.BeginInvoke(() => OnIcon(slot, icon, run));
            // Remembered for that 직업각인 (not the one active by the time this runs, if it changed).
            _engine.StackSkillLearned += (character, slot) => _app.Dispatcher.BeginInvoke(() =>
            {
                if (!_settings.AddStackSkill(character, slot)) return;
                Configure();
                Save(now: true);
            });
            // 전분 위치 찾기: a spot the engine found is kept for that game-area size (설정 → DPS 미터기 shows it).
            _engine.MeterPanelFound += (key, spot) => _app.Dispatcher.BeginInvoke(() =>
            {
                if (_settings.Meter.Panels.TryGetValue(key, out var was) && Math.Abs(was.X - spot.X) <= 2 && Math.Abs(was.Y - spot.Y) <= 2 && was.Width == spot.Width) return;   // the same spot, a pixel off
                _settings.Meter.Panels[key] = spot;
                Configure();
                Save(now: true);
                _app._settingsWindow.Reload();
            });
            // A character picked by hand (tray, 설정 or first run, all through CharacterService.Pick): its emblem is learned.
            _characters.Picked += _engine.RequestEmblem;
            _app._settingsWindow.GainsResetRequested += () => { _engine.ResetGains(); _app.Tell(NoticeTopic.App, $"{_settings.ActiveCharacter}의 배운 게이지 값을 지웠습니다."); };
            // 스킬창 다시 맞추기 by hotkey (the tray and 설정 below): the same Refit.
            _app._hotkeys.Pressed += action => { if (action == nameof(HotkeySettings.DetectCharacter)) _app.Dispatcher.BeginInvoke(() => Refit()); };
        }

        /// <summary>A 클래스 인식 retry is waiting (<see cref="ClassDetect.RetryAfter"/>).</summary>
        bool _classRetry;

        void WireClassFinder()
        {
            _engine.SubclassSlotCaptured += (slot, greyedSkills, ordinary) => _app.Dispatcher.BeginInvoke(async () =>
            {
                if (_characters.ClassSearchDue(GameWindow.TestMode && !_classDev))
                {
                    string? last = _characters.ActiveClass?.Name;
                    bool greyed = greyedSkills is not null;
                    try
                    {
                        // Off the UI thread: a full search and the 일반 slots' vote take a moment.
                        var (found, slots) = await Task.Run(() => Perf.RunCpu("클래스 인식", () =>
                        {
                            var f = SkillClassFinder.Find(IconPrint.Framings(slot), SkillLibrary.Shipped, last, greyed);
                            bool ask = !greyed && f.Class is not null && f.Class != last;   // the usual case, the same class, votes on nothing
                            return (f, ask ? SkillClassFinder.Confirm(ordinary.Select(o => IconPrint.Framings(o)), SkillLibrary.Shipped, f.Class!) : SkillClassFinder.Verdict.Unsure);
                        }));
                        Trace.WriteLine($"[class] {found.Class ?? "?"}/{found.Subclass ?? "-"} {(found.Fast ? "fast" : "full")} {found.Score:0.000} lead {found.Lead:0.000} slots {slots}{(greyed ? " greyed" : "")} (was {last ?? "기본"})");
                        if (_characters.OnClassFound(found, slots, greyed) is { } changed)
                        {
                            _app._settingsWindow.Reload();
                            _app.Tell(NoticeTopic.Character, changed);
                        }
                        if (_characters.Watching && !_classRetry)
                        {
                            _classRetry = true;   // one retry pending at a time: a watch restarted meanwhile doesn't double them
                            _ = Task.Delay(ClassDetect.RetryAfter).ContinueWith(_ => _app.Dispatcher.BeginInvoke(() => { _classRetry = false; if (_characters.Watching) _engine.RequestSubclass(); }));
                        }
                    }
                    // The search is optional: the engine has already spent this capture, so a failure here must not lose the 직업각인 request below.
                    catch (Exception ex) when (ex is not OutOfMemoryException) { Trace.WriteLine($"[class] search failed: {ex}"); }
                }
                if (_characters.OnSubclassSlot(slot, greyedSkills, SkillPoolLearning.Offered(greyedSkills is not null, GameWindow.TestMode, ordinary)) is not { } note) { OnSettingsChanged(); return; }   // ClassMismatch or the history may have changed
                _app._settingsWindow.Reload();
                _app.Tell(NoticeTopic.Subclass, note);
                OnSettingsChanged();
            });
            _engine.OrbSubclassSeen += sub => _app.Dispatcher.BeginInvoke(() =>
            {
                Trace.WriteLine($"[class] orb colour: {sub}");
                // Configure first in any case: the request is used up, so the engine stops reading the orb's colour.
                if (_characters.OnOrbSubclass(sub) is not { } note) { OnSettingsChanged(); return; }
                _app._settingsWindow.Reload();
                _app.Tell(NoticeTopic.Subclass, note);
                OnSettingsChanged();
            });
        }

        void WireDiagnostics()
        {
            // Same coalescing as SnapshotReady: keep only the latest row per slot and post one drain at a time.
            _engine.Debug += row =>
            {
                _debugRows[row.Slot] = row;
                if (Interlocked.Exchange(ref _debugPending, 1) != 0) return;
                _app.Dispatcher.BeginInvoke(() =>
                {
                    Interlocked.Exchange(ref _debugPending, 0);
                    foreach (var slot in _debugRows.Keys.ToList())
                        if (_debugRows.TryRemove(slot, out var r)) _app._settingsWindow.UpdateDiagnostics(r.Slot, r.Crop, r.Reading, r.State);
                });
            };

            // Buff, debuff and boss rows of the debug window, coalesced the same way (latest per key).
            _engine.ExtraDebug += row =>
            {
                _extraRows[row.Key] = row;
                if (Interlocked.Exchange(ref _extraPending, 1) != 0) return;
                _app.Dispatcher.BeginInvoke(() =>
                {
                    Interlocked.Exchange(ref _extraPending, 0);
                    foreach (var key in _extraRows.Keys.ToList())
                        if (_extraRows.TryRemove(key, out var r)) _app._settingsWindow.UpdateDiagnostics(r.Key, r.Crop, r.Reading, r.State);
                });
            };
        }

        void WireForeground()
        {
            // Platform → engine / UI.
            _foreground.Changed += fg => { _engine.GameForeground = fg; _app.Dispatcher.BeginInvoke(() => { _app._gameForeground = fg; _app.UpdateVisibility(); if (fg && _settings.Screens.Display == DisplayMap.GameDisplay) _app.ApplyDisplay(); }); };
            // The foreground event can be missed or come for a window mid-switch (Alt+Tab): asked again every second.
            var verify = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            verify.Tick += (_, _) => _foreground.Verify();
            verify.Start();
            _foreground.OwnChanged += own => _app.Dispatcher.BeginInvoke(() => { _app._ownForeground = own; _app.UpdateVisibility(); });
            _app._settingsWindow.SourceInitialized += (_, _) => Own();
            Own();   // already shown (0 until then)
        }

        // 설정 in front shows the overlays like the game (켜기); its handle exists once it is first shown.
        void Own() { _foreground.OwnWindow = new System.Windows.Interop.WindowInteropHelper(_app._settingsWindow).Handle; _foreground.Recheck(); }
    }
}
