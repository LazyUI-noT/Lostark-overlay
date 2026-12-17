using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    sealed partial class AppSession
    {
        // 캐릭 정보 오버레이 (noncombat-overlay.plan.md) with the 스킬 정보 answers (skill-info.plan.md). One window (user,
        // 2026-12-06): the tray's 스킬 정보 and its hotkey show it at its 정보 캔버스 spot for 보이는 시간 or until pressed again,
        // wherever the game is (a fight starting leaves it open, as the old popup); else it shows on its own N s after a loading screen.
        SkillInfoService? _skillInfo;
        DispatcherTimer? _nonCombatTimer;
        DispatcherTimer? _nonCombatSettleTimer;
        TimeSpan _settleUntil;
        NonCombatView? _nonCombatView;
        string? _nonCombatFor;   // whose build was last asked for; null: ask again (opened, turned on, a loading screen ended)
        NonCombatVisibility _nonCombatVis = new();
        Snapshot? _nonCombatMine;   // the last snapshot, to draw the panel on
        readonly Dictionary<string, SkillInfoHistory?> _nonCombatSeen = [];   // per character, the history last looked at (변경점이 있을 때만)
        TimeSpan _skillInfoShownFor;   // how long the panel opened by hand has been on screen
        static readonly Snapshot NoSnapshot = new(TimeSpan.Zero, [], false, null, [], []);

        void WireSkillInfo()
        {
            _skillInfo = new SkillInfoService(_app.Dispatcher);
            _homework.Updated += BuildNonCombat;   // another character: its skills at once
            _app._tray.SkillInfo += ToggleSkillInfo;
            _app._hotkeys.Pressed += action => { if (action == nameof(HotkeySettings.SkillInfo)) _app.Dispatcher.BeginInvoke(ToggleSkillInfo); };
            _nonCombatTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _nonCombatTimer.Tick += (_, _) =>
            {
                if (_app._skillInfoOpen && _app.InfoOverlaysMayShow) _skillInfoShownFor += _nonCombatTimer.Interval;
                if (_app._skillInfoOpen && NonCombatVisibility.HandOpenOver(_skillInfoShownFor, _settings.NonCombat)) ToggleSkillInfo();
                else BuildNonCombat();
            };
            _nonCombatTimer.Start();
            _nonCombatSettleTimer = new DispatcherTimer { Interval = NonCombatVisibility.SettleDelay };
            _nonCombatSettleTimer.Tick += (_, _) =>
            {
                _nonCombatSettleTimer.Stop();
                _settleUntil = TimeSpan.Zero;
                BuildNonCombat();
            };
            // Any loading screen starts the 로딩 후 timer (into a dungeon too: not known yet), and the armory is asked after the 0.5 s settle.
            _engine.LoadingEnded += () => _app.Dispatcher.BeginInvoke(() =>
            {
                var now = Clock.Now();
                _settleUntil = now + NonCombatVisibility.SettleDelay;
                _nonCombatVis = _nonCombatVis.Loaded(now, _settings.NonCombat);
                _nonCombatFor = null;
                _nonCombatSettleTimer.Stop();
                _nonCombatSettleTimer.Start();
            });
        }

        /// <summary>The tray's 스킬 정보 or its hotkey: shows the panel (asking the API again) or hides it.</summary>
        void ToggleSkillInfo()
        {
            _app._skillInfoOpen = !_app._skillInfoOpen;
            _app._tray.SetSkillInfo(_app._skillInfoOpen);
            if (_app._skillInfoOpen)
            {
                (_nonCombatFor, _skillInfoShownFor, _settleUntil) = (null, TimeSpan.Zero, TimeSpan.Zero);
                _nonCombatSettleTimer?.Stop();
            }
            BuildNonCombat();
            _app.UpdateVisibility();
        }

        void BuildNonCombat()
        {
            if (!_settings.NonCombat.On && !_app._skillInfoOpen || _skillInfo is null)
            {
                (_nonCombatView, _nonCombatFor, _settleUntil) = (null, null, TimeSpan.Zero);
                _nonCombatSettleTimer?.Stop();
                _nonCombatSeen.Clear();   // off: a change made meanwhile isn't news when it is turned on again
                return;
            }
            try
            {
                var view = NonCombatViewNow(_skillInfo);
                if (!NonCombatView.Same(view, _nonCombatView)) _nonCombatView = view;   // the same picture keeps its reference: no redraw
            }
            // An answer the sums can't handle is logged (type only), never a crash on every tick.
            catch (Exception e) when (e is not OutOfMemoryException) { System.Diagnostics.Trace.WriteLine($"[noncombat] build failed: {e.GetType().Name}"); }
            if (_app._skillInfoOpen) PushNonCombat();   // shown by hand: drawn even while no snapshots come
        }

        NonCombatView NonCombatViewNow(SkillInfoService service)
        {
            if (_homework.Current is not { } name)
            {
                _nonCombatFor = null;
                return new([], "캐릭터 불명: 게임 메뉴(ESC)를 한 번 열면 누구인지 읽습니다.");
            }
            if (!_app._skillInfoOpen && Clock.Now() < _settleUntil)
                return _nonCombatView ?? new([], "불러오는 중: 로아 API에서 스킬을 받고 있습니다.");
            if (name != _nonCombatFor)
            {
                service.Refresh(name);   // skipped right after an answer
                _nonCombatFor = name;
            }
            var got = service.Get(name, BuildNonCombat);
            var history = service.HistoryOf(name);
            NoteChange(name, history);
            if (got.Build is not { } build) return new([], SkillInfoState(got) ?? "불러오는 중: 로아 API에서 스킬을 받고 있습니다.");
            var before = history?.Previous?.Skills.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First());
            // a skill without skill points was taken off: not listed (user, 2026-12-06)
            var infos = NonCombatCard.Learned(SkillInfoCalc.Of(build, StaggerTable.Shipped), build);
            var role = MenuPower.RoleIn(_characters.Classes, CombatPowerBook.KeyOf(build.Subclass));
            string sub = build.Subclass is { } t ? $"{build.ClassName} · {t}" : build.ClassName;
            var head = new NonCombatHead($"{name} ({sub})", build.CombatPower, role,
                history?.Previous is { } prev ? SkillInfoChange.Lines(prev, history.Current, role) : [], history?.Previous?.At.ToLocalTime());
            return new(NonCombatCard.Rows(infos, _settings.NonCombat, before), SkillInfoState(got), head);
        }

        /// <summary>변경점이 있을 때만: a build different from the one last looked at starts the panel's N s. The first look at a
        /// character only notes its history.</summary>
        void NoteChange(string name, SkillInfoHistory? history)
        {
            bool known = _nonCombatSeen.TryGetValue(name, out var seen);
            _nonCombatSeen[name] = history;
            if (known && SkillInfoChange.Found(seen, history)) _nonCombatVis = _nonCombatVis.Found(Clock.Now());
        }

        /// <summary>With each snapshot: steps when the panel shows on its own (out of dungeons and fights, N s after a loading screen
        /// or a found change) and hands it the latest view.</summary>
        void UpdateNonCombat(Snapshot? mine)
        {
            _nonCombatMine = mine;
            var now = Clock.Now();
            var (shows, next) = _nonCombatVis.Step(_settings.NonCombat, now, _app._inDungeon || _app._presence.InDungeon(now), _app._presence.BossUp(now));
            _nonCombatVis = next;
            if (shows != _app._noncombatShows)
            {
                _app._noncombatShows = shows;
                _app.UpdateVisibility();
            }
            PushNonCombat();
        }

        void PushNonCombat()
        {
            var basis = _nonCombatMine ?? (_app._skillInfoOpen ? NoSnapshot : null);
            _app._noncombat.Update(basis is null ? null : new Player("", basis with { NonCombat = _nonCombatView }));
        }

        /// <summary>Why there is no build, or no newer one; null while there is nothing to say.</summary>
        static string? SkillInfoState(SkillInfoService.Result got) => got switch
        {
            { NoKey: true } => "로아 API 키 없음: 설정 → 로아 API에서 키를 넣으세요.",
            { Loading: true } => got.Build is null ? "불러오는 중: 로아 API에서 스킬을 받고 있습니다." : null,   // the build there is stays up
            { Failed: { } s } => $"불러오지 못함: {LostArkApi.Message(s)} 스킬 정보를 다시 열면 다시 받습니다.",
            _ => null,
        };
    }
}
